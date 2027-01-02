using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text;

namespace Entwine.Tests;

/// <summary> Made-up files for the checks of effects: what an animation asks for, an effect, and the game's list of where they go on a body. </summary>
internal static class AnimEffectFiles
{
    /// <summary> A timeline that asks for effects. </summary>
    internal static byte[] Timeline(params (short At, int Frames, string Path, short Point, Vector3 Off, Vector3 Turn, float Size)[] effects)
    {
        const int part = 72;
        var names = effects.Select(f => Encoding.ASCII.GetBytes(f.Path + "\0")).ToArray();
        var numbers = 12 + effects.Length * part;
        var texts = numbers + effects.Length * 36;
        var bytes = new byte[texts + names.Sum(n => n.Length)];
        void Int(int at, int value) => BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(at), value);
        void Three(int at, Vector3 v)
        {
            BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(at), v.X);
            BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(at + 4), v.Y);
            BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(at + 8), v.Z);
        }

        "TMLB"u8.CopyTo(bytes);
        Int(4, bytes.Length);
        Int(8, effects.Length);
        for (var i = 0; i < effects.Length; i++)
        {
            var (at, three) = (12 + i * part, numbers + i * 36);
            "C012"u8.CopyTo(bytes.AsSpan(at));
            Int(at + 4, part);
            BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(at + 10), effects[i].At);
            Int(at + 12, effects[i].Frames);
            Int(at + 20, texts - at - 8);
            foreach (var (k, value) in new short[] { 1, effects[i].Point, 2, -1 }.Select((v, k) => (k, v)))
                BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(at + 24 + 2 * k), value);
            foreach (var (k, value) in new[] { new Vector3(effects[i].Size), effects[i].Turn, effects[i].Off }.Select((v, k) => (k, v)))
            {
                Int(at + 32 + 8 * k, three + 12 * k - at - 8);
                Int(at + 36 + 8 * k, 3);
                Three(three + 12 * k, value);
            }

            names[i].CopyTo(bytes, texts);
            texts += names[i].Length;
        }

        return bytes;
    }

    /// <summary> A timeline with nothing in it but feet that come down, at these frames. </summary>
    internal static byte[] Steps(params short[] frames)
    {
        const int part = 28;
        var bytes = new byte[12 + frames.Length * part];
        void Int(int at, int value) => BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(at), value);
        "TMLB"u8.CopyTo(bytes);
        Int(4, bytes.Length);
        Int(8, frames.Length);
        for (var i = 0; i < frames.Length; i++)
        {
            var at = 12 + i * part;
            "C042"u8.CopyTo(bytes.AsSpan(at));
            Int(at + 4, part);
            BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(at + 10), frames[i]);
            Int(at + 12, 1);
            Int(at + 20, 34 + i % 2);
        }

        return bytes;
    }

    private static byte[] Block(string name, params byte[][] inside)
    {
        var size = inside.Sum(b => b.Length);
        var bytes = new byte[8 + ((size + 3) & ~3)];
        for (var i = 0; i < name.Length; i++)
            bytes[name.Length - 1 - i] = (byte)name[i];
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4), size);
        var at = 8;
        foreach (var one in inside)
        {
            one.CopyTo(bytes, at);
            at += one.Length;
        }

        return bytes;
    }

    private static byte[] Block(string name, int value) => Block(name, BitConverter.GetBytes(value));

    /// <summary> An effect file: one binder for each point (-1: the ground), one part for each binder that lasts so many frames (-1: without end), with these pictures, and a sound in its first part.
    /// "holds": for how many frames each binder holds on; 0 for always. "to": 1 where they hold on to a target. </summary>
    internal static byte[] Effect(int[] points, int frames, string[] pictures, string sound = "", int holds = 0, int to = 0)
    {
        var items = new List<byte[]>();
        var lists = new List<byte[]>();
        for (var i = 0; i < points.Length; i++)
        {
            items.AddRange([Block("bEna", 1), Block("StTm", 6), Block("EdTm", frames), Block("BdNo", i), Block("EfNo", -1), Block("EmNo", i)]);
            lists.Add(Block("Item", [.. items]));
        }

        return Block("AVFX",
        [
            Block("Ver", 0x20110913),
            Block("TmLn", [Block("TICn", points.Length), .. lists]),
            .. points.Select((_, i) => Block("Emit", i == 0 && sound.Length > 0 ? [Block("SdNm", Encoding.ASCII.GetBytes(sound + "\0")), Block("SdNo", 3)] : [Block("SdNo", -1)])),
            .. points.Select(p => Block("Bind", Block("Life", holds > 0 ? holds : -1), Block("PrpS", Block("BPT", to), Block("BPTP", p < 0 ? 1 : 3), Block("BPID", Math.Max(p, 0))))),
            .. pictures.Select(p => Block("Tex", Encoding.ASCII.GetBytes(p + "\0"))),
        ]);
    }

    /// <summary> The game's list of attach points on a body. </summary>
    internal static byte[] Points(params (string Bone, int Number, Vector3 At, Vector3 Turn)[] points)
    {
        var bytes = new byte[16 + 64 * points.Length];
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(8), points.Length);
        for (var i = 0; i < points.Length; i++)
        {
            Encoding.ASCII.GetBytes(points[i].Bone).CopyTo(bytes, 16 + 64 * i);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(48 + 64 * i), points[i].Number);
            float[] numbers = [points[i].At.X, points[i].At.Y, points[i].At.Z, points[i].Turn.X, points[i].Turn.Y, points[i].Turn.Z];
            for (var k = 0; k < 6; k++)
                BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(52 + 64 * i + 4 * k), numbers[k]);
        }

        return bytes;
    }
}
