using System;
using System.Buffers.Binary;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;
using Entwine.Anims;
using Entwine.Cum;
using Entwine.Deform;
using Entwine.Portraits;

namespace Entwine.Tests;

/// <summary> The pictures with real bodies, as far as that goes without a graphics card: material files, the chart of colours, the piece of a movement that is shown,
/// and a pose against the clip it is of. </summary>
internal static class PortraitTests
{
    public static void Run(T t)
    {
        Materials(t);
        Colours(t);
        Piece(t);
        Poses(t);
        Kept(t);
        Renamed(t);
        Seats(t);
        Two(t);
        Card(t);
    }

    /// <summary> A material file with two textures, one of them with a newer version beside it, a colour table and one constant. </summary>
    private static byte[] Material(string shader, int table, uint says = 0)
    {
        var strings = Encoding.ASCII.GetBytes($"a/one_n.tex\0a/two_id.tex\0{shader}\0");
        var file = new byte[16 + 8 + strings.Length + table + 12 + 8 + 24 + 12];
        void U16(int at, int value) => BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(at), (ushort)value);
        void U32(int at, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(at), value);
        U16(6, table);
        U16(8, strings.Length);
        U16(10, 25);
        file[12] = 2;
        U16(20, 12);
        U16(22, 0x8000);
        strings.CopyTo(file, 24);
        var at = 24 + strings.Length;
        for (var row = 0; table > 0 && row < 32; row++)
            BinaryPrimitives.WriteHalfLittleEndian(file.AsSpan(at + 64 * row + 2), (Half)(row / 32f));
        at += table;
        U32(at + 8, says);
        U16(at, 12);
        U16(at + 4, 1);
        U16(at + 6, 2);
        U32(at + 12, 0x2C2A34DD);
        U16(at + 18, 12);
        U32(at + 20, 0x565F8FD8);
        file[at + 28] = 1;
        U32(at + 32, 0x0C5EC1F1);
        for (var i = 0; i < 3; i++)
            BinaryPrimitives.WriteSingleLittleEndian(file.AsSpan(at + 44 + 4 * i), 1.4f + i);
        return file;
    }

    private static void Materials(T t)
    {
        var made = MaterialFile.Read(Material("character.shpk", 2048));
        t.Check("materials: the textures have their names, the newer of two its dashes", made?.Textures is ["a/one_n.tex", "a/--two_id.tex"]);
        t.Check($"materials: which is which goes by the samplers ({made?.Normal} {made?.Index} {made?.Mask} {made?.Diffuse})", made is { Normal: 0, Index: 1, Mask: -1, Diffuse: -1 });
        t.Check("materials: the constant behind the table is read", made?.Tint == new Vector3(1.4f, 2.4f, 3.4f));
        t.Check("materials: how each is painted", made!.Kind(false) == PaintKind.Gear && MaterialFile.Read(Material("hair.shpk", 0)) is { } hair && hair.Kind(false) == PaintKind.Hair && hair.Kind(true) == PaintKind.Lashes
            && MaterialFile.Read(Material("characterglass.shpk", 0))!.Kind(false) == PaintKind.Hidden);

        // Stockings say that they are seen through; what hair and glasses say of it changes nothing.
        t.Check("materials: clothes that let see through them are painted as such, and nothing else is", MaterialFile.Read(Material("character.shpk", 2048, 0x1D))!.Kind(false) == PaintKind.Sheer
            && MaterialFile.Read(Material("character.shpk", 2048, 0x0D))!.Kind(false) == PaintKind.Gear && MaterialFile.Read(Material("characterlegacy.shpk", 2048, 0x10))!.Kind(false) == PaintKind.Sheer
            && MaterialFile.Read(Material("hair.shpk", 0, 0x1D))!.Kind(false) == PaintKind.Hair && MaterialFile.Read(Material("characterglass.shpk", 0, 0x1D))!.Kind(false) == PaintKind.Hidden);

        // A file that is cut short anywhere is no file, and nothing worse.
        var (whole, threw) = (Material("skin.shpk", 2048), 0);
        for (var length = 0; length < whole.Length; length++)
        {
            try
            {
                MaterialFile.Read(whole[..length]);
            }
            catch (Exception)
            {
                threw++;
            }
        }

        t.Check($"materials: cut short anywhere nothing is thrown ({threw} of {whole.Length})", threw == 0);
    }

    private static void Colours(T t)
    {
        var chart = new byte[4 * 256 * 200];
        void Put(int at, byte red) => chart[4 * at] = red;
        Put((( 8 * 2 + 1) * 5 + 3) * 256 + 185, 255);
        Put(((8 * 2 + 1) * 5 + 4) * 256 + 87, 128);
        Put(256 + 109, 51);
        Put(106, 102);
        var picked = new byte[26];
        (picked[1], picked[4], picked[8], picked[9], picked[10], picked[11]) = (1, 8, 185, 106, 87, 109);
        var plain = ColourChart.Of(picked, chart);
        picked[7] = 0x80;
        var streaked = ColourChart.Of(picked, chart);
        static bool Near(float a, float b) => MathF.Abs(a - b) < 0.01f;
        t.Check($"colours: each out of its own chart, as light ({plain.Skin.X:F2} {plain.Hair.X:F2} {plain.Iris.X:F2})", Near(plain.Skin.X, 1f) && Near(plain.Hair.X, 0.25f) && Near(plain.Iris.X, 0.16f));
        t.Check("colours: streaks only with the switch for them", plain.Strands == plain.Hair && Near(streaked.Strands.X, 0.04f));
        t.Check("colours: without the chart everything is grey", ColourChart.Of(picked, []) is var none && none.Skin == none.Hair && none.Skin.X > 0.1f);
    }

    /// <summary> One bone that goes along at a steady pace, so where it is tells the moment. </summary>
    private sealed class Goes(float seconds) : IClipTracks
    {
        public int Tracks => 1;
        public int Frames => 100;
        public float Duration => seconds;
        public void Sample(float time, ReadOnlySpan<bool> wanted, Span<QsTransform> into) => into[0] = new QsTransform(new Vector4(Math.Clamp(time, 0f, seconds), 0f, 0f, 0f), Quaternion.Identity, Vector4.One);
        public void Check()
        {
        }
    }

    private static void Piece(T t)
    {
        var tracks = new Goes(20f);
        var piece = new PreviewTracks(new Clip { Animation = null!, File = null!, Duration = 20f, Tracks = 1, Bones = [0] }, tracks);
        float At(float time)
        {
            Span<QsTransform> into = stackalloc QsTransform[1];
            piece.Sample(time, [], into);
            return into[0].Translation.X;
        }

        var (start, length) = PreviewClip.Window(20f);
        t.Check($"the piece: the same one as the figures of bones show ({piece.Duration} s from {At(0f)})", piece.Duration == length && At(0f) == start && MathF.Abs(At(2f) - start - 2f) < 1e-4f);
        t.Check($"the piece: its end goes over into its beginning ({At(length):F3})", MathF.Abs(At(length) - start) < 1e-3f);
        var (most, before) = (0f, At(0f));
        for (var k = 1; k <= 600; k++)
        {
            var now = At(length * k / 600f);
            (most, before) = (MathF.Max(most, MathF.Abs(now - before)), now);
        }

        t.Check($"the piece: nothing leaps on the way ({most:F2})", most < 0.3f);

        // One that goes in a circle is at its beginning again by itself: it is shown as it is, and the one beside it that is not goes over as before.
        var round = new Rounds();
        var loop = new PreviewTracks(new Clip { Animation = null!, File = null!, Duration = 1f, Tracks = 2, Bones = [0, 1] }, round);
        var (off, ends) = (0f, 0f);
        Span<QsTransform> shown = stackalloc QsTransform[2], real = stackalloc QsTransform[2];
        for (var k = 0; k <= 20; k++)
        {
            loop.Sample(k / 20f, [], shown);
            round.Sample(k / 20f, [], real);
            off = MathF.Max(off, (shown[0].Translation - real[0].Translation).AsVector3().Length());
            ends = shown[1].Translation.X;
        }

        t.Check($"the piece: what comes back to its beginning by itself is not pulled there ({off * 100f:F1} cm), and what does not is ({ends:F3})", off < 0.001f && ends < 0.001f);
    }

    /// <summary> A bone that goes in a circle once a second, with rubbish in the fourth numbers as some tools leave it, and one that goes along and does not come back. </summary>
    private sealed class Rounds : IClipTracks
    {
        public int Tracks => 2;
        public int Frames => 31;
        public float Duration => 1f;
        public void Sample(float time, ReadOnlySpan<bool> wanted, Span<QsTransform> into)
        {
            var (sin, cos) = MathF.SinCos(MathF.Tau * time);
            into[0] = new QsTransform(new Vector4(cos, sin, 0f, time), Quaternion.Identity, new Vector4(1f, 1f, 1f, float.NaN));
            into[1] = new QsTransform(new Vector4(time, 0f, 0f, 0f), Quaternion.Identity, Vector4.One);
        }

        public void Check()
        {
        }
    }

    /// <summary> On the very body it was made on, somebody in a picture is where the movement itself has them. </summary>
    private static void Poses(T t)
    {
        var body = AnimsClipFiles.Person(0, 801);
        var tile = OwnAnims.Tiles.First(one => one.Name == "Slow dance");
        var motion = OwnAnims.Make("Slow dance", 0, body, body)!;
        var packed = BoneMotion.Show(motion.Clip, motion, body, tile.Adult)!;
        var pose = new BodyPose(FittedMotion.For([new AnimRole(packed, body, body)])![0], body, 1f);
        var real = new ClipPose(motion.Clip, motion, body, default);
        var far = 0f;
        foreach (var time in new[] { 0.1f, 0.9f, 1.7f })
        {
            pose.Move(time);
            real.Move(time);
            foreach (var bone in new[] { "j_kosi", "j_kao", "j_te_l", "j_te_r", "j_asi_d_l", "j_asi_d_r" })
                far = MathF.Max(far, Vector3.Distance(pose.Place(bone)!.Value, real.Place(body.IndexOf(bone))));
        }

        t.Check($"poses: the same as the movement itself ({far * 1000f:F1} mm at the most)", far < 0.006f);
        var sent = false;
        try
        {
            packed.Write();
            sent = true;
        }
        catch (InvalidOperationException)
        {
            // What is made for a picture is not packed.
        }

        t.Check("poses: a movement for a picture cannot be sent", !sent);
        pose.Move(0.3f);
        var hand = pose.Place("j_te_l")!.Value;
        pose.Move(0.3f + 5f * pose.Seconds);
        t.Check("poses: it goes round for ever", Vector3.Distance(hand, pose.Place("j_te_l")!.Value) < 0.001f);

        // At rest a corner stays where it is, and twice as large it is twice as far.
        var shape = new BodyShape { Bones = ["j_te_l", "nobody_has_this", "on_the_hand"], OnHead = [false, true, false], Above = [[], [], ["nor_this", "j_te_r", "j_ude_b_r"]] };
        var bound = pose.Bind(shape);
        t.Check("poses: a bone the body does not have goes with the nearest above it, or else with the head",
            bound[0] == body.IndexOf("j_te_l") && bound[1] == body.IndexOf("j_kao") && bound[2] == body.IndexOf("j_te_r"));
        var (rows, twice) = (new Vector4[9], new Vector4[9]);
        pose.Rows(bound, rows);
        var large = new BodyPose(FittedMotion.For([new AnimRole(packed, body, body)])![0], body, 2f);
        large.Move(0.3f);
        large.Rows(large.Bind(shape), twice);
        t.Check("poses: twice as large is twice as far", Enumerable.Range(0, 9).All(i => Vector4.Distance(rows[i] * 2f, twice[i]) < 0.01f));
    }

    /// <summary> A look on the disk comes back as it was, one that is cut short is none, and a damaged one throws nothing. </summary>
    private static void Kept(T t)
    {
        var body = AnimsClipFiles.Person(0, 801);
        var large = new byte[4 * 64 * 32];
        for (var i = 0; i < large.Length; i++)
            large[i] = (byte)(i / 4 % 64 < 32 ? 200 : 100);
        var small = new KeptPicture(28, 64, 32, [large]).Smaller(16);
        t.Check($"kept looks: a large texture becomes a small one with all its halves ({small.Wide} by {small.High}, {small.Sizes.Length} sizes)",
            small is { Wide: 16, High: 8, Sizes.Length: 5 } && small.Sizes[0].Length == 4 * 16 * 8 && small.Sizes[0][0] == 200 && small.Sizes[0][4 * 15] == 100 && small.Sizes[4].Length == 4 && small.Sizes[4][0] == 150);

        var look = new LookFile
        {
            Of = 77, Body = new AnimBody(body, 0.97f, true) { Build = new BodyBuild([Vector3.One, new(1.2f)], [default, Vector3.UnitX]) }, Colours = new BodyColours(Vector3.One, Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ),
            Shape = new BodyShape
            {
                Corners = [new() { At = Vector3.One, Share0 = 255 }, new() { Uv = Vector2.One, Bone0 = 1, Share0 = 255 }, new() { Facing = Vector3.UnitY, Share0 = 255 }], Order = [0, 1, 2],
                Parts = [new(0, 3, 4, 1, "a")], Bones = ["j_te_l", "ponytail"], OnHead = [false, true], Above = [[], ["j_kao"]],
            },
            Paints = [new KeptPaint(PaintKind.Hair, new(1.4f), true, 32, [0, -1, 0, -1, -1])], Pictures = [small],
        };
        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"entwine-look-{Environment.ProcessId}.ewl");
        try
        {
            look.Write(path);
            var back = LookFile.Read(path);
            t.Check("kept looks: it comes back with its body, its shape and its colours", back is { Of: 77, Body.Size: 0.97f } && back.Body.Bones.Print == body.Print && back.Body.Build!.Sizes[1] == new Vector3(1.2f)
                && back.Colours == look.Colours && back.Shape.Corners.SequenceEqual(look.Shape.Corners) && back.Shape.Order.SequenceEqual(look.Shape.Order) && back.Shape.Above[1][0] == "j_kao" && back.Shape.OnHead[1]);
            t.Check("kept looks: and with what it is painted", back!.Paints[0] is { Kind: PaintKind.Hair, Shaded: true, TableRows: 32, Pictures: [0, -1, 0, -1, -1] } && back.Pictures[0].Sizes[0].SequenceEqual(small.Sizes[0]));
            t.Check("kept looks: which one a file has is told without reading it", LookFile.OfFile(path) == 77 && LookFile.OfFile(path + "x") == 0);

            var whole = System.IO.File.ReadAllBytes(path);

            // A list that says it has no numbers, and a name that says it has no end: with each the file is none.
            var plain = new System.IO.MemoryStream();
            using (var unpacked = new System.IO.Compression.DeflateStream(new System.IO.MemoryStream(whole, 16, whole.Length - 16), System.IO.Compression.CompressionMode.Decompress))
                unpacked.CopyTo(plain);
            var run = plain.ToArray().AsSpan().IndexOf((ReadOnlySpan<byte>)[1, 0, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, 3, 0, 0, 0]);
            var (emptyRun, endlessName) = (With(run + 4, [0]), With(12, [255, 255, 255, 255, 255]));
            t.Check("kept looks: a list without its numbers and a name without an end are no look, and nothing is thrown", run > 0 && emptyRun && endlessName);

            bool With(int at, byte[] instead)
            {
                var bytes = plain.ToArray();
                instead.CopyTo(bytes, at);
                using (var file = System.IO.File.Create(path))
                {
                    file.Write(whole.AsSpan(0, 16));
                    using var packed = new System.IO.Compression.DeflateStream(file, System.IO.Compression.CompressionLevel.Fastest);
                    packed.Write(bytes);
                }

                try
                {
                    return LookFile.Read(path) == null;
                }
                catch (Exception)
                {
                    return false;
                }
            }

            var (random, threw, halves) = (new Random(3), 0, 0);
            for (var i = 0; i < 300; i++)
            {
                var broken = (byte[])whole.Clone();
                if (i % 2 == 0)
                    broken = broken[..random.Next(broken.Length * 3 / 4)];
                else
                    broken[random.Next(16, broken.Length)] ^= (byte)random.Next(1, 256);
                System.IO.File.WriteAllBytes(path, broken);
                try
                {
                    if (LookFile.Read(path) != null && i % 2 == 0)
                        halves++;
                }
                catch (Exception)
                {
                    threw++;
                }
            }

            t.Check($"kept looks: one that is cut short is none ({halves} came back), and a changed one does nothing worse ({threw} of 300 threw)", halves == 0 && threw == 0);
        }
        finally
        {
            System.IO.File.Delete(path);
        }
    }

    /// <summary> What makes a look another one, so that it is written again; and a file goes along with a new name, and goes with its companion. </summary>
    private static void Renamed(T t)
    {
        var (body, other) = (AnimsClipFiles.Person(0, 801), AnimsClipFiles.Person(0, 101));
        var shape = new BodyShape { Order = [0, 1, 2] };
        AnimBody Made(float size, float chest, float shift) => new(body, size, true) { Build = new BodyBuild([Vector3.One, new(chest)], [default, new(0f, shift, 0f)]) };
        ulong Sum(in AnimBody who, float skin = 0.5f) => LookFile.Sum(who, shape, new BodyColours(new(skin), default, default, default), [new KeptPicture(28, 1, 1, [[1, 2, 3, 4]])]);
        var usual = Sum(Made(1f, 1f, 0f));
        t.Check("kept looks: the same body measured again is no other look", usual == Sum(Made(1.002f, 1.004f, 0.0004f)) && usual != 0);
        t.Check("kept looks: another height, other proportions and other bones are", new[] { Made(1.05f, 1f, 0f), Made(1f, 1.1f, 0f), Made(1f, 1f, 0.01f), Made(1f, 1f, 0f) with { Bones = other }, Made(1f, 1f, 0f) with { Build = null } }
            .All(one => Sum(one) != usual) && Sum(Made(1f, 1f, 0f), 0.6f) != usual);

        var folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"entwine-looks-{Environment.ProcessId}");
        System.IO.Directory.CreateDirectory(folder);
        try
        {
            string Of(string name) => LookFile.PathOf(folder, name);
            string Holds(string name) => System.IO.File.Exists(Of(name)) ? System.IO.File.ReadAllText(Of(name)) : "nothing";
            foreach (var name in new[] { "Old", "New", "Gone" })
                System.IO.File.WriteAllText(Of(name), name);
            LookFile.Forget(folder, "Old", "New");
            t.Check("kept looks: with a new name it goes along, over what was there", Holds("Old") == "nothing" && Holds("New") == "Old");
            LookFile.Forget(folder, "Never kept", "New");
            LookFile.Forget(folder, "Gone", null);
            LookFile.Forget(folder, "Gone", null);
            t.Check("kept looks: nobody gets the look of somebody who had their name, and a deleted one is gone", Holds("New") == "nothing" && Holds("Gone") == "nothing");
        }
        finally
        {
            System.IO.Directory.Delete(folder, true);
        }
    }

    /// <summary> What only the game's graphics card can run, as far as its source tells. </summary>
    private static void Card(T t)
    {
        var painter = Source("Portraits/BodyPainter.cs");

        // A bare address of a field is wrong once the memory is tidied. So it is given of locals only, or while the whole painter is held in its place.
        var (held, end) = (Regex.Match(painter, @"fixed \(ID3D11Device\*\* into = device\)\s*\{[^~]*?States\(\);\s*\}").Index, painter.IndexOf("private static BodyShape Disc()", StringComparison.Ordinal));
        var bare = Regex.Matches(painter, @"([\w.]+)\.GetAddressOf\(\)").Where(use => !Regex.IsMatch(painter, $@"ComPtr<\w+> {Regex.Escape(use.Groups[1].Value)} = default;")
            && !(use.Index > held && use.Index < end && !use.Groups[1].Value.Contains('.'))).Select(use => use.Groups[1].Value).ToArray();
        t.Check($"the painter: the graphics card writes into no field that may be moved meanwhile ({string.Join(", ", bare)})", held > 0 && end > held && bare.Length == 0);

        // A build without one of the shaders has to stop: at run time everybody would only be bones.
        var (project, shaders) = (Resource("Entwine.csproj"), Regex.Matches(painter, @"shader\(""([\w-]+)""\)").Select(use => use.Groups[1].Value).Distinct().ToArray());
        t.Check($"the painter: the project names each of its {shaders.Length} shaders", shaders.Length == 4 && shaders.All(name => project.Contains($@"Portraits\Shaders\{name}.cso", StringComparison.Ordinal)));
        t.Check("the two: their picture is let go of also when real bodies are switched off", Source("Windows/PairPicture.cs") is var two && !two.Contains("real?.Pictures.Drop", StringComparison.Ordinal) && two.Contains("painter?.Drop(themselves)", StringComparison.Ordinal));
        t.Check("the pictures: those the windows hold are let go of with everything else", Regex.IsMatch(Source("Portraits/BodyPictures.cs"), @"public void Dispose\(\)[\s\S]*foreach \(var picture in held\)\s+picture\.Dispose\(\);"));
    }

    private static string Source(string file) => Resource("source/" + file.Replace('/', System.IO.Path.DirectorySeparatorChar)) is { Length: > 0 } text ? text : Resource("source/" + file);

    private static string Resource(string name)
    {
        using var stream = typeof(PortraitTests).Assembly.GetManifestResourceStream(name);
        return stream != null ? new System.IO.StreamReader(stream).ReadToEnd() : string.Empty;
    }

    /// <summary> Somebody on a chair: the seat is under their thighs and ends behind their knees, also with both legs to one side, and who stands has none. </summary>
    private static void Seats(T t)
    {
        static Vector3[] Sits(Vector3 knee, Vector3 foot, float hips = 0.60f)
        {
            var joints = new Vector3[PreviewClip.Joints];
            void Put(FigureJoint joint, float x, float y, float z) => joints[(int)joint] = new Vector3(x, y, z);
            Put(FigureJoint.Hips, 0f, hips, 0f);
            Put(FigureJoint.Waist, 0f, hips + 0.15f, 0f);
            Put(FigureJoint.Chest, 0f, hips + 0.35f, 0f);
            Put(FigureJoint.Head, 0f, hips + 0.6f, 0f);
            foreach (var (side, root) in new[] { (1f, FigureJoint.HipL), (-1f, FigureJoint.HipR) })
            {
                Put(root, 0.09f * side, hips - 0.02f, 0.02f);
                Put(root + 1, 0.10f * side + knee.X, knee.Y, knee.Z);
                Put(root + 2, 0.10f * side + foot.X, foot.Y, foot.Z);
                Put(root + 3, 0.10f * side + foot.X, foot.Y - 0.07f, foot.Z + 0.12f);
            }

            return joints;
        }

        var ahead = BodySeat.For([Sits(new(0f, 0.57f, 0.45f), new(0f, 0.16f, 0.47f))], [1f]);
        t.Check($"seats: under the thighs, and it ends behind the knees ({ahead})", ahead is var (from, to, floor) && to.Y is > 0.44f and < 0.53f && to.Z is > 0.2f and < 0.40f && from.Z < -0.04f && from.X < -0.1f && to.X > 0.1f
            && floor is > 0.04f and < 0.08f);
        var aside = BodySeat.For([Sits(new(0.45f, 0.57f, 0f), new(0.47f, 0.16f, 0f))], [1f]);
        t.Check($"seats: with both legs to one side it ends before those ({aside})", aside is var (low, high, _) && high.X is > 0.1f and < 0.32f && low.X < -0.1f);
        t.Check("seats: one who stands or sits on the floor has none", BodySeat.For([Sits(new(0f, 0.2f, 0.4f), new(0f, 0.08f, 0.1f), 0.2f)], [1f]) == null);
        var up = BodySeat.For([Sits(new(0f, 0.57f, 0.45f), new(0f, 0.56f, 0.85f))], [1f]);
        t.Check($"seats: legs that lie on it have it go on under them ({up})", up is var (_, end, ground) && end.Z > 0.8f && ground == 0f);
    }

    /// <summary> The two of the Pairs page: hand in hand their hands meet, also of a tall and a small one, and who is not near is a figure of bones. </summary>
    private static void Two(T t)
    {
        var (small, tall) = (AnimsClipFiles.Person(0, 801), AnimsClipFiles.Person(0, 101));
        var joints = new Vector3[2 * PreviewClip.Joints];
        joints[(int)FigureJoint.Hips] = new Vector3(-0.43f, 0.98f, 0f);
        joints[PreviewClip.Joints + (int)FigureJoint.Hips] = new Vector3(0.43f, 0.98f, 0f);
        joints[(int)FigureJoint.HandL] = joints[PreviewClip.Joints + (int)FigureJoint.HandR] = new Vector3(0f, 0.95f, 0.05f);
        var apart = 0f;
        foreach (var size in new[] { 0.9f, 1f, 1.15f })
        {
            var two = PairSitting.Of(null, "A", new AnimBody(small, 1f, true), "B", new AnimBody(tall, size, true))!;
            two.Stand(joints, (0.32f, -0.32f), (1f, 1f), 1.0);
            apart = MathF.Max(apart, Vector3.Distance(two.People[0].Place("j_te_l")!.Value, two.People[1].Place("j_te_r")!.Value));
        }

        t.Check($"the two: hand in hand their wrists are near each other, whoever is taller ({apart * 100f:F1} cm)", apart < 0.13f);
        var mine = new AnimBody(small, 1f, true);
        var first = PairSitting.Of(null, "A", mine, "B", null)!;
        t.Check("the two: who is not near is nobody, as large as the user", first.Names is ["A", ""] && first.People.Length == 2);
        t.Check("the two: they stay the same while nothing changes, and not when the other one comes", ReferenceEquals(first, PairSitting.Of(first, "A", mine, "B", null))
            && PairSitting.Of(first, "A", mine, "B", new AnimBody(tall, 1f, true)) is { Names: ["A", "B"] });
        first.Stand(joints, (0.5f, -0.5f), (0f, 0f), 1.0);
        var feet = MathF.Min(first.People[0].Place("j_asi_d_l")!.Value.Y, first.People[1].Place("j_asi_d_l")!.Value.Y);
        t.Check($"the two: they stand on the floor, each on their own side ({feet:F2})", feet is > 0f and < 0.15f && first.People[0].Place("j_kosi")!.Value.X < -0.3f && first.People[1].Place("j_kosi")!.Value.X > 0.3f);
        PairSitting Large(float size)
        {
            var two = PairSitting.Of(null, "A", mine, "B", new AnimBody(tall, size, true))!;
            two.Stand(joints, (0f, 0f), (0f, 0f), 1.0);
            return two;
        }

        var (usual, giant) = (Large(1f), Large(1.6f));
        t.Check($"the two: who is larger is so, and for somebody very tall both are drawn smaller ({usual.Crown.Y:F2} m, {giant.Crown.Y:F2} m, {giant.Smaller:F2})",
            giant.Crown.Y > usual.Crown.Y * 1.4f && giant.Smaller < 0.95f && giant.Crown.X > 0.2f);

        // A face alone: the head is in the middle of its ring, whoever it is, and how large they are is no matter.
        foreach (var (name, body) in new[] { ("small", new AnimBody(small, 1f, true)), ("tall", new AnimBody(tall, 1.15f, true)) })
        {
            var face = FaceSitting.Of(null, name, body)!;
            var eye = face.Camera(new Vector2(60f));
            Vector2 Seen(string bone)
            {
                var way = face.People[0].Place(bone)!.Value - (eye.LooksAt + eye.Back * eye.Far);
                return eye.Middle + new Vector2(Vector3.Dot(way, eye.Right), -Vector3.Dot(way, eye.Up)) * (eye.Focal / -Vector3.Dot(way, eye.Back));
            }

            var (neck, head) = (Seen("j_kubi"), Seen("j_kao"));
            t.Check($"a face: the head stands in the middle of its ring ({name}: {head}, neck {neck})", head.X is > 20f and < 40f && head.Y is > 14f and < 32f && neck.Y is > 30f and < 50f);
            t.Check($"a face: it stays the same while nothing changes ({name})", ReferenceEquals(face, FaceSitting.Of(face, name, body)) && !ReferenceEquals(face, FaceSitting.Of(face, name, body with { Size = 1.4f })));
        }
    }
}
