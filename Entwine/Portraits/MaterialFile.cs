using System;
using System.Buffers.Binary;
using System.Numerics;
using System.Text;

namespace Entwine.Portraits;

/// <summary> How a surface is painted. </summary>
internal enum PaintKind
{
    /// <summary> Clothes and jewellery: their colours are in a small table. </summary>
    Gear,
    Skin,
    Hair,
    Eye,

    /// <summary> Brows and lashes. </summary>
    Lashes,

    /// <summary> One plain colour: bones, and what they sit on. </summary>
    Plain,

    /// <summary> The light somebody stands in. </summary>
    Light,

    /// <summary> Glass and shadows painted on a face, which are left out. </summary>
    Hidden,

    /// <summary> Clothes that let see through them, as stockings do. </summary>
    Sheer,
}

/// <summary> What a material file (.mtrl) says: how its surface is painted, and which of its textures is which. </summary>
internal sealed class MaterialFile
{
    private const uint NormalMap = 0x0C5EC1F1, MaskMap = 0x8A4E82B6, IndexMap = 0x565F8FD8, DiffuseMap = 0x115306BE, DiffuseColour = 0x2C2A34DD;

    /// <summary> Among what the file says of its surface: what is not solid is seen through, and not cut out. </summary>
    private const uint SeenThrough = 0x10;

    public string Shader { get; private init; } = string.Empty;
    public string[] Textures { get; private init; } = [];

    /// <summary> Places in <see cref="Textures"/>; -1 for none. </summary>
    public int Normal { get; private set; } = -1;
    public int Mask { get; private set; } = -1;
    public int Index { get; private set; } = -1;
    public int Diffuse { get; private set; } = -1;

    /// <summary> What the colour is made times as bright by. </summary>
    public Vector3 Tint { get; private set; } = Vector3.One;

    /// <summary> What is not solid of it is seen through. </summary>
    public bool Sheer { get; private init; }

    /// <summary> Null for a file that is none, or is damaged. </summary>
    public static MaterialFile? Read(byte[]? file)
    {
        if (file is not { Length: > 16 })
            return null;

        try
        {
            return Parse(file);
        }
        catch (Exception e) when (e is ArgumentOutOfRangeException or IndexOutOfRangeException or ArgumentException)
        {
            return null;
        }
    }

    private static MaterialFile Parse(byte[] d)
    {
        int U16(int at) => BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(at));
        uint U32(int at) => BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(at));
        var (tableSize, stringSize, shaderAt) = (U16(6), U16(8), U16(10));
        int textures = d[12], uvs = d[13], colours = d[14], more = d[15];
        const int list = 16;
        var strings = list + 4 * (textures + uvs + colours);
        string Text(int offset)
        {
            var from = strings + offset;
            return Encoding.UTF8.GetString(d, from, Array.IndexOf(d, (byte)0, from) - from);
        }

        var names = new string[textures];
        for (var i = 0; i < names.Length; i++)
        {
            names[i] = Text(U16(list + 4 * i));

            // One of these has its newer version beside it, with two dashes before its name.
            if ((U16(list + 4 * i + 2) & 0x8000) != 0)
                names[i] = names[i].Insert(names[i].LastIndexOf('/') + 1, "--");
        }

        // The colours of its own table are not read: the game has them, dyed, on its graphics card.
        var at = strings + stringSize + more + tableSize;
        var says = U32(at + 8);
        int keys = U16(at + 2), constants = U16(at + 4), samplers = U16(at + 6);
        var constantsAt = at + 12 + 8 * keys;
        var samplersAt = constantsAt + 8 * constants;
        var valuesAt = samplersAt + 12 * samplers;
        var made = new MaterialFile { Shader = Text(shaderAt), Textures = names, Sheer = (says & SeenThrough) != 0 };
        for (var i = 0; i < constants; i++)
        {
            if (U32(constantsAt + 8 * i) != DiffuseColour || U16(constantsAt + 8 * i + 6) < 12)
                continue;
            var value = valuesAt + U16(constantsAt + 8 * i + 4);
            made.Tint = new Vector3(BitConverter.ToSingle(d, value), BitConverter.ToSingle(d, value + 4), BitConverter.ToSingle(d, value + 8));
        }

        for (var i = 0; i < samplers; i++)
        {
            int texture = d[samplersAt + 12 * i + 8];
            if (texture >= textures)
                continue;
            switch (U32(samplersAt + 12 * i))
            {
                case NormalMap: made.Normal = texture; break;
                case MaskMap: made.Mask = texture; break;
                case IndexMap: made.Index = texture; break;
                case DiffuseMap: made.Diffuse = texture; break;
            }
        }

        return made;
    }

    /// <summary> Its mask tells where it lies in folds: the newer kind of clothes. </summary>
    public bool Shaded => Shader == "character.shpk";

    /// <summary> How it is painted; "face" for one that is on a face. </summary>
    public PaintKind Kind(bool face) => Shader switch
    {
        "skin.shpk" => PaintKind.Skin,
        "hair.shpk" => face ? PaintKind.Lashes : PaintKind.Hair,
        "iris.shpk" => PaintKind.Eye,
        "characterglass.shpk" or "characterocclusion.shpk" or "charactertransparency.shpk" or "charactertattoo.shpk" => PaintKind.Hidden,
        _ => Sheer ? PaintKind.Sheer : PaintKind.Gear,
    };
}
