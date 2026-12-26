using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Entwine.Anims;
using Entwine.Cum;

namespace Entwine.Tests;

/// <summary> Checks the reader of animation files without the game: on files made up here, on damaged ones, and on the game's own where the game is. </summary>
internal static class AnimsClipTests
{
    private static readonly int[] Body = Enumerable.Range(0, 105).Where(i => i != 0 && i != 2).ToArray();

    public static void Run(T t)
    {
        Header(t);
        Tagfiles(t);
        Clips(t);
        Whole(t);
        Greedy(t);
        Interleaved(t);
        Splines(t);
        Numbers(t);
        Previews(t);
        Cache(t);
        Motions(t);
        Damage(t);
        if (GameInstall.Data == null)
            Console.WriteLine("note  animation clips: the game was not found on this computer, so its own animations were not checked");
        else
            Game(t);
    }

    /// <summary> A calm dance: the hips go round and up and down, the trunk sways, the arms and legs swing, and it closes after a second. </summary>
    private static QsTransform Dance(ClipBody body, int bone, float time, float round = 1f)
    {
        var a = MathF.Tau * time / round;
        var rest = body.Rest[bone];
        var place = new Vector3(rest.Translation.X, rest.Translation.Y, rest.Translation.Z);
        var turn = body.Names[bone] switch
        {
            "n_hara" => Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.4f * MathF.Sin(a)),
            "j_sebo_b" or "j_sebo_c" => Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 0.15f * MathF.Sin(a + 0.4f)),
            "j_kao" => Quaternion.CreateFromAxisAngle(Vector3.UnitX, 0.2f * MathF.Sin(2f * a)),
            "j_ude_a_l" or "j_ude_a_r" => Quaternion.CreateFromAxisAngle(Vector3.Normalize(new Vector3(0.2f, 0.3f, 1f)), -0.9f + 0.5f * MathF.Sin(a)),
            "j_ude_b_l" or "j_ude_b_r" => Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.8f + 0.6f * MathF.Cos(a)),
            "j_asi_a_l" or "j_asi_a_r" => Quaternion.CreateFromAxisAngle(Vector3.UnitX, -0.4f + 0.3f * MathF.Sin(a)),
            "j_asi_b_l" or "j_asi_b_r" => Quaternion.CreateFromAxisAngle(Vector3.UnitX, 0.7f + 0.3f * MathF.Cos(a)),
            _ => Quaternion.Identity,
        };
        if (body.Names[bone] == "n_hara")
            place += new Vector3(0.10f * MathF.Sin(a), 0.03f * MathF.Cos(2f * a), 0.06f * MathF.Cos(a));
        return AnimsClipFiles.At(place, turn);
    }

    private static ClipFile Read(HkTagfile havok, params (string, short, int)[] entries) =>
        ClipFile.Read(AnimsClipFiles.Pap(havok, entries.Length > 0 ? entries : [("cbem_test", 0, 0)]));

    private static bool Refused(Action what)
    {
        try
        {
            what();
            return false;
        }
        catch (InvalidDataException)
        {
            return true;
        }
    }

    private static void Header(T t)
    {
        var body = AnimsClipFiles.Person();
        var file = AnimsClipFiles.Pap(AnimsClipFiles.Havok(5, AnimsClipFiles.Interleaved(Body, 1f, (i, s) => Dance(body, Body[i], s))), ("cbem_hug", 0, 0), ("a_name_of_exactly_thirty_two_byt", 0, 1));
        var pap = PapFile.Read(file);
        t.Check("animation file: its body, its two animations and their names", pap.ModelId == 801 && pap.IsHuman && pap.Entries.Length == 2 && pap.Entries[0].Name == "cbem_hug"
            && pap.Entries[1].Name == "a_name_of_exactly_thirty_two_byt" && pap.Entries[1].Face == 1);
        t.Check("animation file: the movement is where the header says", file.AsSpan()[pap.Havok][..8].SequenceEqual(HkTagfile.Magic) && file.AsSpan()[pap.Timelines][..4].SequenceEqual("TMLB"u8));

        byte[] With(int at, params byte[] bytes)
        {
            var copy = (byte[])file.Clone();
            bytes.CopyTo(copy, at);
            return copy;
        }

        t.Check("animation file: anything else is refused", Refused(() => PapFile.Read("not a pap at all, only words that go on"u8)) && Refused(() => PapFile.Read([])));
        t.Check("animation file: another version is refused", Refused(() => PapFile.Read(With(4, 2))));
        t.Check("animation file: no animations, or fewer than none, are refused", Refused(() => PapFile.Read(With(8, 0, 0))) && Refused(() => PapFile.Read(With(8, 0xFF, 0xFF))));
        t.Check("animation file: more animations than fit are refused", Refused(() => PapFile.Read(With(8, 0xFF, 0x0F))));
        t.Check("animation file: a table, a movement or an end outside the file is refused", new[] { 14, 18, 22 }.All(at => Refused(() => PapFile.Read(With(at, 0xFF, 0xFF, 0xFF, 0x7F))) && Refused(() => PapFile.Read(With(at, 0, 0, 0, 0x80)))));
        t.Check("animation file: one cut off at every length is refused or read, never worse", Enumerable.Range(0, 200).All(n => Refused(() => PapFile.Read(file.AsSpan(0, n * file.Length / 200)))));
    }

    private static void Tagfiles(T t)
    {
        var numbers = AnimsClipFiles.Ints([1, 2, 3, 4, 5, -6, 70000, 8, 9]);
        var recipe = new AnimsClipFiles.Recipe
        {
            Format = ClipFormat.Predictive, Bones = Body,
            Fill = a =>
            {
                a.Set("compressedData", new HkArray { Count = 3000, Items = new byte[3000] });
                a.Set("intArrayOffsets", numbers);
                a.Set("floatArrayOffsets", AnimsClipFiles.Ints([7, 8, 9]));
                a.Set("numBones", 105L);
            },
        };
        foreach (var version in new[] { 3, 5 })
        {
            var made = AnimsClipFiles.Havok(version, recipe);
            var bytes = made.Write();
            var read = HkTagfile.Read(bytes);
            t.Check($"Havok file of version {version}: read and written back gives the same bytes", read.Write().AsSpan().SequenceEqual(bytes) && read.Version == version);
            var animation = read.Objects.First(o => o.Class.Name == "hkaPredictiveCompressedAnimation");
            t.Check($"...with its nine whole numbers of a known length", animation.Get("intArrayOffsets") is HkArray { Count: 9, Items: long[] items } && items.SequenceEqual((long[])numbers.Items)
                && ClipFile.Int(animation, "numBones") == 105);
        }

        var five = HkTagfile.Read(AnimsClipFiles.Havok(5, recipe).Write());
        t.Check("Havok file of version 5: who wrote it is kept", five is { Sdk: "hk_2014.1.0-r1", MaxPredicate: 21, Predicates: [20] });
        var four = AnimsClipFiles.Havok(3, recipe).Write();
        four[9] = 8;
        t.Check("Havok file: a version nobody knows is refused", Refused(() => HkTagfile.Read(four)));

        var file = AnimsClipFiles.Havok(5, recipe).Write();
        var shared = HkTagfile.ReadShared(file);
        var bytesOf = shared.Objects.First(o => o.Class.Name == "hkaPredictiveCompressedAnimation").Get("compressedData") as HkArray;
        t.Check("Havok file read without copying: a long array stays in the file", bytesOf is { Count: 3000, Raw.Length: 3000, Items.Length: 0 });
        t.Check("...and such a file is not written back with holes in it", Refused(() => shared.Write()));

        // Structs without members, or many of a few members, take next to no room in a file: they may not take a computer's memory.
        var flood = new HkTagfile { Version = 3 };
        var empty = new HkClass { Name = "a" };
        for (var i = 0; i < 200; i++)
            empty.Members.Add(new HkMember($"m{i}", HkTagfile.Int, 0, null));
        var holder = new HkClass { Name = "b" };
        holder.Members.Add(new HkMember("all", HkTagfile.ArrayFlag | HkTagfile.Struct, 0, "a"));
        flood.Classes.AddRange([empty, holder]);
        flood.Order.AddRange([1, 2]);
        var one = new HkObject(holder) { Tag = 4 };
        one.Set("all", new HkArray { Count = 60000, Items = new HkObject[0] });
        flood.Objects.Add(one);
        flood.Order.Add(-1);
        var padded = flood.Write().Concat(new byte[70000]).ToArray();
        t.Check("Havok file: tens of thousands of empty structs of many members are refused", Refused(() => HkTagfile.Read(padded)));

        var classes = new HkTagfile { Version = 3 };
        HkClass? parent = null;
        for (var i = 0; i < 5000; i++)
        {
            parent = new HkClass { Name = $"c{i}", Parent = parent };
            classes.Classes.Add(parent);
            classes.Order.Add(i + 1);
        }

        t.Check("Havok file: thousands of classes, each the child of the last, are refused", Refused(() => HkTagfile.Read(classes.Write())));
    }

    private static void Clips(T t)
    {
        var body = AnimsClipFiles.Person();
        var dance = AnimsClipFiles.Interleaved(Body, 2f, (i, s) => Dance(body, Body[i], s));
        var file = Read(AnimsClipFiles.Havok(5, dance, AnimsClipFiles.Interleaved([5, 6], 0.5f, (i, s) => Dance(body, 5 + i, s))), ("one", 0, 0), ("two", 1, 0));
        var clip = file.Clips[0];
        t.Check("clip: its kind, length, tracks and bones", clip is { Format: ClipFormat.Interleaved, Duration: 2f, Tracks: 103, BonesNeeded: 105, Additive: false, SkeletonName: "n_root", MadeForBones: -1 } && clip.Bones.SequenceEqual(Body));
        t.Check("clip: the second animation's movement", file.Of(file.Pap.Entries[1]) is { Tracks: 2, Duration: 0.5f, BonesNeeded: 7 });

        Clip Only(AnimsClipFiles.Recipe recipe) => Read(AnimsClipFiles.Havok(5, recipe)).Clips[0];
        AnimsClipFiles.Recipe Plain(Action<AnimsClipFiles.Recipe> change)
        {
            var made = AnimsClipFiles.Interleaved([1, 2, 3], 1f, (_, _) => QsTransform.Identity);
            change(made);
            return made;
        }

        t.Check("clip: without a list of bones track i moves bone i", Only(Plain(r => r.Listed = false)) is { BonesNeeded: 3 } own && own.Bones.SequenceEqual([0, 1, 2]));
        t.Check("clip: one that goes on top of others says so", Only(Plain(r => r.Blend = 1)).Additive);
        t.Check("clip: float slots count", Only(Plain(r => (r.FloatTracks, r.FloatSlots) = (2, [3, 9]))) is { FloatTracks: 2, FloatsNeeded: 10 });
        t.Check("clip: a list of another length than there are tracks is refused", Refused(() => Only(Plain(r => r.Tracks = 4))));
        t.Check("clip: a bone before the first is refused", Refused(() => Only(Plain(r => r.Bones = [1, -1, 2]))) && Refused(() => Only(Plain(r => r.Bones = [1, 40000, 2]))));
        t.Check("clip: a class that says it is another kind is refused (the game goes by the number)", Refused(() => Only(Plain(r => r.Type = 3))));
        t.Check("clip: a kind nobody knows is refused", Refused(() => Only(Plain(r => r.Format = ClipFormat.Unknown))));
        t.Check("clip: a length that is no length is refused", new[] { -1f, float.NaN, float.PositiveInfinity, 1e9f }.All(d => Refused(() => Only(Plain(r => r.Duration = d)))));
        t.Check("clip: an animation whose movement is not in the file is refused", Refused(() => Read(AnimsClipFiles.Havok(5, dance), ("one", 1, 0))) && Refused(() => Read(AnimsClipFiles.Havok(5, dance), ("one", -1, 0))));
        t.Check("clip: more tracks than any body has is refused", Refused(() => Only(Plain(r => (r.Bones, r.Listed, r.Tracks) = ([], false, 5000)))));

        var predictive = Only(new AnimsClipFiles.Recipe { Format = ClipFormat.Predictive, Bones = [1, 3], Fill = a => a.Set("numBones", 154L) });
        t.Check("clip: a predictive one needs the bones it was made for, not only those it moves", predictive is { Format: ClipFormat.Predictive, MadeForBones: 154, BonesNeeded: 154 });
        byte[] head = [40, 0, 172, 0, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0];
        var quantized = Only(new AnimsClipFiles.Recipe { Format = ClipFormat.Quantized, Bones = [1, 3], Fill = a => a.Set("data", new HkArray { Count = head.Length, Items = head }) });
        t.Check("clip: and so does a quantized one", quantized is { Format: ClipFormat.Quantized, MadeForBones: 172, BonesNeeded: 172, FloatsNeeded: 2 });
        t.Check("clip: a quantized one without data is refused", Refused(() => Only(new AnimsClipFiles.Recipe { Format = ClipFormat.Quantized, Bones = [1, 3] })));
    }

    /// <summary> Why the movements of a file cannot be read to their end, null when they can: what a file is refused for before it is laid on anybody. </summary>
    private static string? Odd(ClipFile file)
    {
        try
        {
            foreach (var clip in file.Clips)
            {
                if (ClipTracks.Open(clip, null) is not { } tracks)
                    return "not read";
                tracks.Check();
            }

            return null;
        }
        catch (InvalidDataException e)
        {
            return e.Message;
        }
    }

    private static void Whole(T t)
    {
        AnimsClipFiles.Recipe Moves(params int[] bones) => AnimsClipFiles.Interleaved(bones, 1f, (_, _) => QsTransform.Identity);
        ClipFile One(AnimsClipFiles.Recipe recipe) => ClipFile.Read(AnimsClipFiles.Pap(AnimsClipFiles.Havok(5, recipe).Write(), 801, 0, ("x", 0, 0)));

        t.Check("whole: a movement that is all there", Odd(One(Moves(1, 3, 105))) == null);
        var parts = Moves(1);
        parts.Partitions = 2;
        t.Check("not whole: a clip that names groups of bones", Odd(One(parts)) != null);
        var hole = Moves(1, 3);
        hole.Fill = a => a.Set("transforms", new HkArray { Count = 3, Items = new float[36] });
        t.Check("not whole: a movement that ends halfway a frame", Odd(One(hole)) != null);
        var none = AnimsClipFiles.Interleaved([1, 3], 1f, (_, s) => AnimsClipFiles.At(new Vector3(s > 0.5f ? float.NaN : 0f), Quaternion.Identity));
        t.Check("not whole: a movement with numbers that are none", Odd(One(none)) != null);
        foreach (var way in new[] { 3, 4 })
        {
            var (recipe, _) = AnimsClipFiles.Spline([5], 20, 31, 1, [new AnimsClipFiles.Kept(0, 1, 0, false, 1, false)], (_, _) => AnimsClipFiles.At(Vector3.Zero, Quaternion.CreateFromYawPitchRoll(0.4f, 0.2f, 0.1f)));
            t.Check($"whole: a turn kept in 40 bits, before it is said to be of kind {way}", Odd(One(recipe)) == null);
            var havok = AnimsClipFiles.Havok(5, recipe);
            var data = (byte[])((HkArray)havok.Objects[2].Get("data")!).Items;
            data[0] = (byte)(data[0] & ~(15 << 2) | way << 2);
            t.Check($"not whole: a turn of kind {way}, which is not read", Odd(ClipFile.Read(AnimsClipFiles.Pap(havok, ("x", 0, 0)))) is { } why && why.Contains($"({way})", StringComparison.Ordinal));
        }
    }

    /// <summary> Small files that ask for much: they are refused before the memory is taken. </summary>
    private static void Greedy(T t)
    {
        ClipFile Repeated(int times)
        {
            var havok = AnimsClipFiles.Havok(5, AnimsClipFiles.Interleaved(Body, 1f, (_, _) => QsTransform.Identity));
            var container = havok.Objects.First(o => o.Class.Name == "hkaAnimationContainer");
            var one = ((HkRef[])((HkArray)container.Get("bindings")!).Items)[0];
            container.Set("bindings", new HkArray { Count = times, Items = Enumerable.Repeat(one, times).ToArray() });
            return ClipFile.Read(AnimsClipFiles.Pap(havok, ("x", 0, 0)));
        }

        t.Check("greedy: a movement that is named a thousand times is read once", Repeated(1000).Clips is { Length: 1000 } clips && clips.All(c => ReferenceEquals(c, clips[0])));
        t.Check("greedy: a list of more movements than a file has animations is refused", Refused(() => Repeated(100_000)));

        // A struct without members, or a tuple of one byte, is next to nothing in the file and a hundred bytes in memory.
        const int many = 400_000;
        byte[] File(HkMember member, Array items)
        {
            var file = new HkTagfile { Version = 3 };
            var (empty, holder) = (new HkClass { Name = "hkEmpty" }, new HkClass { Name = "hkHolder" });
            holder.Members.AddRange([member, new HkMember("padding", HkTagfile.ArrayFlag | HkTagfile.Byte, 0, null)]);
            file.Classes.AddRange([empty, holder]);
            var obj = new HkObject(holder) { Tag = 4 };
            obj.Set(member.Name, new HkArray { Count = items.Length, Items = items });
            obj.Set("padding", new HkArray { Count = many, Items = new byte[many] });
            file.Objects.Add(obj);
            file.Order.AddRange([1, 2, -1]);
            return file.Write();
        }

        var none = new HkClass { Name = "hkEmpty" };
        byte[] Structs(int count) => File(new HkMember("many", HkTagfile.ArrayFlag | HkTagfile.Struct, 0, "hkEmpty"), Enumerable.Range(0, count).Select(_ => new HkObject(none)).ToArray());
        byte[] Tuples(int count) => File(new HkMember("many", HkTagfile.ArrayFlag | HkTagfile.TupleFlag | HkTagfile.Byte, 1, null), Enumerable.Range(0, count).Select(_ => (object?)new HkArray { Count = 1, Items = new byte[1] }).ToArray());
        t.Check("greedy: a thousand of them are read", HkTagfile.Read(Structs(1000)).Objects.Count == 1 && HkTagfile.Read(Tuples(1000)).Objects.Count == 1);
        foreach (var (what, bytes) in new[] { ("empty structs", Structs(many)), ("tuples of a byte", Tuples(many)) })
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            var refused = Refused(() => HkTagfile.Read(bytes));
            var took = GC.GetAllocatedBytesForCurrentThread() - before;
            t.Check($"greedy: {many} {what} in {bytes.Length >> 10} kB are refused, after {took >> 20} MB", refused && took < 24 << 20);
        }
    }

    private static void Interleaved(T t)
    {
        var body = AnimsClipFiles.Person();
        var clip = Read(AnimsClipFiles.Havok(5, AnimsClipFiles.Interleaved(Body, 1f, (i, s) => Dance(body, Body[i], s)))).Clips[0];
        var tracks = ClipTracks.Open(clip, body)!;
        tracks.Check();
        var into = new QsTransform[clip.Tracks];
        var worst = 0f;
        for (var f = 0; f <= 60; f++)
        {
            tracks.Sample(f / 60f, default, into);
            for (var i = 0; i < into.Length; i++)
                worst = MathF.Max(worst, Apart(into[i], Dance(body, Body[i], f / 60f)));
        }

        t.Check($"plain movement: at every frame and halfway it is what was put in (within {worst:F4})", tracks is { Frames: 31, Tracks: 103 } && worst < 0.004f);
        tracks.Sample(0.4f, default, into);
        var one = into[10];
        var wanted = new bool[clip.Tracks];
        wanted[10] = true;
        Array.Clear(into);
        tracks.Sample(0.4f, wanted, into);
        t.Check("plain movement: only the tracks that are asked for", into[10] == one && into[11] == default);
        tracks.Sample(-5f, default, into);
        var first = into[20];
        tracks.Sample(99f, default, into);
        t.Check("plain movement: before the beginning and after the end it is held", Apart(first, Dance(body, Body[20], 0f)) < 1e-4f && Apart(into[20], Dance(body, Body[20], 1f)) < 1e-4f);
    }

    private static float Apart(QsTransform a, QsTransform b) =>
        (a.Translation - b.Translation).Length() + (new Vector3(a.Scale.X, a.Scale.Y, a.Scale.Z) - new Vector3(b.Scale.X, b.Scale.Y, b.Scale.Z)).Length()
        + MathF.Min((a.Rotation - b.Rotation).Length(), (a.Rotation + b.Rotation).Length());

    private static void Splines(T t)
    {
        // Every way a turn is squeezed, with the turn's largest part in each of the four places and both signs, over several blocks and all three degrees.
        string[] ways = ["polar, 32 bits", "three of 12 bits", "three of 15 bits", "", "", "whole"];
        float[] steps = [0.006f, 0.001f, 0.0002f, 0, 0, 0.0001f];
        int[] bones = Enumerable.Range(3, 24).ToArray();
        QsTransform Move(int i, float s)
        {
            var main = (i % 8) switch { 0 => Vector3.UnitX, 1 => Vector3.UnitY, 2 => Vector3.UnitZ, 3 => new Vector3(0.6f, 0.8f, 0f), 4 => -Vector3.UnitX, 5 => -Vector3.UnitY, 6 => -Vector3.UnitZ, _ => new Vector3(0f, -0.6f, 0.8f) };
            var turn = Quaternion.CreateFromAxisAngle(main, i % 3 == 0 ? 2.9f + 0.4f * MathF.Sin(3f * s) : 0.5f + 2.5f * s);
            return new QsTransform(new Vector4(0.3f * MathF.Sin(2f * s + i), 0.1f * i, s * 0.5f, 0f), turn, new Vector4(1f + 0.2f * s, 1f, 0.8f + 0.1f * MathF.Cos(s), 1f));
        }

        foreach (var way in new[] { 0, 1, 2, 5 })
            foreach (var degree in new[] { 1, 2, 3 })
            {
                var kept = new[] { new AnimsClipFiles.Kept(2, 2, 2, true, way, true), new AnimsClipFiles.Kept(1, 2, 0, false, way, false), new AnimsClipFiles.Kept(0, 1, 1, false, way, false), new AnimsClipFiles.Kept(2, 0, 2, false, way, false), new AnimsClipFiles.Kept(2, 2, 0, true, way, false) };
                var (recipe, truth) = AnimsClipFiles.Spline(bones, 75, 31, degree, kept, Move);
                var clip = Read(AnimsClipFiles.Havok(degree == 2 ? 3 : 5, recipe)).Clips[0];
                var tracks = ClipTracks.Open(clip, AnimsClipFiles.Person())!;
                tracks.Check();
                var into = new QsTransform[clip.Tracks];
                var (worst, off) = (0f, 0f);
                for (var f = 0; f <= 74 * 4; f++)
                {
                    tracks.Sample(f / 4f / 30f, default, into);
                    for (var i = 0; i < into.Length; i++)
                    {
                        worst = MathF.Max(worst, Apart(into[i], truth(i, f / 4f)));
                        // The first track of every five has all three as curves; a curve of degree 1 goes through every frame.
                        if (degree == 1 && f % 4 == 0 && i % 5 == 0)
                            off = MathF.Max(off, MathF.Min((into[i].Rotation - Move(i, f / 120f).Rotation).Length(), (into[i].Rotation + Move(i, f / 120f).Rotation).Length()));
                    }
                }

                t.Check($"curves: turns as {ways[way]}, degree {degree}: 24 tracks in 3 blocks as the book has them (within {worst:F5})", worst < 0.0005f);
                if (degree == 1)
                    t.Check($"...and at the frames as they were put in (within {off:F5})", off < steps[way] + 0.0001f);
            }

        var (small, _) = AnimsClipFiles.Spline(bones, 75, 31, 3, [new AnimsClipFiles.Kept(2, 2, 2, true, 1, true)], Move);
        var good = AnimsClipFiles.Havok(5, small);
        void Change(string member, object value) => good.Objects[2].Set(member, value);
        bool Bad(string member, object value)
        {
            var before = good.Objects[2].Get(member);
            Change(member, value);
            var file = Read(good);
            Change(member, before!);
            return Refused(() => ClipTracks.Open(file.Clips[0], AnimsClipFiles.Person())!.Check());
        }

        t.Check("curves: too few blocks, frames that do not fit the length, or a block that is not in the data are refused",
            Bad("numBlocks", 2L) && Bad("numFrames", 200L) && Bad("numFrames", 0L) && Bad("maxFramesPerBlock", 1L) && Bad("blockOffsets", AnimsClipFiles.Ints([0, 4, 1 << 20])) && Bad("frameDuration", float.NaN) && Bad("endian", 1L) && Bad("maskAndQuantizationSize", 8L));
        var data = (byte[])((HkArray)good.Objects[2].Get("data")!).Items;
        t.Check("curves: data that ends too early is refused", Bad("data", new HkArray { Count = data.Length - 40, Items = data[..^40] }));
    }

    private static void Numbers(T t)
    {
        var random = new Random(4);
        var numbers = new int[6000];
        for (var i = 0; i < numbers.Length; i++)
            numbers[i] = (i / 500 % 4) switch { 0 => 0, 1 => random.Next(-3, 4), 2 => random.Next(-3000, 3000), _ => random.Next(-8000000, 8000000) };
        var to = new NumberPacker();
        var models = NumberPacker.RowModels();
        to.Plain(0xDEADBEEF, 32);
        for (var c = 0; c < 3; c++)
            to.Row(models, numbers, c, 3, 2000);
        to.Plain(5, 3);
        var bytes = to.Done();
        var from = new NumberUnpacker(bytes);
        var again = new int[numbers.Length];
        models = NumberPacker.RowModels();
        var head = from.Plain(32);
        for (var c = 0; c < 3; c++)
            from.Row(models, again, c, 3, 2000);
        t.Check("packed numbers: 6000 small and large ones come back as they were", head == 0xDEADBEEF && again.SequenceEqual(numbers) && from.Plain(3) == 5);

        var still = new NumberPacker();
        still.Row(NumberPacker.RowModels(), new int[3000], 0, 1, 3000);
        t.Check($"packed numbers: 3000 zeros take next to nothing ({still.Done().Length} bytes)", still.Done().Length < 60);

        // Likelihoods that push the numbers against the top, where a carry goes back through bytes already written.
        var carries = true;
        for (var seed = 0; seed < 300; seed++)
        {
            var chance = new Random(seed);
            var bits = Enumerable.Range(0, 400).Select(i => chance.Next(100) < (i / 100 % 2 == 0 ? 97 : 40)).ToArray();
            var one = new NumberPacker();
            var likely = NumberPacker.Chance.Even;
            foreach (var bit in bits)
                one.Bit(ref likely, bit);
            var back = new NumberUnpacker(one.Done());
            likely = NumberPacker.Chance.Even;
            foreach (var bit in bits)
                carries &= back.Bit(ref likely) == bit;
        }

        t.Check("packed numbers: 300 rows of yes and no come back as they were", carries);
    }

    internal static (Clip Clip, IClipTracks Tracks) Danced(ClipBody body, float seconds, float round)
    {
        var clip = Read(AnimsClipFiles.Havok(5, AnimsClipFiles.Interleaved(Body, seconds, (i, s) => Dance(body, Body[i], s, round)))).Clips[0];
        return (clip, ClipTracks.Open(clip, body)!);
    }

    private static void Previews(T t)
    {
        var body = AnimsClipFiles.Person();
        var (clip, tracks) = Danced(body, 2f, 1f);
        var preview = PreviewClip.Make(clip, tracks, body)!;
        var bytes = preview.Write();
        var again = PreviewClip.Read(bytes);
        t.Check($"preview: 2 seconds in {preview.Keys} keys and {bytes.Length} bytes", preview is { Keys: 24, Duration: 2f, Shown: 2f, Model: 801 } && bytes.Length < 3000);
        var (joints, back, real) = (new Vector3[PreviewClip.Joints], new Vector3[PreviewClip.Joints], new Vector3[PreviewClip.Joints]);
        var (same, off) = (true, 0f);
        var pose = new ClipPose(clip, tracks, body, default);
        for (var k = 0; k < 100; k++)
        {
            preview.At(k * 0.037f, joints);
            again.At(k * 0.037f, back);
            same &= joints.SequenceEqual(back);
            pose.Move(k * 0.037f % 2f);
            foreach (var (joint, bone) in new[] { (FigureJoint.Hips, "j_kosi"), (FigureJoint.Head, "j_kao"), (FigureJoint.HandL, "j_te_l"), (FigureJoint.FootR, "j_asi_d_r"), (FigureJoint.ToesL, "j_asi_e_l") })
                off = MathF.Max(off, Vector3.Distance(joints[(int)joint], pose.Place(body.IndexOf(bone))));
        }

        t.Check("preview: written and read back it is the same", same);
        t.Check($"preview: hips, head, hands and feet are where the animation has them, between the keys too (within {off * 100:F1} cm)", off < 0.02f);
        preview.At(0f, joints);
        preview.At(2f, back);
        t.Check("preview: it goes round without a jump", joints.Zip(back, Vector3.Distance).Max() < 0.001f);

        var (long1, longTracks) = Danced(body, 40f, 2f);
        var six = PreviewClip.Make(long1, longTracks, body)!;
        t.Check("preview: of 40 seconds it shows 6 from the middle, in at most 48 keys", six is { Keys: 48, Shown: 6f, Duration: 40f } && PreviewClip.Window(40f) == (17f, 6f) && six.Write().Length < 6000);

        // Somebody who walks off: the end is a metre from the beginning.
        var walk = Read(AnimsClipFiles.Havok(5, AnimsClipFiles.Interleaved(Body, 3f, (i, s) => Body[i] == 1 ? AnimsClipFiles.At(new Vector3(0f, 1f, s / 3f), Quaternion.Identity) : Dance(body, Body[i], s)))).Clips[0];
        var walked = PreviewClip.Make(walk, ClipTracks.Open(walk, body)!, body)!;
        var jump = 0f;
        walked.At(0f, back);
        for (var k = 1; k <= 180; k++)
        {
            walked.At(k / 60f, joints);
            jump = MathF.Max(jump, Vector3.Distance(joints[0], back[0]));
            (joints, back) = (back, joints);
        }

        t.Check($"preview: one that does not end where it began goes back smoothly (at most {jump * 100:F1} cm in a sixtieth of a second)", jump < 0.08f);
        var still = Read(AnimsClipFiles.Havok(5, AnimsClipFiles.Interleaved(Body, 1f / 30f, (i, _) => Dance(body, Body[i], 0.2f)))).Clips[0];
        t.Check("preview: a pose of two frames is one key", PreviewClip.Make(still, ClipTracks.Open(still, body)!, body) is { Keys: 1 });
        var fingers = Read(AnimsClipFiles.Havok(5, AnimsClipFiles.Interleaved([76, 77, 90, 91], 1f, (_, _) => QsTransform.Identity))).Clips[0];
        t.Check("preview: none for a clip that only moves fingers", PreviewClip.Make(fingers, ClipTracks.Open(fingers, body)!, body) == null);
    }

    private static void Cache(T t)
    {
        var folder = Path.Combine(Path.GetTempPath(), $"entwine-previews-{Environment.ProcessId}");
        try
        {
            var body = AnimsClipFiles.Person();
            var (clip, tracks) = Danced(body, 1f, 1f);
            var preview = PreviewClip.Make(clip, tracks, body)!;
            var cache = new PreviewCache(folder);
            var key = PreviewCache.Key([1, 2, 3], 0);
            t.Check("kept previews: nothing before the first", cache.Find(key) == null);
            cache.Keep(key, preview);
            t.Check("kept previews: found again, and only by the same content and the same animation", cache.Find(key) is { Keys: 12 } && cache.Find(PreviewCache.Key([1, 2, 4], 0)) == null && cache.Find(PreviewCache.Key([1, 2, 3], 1)) == null);
            var path = Directory.GetFiles(folder).Single();
            var bytes = File.ReadAllBytes(path);
            File.WriteAllBytes(path, bytes[..^3]);
            var cut = cache.Find(key);
            bytes[^2] ^= 0x10;
            File.WriteAllBytes(path, bytes);
            t.Check("kept previews: one that was not written to its end, or changed, counts as none", cut == null && cache.Find(key) == null);
            cache.Keep(key, preview);
            t.Check("kept previews: and is made anew", cache.Find(key) != null && Directory.GetFiles(folder).Length == 1);
            for (var i = 0; i < 5; i++)
                cache.Keep(PreviewCache.Key([(byte)i], 0), preview);
            cache.Trim(3);
            t.Check("kept previews: no more than so many", Directory.GetFiles(folder).Length == 3);

            // Out of two mods with the same animation, by two workers: whoever put it there finds it, though the other one is putting it there as well.
            var missing = 0;
            using (var both = new System.Threading.Barrier(2))
            {
                var other = new System.Threading.Thread(Twice);
                other.Start();
                Twice();
                other.Join();

                void Twice()
                {
                    for (var i = 0; i < 150; i++)
                    {
                        both.SignalAndWait();
                        cache.Keep($"twice-{i}", preview);
                        if (cache.Find($"twice-{i}") == null)
                            System.Threading.Interlocked.Increment(ref missing);
                    }
                }
            }

            t.Check($"kept previews: two who put the same one there at once both find it right after (not there {missing} of 300 times, {cache.Trouble ?? "no trouble"})", missing == 0 && cache.Trouble == null);

            File.WriteAllBytes(Path.Combine(folder, "a.pap"), new byte[70]);
            var reader = new ClipReader();
            t.Check("reading files: one after another, and one that is not there is refused like a damaged one", reader.Load(Path.Combine(folder, "a.pap")).Length == 70
                && Refused(() => reader.Load(Path.Combine(folder, "b.pap"))) && Refused(() => reader.Load(folder)) && Refused(() => reader.Load("")));

            // By the thousand, and some are very large: memory for each of those would be hundreds of megabytes for the game to clear up.
            using (var large = File.Create(Path.Combine(folder, "large.pap")))
                large.SetLength(20 << 20);
            var had = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 8; i++)
                reader.Load(Path.Combine(folder, i % 2 == 0 ? "large.pap" : "a.pap"));
            had = GC.GetAllocatedBytesForCurrentThread() - had;
            t.Check($"reading files: a large one, a small one and so on, eight in all, take the memory of one ({had >> 20} MB)", had < 40 << 20);
        }
        finally
        {
            if (Directory.Exists(folder))
                Directory.Delete(folder, true);
        }
    }

    /// <summary> How far the joints of a packed movement are from the real ones, in millimetres, at most. </summary>
    private static float Off(BoneMotion motion, Clip clip, IClipTracks tracks, ClipBody body)
    {
        var pose = new ClipPose(clip, tracks, body, default);
        var turns = new BoneTurn[motion.Count];
        var at = Enumerable.Range(0, motion.Count).Select(i => body.IndexOf(motion.Bone(i))).ToArray();
        var made = new (Vector3 At, Quaternion Turn)[body.Names.Length];
        var off = 0f;
        for (var f = 0; f < clip.Duration * 60f; f++)
        {
            pose.Move(f / 60f);
            motion.Sample(f / 60f, turns);
            for (var b = 0; b < made.Length; b++)
            {
                var (local, rest, i) = (pose.Local(b), body.Rest[b], Array.IndexOf(at, b));
                var place = new Vector3(local.Translation.X, local.Translation.Y, local.Translation.Z);
                var turn = local.Rotation;
                if (i >= 0)
                    (place, turn) = (new Vector3(rest.Translation.X, rest.Translation.Y, rest.Translation.Z) + turns[i].Move, turns[i].Unturned ? rest.Rotation : turns[i].Turn);
                var on = body.Parents[b] < 0 ? (At: Vector3.Zero, Turn: Quaternion.Identity) : made[body.Parents[b]];
                made[b] = (on.At + Vector3.Transform(place, on.Turn), Quaternion.Normalize(on.Turn * turn));
                if (i >= 0)
                    off = MathF.Max(off, 1000f * Vector3.Distance(made[b].At, pose.Place(b)));
            }
        }

        return off;
    }

    /// <summary> A sent movement of nothing, from an Entwine that knows so many bones. </summary>
    private static byte[] Knowing(int bones)
    {
        var to = new NumberPacker();
        foreach (var (value, bits) in new[] { (1u, 4), (1u, 1), (40000u, 21), (1000u, 12), (801u, 14), ((uint)bones, 8) })
            to.Plain(value, bits);
        var yes = NumberPacker.Chance.Even;
        for (var i = 0; i < bones; i++)
            to.Bit(ref yes, false);
        return to.Done();
    }

    private static void Motions(T t)
    {
        t.Check("sent movement: every bone once, a parent before its child, the ones for adult things last", BoneMotion.Known.Distinct().Count() == BoneMotion.Known.Length && BoneMotion.Known.Length < 256
            && AnimsClipFiles.Person() is var p && BoneMotion.Known.Select(p.IndexOf).Where(b => b >= 0).ToArray() is var order && order.Select((b, i) => (b, i)).All(x => !order.Skip(x.i).Contains(p.Parents[x.b]))
            && BoneMotion.Known[..BoneMotion.FirstAdult].All(n => !n.Contains("ochinko") && !n.Contains("omanko") && !n.Contains("koumon") && !n.Contains("inshin") && !n.Contains("kuritto")));
        // A movement that was sent names them by their number.
        t.Check("sent movement: the tail and the skirt stand after all others, whose numbers never change", BoneMotion.FirstAdult == 75 && BoneMotion.FirstHanging == 88 && BoneMotion.Known[..88].All(n => !n.StartsWith("n_sippo") && !n.StartsWith("j_sk"))
            && BoneMotion.Known[88..].All(n => n.StartsWith("n_sippo") || n.StartsWith("j_sk")) && BoneMotion.Known.Length == 111);

        var body = AnimsClipFiles.Person();
        var (clip, tracks) = Danced(body, 4f, 1f);
        var motion = BoneMotion.Make(clip, tracks, body)!;
        var bytes = motion.Write();
        var again = BoneMotion.Read(bytes);
        var off = Off(again, clip, tracks, body);
        t.Check($"sent movement: a 4 s dance in {bytes.Length} bytes, no joint further off than {off:F1} mm", bytes.Length < 1500 && off < 6f && motion.Loops && motion.Off.Most99 < 2.5f);
        t.Check("sent movement: its length, body and height come along", MathF.Abs(again.Duration - 4f) < 0.0002f && again is { Model: 801, Loops: true } && MathF.Abs(again.Height - 1f) < 0.001f && again.Count == motion.Count);
        var (one, two) = (new BoneTurn[motion.Count], new BoneTurn[motion.Count]);
        var same = true;
        for (var k = 0; k < 90; k++)
        {
            motion.Sample(k * 0.0731f, one);
            again.Sample(k * 0.0731f, two);
            for (var i = 0; i < one.Length; i++)
                same &= one[i].Unturned == two[i].Unturned && (one[i].Unturned || (one[i].Turn - two[i].Turn).Length() < 1e-3f) && Vector3.Distance(one[i].Move, two[i].Move) < 1e-4f;
        }

        t.Check("sent movement: who reads it has what who packed it looked at", same);
        t.Check("sent movement: one from when fewer bones were known is read, one that may name bones not known here is refused",
            BoneMotion.Read(Knowing(88)) is { Count: 0, Model: 801 } && Refused(() => BoneMotion.Read(Knowing(BoneMotion.Known.Length + 1))));
        again.Sample(0f, one);
        again.Sample(4f, two);
        t.Check("sent movement: it closes", one.Zip(two).All(x => (x.First.Turn - x.Second.Turn).Length() < 1e-4f && x.First.Move == x.Second.Move));

        // Somebody who spins round three times, where an angle does not end where it began.
        var spin = Read(AnimsClipFiles.Havok(5, AnimsClipFiles.Interleaved(Body, 3f, (i, s) => Body[i] == 1 ? AnimsClipFiles.At(new Vector3(0f, 1f, 0f), Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Tau * s)) : Dance(body, Body[i], s)))).Clips[0];
        var spun = ClipTracks.Open(spin, body)!;
        var packed = BoneMotion.Read(BoneMotion.Make(spin, spun, body)!.Write());
        t.Check($"sent movement: three rounds on the spot ({Off(packed, spin, spun, body):F1} mm off at most)", Off(packed, spin, spun, body) < 12f);

        var least = BoneMotion.MakeWithin(clip, tracks, body, 400);
        t.Check($"sent movement: made to fit 400 bytes ({least?.Write().Length} bytes, {least?.Off.Most99:F1} mm off)", least != null && least.Write().Length <= 400 && least.Off.Most99 < 20f);
        t.Check("sent movement: that one without the tail and the skirt", least != null && !Enumerable.Range(0, least.Count).Any(i => least.Bone(i).StartsWith("n_sippo") || least.Bone(i).StartsWith("j_sk")) && Enumerable.Range(0, motion.Count).Any(i => motion.Bone(i).StartsWith("j_sk")));
        t.Check("sent movement: none when it cannot fit", BoneMotion.MakeWithin(clip, tracks, body, 20) == null);
        var over = AnimsClipFiles.Interleaved(Body, 1f, (i, s) => Dance(body, Body[i], s));
        over.Blend = 1;
        var added = Read(AnimsClipFiles.Havok(5, over)).Clips[0];
        var far = Read(AnimsClipFiles.Havok(5, AnimsClipFiles.Interleaved(Body, 1f, (i, s) => Body[i] == 3 ? AnimsClipFiles.At(new Vector3(1e20f * s), Quaternion.Identity) : Dance(body, Body[i], s)))).Clips[0];
        t.Check("sent movement: a bone that flies off to the stars is refused", Refused(() => BoneMotion.Make(far, ClipTracks.Open(far, body)!, body)) && PreviewClip.Make(far, ClipTracks.Open(far, body)!, body) == null);
        t.Check("sent movement: none of a clip that goes on top of others", BoneMotion.Make(added, ClipTracks.Open(added, body)!, body) == null);
    }

    /// <summary> Bytes changed at random, and bytes that were never anything: refused or read, but nothing else happens, and it does not take long. </summary>
    private static void Damage(T t)
    {
        var body = AnimsClipFiles.Person();
        var random = new Random(9);
        AnimsClipFiles.Kept[] kept = [new(2, 2, 2, true, 1, true), new(1, 2, 0, false, 2, false)];
        var spline = AnimsClipFiles.Spline(Body, 40, 31, 3, kept, (i, s) => Dance(body, Body[i], s)).Recipe;
        byte[][] files = [AnimsClipFiles.Pap(AnimsClipFiles.Havok(5, spline), ("x", 0, 0)), AnimsClipFiles.Pap(AnimsClipFiles.Havok(3, AnimsClipFiles.Interleaved(Body[..20], 0.3f, (i, s) => Dance(body, Body[i], s)), spline), ("x", 0, 0), ("y", 1, 0))];
        var (read, refused, other) = (0, 0, new HashSet<string>());
        for (var n = 0; n < 4000; n++)
        {
            var bytes = (byte[])files[n % 2].Clone();
            // Half of them in the part that says what the rest is, where it hurts most.
            var most = n % 4 < 2 ? 4000 : bytes.Length;
            for (var k = random.Next(1, 5); k > 0; k--)
                bytes[random.Next(26, most)] = (byte)random.Next(256);
            Try(() =>
            {
                var file = ClipFile.Read(bytes);
                Odd(file);
                foreach (var clip in file.Clips)
                    if (ClipTracks.Open(clip, body) is { } tracks)
                    {
                        PreviewClip.Make(clip, tracks, body)?.Write();
                        if (n % 20 < 2)
                            BoneMotion.Make(clip, tracks, body)?.Write();
                    }
            });
        }

        t.Check($"damaged files: of 4000 {refused} are refused and {read} still read, and nothing worse happens{(other.Count > 0 ? ": " + string.Join("; ", other.Take(4)) : "")}", other.Count == 0 && refused > 500);

        var (clip2, tracks2) = Danced(body, 2f, 1f);
        var (sent, shown) = (BoneMotion.Make(clip2, tracks2, body)!.Write(), PreviewClip.Make(clip2, tracks2, body)!.Write());
        (read, refused) = (0, 0);
        var turns = new BoneTurn[BoneMotion.Known.Length];
        var joints = new Vector3[PreviewClip.Joints];
        var finite = true;
        for (var n = 0; n < 6000; n++)
        {
            var whole = n % 2 == 0 ? sent : shown;
            var bytes = n % 3 == 0 ? new byte[random.Next(0, 400)] : (byte[])whole.Clone();
            if (n % 3 == 0)
            {
                random.NextBytes(bytes);
                if (bytes.Length > 0 && n % 2 == 0)
                    bytes[0] = (byte)(bytes[0] & 0x0F | 0x10);
            }
            else
            {
                for (var k = random.Next(1, 6); k > 0; k--)
                    bytes[random.Next(0, n % 5 == 0 ? 12 : bytes.Length)] = (byte)random.Next(256);
            }

            Try(() =>
            {
                if (n % 2 == 0)
                {
                    var motion = BoneMotion.Read(bytes);
                    motion.Sample(0.7f, turns);
                    for (var i = 0; i < motion.Count; i++)
                        finite &= float.IsFinite(turns[i].Move.Length()) && MathF.Abs(turns[i].Turn.Length() - 1f) < 1e-3f;
                }
                else
                {
                    PreviewClip.Read(bytes).At(0.7f, joints);
                    finite &= joints.All(j => j.Length() < 200f);
                }
            });
        }

        t.Check($"damaged messages and previews: of 6000 {refused} are refused, {read} still read, and what is read is a movement{(other.Count > 0 ? ": " + string.Join("; ", other.Take(4)) : "")}", other.Count == 0 && finite && refused > 500);

        void Try(Action what)
        {
            try
            {
                what();
                read++;
            }
            catch (InvalidDataException)
            {
                refused++;
            }
            catch (Exception e)
            {
                other.Add($"{e.GetType().Name} {e.StackTrace?.Split('\n')[0].Trim()}");
            }
        }
    }

    // ---- the game's own ----

    private static ClipFile? Own(int model, string name) =>
        GameInstall.Read($"chara/human/c{model:D4}/animation/a0001/bt_common/{name}.pap") is { } bytes ? ClipFile.Read(bytes) : null;

    private static void Game(T t)
    {
        foreach (var model in new[] { 101, 201, 801, 1101 })
        {
            if (AnimsClipWord.Body(model) is not { } body || Own(model, "resident/idle") is not { } idle)
                continue;

            var clip = idle.Clips.First(c => !c.Additive);
            var pose = new ClipPose(clip, ClipTracks.Open(clip, body)!, body, default);
            var (low, high, sway) = (9f, -9f, 0f);
            Vector3? first = null;
            for (var k = 0; k <= 40; k++)
            {
                pose.Move(clip.Duration * k / 40f);
                foreach (var toe in new[] { "j_asi_e_l", "j_asi_e_r" })
                    (low, high) = (MathF.Min(low, pose.Place(body.IndexOf(toe)).Y), MathF.Max(high, pose.Place(body.IndexOf(toe)).Y));
                var hips = pose.Place(body.IndexOf("j_kosi"));
                first ??= hips;
                sway = MathF.Max(sway, Vector3.Distance(hips, first.Value));
            }

            var head = pose.Place(body.IndexOf("j_kao"));
            t.Check($"the game's own idle on c{model:D4}: both feet stay on the floor (toes {low * 100:F1} to {high * 100:F1} cm), the head is above them", low > 0f && high < 0.03f && head.Y > 0.7f && MathF.Abs(head.X) < 0.1f && sway < 0.05f);
        }

        var elbows = AnimsClipWord.Body(801);
        var (worstTurn, worstSize, worstWrist, poses) = (0f, 0f, 0f, 0);
        foreach (var name in new[] { "joy", "goodbye_st", "kneel", "hug" })
        {
            if (elbows == null || Own(801, "emote/" + name) is not { } file)
                continue;
            var clip = file.Clips.First(c => !c.Additive && c.Tracks > 50);
            var pose = new ClipPose(clip, ClipTracks.Open(clip, elbows)!, elbows, default);
            for (var k = 0; k < 40; k++)
            {
                pose.Move(clip.Duration * k / 40f);
                foreach (var side in new[] { "_l", "_r" })
                {
                    var real = pose.Local(elbows.IndexOf("n_hhiji" + side));
                    var (turn, size) = ArmHelpers.Elbow(pose.Local(elbows.IndexOf("j_ude_b" + side)).Rotation);
                    worstTurn = MathF.Max(worstTurn, AnimsClipWord.Angle(turn, real.Rotation) * 57.3f);
                    worstSize = MathF.Max(worstSize, (size - new Vector3(real.Scale.X, real.Scale.Y, real.Scale.Z)).Length());
                    var wrist = elbows.IndexOf("n_hte" + side);
                    worstWrist = MathF.Max(worstWrist, AnimsClipWord.Angle(ArmHelpers.Wrist(pose.Local(elbows.IndexOf("j_te" + side)).Rotation, elbows.Rest[wrist].Rotation), pose.Local(wrist).Rotation) * 57.3f);
                    poses++;
                }
            }
        }

        t.Check($"helper bones in the arm follow as the game has them: {poses} poses, elbow within {worstTurn:F1} degrees and {worstSize:F3} in size, wrist within {worstWrist:F1} degrees", poses == 0 || worstTurn < 2f && worstSize < 0.02f && worstWrist < 7f);
    }
}
