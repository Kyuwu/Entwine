using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Entwine.Anims;
using Entwine.Cum;

namespace Entwine.Tests;

/// <summary> Made-up animation files and a made-up person for the checks of the clip reader: whole .pap files, written here bit by bit as the game's and the mods' tools do. </summary>
internal static class AnimsClipFiles
{
    /// <summary> The bones of a person with a tail as the game numbers them, each with its parent's number. </summary>
    private const string GameBones =
        "n_root -1 n_hara 0 n_throw 0 j_kosi 1 j_sebo_a 1 j_asi_a_l 3 j_asi_a_r 3 j_buki2_kosi_l 3 j_buki2_kosi_r 3 j_buki_kosi_l 3 j_buki_kosi_r 3 j_sebo_b 4 "
        + "j_sk_b_a_l 3 j_sk_b_a_r 3 j_sk_f_a_l 3 j_sk_f_a_r 3 j_sk_s_a_l 3 j_sk_s_a_r 3 j_asi_b_l 5 j_asi_b_r 6 j_mune_l 11 j_mune_r 11 j_sebo_c 11 j_sk_b_b_l 12 "
        + "j_sk_b_b_r 13 j_sk_f_b_l 14 j_sk_f_b_r 15 j_sk_s_b_l 16 j_sk_s_b_r 17 j_asi_c_l 18 j_asi_c_r 19 j_buki_sebo_l 22 j_buki_sebo_r 22 j_kubi 22 j_sako_l 22 "
        + "j_sako_r 22 j_sk_b_c_l 23 j_sk_b_c_r 24 j_sk_f_c_l 25 j_sk_f_c_r 26 j_sk_s_c_l 27 j_sk_s_c_r 28 n_hizasoubi_l 18 n_hizasoubi_r 19 j_asi_d_l 29 "
        + "j_asi_d_r 30 j_kao 33 j_ude_a_l 34 j_ude_a_r 35 n_kataarmor_l 34 n_kataarmor_r 35 j_ago 46 j_asi_e_l 44 j_asi_e_r 45 j_kami_a 46 j_kami_f_l 46 "
        + "j_kami_f_r 46 j_mimi_l 46 j_mimi_r 46 j_ude_b_l 47 j_ude_b_r 48 n_hkata_l 47 n_hkata_r 48 j_kami_b 54 j_te_l 59 j_te_r 60 n_buki_tate_l 59 "
        + "n_buki_tate_r 60 n_ear_a_l 57 n_ear_a_r 58 n_hhiji_l 59 n_hhiji_r 60 n_hijisoubi_l 59 n_hijisoubi_r 60 n_hte_l 59 n_hte_r 60 j_hito_a_l 64 j_hito_a_r 65 "
        + "j_ko_a_l 64 j_ko_a_r 65 j_kusu_a_l 64 j_kusu_a_r 65 j_naka_a_l 64 j_naka_a_r 65 j_oya_a_l 64 j_oya_a_r 65 n_buki_l 64 n_buki_r 65 n_ear_b_l 68 "
        + "n_ear_b_r 69 j_hito_b_l 76 j_hito_b_r 77 j_ko_b_l 78 j_ko_b_r 79 j_kusu_b_l 80 j_kusu_b_r 81 j_naka_b_l 82 j_naka_b_r 83 j_oya_b_l 84 j_oya_b_r 85 "
        + "n_sippo_a 3 n_sippo_b 100 n_sippo_c 101 n_sippo_d 102 n_sippo_e 103 n_hara_noanim_trans 0";

    /// <summary> A person standing with the arms out, every bone turned as the world is. <paramref name="more"/> bones are added after the game's, as a body mod does. </summary>
    public static ClipBody Person(int more = 0, int model = 801)
    {
        var words = GameBones.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var count = words.Length / 2;
        var body = new ClipBody { Model = model, Names = new string[count + more], Parents = new int[count + more], Rest = new QsTransform[count + more] };
        for (var i = 0; i < count + more; i++)
        {
            body.Names[i] = i < count ? words[2 * i] : i - count < Extra.Length ? Extra[i - count] : $"xx_{i}";
            body.Parents[i] = i < count ? int.Parse(words[2 * i + 1]) : 3;
            body.Rest[i] = At(Place(body.Names[i]), Quaternion.Identity);
        }

        return body;
    }

    private static readonly string[] Extra = ["iv_ko_c_l", "iv_kusu_c_l", "iv_naka_c_l", "iv_hito_c_l"];

    private static Vector3 Place(string bone)
    {
        var side = bone.EndsWith("_l") ? 1f : -1f;
        return bone[..Math.Max(bone.LastIndexOf('_'), 0)] switch
        {
            "j_sako" => new Vector3(0.03f * side, 0.03f, 0f), "j_ude_a" => new Vector3(0.10f * side, 0f, 0f), "j_ude_b" => new Vector3(0.25f * side, 0f, 0f), "j_te" => new Vector3(0.21f * side, 0f, 0f),
            "j_asi_a" => new Vector3(0.10f * side, -0.08f, 0f), "j_asi_b" => new Vector3(0f, -0.36f, 0f), "j_asi_c" => new Vector3(0f, -0.06f, 0f), "j_asi_d" => new Vector3(0f, -0.39f, 0f),
            "j_asi_e" => new Vector3(0f, -0.07f, 0.10f), "j_hito_a" or "j_naka_a" or "j_kusu_a" or "j_ko_a" => new Vector3(0.07f * side, 0f, 0f),
            _ => bone switch
            {
                "n_hara" => new Vector3(0f, 1f, 0f), "j_sebo_b" or "j_sebo_c" or "j_kubi" => new Vector3(0f, 0.12f, 0f), "j_kao" => new Vector3(0f, 0.10f, 0f),
                "n_root" or "j_kosi" or "j_sebo_a" => Vector3.Zero, _ => new Vector3(0.03f * side, 0f, 0f),
            },
        };
    }

    public static QsTransform At(Vector3 place, Quaternion turn) => new(new Vector4(place, 0f), turn, Vector4.One);

    /// <summary> A movement whose bones are shifted by so much from their rest the whole time, on a body of another height: every number of it is one that is let through by itself. </summary>
    public static BoneMotion Bent(BoneMotion motion, Func<string, Vector3> by, float? height = null)
    {
        const BindingFlags any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
        var bent = BoneMotion.Read(motion.Write());
        if (height is { } high)
            typeof(BoneMotion).GetProperty(nameof(BoneMotion.Height))!.SetValue(bent, high);
        var moves = (Array)typeof(BoneMotion).GetField("moves", any)!.GetValue(bent)!;
        for (var i = 0; i < bent.Count; i++)
        {
            var line = moves.GetValue(i)!;
            var kept = line.GetType().GetField("Kept")!;
            kept.SetValue(line, Enum.Parse(kept.FieldType, "Still"));
            line.GetType().GetField("At")!.SetValue(line, by(bent.Bone(i)));
        }

        return BoneMotion.Read(bent.Write());
    }

    // ---- the Havok part ----

    /// <summary> What a made-up clip is made of. </summary>
    public sealed class Recipe
    {
        public ClipFormat Format = ClipFormat.Interleaved;
        public int[] Bones = [];
        public bool Listed = true;
        public float Duration = 1f;
        public int Tracks;
        public int FloatTracks;
        public long[] FloatSlots = [];
        public int Blend;
        public int? Type;
        public string Skeleton = "n_root";
        public Action<HkObject>? Fill;
        public int Partitions;
    }

    /// <summary> A Havok part with these clips, of the version the mods' tools write (5) or the game's (3). </summary>
    public static HkTagfile Havok(int version, params Recipe[] recipes)
    {
        const int array = HkTagfile.ArrayFlag, tuple = HkTagfile.TupleFlag;
        var file = new HkTagfile { Version = version };
        if (version == 5)
            (file.Sdk, file.MaxPredicate, file.Predicates) = ("hk_2014.1.0-r1", 21, [20]);

        HkClass Add(string name, int number, HkClass? parent, params HkMember[] members)
        {
            var type = new HkClass { Name = name, Version = number, Parent = parent };
            type.Members.AddRange(members);
            file.Classes.Add(type);
            file.Order.Add(file.Classes.Count);
            return type;
        }

        static HkMember M(string name, int type, string? className = null, int count = 0) => new(name, type, count, className);

        var root = Add("hkRootLevelContainer", 0, null, M("namedVariants", array | HkTagfile.Struct, "hkRootLevelContainerNamedVariant"));
        var variant = Add("hkRootLevelContainerNamedVariant", 1, null, M("name", HkTagfile.CString), M("className", HkTagfile.CString), M("variant", HkTagfile.Object, "hkReferencedObject"));
        var plain = Add("hkBaseObject", 0, null);
        var counted = Add("hkReferencedObject", 3, plain, M("memSizeAndRefCount", HkTagfile.Void));
        var container = Add("hkaAnimationContainer", 1, counted, M("skeletons", array | HkTagfile.Object, "hkaSkeleton"), M("animations", array | HkTagfile.Object, "hkaAnimation"),
            M("bindings", array | HkTagfile.Object, "hkaAnimationBinding"));
        var animation = Add("hkaAnimation", 3, counted, M("type", HkTagfile.Int), M("duration", HkTagfile.Real), M("numberOfTransformTracks", HkTagfile.Int), M("numberOfFloatTracks", HkTagfile.Int));
        var binding = Add("hkaAnimationBinding", 3, counted, M("originalSkeletonName", HkTagfile.CString), M("animation", HkTagfile.Object, "hkaAnimation"),
            M("transformTrackToBoneIndices", array | HkTagfile.Int), M("floatTrackToFloatSlotIndices", array | HkTagfile.Int), M("partitionIndices", array | HkTagfile.Int), M("blendHint", HkTagfile.Int));
        var formats = new Dictionary<ClipFormat, HkClass>
        {
            [ClipFormat.Interleaved] = Add("hkaInterleavedUncompressedAnimation", 0, animation, M("transforms", array | HkTagfile.Vec12), M("floats", array | HkTagfile.Real)),
            [ClipFormat.Spline] = Add("hkaSplineCompressedAnimation", 0, animation, M("numFrames", HkTagfile.Int), M("numBlocks", HkTagfile.Int), M("maxFramesPerBlock", HkTagfile.Int),
                M("maskAndQuantizationSize", HkTagfile.Int), M("blockDuration", HkTagfile.Real), M("blockInverseDuration", HkTagfile.Real), M("frameDuration", HkTagfile.Real),
                M("blockOffsets", array | HkTagfile.Int), M("floatBlockOffsets", array | HkTagfile.Int), M("data", array | HkTagfile.Byte), M("endian", HkTagfile.Int)),
            [ClipFormat.Quantized] = Add("hkaQuantizedAnimation", 0, animation, M("data", array | HkTagfile.Byte), M("endian", HkTagfile.Int)),
            [ClipFormat.Predictive] = Add("hkaPredictiveCompressedAnimation", 1, animation, M("compressedData", array | HkTagfile.Byte), M("intData", array | HkTagfile.Int),
                M("intArrayOffsets", tuple | HkTagfile.Int, null, 9), M("floatData", array | HkTagfile.Real), M("floatArrayOffsets", tuple | HkTagfile.Int, null, 3), M("numBones", HkTagfile.Int),
                M("numFloatSlots", HkTagfile.Int), M("numFrames", HkTagfile.Int)),
            [ClipFormat.Unknown] = Add("hkaMirroredAnimation", 0, animation),
        };

        HkObject Top(HkClass type)
        {
            var obj = new HkObject(type) { Tag = 4 };
            file.Objects.Add(obj);
            file.Order.Add(-file.Objects.Count);
            return obj;
        }

        var top = Top(root);
        var named = new HkObject(variant);
        named.Set("name", "Merged Animation Container");
        named.Set("className", "hkaAnimationContainer");
        named.Set("variant", new HkRef(2));
        top.Set("namedVariants", new HkArray { Count = 1, Items = new[] { named } });
        var all = Top(container);
        var (animations, bindings) = (new List<HkRef>(), new List<HkRef>());
        foreach (var recipe in recipes)
        {
            var tracks = recipe.Tracks > 0 ? recipe.Tracks : recipe.Bones.Length;
            var moving = Top(formats[recipe.Format]);
            animations.Add(new HkRef(file.Objects.Count));
            moving.Set("type", (long)(recipe.Type ?? (int)recipe.Format));
            moving.Set("duration", recipe.Duration);
            moving.Set("numberOfTransformTracks", (long)tracks);
            if (recipe.FloatTracks > 0)
                moving.Set("numberOfFloatTracks", (long)recipe.FloatTracks);
            recipe.Fill?.Invoke(moving);
            var bound = Top(binding);
            bindings.Add(new HkRef(file.Objects.Count));
            bound.Set("originalSkeletonName", recipe.Skeleton);
            bound.Set("animation", animations[^1]);
            if (recipe.Listed)
                bound.Set("transformTrackToBoneIndices", Ints(recipe.Bones.Select(b => (long)b)));
            if (recipe.FloatSlots.Length > 0)
                bound.Set("floatTrackToFloatSlotIndices", Ints(recipe.FloatSlots));
            if (recipe.Partitions > 0)
                bound.Set("partitionIndices", Ints(new long[recipe.Partitions]));
            if (recipe.Blend != 0)
                bound.Set("blendHint", (long)recipe.Blend);
        }

        all.Set("animations", new HkArray { Count = animations.Count, Items = animations.ToArray() });
        all.Set("bindings", new HkArray { Count = bindings.Count, Items = bindings.ToArray() });
        return file;
    }

    public static HkArray Ints(IEnumerable<long> numbers)
    {
        var items = numbers.ToArray();
        return new HkArray { Count = items.Length, Items = items };
    }

    // ---- the file round it ----

    public static byte[] Pap(HkTagfile havok, params (string Name, short Index, int Face)[] entries) => Pap(havok.Write(), 801, 0, entries);

    public static byte[] Pap(byte[] havok, short model, byte type, params (string Name, short Index, int Face)[] entries)
    {
        var table = 26;
        var at = table + 40 * entries.Length;
        var file = new byte[at + havok.Length + 16];
        "pap "u8.CopyTo(file);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(4), 0x00020001);
        BinaryPrimitives.WriteInt16LittleEndian(file.AsSpan(8), (short)entries.Length);
        BinaryPrimitives.WriteInt16LittleEndian(file.AsSpan(10), model);
        file[12] = type;
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(14), table);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(18), at);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(22), at + havok.Length);
        for (var i = 0; i < entries.Length; i++)
        {
            System.Text.Encoding.ASCII.GetBytes(entries[i].Name).CopyTo(file, table + 40 * i);
            BinaryPrimitives.WriteInt16LittleEndian(file.AsSpan(table + 40 * i + 34), entries[i].Index);
            BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(table + 40 * i + 36), entries[i].Face);
        }

        havok.CopyTo(file, at);
        "TMLB"u8.CopyTo(file.AsSpan(at + havok.Length));
        return file;
    }

    // ---- movement ----

    /// <summary> Where a bone is relative to its parent at a moment. </summary>
    public delegate QsTransform Movement(int track, float time);

    /// <summary> The movement of all bones as it is, thirty times a second. </summary>
    public static Recipe Interleaved(int[] bones, float seconds, Movement movement)
    {
        var frames = (int)MathF.Round(seconds * 30f) + 1;
        var floats = new float[frames * bones.Length * 12];
        for (var f = 0; f < frames; f++)
            for (var i = 0; i < bones.Length; i++)
            {
                var t = movement(i, seconds * f / Math.Max(frames - 1, 1));
                float[] numbers = [t.Translation.X, t.Translation.Y, t.Translation.Z, 0f, t.Rotation.X, t.Rotation.Y, t.Rotation.Z, t.Rotation.W, t.Scale.X, t.Scale.Y, t.Scale.Z, 1f];
                numbers.CopyTo(floats, (f * bones.Length + i) * 12);
            }

        return new Recipe { Bones = bones, Duration = seconds, Fill = a => a.Set("transforms", new HkArray { Count = frames * bones.Length, Items = floats }) };
    }

    /// <summary> How a track of a made-up spline clip is kept: its place and size as nothing (0), one value (1) or a curve (2), its turn the same, and how each is squeezed. </summary>
    public readonly record struct Kept(int Place, int Turn, int Size, bool WidePlace, int TurnWay, bool WideSize);

    /// <summary> The same as curves: in every block one point per frame for degree 1, which goes through the frames as they are, or fewer for higher degrees. Also gives what the curves are
    /// by the book, worked out another way than the reader does (de Boor's own steps, in double numbers), for each frame and halfway to the next. </summary>
    public static (Recipe Recipe, Func<int, float, QsTransform> Truth) Spline(int[] bones, int frames, int perBlock, int degree, Kept[] kept, Movement movement, float frameSeconds = 1f / 30f)
    {
        var blocks = Math.Max((frames - 2) / (perBlock - 1) + 1, 1);
        var data = new List<byte>();
        var offsets = new List<long>();
        var curves = new Dictionary<(int Block, int Track, int Part), (double[] Knots, double[][] Points)>();
        for (var b = 0; b < blocks; b++)
        {
            var from = b * (perBlock - 1);
            var last = Math.Min(from + perBlock - 1, frames - 1) - from;
            offsets.Add(data.Count);
            var begins = data.Count;
            for (var i = 0; i < bones.Length; i++)
            {
                var k = kept[i % kept.Length];
                static int Mask(int how, int parts) => how == 0 ? 0 : how == 1 ? parts : parts << 4;
                // A place moves along two axes and stands still on the third, to have both kinds in one track.
                data.Add((byte)((k.WidePlace ? 1 : 0) | k.TurnWay << 2 | (k.WideSize ? 1 : 0) << 6));
                data.Add((byte)(k.Place == 2 ? 0x52 : Mask(k.Place, 7)));
                data.Add((byte)Mask(k.Turn, 15));
                data.Add((byte)Mask(k.Size, 7));
            }

            // The knots: the first and last as often as the curve needs to touch its ends, and evenly between, counted in frames.
            var inner = degree == 1 ? Math.Max(last - 1, 0) : Math.Max(last / 3 - 1, 0);
            var points = inner + degree + 1;
            var knots = new List<int>();
            for (var n = 0; n <= degree; n++)
                knots.Add(0);
            for (var n = 1; n <= inner; n++)
                knots.Add(n * last / (inner + 1));
            for (var n = 0; n <= degree; n++)
                knots.Add(last);

            void Curve()
            {
                data.Add((byte)(points - 1));
                data.Add((byte)(points - 1 >> 8));
                data.Add((byte)degree);
                data.AddRange(knots.Select(n => (byte)n));
            }

            void Align(int to)
            {
                while ((data.Count - begins) % to != 0)
                    data.Add(0);
            }

            void Real(float value) => data.AddRange(BitConverter.GetBytes(value));

            // Point n of a curve stands where its knots are on average, which for degree 1 is the frame itself.
            float When(int n) => (from + (float)knots.Skip(n + 1).Take(degree).Average()) * frameSeconds;

            for (var i = 0; i < bones.Length; i++)
            {
                var k = kept[i % kept.Length];
                Vector(k.Place, k.WidePlace, 0, t => V(movement(i, t).Translation), k.Place == 2 ? 0b101 : 0b111);
                Turn(k.Turn, k.TurnWay);
                Vector(k.Size, k.WideSize, 2, t => V(movement(i, t).Scale), 0b111);

                void Vector(int how, bool wide, int part, Func<float, Vector3> of, int moving)
                {
                    if (how == 0)
                        return;
                    if (how == 2)
                        Curve();
                    Align(4);
                    var still = of(0f);
                    var values = Enumerable.Range(0, points).Select(n => of(When(n))).ToArray();
                    var (low, range) = (new float[3], new float[3]);
                    for (var axis = 0; axis < 3; axis++)
                    {
                        if (how == 1 || (moving >> axis & 1) == 0)
                        {
                            Real(low[axis] = still[axis]);
                            continue;
                        }

                        low[axis] = values.Min(v => v[axis]);
                        range[axis] = values.Max(v => v[axis]) - low[axis];
                        Real(low[axis]);
                        Real(low[axis] + range[axis]);
                    }

                    var kept3 = new double[points][];
                    for (var n = 0; n < points; n++)
                    {
                        kept3[n] = new double[3];
                        for (var axis = 0; axis < 3; axis++)
                        {
                            kept3[n][axis] = low[axis];
                            if (how == 1 || (moving >> axis & 1) == 0)
                                continue;
                            var most = wide ? 65535 : 255;
                            var number = (int)MathF.Round((values[n][axis] - low[axis]) / MathF.Max(range[axis], 1e-9f) * most);
                            data.Add((byte)number);
                            if (wide)
                                data.Add((byte)(number >> 8));
                            kept3[n][axis] += (double)range[axis] * number / most;
                        }
                    }

                    Align(4);
                    curves[(b, i, part)] = (knots.Select(n => (double)n).ToArray(), kept3);
                }

                void Turn(int how, int way)
                {
                    if (how == 0)
                        return;
                    if (how == 2)
                        Curve();
                    Align(way is 0 or 5 ? 4 : way == 2 ? 2 : 1);
                    var made = new double[points][];
                    var before = Quaternion.Identity;
                    for (var n = 0; n < (how == 1 ? 1 : points); n++)
                    {
                        var turn = Quaternion.Normalize(movement(i, how == 1 ? 0f : When(n)).Rotation);
                        if (n > 0 && Quaternion.Dot(turn, before) < 0f)
                            turn = -turn;
                        before = turn;
                        var (bytes, value) = Squeeze(turn, way);
                        data.AddRange(bytes);
                        made[n] = value;
                    }

                    for (var n = 1; how == 1 && n < points; n++)
                        made[n] = made[0];
                    Align(4);
                    curves[(b, i, 1)] = (knots.Select(n => (double)n).ToArray(), made);
                }
            }

            Align(4);
        }

        var bytesOf = data.ToArray();
        var recipe = new Recipe
        {
            Format = ClipFormat.Spline, Bones = bones, Duration = (frames - 1) * frameSeconds,
            Fill = a =>
            {
                a.Set("numFrames", (long)frames);
                a.Set("numBlocks", (long)blocks);
                a.Set("maxFramesPerBlock", (long)perBlock);
                a.Set("maskAndQuantizationSize", 4L * bones.Length);
                a.Set("blockDuration", (perBlock - 1) * frameSeconds);
                a.Set("blockInverseDuration", 1f / ((perBlock - 1) * frameSeconds));
                a.Set("frameDuration", frameSeconds);
                a.Set("blockOffsets", Ints(offsets));
                a.Set("floatBlockOffsets", Ints(offsets));
                a.Set("data", new HkArray { Count = bytesOf.Length, Items = bytesOf });
            },
        };
        return (recipe, Truth);

        QsTransform Truth(int track, float frame)
        {
            var b = Math.Min((int)(frame / (perBlock - 1)), blocks - 1);
            var at = (double)frame - b * (perBlock - 1);
            double[] Part(int part, double[] rest) => curves.TryGetValue((b, track, part), out var c) ? DeBoor(c.Knots, c.Points, degree, at) : rest;
            var (p, q, s) = (Part(0, [0, 0, 0]), Part(1, [0, 0, 0, 1]), Part(2, [1, 1, 1]));
            return new QsTransform(new Vector4((float)p[0], (float)p[1], (float)p[2], 0f), Quaternion.Normalize(new Quaternion((float)q[0], (float)q[1], (float)q[2], (float)q[3])),
                new Vector4((float)s[0], (float)s[1], (float)s[2], 1f));
        }
    }

    private static Vector3 V(Vector4 v) => new(v.X, v.Y, v.Z);

    private static double[] DeBoor(double[] knots, double[][] points, int degree, double at)
    {
        var span = degree;
        while (span < points.Length - 1 && at >= knots[span + 1])
            span++;
        var d = Enumerable.Range(0, degree + 1).Select(j => (double[])points[j + span - degree].Clone()).ToArray();
        for (var r = 1; r <= degree; r++)
            for (var j = degree; j >= r; j--)
            {
                var (low, high) = (knots[j + span - degree], knots[j + 1 + span - r]);
                var part = high > low ? (at - low) / (high - low) : 0;
                for (var c = 0; c < d[j].Length; c++)
                    d[j][c] = (1 - part) * d[j - 1][c] + part * d[j][c];
            }

        return d[degree];
    }

    /// <summary> A turn squeezed the way its number says, and what it is after that. </summary>
    private static (byte[] Bytes, double[] Value) Squeeze(Quaternion turn, int way)
    {
        float[] q = [turn.X, turn.Y, turn.Z, turn.W];
        if (way == 5)
            return (q.SelectMany(BitConverter.GetBytes).ToArray(), q.Select(x => (double)x).ToArray());

        if (way == 0)
        {
            // The way the first three point as a square spiral from the pole, the fourth by its distance from 1, and the four signs.
            var a = q.Select(x => (double)MathF.Abs(x)).ToArray();
            var last = (uint)Math.Round(Math.Sqrt(Math.Max(1 - a[3], 0)) * 1023);
            var length = Math.Sqrt(a[0] * a[0] + a[1] * a[1] + a[2] * a[2]);
            var down = length > 1e-9 ? Math.Acos(Math.Min(a[2] / length, 1)) : 0;
            var ring = Math.Round(down / (Math.PI / 2) * 511);
            var round = Math.Atan2(a[1], a[0]);
            var step = Math.Min(Math.Round(round / (Math.PI / 4) * ring), 2 * ring);
            var bits = (uint)(ring * ring + step) | last << 18 | (q[0] < 0 ? 1u << 28 : 0) | (q[1] < 0 ? 1u << 29 : 0) | (q[2] < 0 ? 1u << 30 : 0) | (q[3] < 0 ? 1u << 31 : 0);
            var w = 1 - last / 1023d * (last / 1023d);
            var rest = Math.Sqrt(Math.Max(1 - w * w, 0));
            var (theta, phi) = (ring * Math.PI / 2 / 511, ring > 0 ? Math.PI / 4 * step / ring : 0);
            return (BitConverter.GetBytes(bits),
            [
                Math.Sin(theta) * Math.Cos(phi) * rest * Math.Sign(q[0] < 0 ? -1 : 1), Math.Sin(theta) * Math.Sin(phi) * rest * Math.Sign(q[1] < 0 ? -1 : 1),
                Math.Cos(theta) * rest * Math.Sign(q[2] < 0 ? -1 : 1), w * Math.Sign(q[3] < 0 ? -1 : 1),
            ]);
        }

        var most = way == 2 ? 16383 : 2047;
        var missing = Array.IndexOf(q.Select(MathF.Abs).ToArray(), q.Max(MathF.Abs));
        var negative = q[missing] < 0f;
        var three = q.Where((_, i) => i != missing).Select(x => (int)Math.Round(x * Math.Sqrt(2) * most) + most).ToArray();
        byte[] bytes;
        if (way == 2)
        {
            var words = new[] { three[0] | (missing & 1) << 15, three[1] | (missing >> 1) << 15, three[2] | (negative ? 1 << 15 : 0) };
            bytes = words.SelectMany(w => new[] { (byte)w, (byte)(w >> 8) }).ToArray();
        }
        else
        {
            var bits = (ulong)three[0] | (ulong)three[1] << 12 | (ulong)three[2] << 24 | (ulong)missing << 36 | (negative ? 1UL << 38 : 0);
            bytes = BitConverter.GetBytes(bits)[..5];
        }

        var parts = three.Select(n => (n - most) / Math.Sqrt(2) / most).ToList();
        var big = Math.Sqrt(Math.Max(1 - parts.Sum(p => p * p), 0)) * (negative ? -1 : 1);
        parts.Insert(missing, big);
        return (bytes, parts.ToArray());
    }
}
