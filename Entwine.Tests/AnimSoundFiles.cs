using System;
using System.Buffers.Binary;

namespace Entwine.Tests;

/// <summary> Made-up sound files for the checks. </summary>
internal static class AnimSoundFiles
{
    public static byte[] One() => SoundFile(1, 4);

    /// <summary> One of the game's sound files with plain samples in it, so many sounds of a tenth of a second each. </summary>
    internal static byte[] SoundFile(int sounds, int takes, int frames = 4800, short level = 8000)
    {
        const int head = 0x30, tables = 0x20;
        var list = head + tables;
        var one = 0x20 + frames * 2;
        var bytes = new byte[list + takes * 4 + takes * one];
        void Int(int at, int value) => BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(at), value);
        "SEDBSSCF"u8.CopyTo(bytes);
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(14), head);
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(head), (short)sounds);
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(head + 4), (short)takes);
        Int(head + 12, list);
        for (var i = 0; i < takes; i++)
        {
            var at = list + takes * 4 + i * one;
            Int(list + i * 4, at);
            (Int32 size, var rate) = (frames * 2, 48000);
            Int(at, size);
            Int(at + 4, 1);
            Int(at + 8, rate);
            Int(at + 12, 1);
            for (var k = 0; k < frames; k++)
                BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(at + 0x20 + k * 2), (short)(level * (i + 1) / takes));
        }

        return bytes;
    }
}
