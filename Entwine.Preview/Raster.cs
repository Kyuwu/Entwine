using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace Entwine.Preview;

/// <summary> One texture ImGui draws from: the font atlas, as RGBA with red in the lowest byte. </summary>
internal sealed unsafe class Texture
{
    public int Width;
    public int Height;
    public uint* Pixels;
}

/// <summary>
/// Turns what ImGui wants drawn into pixels, on the processor. ImGui hands over triangles with a colour and a
/// texture position at every corner; this fills them the way a graphics card would, slowly but with no window,
/// no device and no game.
/// </summary>
internal sealed unsafe class Raster
{
    public readonly int Width;
    public readonly int Height;

    // Red, green, blue and coverage per pixel, each 0 to 1.
    private readonly float[] colour;

    public Raster(int width, int height)
    {
        Width = width;
        Height = height;
        colour = new float[width * height * 4];
    }

    public void Clear(Vector4 with)
    {
        for (var i = 0; i < colour.Length; i += 4)
        {
            colour[i] = with.X;
            colour[i + 1] = with.Y;
            colour[i + 2] = with.Z;
            colour[i + 3] = with.W;
        }
    }

    /// <summary> A soft two-colour backdrop, so translucent windows show what they would look like over a game. </summary>
    public void Backdrop(Vector3 top, Vector3 bottom)
    {
        for (var y = 0; y < Height; y++)
        {
            var mix = y / (float)Math.Max(1, Height - 1);
            var row = Vector3.Lerp(top, bottom, mix);
            for (var x = 0; x < Width; x++)
            {
                var at = (y * Width + x) * 4;
                colour[at] = row.X;
                colour[at + 1] = row.Y;
                colour[at + 2] = row.Z;
                colour[at + 3] = 1f;
            }
        }
    }

    // ImGui's growing array as it lies in memory.
    private struct RawVector
    {
#pragma warning disable CS0649 // filled by ImGui, read through a pointer
        public int Size;
        public int Capacity;
        public void* Data;
#pragma warning restore CS0649
    }

    public void Draw(ImDrawDataPtr data, IReadOnlyDictionary<nint, Texture> textures)
    {
        var raw = data.Handle;
        if (raw == null || raw->Valid == 0)
            return;

        var origin = raw->DisplayPos;
        for (var n = 0; n < raw->CmdListsCount; n++)
        {
            var list = raw->CmdLists[n];
            var commands = (RawVector*)&list->CmdBuffer;
            var indices = (RawVector*)&list->IdxBuffer;
            var vertices = (RawVector*)&list->VtxBuffer;
            var vertex = (ImDrawVert*)vertices->Data;
            var index = (ushort*)indices->Data;

            for (var c = 0; c < commands->Size; c++)
            {
                var command = (ImDrawCmd*)commands->Data + c;
                if (command->UserCallback != null || command->ElemCount == 0)
                    continue;

                var clipMinX = Math.Max(0, (int)MathF.Floor(command->ClipRect.X - origin.X));
                var clipMinY = Math.Max(0, (int)MathF.Floor(command->ClipRect.Y - origin.Y));
                var clipMaxX = Math.Min(Width, (int)MathF.Ceiling(command->ClipRect.Z - origin.X));
                var clipMaxY = Math.Min(Height, (int)MathF.Ceiling(command->ClipRect.W - origin.Y));
                if (clipMaxX <= clipMinX || clipMaxY <= clipMinY)
                    continue;

                textures.TryGetValue(*(nint*)&command->TextureId, out var texture);

                for (var i = 0u; i + 2 < command->ElemCount; i += 3)
                {
                    var a = vertex[command->VtxOffset + index[command->IdxOffset + i]];
                    var b = vertex[command->VtxOffset + index[command->IdxOffset + i + 1]];
                    var d = vertex[command->VtxOffset + index[command->IdxOffset + i + 2]];
                    a.Pos -= origin;
                    b.Pos -= origin;
                    d.Pos -= origin;
                    Triangle(a, b, d, texture, clipMinX, clipMinY, clipMaxX, clipMaxY);
                }
            }
        }
    }

    private static float Edge(Vector2 a, Vector2 b, float x, float y) => (b.X - a.X) * (y - a.Y) - (b.Y - a.Y) * (x - a.X);

    // A pixel exactly on an edge belongs to one of the two triangles that share it, never to both.
    private static bool Owns(Vector2 a, Vector2 b)
    {
        var dx = b.X - a.X;
        var dy = b.Y - a.Y;
        return dy < 0f || (dy == 0f && dx > 0f);
    }

    private void Triangle(ImDrawVert a, ImDrawVert b, ImDrawVert c, Texture? texture, int minX, int minY, int maxX, int maxY)
    {
        var area = Edge(a.Pos, b.Pos, c.Pos.X, c.Pos.Y);
        if (MathF.Abs(area) < 1e-6f)
            return;

        // Keep one winding, so the edge tests below read the same for every triangle.
        if (area < 0f)
        {
            (b, c) = (c, b);
            area = -area;
        }

        var x0 = Math.Max(minX, (int)MathF.Floor(MathF.Min(a.Pos.X, MathF.Min(b.Pos.X, c.Pos.X))));
        var y0 = Math.Max(minY, (int)MathF.Floor(MathF.Min(a.Pos.Y, MathF.Min(b.Pos.Y, c.Pos.Y))));
        var x1 = Math.Min(maxX, (int)MathF.Ceiling(MathF.Max(a.Pos.X, MathF.Max(b.Pos.X, c.Pos.X))));
        var y1 = Math.Min(maxY, (int)MathF.Ceiling(MathF.Max(a.Pos.Y, MathF.Max(b.Pos.Y, c.Pos.Y))));
        if (x1 <= x0 || y1 <= y0)
            return;

        var ownAb = Owns(a.Pos, b.Pos);
        var ownBc = Owns(b.Pos, c.Pos);
        var ownCa = Owns(c.Pos, a.Pos);

        var colourA = Unpack(a.Col);
        var colourB = Unpack(b.Col);
        var colourC = Unpack(c.Col);
        var flat = a.Col == b.Col && b.Col == c.Col;
        var plain = texture == null || (a.Uv == b.Uv && b.Uv == c.Uv);
        var plainTexel = plain && texture != null ? Sample(texture, a.Uv) : Vector4.One;
        var inverse = 1f / area;

        for (var y = y0; y < y1; y++)
        {
            var py = y + 0.5f;
            for (var x = x0; x < x1; x++)
            {
                var px = x + 0.5f;
                var wc = Edge(a.Pos, b.Pos, px, py);
                var wa = Edge(b.Pos, c.Pos, px, py);
                var wb = Edge(c.Pos, a.Pos, px, py);
                if (wc < 0f || wa < 0f || wb < 0f)
                    continue;
                if ((wc == 0f && !ownAb) || (wa == 0f && !ownBc) || (wb == 0f && !ownCa))
                    continue;

                wa *= inverse;
                wb *= inverse;
                wc *= inverse;

                var source = flat ? colourA : colourA * wa + colourB * wb + colourC * wc;
                source *= plain ? plainTexel : Sample(texture!, a.Uv * wa + b.Uv * wb + c.Uv * wc);
                if (source.W <= 0f)
                    continue;

                var at = (y * Width + x) * 4;
                var keep = 1f - source.W;
                colour[at] = source.X * source.W + colour[at] * keep;
                colour[at + 1] = source.Y * source.W + colour[at + 1] * keep;
                colour[at + 2] = source.Z * source.W + colour[at + 2] * keep;
                colour[at + 3] = source.W + colour[at + 3] * keep;
            }
        }
    }

    private static Vector4 Unpack(uint packed)
        => new((packed & 0xFF) / 255f, ((packed >> 8) & 0xFF) / 255f, ((packed >> 16) & 0xFF) / 255f, (packed >> 24) / 255f);

    /// <summary> The texture's colour at a position, smoothed between the four nearest texels. </summary>
    private static Vector4 Sample(Texture texture, Vector2 uv)
    {
        var x = uv.X * texture.Width - 0.5f;
        var y = uv.Y * texture.Height - 0.5f;
        var x0 = (int)MathF.Floor(x);
        var y0 = (int)MathF.Floor(y);
        var fx = x - x0;
        var fy = y - y0;

        var top = Vector4.Lerp(Texel(texture, x0, y0), Texel(texture, x0 + 1, y0), fx);
        var bottom = Vector4.Lerp(Texel(texture, x0, y0 + 1), Texel(texture, x0 + 1, y0 + 1), fx);
        return Vector4.Lerp(top, bottom, fy);
    }

    private static Vector4 Texel(Texture texture, int x, int y)
    {
        x = Math.Clamp(x, 0, texture.Width - 1);
        y = Math.Clamp(y, 0, texture.Height - 1);
        return Unpack(texture.Pixels[y * texture.Width + x]);
    }

    public byte[] ToRgba()
    {
        var bytes = new byte[Width * Height * 4];
        for (var i = 0; i < colour.Length; i++)
            bytes[i] = (byte)Math.Clamp((int)MathF.Round(colour[i] * 255f), 0, 255);
        return bytes;
    }
}
