using System;
using System.Buffers.Binary;
using System.IO;
using System.Numerics;
using System.Text;

namespace Entwine.Cum;

/// <summary> Makes the cum material: a gear material read from the game, with our textures and colours put in.
/// No game file ships with the plugin. </summary>
internal static class CumMaterial
{
    /// <summary> The template: a character.shpk gear material in the default texture mode, no decal, one UV set, three textures (normal, mask, id) and a 32-row colour table. </summary>
    public const string TemplateMaterial = "chara/equipment/e0849/material/v0001/mt_c0101e0849_dwn_a.mtrl";

    public const string ShaderPackage = "character.shpk";

    /// <summary> The samplers that read the three textures. </summary>
    public const uint NormalSampler = 0x0C5EC1F1, MaskSampler = 0x8A4E82B6, IdSampler = 0x565F8FD8;

    /// <summary> Colour-table rows: 32 of 32 halves each (8 columns of 4). </summary>
    public const int Rows = 32, RowHalves = 32;

    /// <summary> The glossy row (0): smooth, a faint glow of its own colour. The milky row (1): darker and rougher. </summary>
    public const float GlossRoughness = 0.1f, MilkRoughness = 0.3f, Glow = 0.08f, MilkShade = 0.75f, MilkSpecular = 0.6f;

    /// <summary> The shader flag that lets a material be see-through, and the constant with the opacity from which it is drawn solid. </summary>
    public const uint SeeThroughFlag = 0x10, SolidFromConstant = 0x29AC0223;

    /// <summary> Just under 1, so nothing of the cum is drawn solid. </summary>
    public const float SolidFrom = 0.99f;

    // Columns of a row, counted in halves.
    private const int Diffuse = 0, Specular = 4, Emissive = 8, SheenRate = 12, Roughness = 16, Metalness = 18, TileAlpha = 26;

    /// <summary> Where the three textures go for a monster body's files. </summary>
    public static (string Normal, string Mask, string Id) TexturePaths(int monster, int body)
    {
        var folder = $"chara/monster/m{monster:D4}/obj/body/b{body:D4}/texture/";
        return (folder + "entwine_cum_n.tex", folder + "entwine_cum_m.tex", folder + "entwine_cum_id.tex");
    }

    /// <summary> The material file's own name for a colour, as the colour picker shows it (0 to 1). </summary>
    public static string FileName(Vector3 colour)
        => $"mt_cum_{Byte(colour.X):x2}{Byte(colour.Y):x2}{Byte(colour.Z):x2}.mtrl";

    /// <summary> The colour picker's colour (sRGB) as the colour table holds it (linear). </summary>
    public static Vector3 Linear(Vector3 srgb) => new(Linear(srgb.X), Linear(srgb.Y), Linear(srgb.Z));

    private static float Linear(float c)
    {
        c = Math.Clamp(c, 0f, 1f);
        return c <= 0.04045f ? c / 12.92f : MathF.Pow((c + 0.055f) / 1.055f, 2.4f);
    }

    private static byte Byte(float c) => (byte)MathF.Round(Math.Clamp(c, 0f, 1f) * 255f);

    /// <summary> What a material file holds, read far enough to rebuild it. </summary>
    public sealed class Parts
    {
        public uint Version;
        public string[] Textures = [];
        public ushort[] TextureFlags = [];
        public string[] UvSets = [];
        public ushort[] UvIndex = [];
        public string[] ColourSets = [];
        public ushort[] ColourIndex = [];
        public string Shader = string.Empty;
        public byte[] Additional = [];
        public byte[] DataSet = [];

        /// <summary> Everything after the data set: shader keys, constants, samplers and values, kept as they are. </summary>
        public byte[] ShaderPart = [];

        public uint[] SamplerIds = [];
        public byte[] SamplerTexture = [];
        public (uint Category, uint Value)[] Keys = [];

        public uint TableFlags => Additional.Length >= 4 ? BinaryPrimitives.ReadUInt32LittleEndian(Additional) : 0u;
        public bool HasTable => (TableFlags & 0x4) != 0;
        public bool HasDye => (TableFlags & 0x8) != 0;
        public int TableWidth => 1 << (int)((TableFlags >> 4) & 0xF);
        public int TableHeight => 1 << (int)((TableFlags >> 8) & 0xF);

        public float Row(int row, int column) => (float)BinaryPrimitives.ReadHalfLittleEndian(DataSet.AsSpan(2 * (row * RowHalves + column), 2));
    }

    /// <summary> Reads a material file; null (and why) for one that is cut short. </summary>
    public static Parts? Read(ReadOnlySpan<byte> d, out string why)
    {
        why = string.Empty;
        try
        {
            var p = new Parts { Version = BinaryPrimitives.ReadUInt32LittleEndian(d) };
            int dataSetSize = BinaryPrimitives.ReadUInt16LittleEndian(d[6..]);
            int stringSize = BinaryPrimitives.ReadUInt16LittleEndian(d[8..]);
            int shaderAt = BinaryPrimitives.ReadUInt16LittleEndian(d[10..]);
            int textures = d[12], uvSets = d[13], colourSets = d[14], additional = d[15];
            var at = 16;
            var stringsAt = at + 4 * (textures + uvSets + colourSets);
            var strings = d.Slice(stringsAt, stringSize).ToArray();
            string Text(int offset)
            {
                var end = Array.IndexOf(strings, (byte)0, offset);
                return Encoding.UTF8.GetString(strings, offset, (end < 0 ? strings.Length : end) - offset);
            }

            (string[] Names, ushort[] Second) Entries(ReadOnlySpan<byte> s, int count, ref int from)
            {
                var names = new string[count];
                var second = new ushort[count];
                for (var i = 0; i < count; i++, from += 4)
                {
                    names[i] = Text(BinaryPrimitives.ReadUInt16LittleEndian(s[from..]));
                    second[i] = BinaryPrimitives.ReadUInt16LittleEndian(s[(from + 2)..]);
                }

                return (names, second);
            }

            (p.Textures, p.TextureFlags) = Entries(d, textures, ref at);
            (p.UvSets, p.UvIndex) = Entries(d, uvSets, ref at);
            (p.ColourSets, p.ColourIndex) = Entries(d, colourSets, ref at);
            p.Shader = Text(shaderAt);
            at = stringsAt + stringSize;
            p.Additional = d.Slice(at, additional).ToArray();
            at += additional;
            p.DataSet = d.Slice(at, dataSetSize).ToArray();
            at += dataSetSize;
            p.ShaderPart = d[at..].ToArray();

            var s = p.ShaderPart.AsSpan();
            int keys = BinaryPrimitives.ReadUInt16LittleEndian(s[2..]), constants = BinaryPrimitives.ReadUInt16LittleEndian(s[4..]), samplers = BinaryPrimitives.ReadUInt16LittleEndian(s[6..]);
            p.Keys = new (uint, uint)[keys];
            for (var k = 0; k < keys; k++)
                p.Keys[k] = (BinaryPrimitives.ReadUInt32LittleEndian(s[(12 + 8 * k)..]), BinaryPrimitives.ReadUInt32LittleEndian(s[(16 + 8 * k)..]));
            var samplersAt = 12 + 8 * keys + 8 * constants;
            p.SamplerIds = new uint[samplers];
            p.SamplerTexture = new byte[samplers];
            for (var k = 0; k < samplers; k++)
            {
                p.SamplerIds[k] = BinaryPrimitives.ReadUInt32LittleEndian(s[(samplersAt + 12 * k)..]);
                p.SamplerTexture[k] = s[samplersAt + 12 * k + 8];
            }

            if (samplersAt + 12 * samplers > s.Length)
                throw new ArgumentOutOfRangeException(nameof(d));
            return p;
        }
        catch (Exception e) when (e is ArgumentOutOfRangeException or IndexOutOfRangeException)
        {
            why = "the material file is cut short";
            return null;
        }
    }

    /// <summary> One paint of a model with several: a row of the colour table. </summary>
    /// <param name="Colour"> As a colour picker shows it (sRGB, 0 to 1). </param>
    /// <param name="Glow"> How much of its colour it shines with by itself: 0 is none. </param>
    public readonly record struct Paint(Vector3 Colour, float Glow = 0f, float Roughness = 0.35f, float Metal = 0f, float Specular = 0.8f);

    /// <summary> Builds the material file for one colour from the game's template.
    /// Returns null, and says why, when a patch changed the template. </summary>
    public static byte[]? Build(ReadOnlySpan<byte> template, Vector3 colour, string normal, string mask, string id, out string why)
    {
        if (Prepare(template, normal, mask, id, out why) is not { } ready)
            return null;

        WriteRows(ready.Table, ready.Parts.DataSet, Linear(colour));
        SeeThrough(ready.Parts.ShaderPart);
        return Assemble(ready.Parts, ready.Paths, ready.Table);
    }

    /// <summary> Builds a solid material with one row for each paint, in their order; the rows after them repeat the last. </summary>
    public static byte[]? Build(ReadOnlySpan<byte> template, ReadOnlySpan<Paint> paints, string normal, string mask, string id, out string why)
    {
        if (paints.Length is 0 or > Rows)
        {
            why = $"{paints.Length} paints, and there is room for 1 to {Rows}";
            return null;
        }

        if (Prepare(template, normal, mask, id, out why) is not { } ready)
            return null;

        Span<ushort> row = stackalloc ushort[RowHalves];
        for (var r = 0; r < Rows; r++)
        {
            var paint = paints[Math.Min(r, paints.Length - 1)];
            for (var c = 0; c < RowHalves; c++)
                row[c] = BinaryPrimitives.ReadUInt16LittleEndian(ready.Parts.DataSet.AsSpan(2 * c));

            var colour = Linear(paint.Colour);
            Set(row, Diffuse, colour);
            Set(row, Specular, new Vector3(paint.Specular));
            Set(row, Emissive, colour * paint.Glow);
            Set(row, Roughness, paint.Roughness);
            Plain(row);
            Set(row, Metalness, paint.Metal);
            for (var c = 0; c < RowHalves; c++)
                BinaryPrimitives.WriteUInt16LittleEndian(ready.Table.AsSpan(2 * (r * RowHalves + c)), row[c]);
        }

        return Assemble(ready.Parts, ready.Paths, ready.Table);
    }

    /// <summary> The template read and checked, our textures where its samplers read them, and its colour table to write in, with no dyes. </summary>
    private static (Parts Parts, string[] Paths, byte[] Table)? Prepare(ReadOnlySpan<byte> template, string normal, string mask, string id, out string why)
    {
        if (Read(template, out why) is not { } p)
            return null;

        if (p.Shader != ShaderPackage)
        {
            why = $"the template uses {p.Shader}, not {ShaderPackage}";
            return null;
        }

        if (!p.HasTable || p.TableWidth != 8 || p.TableHeight != Rows || p.DataSet.Length < Rows * RowHalves * 2)
        {
            why = "the template has no 32-row colour table";
            return null;
        }

        // Our paths go where the samplers read them, whatever order the template lists its textures in.
        var paths = (string[])p.Textures.Clone();
        foreach (var (sampler, path) in new[] { (NormalSampler, normal), (MaskSampler, mask), (IdSampler, id) })
        {
            var k = Array.IndexOf(p.SamplerIds, sampler);
            if (k < 0 || p.SamplerTexture[k] >= paths.Length)
            {
                why = $"the template has no texture for sampler {sampler:X8}";
                return null;
            }

            paths[p.SamplerTexture[k]] = path;
        }

        var table = (byte[])p.DataSet.Clone();
        if (p.HasDye)
            table.AsSpan(Rows * RowHalves * 2).Clear(); // no dyes
        return (p, paths, table);
    }

    /// <summary> Switches see-through on in a material's shader part, as see-through gear has it. </summary>
    private static void SeeThrough(Span<byte> shader)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(shader[8..], BinaryPrimitives.ReadUInt32LittleEndian(shader[8..]) | SeeThroughFlag);
        int keys = BinaryPrimitives.ReadUInt16LittleEndian(shader[2..]), constants = BinaryPrimitives.ReadUInt16LittleEndian(shader[4..]);
        int samplers = BinaryPrimitives.ReadUInt16LittleEndian(shader[6..]);
        var constantsAt = 12 + 8 * keys;
        var valuesAt = constantsAt + 8 * constants + 12 * samplers;
        for (var i = 0; i < constants; i++)
        {
            var entry = shader[(constantsAt + 8 * i)..];
            var at = valuesAt + BinaryPrimitives.ReadUInt16LittleEndian(entry[4..]);
            if (BinaryPrimitives.ReadUInt32LittleEndian(entry) == SolidFromConstant && at + 4 <= shader.Length)
                BinaryPrimitives.WriteSingleLittleEndian(shader[at..], SolidFrom);
        }
    }

    /// <summary> Rows 0 (glossy) and 1 (milky), repeated down the table; columns this does not set keep the template's first row. </summary>
    private static void WriteRows(byte[] table, byte[] template, Vector3 colour)
    {
        Span<ushort> gloss = stackalloc ushort[RowHalves];
        Span<ushort> milk = stackalloc ushort[RowHalves];
        for (var c = 0; c < RowHalves; c++)
            gloss[c] = milk[c] = BinaryPrimitives.ReadUInt16LittleEndian(template.AsSpan(2 * c));

        Set(gloss, Diffuse, colour);
        Set(gloss, Specular, Vector3.One);
        Set(gloss, Emissive, colour * Glow);
        Set(gloss, Roughness, GlossRoughness);

        Set(milk, Diffuse, colour * MilkShade);
        Set(milk, Specular, new Vector3(MilkSpecular));
        Set(milk, Emissive, Vector3.Zero);
        Set(milk, Roughness, MilkRoughness);

        Plain(gloss);
        Plain(milk);

        for (var r = 0; r < Rows; r++)
        {
            var source = r % 2 == 0 ? gloss : milk;
            for (var c = 0; c < RowHalves; c++)
                BinaryPrimitives.WriteUInt16LittleEndian(table.AsSpan(2 * (r * RowHalves + c)), source[c]);
        }
    }

    /// <summary> Not cloth and not metal: no sheen, no tiled cloth detail. </summary>
    private static void Plain(Span<ushort> row)
    {
        Set(row, SheenRate, 0f);
        Set(row, Metalness, 0f);
        Set(row, TileAlpha, 0f);
    }

    private static void Set(Span<ushort> row, int column, float value) => row[column] = BitConverter.HalfToUInt16Bits((Half)value);

    private static void Set(Span<ushort> row, int column, Vector3 value)
    {
        Set(row, column, value.X);
        Set(row, column + 1, value.Y);
        Set(row, column + 2, value.Z);
    }

    private static byte[] Assemble(Parts p, string[] textures, byte[] table)
    {
        var strings = new MemoryStream();
        ushort Add(string text)
        {
            var at = (ushort)strings.Position;
            strings.Write(Encoding.UTF8.GetBytes(text + "\0"));
            return at;
        }

        var textureAt = Array.ConvertAll(textures, Add);
        var uvAt = Array.ConvertAll(p.UvSets, Add);
        var colourAt = Array.ConvertAll(p.ColourSets, Add);
        var shaderAt = Add(p.Shader);
        while (strings.Position % 4 != 0)
            strings.WriteByte(0);

        var file = new MemoryStream();
        var w = new BinaryWriter(file);
        w.Write(p.Version);
        w.Write((ushort)0); // file size, filled in below
        w.Write((ushort)table.Length);
        w.Write((ushort)strings.Length);
        w.Write(shaderAt);
        w.Write((byte)textures.Length);
        w.Write((byte)p.UvSets.Length);
        w.Write((byte)p.ColourSets.Length);
        w.Write((byte)p.Additional.Length);
        for (var i = 0; i < textures.Length; i++)
        {
            w.Write(textureAt[i]);
            w.Write(p.TextureFlags[i]);
        }

        for (var i = 0; i < uvAt.Length; i++)
        {
            w.Write(uvAt[i]);
            w.Write(p.UvIndex[i]);
        }

        for (var i = 0; i < colourAt.Length; i++)
        {
            w.Write(colourAt[i]);
            w.Write(p.ColourIndex[i]);
        }

        w.Write(strings.ToArray());
        w.Write(p.Additional);
        w.Write(table);
        w.Write(p.ShaderPart);

        var bytes = file.ToArray();
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(4), (ushort)bytes.Length);
        return bytes;
    }
}
