using System;
using System.Collections.Generic;
using System.IO;
using Entwine.Cum;

namespace Entwine.Anims;

/// <summary> How a clip keeps its movement, numbered as Havok numbers them in the file. </summary>
internal enum ClipFormat
{
    Unknown = 0,

    /// <summary> Every track's transform for every frame, as it is. </summary>
    Interleaved = 1,

    /// <summary> Curves through a few points per track. </summary>
    Spline = 3,
    Quantized = 4,
    Predictive = 5,
}

/// <summary> One movement of an animation file: what it is, how long, and which bones it moves. The movement itself is read by <see cref="ClipTracks"/>. </summary>
internal sealed class Clip
{
    public ClipFormat Format;

    /// <summary> Seconds. </summary>
    public float Duration;

    /// <summary> How many bones it moves, and how many loose numbers (float slots). </summary>
    public int Tracks, FloatTracks;

    /// <summary> The bone each track moves, by its number in the skeleton. Without a list in the file track i moves bone i, and that is filled in here. </summary>
    public int[] Bones = [];

    /// <summary> The float slot each float track moves, the same way. </summary>
    public int[] FloatSlots = [];

    /// <summary> The bones and float slots of the skeleton it was made for, which quantized and predictive clips count on; -1 in the others. </summary>
    public int MadeForBones = -1, MadeForFloats = -1;

    /// <summary> The skeleton it was made on, as the file names it: the first bone's name mostly. </summary>
    public string SkeletonName = "";

    /// <summary> The faces its timeline asks for, for whoever read those (<see cref="ClipFaces"/>). </summary>
    public IReadOnlyList<FaceCue> Faces = [];

    /// <summary> And all of them by their own names, those of mods and the lips too; null for none. </summary>
    public FaceAsk? Asks;

    /// <summary> And the sounds (<see cref="ClipSounds"/>). </summary>
    public IReadOnlyList<SoundCue> Sounds = [];

    /// <summary> And the effects (<see cref="ClipEffects"/>). </summary>
    public IReadOnlyList<EffectCue> Effects = [];

    /// <summary> It is put on top of another movement instead of taking its place. </summary>
    public bool Additive;

    /// <summary> It names whole groups of bones instead of bones, which no known file does. </summary>
    public bool Partitioned;

    /// <summary> The animation in the Havok part, and that part, for the readers of each format. </summary>
    public required HkObject Animation;
    public required HkTagfile File;

    /// <summary> One past the highest bone and float slot it touches. </summary>
    public int BonesNeeded, FloatsNeeded;
}

/// <summary> An animation file (.pap) with its movements. Reads what is in the file, without the game; the movement stays in the file's bytes until it is asked for,
/// so the bytes must stay as they are while this is used. Whatever does not add up is an <see cref="InvalidDataException"/>, and nothing else is thrown. </summary>
internal sealed class ClipFile
{
    /// <summary> More tracks than any body has bones: the largest seen with body mods is some hundreds. </summary>
    public const int MostTracks = 2048;

    /// <summary> The bones that all movements of one file move, added up: far more than any file has, and a list of them still fits in a few megabytes. </summary>
    private const int MostInAll = 1 << 20;

    /// <summary> The longest movement that is read, in seconds: longer ones are songs' dances of a quarter of an hour, and broken numbers. </summary>
    public const float LongestSeconds = 1800f;

    /// <summary> Larger files than this are left alone: 99 in 100 are under 14 MB, and one of a hundred minutes is no hug. </summary>
    public const long LargestFile = 96L << 20;

    public required PapFile Pap;

    /// <summary> The movements, in the order of the Havok part. </summary>
    public Clip[] Clips = [];

    /// <summary> The movement of one of the file's animations. </summary>
    public Clip Of(PapEntry entry) => entry.HavokIndex >= 0 && entry.HavokIndex < Clips.Length
        ? Clips[entry.HavokIndex]
        : throw new InvalidDataException($"animation {entry.Name} is movement {entry.HavokIndex} of {Clips.Length}");

    public static ClipFile Read(ReadOnlyMemory<byte> file)
    {
        var pap = PapFile.Read(file.Span);
        var havok = HkTagfile.ReadShared(file[pap.Havok]);
        var container = Container(havok);
        if (container.Get("bindings") is not HkArray { Items: HkRef[] { Length: > 0 } bindings })
            throw new InvalidDataException("the animation file has no movement");

        if (bindings.Length > PapFile.MostEntries)
            throw new InvalidDataException($"an animation file with {bindings.Length} movements");

        // A list can name the same one more than once: read once, or a small file with a long list takes gigabytes.
        var clips = new Clip[bindings.Length];
        var known = new Dictionary<int, Clip>();
        var inAll = 0L;
        for (var i = 0; i < clips.Length; i++)
        {
            if (known.TryGetValue(bindings[i].Index, out var same))
            {
                clips[i] = same;
                continue;
            }

            clips[i] = known[bindings[i].Index] = ReadClip(havok, bindings[i]);
            inAll += clips[i].Tracks + clips[i].FloatTracks;
            if (inAll > MostInAll)
                throw new InvalidDataException("movements of more bones than any file has");
        }

        // The game looks its animations up by these numbers without asking whether they exist.
        foreach (var entry in pap.Entries)
            if (entry.HavokIndex < 0 || entry.HavokIndex >= clips.Length)
                throw new InvalidDataException($"animation {entry.Name} is movement {entry.HavokIndex} of {clips.Length}");

        return new ClipFile { Pap = pap, Clips = clips };
    }

    private static HkObject Container(HkTagfile havok)
    {
        foreach (var obj in havok.Objects)
        {
            if (obj.Class.Name != "hkRootLevelContainer" || obj.Get("namedVariants") is not HkArray { Items: HkObject[] variants })
                continue;

            foreach (var variant in variants)
                if (variant.Get("variant") is HkRef at && havok.Resolve(at) is { Class.Name: "hkaAnimationContainer" } container)
                    return container;
        }

        throw new InvalidDataException("the animation file's Havok part has no animations (hkaAnimationContainer)");
    }

    private static Clip ReadClip(HkTagfile havok, HkRef at)
    {
        if (havok.Resolve(at) is not { Class.Name: "hkaAnimationBinding" } binding)
            throw new InvalidDataException("a movement without its binding (hkaAnimationBinding)");
        if (binding.Get("animation") is not HkRef to || havok.Resolve(to) is not { } animation)
            throw new InvalidDataException("a binding without its movement");

        var format = animation.Class.Name switch
        {
            "hkaInterleavedUncompressedAnimation" => ClipFormat.Interleaved,
            "hkaSplineCompressedAnimation" => ClipFormat.Spline,
            "hkaQuantizedAnimation" => ClipFormat.Quantized,
            "hkaPredictiveCompressedAnimation" => ClipFormat.Predictive,
            _ => throw new InvalidDataException($"a movement of a kind that is not known: {animation.Class.Name}"),
        };

        // Havok goes by this number, not by the class, for what it takes the memory to be.
        var type = Int(animation, "type");
        if (type != (int)format)
            throw new InvalidDataException($"a movement of class {animation.Class.Name} says it is of type {type}");

        var tracks = Int(animation, "numberOfTransformTracks");
        var floats = Int(animation, "numberOfFloatTracks");
        if (tracks is < 0 or > MostTracks || floats is < 0 or > MostTracks)
            throw new InvalidDataException($"a movement of {tracks} bones and {floats} numbers");
        if (animation.Get("duration") is not float duration || !(duration >= 0f && duration <= LongestSeconds))
            throw new InvalidDataException("a movement without a length in seconds");

        var clip = new Clip
        {
            Format = format, Duration = duration, Tracks = tracks, FloatTracks = floats, Animation = animation, File = havok,
            SkeletonName = binding.Get("originalSkeletonName") as string ?? "", Additive = Int(binding, "blendHint") != 0,
            Partitioned = binding.Get("partitionIndices") is HkArray { Count: > 0 },
            Bones = Map(binding, "transformTrackToBoneIndices", tracks), FloatSlots = Map(binding, "floatTrackToFloatSlotIndices", floats),
        };
        if (format == ClipFormat.Predictive)
            (clip.MadeForBones, clip.MadeForFloats) = (Int(animation, "numBones"), Int(animation, "numFloatSlots"));
        else if (format == ClipFormat.Quantized)
            (clip.MadeForBones, clip.MadeForFloats) = QuantizedHeader(animation);

        clip.BonesNeeded = Math.Max(Highest(clip.Bones) + 1, clip.MadeForBones);
        clip.FloatsNeeded = Math.Max(Highest(clip.FloatSlots) + 1, clip.MadeForFloats);
        return clip;
    }

    /// <summary> Which bone each track moves. A list of another length than there are tracks is refused, and so is a bone before the first. </summary>
    private static int[] Map(HkObject binding, string member, int tracks)
    {
        var list = binding.Get(member) is HkArray { Items: long[] items } ? items : [];
        var map = new int[tracks];
        if (list.Length == 0)
        {
            for (var i = 0; i < tracks; i++)
                map[i] = i;
            return map;
        }

        if (list.Length != tracks)
            throw new InvalidDataException($"a movement of {tracks} tracks names {list.Length} bones");
        for (var i = 0; i < tracks; i++)
            map[i] = list[i] is >= 0 and <= short.MaxValue ? (int)list[i] : throw new InvalidDataException($"a movement moves bone {list[i]}");
        return map;
    }

    /// <summary> A quantized clip's data begins with its own header: the header's size, then the bones and float slots it was made for, 16 bits each. </summary>
    private static (int Bones, int Floats) QuantizedHeader(HkObject animation)
    {
        var data = Bytes(animation, "data");
        if (data.Length < 12)
            throw new InvalidDataException("a quantized movement without its data");
        return (data[2] | data[3] << 8, data[4] | data[5] << 8);
    }

    private static int Highest(int[] map)
    {
        var highest = -1;
        foreach (var at in map)
            highest = Math.Max(highest, at);
        return highest;
    }

    // ---- members of the Havok part's objects, for the readers of the formats too ----

    /// <summary> A whole number of an object. The file leaves out the ones that are 0. </summary>
    public static int Int(HkObject obj, string member) => obj.Get(member) switch
    {
        long value when value is >= int.MinValue and <= int.MaxValue => (int)value,
        byte value => value,
        null => 0,
        _ => throw new InvalidDataException($"{obj.Class.Name}.{member} is not a whole number"),
    };

    public static float Real(HkObject obj, string member) => obj.Get(member) is float value ? value : 0f;

    /// <summary> An array of bytes, where it lies in the file or as the reader copied it. </summary>
    public static ReadOnlySpan<byte> Bytes(HkObject obj, string member) =>
        obj.Get(member) is not HkArray array ? default : !array.Raw.IsEmpty ? array.Raw.Span : array.Items as byte[];

    /// <summary> An array of floats (or of vectors, one float after another). </summary>
    public static ReadOnlySpan<float> Floats(HkObject obj, string member) =>
        obj.Get(member) is not HkArray array ? default
        : !array.Raw.IsEmpty ? System.Runtime.InteropServices.MemoryMarshal.Cast<byte, float>(array.Raw.Span) : array.Items as float[];

    public static long[] Ints(HkObject obj, string member) => obj.Get(member) is HkArray { Items: long[] items } ? items : [];
}
