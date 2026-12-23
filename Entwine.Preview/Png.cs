using System;
using System.IO;
using System.IO.Compression;

namespace Entwine.Preview;

/// <summary> Writes a picture as a PNG file, and reads the plain ones the plugin carries. </summary>
internal static class Png
{
    private static readonly uint[] CrcTable = BuildCrcTable();

    public static void Save(string path, int width, int height, byte[] rgba)
    {
        using var file = File.Create(path);
        file.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);

        var header = new byte[13];
        WriteBigEndian(header, 0, (uint)width);
        WriteBigEndian(header, 4, (uint)height);
        header[8] = 8; // bits per channel
        header[9] = 6; // RGBA
        Chunk(file, "IHDR", header);

        using var packed = new MemoryStream();
        using (var zlib = new ZLibStream(packed, CompressionLevel.Optimal, leaveOpen: true))
        {
            var stride = width * 4;
            for (var y = 0; y < height; y++)
            {
                zlib.WriteByte(0); // no filter on this row
                zlib.Write(rgba, y * stride, stride);
            }
        }

        Chunk(file, "IDAT", packed.ToArray());
        Chunk(file, "IEND", []);
    }

    /// <summary> Reads a PNG of eight bits a channel, with or without see-through and not interlaced, as RGBA; null for any other. </summary>
    public static (int Width, int Height, byte[] Rgba)? Load(Stream file)
    {
        using var whole = new MemoryStream();
        file.CopyTo(whole);
        var bytes = whole.ToArray();
        int Number(int at) => bytes[at] << 24 | bytes[at + 1] << 16 | bytes[at + 2] << 8 | bytes[at + 3];
        if (bytes.Length < 33 || bytes[24] != 8 || bytes[25] is not (2 or 6) || bytes[28] != 0)
            return null;

        var (width, height, channels) = (Number(16), Number(20), bytes[25] == 6 ? 4 : 3);
        using var packed = new MemoryStream();
        for (var at = 8; at + 8 <= bytes.Length;)
        {
            var length = Number(at);
            if (bytes[at + 4] == 'I' && bytes[at + 5] == 'D' && bytes[at + 6] == 'A' && bytes[at + 7] == 'T')
                packed.Write(bytes, at + 8, length);
            at += length + 12;
        }

        packed.Position = 0;
        using var zlib = new ZLibStream(packed, CompressionMode.Decompress);
        var stride = width * channels;
        var (row, above, rgba) = (new byte[stride], new byte[stride], new byte[width * height * 4]);
        for (var y = 0; y < height; y++)
        {
            var filter = zlib.ReadByte();
            zlib.ReadExactly(row);
            for (var x = 0; x < stride; x++)
            {
                var (left, up, corner) = (x >= channels ? row[x - channels] : 0, (int)above[x], x >= channels ? above[x - channels] : 0);
                row[x] += (byte)(filter switch { 1 => left, 2 => up, 3 => (left + up) / 2, 4 => Paeth(left, up, corner), _ => 0 });
            }

            for (var x = 0; x < width; x++)
            {
                for (var c = 0; c < 4; c++)
                    rgba[(y * width + x) * 4 + c] = c < channels ? row[x * channels + c] : (byte)255;
            }

            (row, above) = (above, row);
        }

        return (width, height, rgba);
    }

    private static int Paeth(int left, int up, int corner)
    {
        var guess = left + up - corner;
        var (a, b, c) = (Math.Abs(guess - left), Math.Abs(guess - up), Math.Abs(guess - corner));
        return a <= b && a <= c ? left : b <= c ? up : corner;
    }

    private static void Chunk(Stream file, string type, byte[] data)
    {
        var head = new byte[8];
        WriteBigEndian(head, 0, (uint)data.Length);
        for (var i = 0; i < 4; i++)
            head[4 + i] = (byte)type[i];
        file.Write(head);
        file.Write(data);

        var crc = 0xFFFFFFFFu;
        for (var i = 4; i < 8; i++)
            crc = CrcTable[(crc ^ head[i]) & 0xFF] ^ (crc >> 8);
        foreach (var b in data)
            crc = CrcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);

        var tail = new byte[4];
        WriteBigEndian(tail, 0, crc ^ 0xFFFFFFFFu);
        file.Write(tail);
    }

    private static void WriteBigEndian(byte[] target, int at, uint value)
    {
        target[at] = (byte)(value >> 24);
        target[at + 1] = (byte)(value >> 16);
        target[at + 2] = (byte)(value >> 8);
        target[at + 3] = (byte)value;
    }

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            var c = n;
            for (var k = 0; k < 8; k++)
                c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            table[n] = c;
        }

        return table;
    }
}
