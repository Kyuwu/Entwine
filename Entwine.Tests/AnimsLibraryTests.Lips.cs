using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using Entwine.Anims;
using Entwine.Cum;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> Faces a mod brings itself and lips that move to a song: out of the files as mods have them, and laid on a face bone by bone. </summary>
internal static partial class AnimsLibraryTests
{
    private const string SongLips = "cfxl_song", OwnFace = "cfxf_own";

    /// <summary> A timeline that names a file of faces (none when empty) and asks for some: when, for how many thirtieths (-1 to the end), and from which thirtieth of its own. </summary>
    private static byte[] Asking(string library, params (short At, int Lasts, string Name, float Start)[] faces)
    {
        const int size = 40;
        var (head, text) = (28 + (library.Length > 0 ? 12 : 0), new List<byte>());
        var words = head + faces.Length * size;
        var bytes = new byte[words];
        void Int(int at, int value) => BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(at), value);
        int Word(string word, int part)
        {
            var at = words + text.Count - part - 8;
            text.AddRange(Encoding.ASCII.GetBytes(word + "\0"));
            return at;
        }

        "TMLB"u8.CopyTo(bytes);
        Int(8, faces.Length + 2);
        "TMDH"u8.CopyTo(bytes.AsSpan(12));
        Int(16, 16);
        if (library.Length > 0)
        {
            "TMPP"u8.CopyTo(bytes.AsSpan(28));
            Int(32, 12);
            Int(36, Word(library, 28));
        }

        for (var i = 0; i < faces.Length; i++)
        {
            var at = head + i * size;
            "C010"u8.CopyTo(bytes.AsSpan(at));
            Int(at + 4, size);
            BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(at + 10), faces[i].At);
            Int(at + 12, faces[i].Lasts);
            BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(at + 24), faces[i].Start);
            Int(at + 32, Word(faces[i].Name, at));
        }

        byte[] all = [.. bytes, .. text];
        BinaryPrimitives.WriteInt32LittleEndian(all.AsSpan(4), all.Length);
        return all;
    }

    /// <summary> The same animation file with another timeline behind it. </summary>
    private static byte[] With(byte[] pap, byte[] timeline) => [.. pap.AsSpan(0, BinaryPrimitives.ReadInt32LittleEndian(pap.AsSpan(22))), .. timeline];

    private static Quaternion Turned(float degrees) => Quaternion.CreateFromAxisAngle(Vector3.UnitX, degrees * MathF.PI / 180f);

    /// <summary> How far the mouth of the song is open, in degrees: once a second. </summary>
    private static float Sings(float time) => 10f * (1f - MathF.Cos(MathF.Tau * time));

    /// <summary> A file with two movements for this face: lips that go on top of it, kept as the game keeps its own, and a whole face that has the jaw 8 degrees open and the cheek 4 mm up. </summary>
    private static byte[] FaceFile(ClipBody face)
    {
        var (jaw, cheek) = (face.IndexOf("j_f_ago"), face.IndexOf("j_f_hoho_l"));
        var home = V(face.Rest[jaw]);
        var lips = AnimsClipFiles.Interleaved([jaw], 4f, (_, time) => AnimsClipFiles.At(home - Vector3.Transform(home, Turned(Sings(time))), Turned(Sings(time))));
        lips.Blend = 1;
        var whole = AnimsClipFiles.Interleaved([0, jaw, cheek], 1f, (track, _) => track switch
        {
            0 => AnimsClipFiles.At(new Vector3(5f, 5f, 5f), Turned(90f)),
            1 => face.Rest[jaw] with { Rotation = Turned(8f) * face.Rest[jaw].Rotation },
            _ => AnimsClipFiles.At(V(face.Rest[cheek]) + new Vector3(0f, 0.004f, 0f), face.Rest[cheek].Rotation),
        });
        return AnimsClipFiles.Pap(AnimsClipFiles.Havok(5, lips, whole).Write(), 101, 0, (SongLips, 0, 1), (OwnFace, 1, 1));
    }

    private static Vector3 V(in QsTransform t) => new(t.Translation.X, t.Translation.Y, t.Translation.Z);

    internal static void RunLips(T t)
    {
        // What a file asks for.
        var asks = Asking("My_Song", (0, -1, SongLips, 0f), (30, 60, OwnFace, 15f), (15, 30, "cfxf_smile", 0f), (0, 30, "cbem_dance16_2lp", 0f), (5, 0, "cfxf_bad", 0f));
        var ask = ClipFaces.Ask(asks, .., 0, 4f);
        t.Check($"lips: what an animation asks of a face, with its file and by its own names ({ask?.Library}: {string.Join(", ", ask?.Plays ?? [])})",
            ask is { Library: "my_song" } && ask.Plays.SequenceEqual([new FacePlay(0f, 4f + 1f / 30f, 0f, SongLips), new FacePlay(0.5f, 1.5f, 0f, "cfxf_smile"), new FacePlay(1f, 3f, 0.5f, OwnFace)]) && ask.Plays[0].Lips && !ask.Plays[1].Lips);
        t.Check("faces: one without an end of its own stays until the movement is over", ClipFaces.Read(Asking("", (30, -1, "cfxf_fear", 0f)), .., 0, 4f) is [{ At: 1f, Name: "fear" } one] && MathF.Abs(one.Until - 4f - 1f / 30f) < 1e-4f);
        t.Check("faces: and none goes on after that", ClipFaces.Read(Asking("", (30, 1410065407, "cfxf_fear", 0f)), .., 0, 4f) is [var longer] && MathF.Abs(longer.Until - 4f - 1f / 30f) < 1e-4f && ClipFaces.Read(Asking("", (150, -1, "cfxf_fear", 0f)), .., 0, 4f).Count == 0);
        string At(float ends, int lasts, float time) => ClipFaces.At(ClipFaces.Read(Asking("", (0, lasts, "cfxf_fear", 0f)), .., 0, ends), time);
        t.Check("faces: it is still there in the very last moment, where somebody waits, and in a pose of one frame", At(4f, -1, 4f) == "fear" && At(4f, 600, 4f) == "fear" && At(0f, -1, 0f) == "fear" && At(0f, 600, 0f) == "fear" && At(4f, 30, 4f) == "");
        t.Check("lips: a file by a path that leads elsewhere is none", ClipFaces.Ask(Asking("../../secret", (0, 30, SongLips, 0f)), .., 0)?.Library == "" && ClipFaces.Ask(Asking("x", (0, 30, "cbem_x", 0f)), .., 0) == null);
        t.Check("lips: the folder of a face is in the name of its skeleton", AnimLibrary.FaceRigOf("chara/human/c0801/skeleton/face/f0002/skl_c0801f0002.sklb") == (801, 2) && AnimLibrary.FaceRigOf("E:/mods/common/3/face.sklb") == default && AnimLibrary.FaceRigOf("skl_c0801b0001.sklb") == default);
        t.Check("lips: and the game looks for its files there", AnimLibrary.PathOf("smile", 801, 2) == "chara/human/c0801/animation/f0002/nonresident/smile.pap" && AnimLibrary.PathOf("resident/face", 101, 3) == "chara/human/c0101/animation/f0003/resident/face.pap");

        using var fake = FakeCharacter.WithSockets(Vector3.Zero, 0f);
        var editor = new PoseEditor(0, 1);
        ClipBody bones;
        unsafe
        {
            editor.Begin(fake.Skel);
            bones = AnimPose.FaceOf(editor)!.Value.Bones;
            editor.End();
        }

        // Broken files: nothing is thrown, and every number that comes out is one.
        var (good, random, threw) = (FaceFile(bones), new Random(7), 0);
        var plays = new FaceAsk("x", [new FacePlay(0f, 4f, 0f, SongLips), new FacePlay(0f, 4f, 0f, OwnFace)]);
        for (var i = 0; i < 3000; i++)
        {
            var broken = (byte[])good.Clone();
            for (var k = random.Next(1, 5); k > 0; k--)
                broken[random.Next(broken.Length)] = (byte)random.Next(256);
            try
            {
                foreach (var piece in FaceMotion.Read(plays, bones, [(broken, true)])?.Pieces ?? [])
                {
                    var into = new FaceChange[piece.Bones.Length];
                    piece.Sample(0.3f, into);
                }
            }
            catch (Exception)
            {
                threw++;
            }
        }

        t.Check($"lips: 3,000 broken files throw nothing ({threw})", threw == 0);

        InFolder((mods, kept) =>
        {
            var timeline = Asking("my_song", (0, -1, SongLips, 0f), (60, 60, OwnFace, 0f));
            Whole(mods, "song", "Lamp", ("chara/human/c0101/animation/a0001/bt_common/emote/loop_emot19_loop", With(Song(4f, 0.3f), timeline)), ("chara/human/c0101/animation/f0002/nonresident/my_song", good));
            using var library = Open(mods, kept);
            var tile = library.Tiles.Single();
            FittedMotion? Cast(FaceBody? face) => AnimCast.Open(library, tile, [new AnimBody(Body, 1f, true) { Face = face }], [0], m => m == 101 ? Body : null, out _) is [var one] ? one : null;
            var made = Cast(new FaceBody(bones, 101, 2));
            t.Check($"lips: out of the mod itself, for the face that is drawn ({made?.Motion.MovesSaid})", made?.Motion.Moves is { Pieces: [{ Play.Name: SongLips, OnTop: true }, { Play.Name: OwnFace, OnTop: false }] });
            t.Check("lips: for a face the mod has none for it dances without", Cast(new FaceBody(bones, 101, 3)) is { Motion: { Moves: null, MovesSaid.Length: > 0 } } && Cast(null) is { Motion: { Moves: null, MovesSaid: "" } });
            if (made?.Motion.Moves is { } moves)
                OnAFace(t, fake, editor, moves);
        });
        Shrunk(t, fake, editor, bones);

        // Switched off in the mod there are none, and the switch is a setting of this animation.
        const string dance = "chara/human/c0101/animation/a0001/bt_common/emote/dance01_loop.pap";
        ModOption O(string name, params (string Path, string File)[] files) => new(name, "", [.. files.Select(f => new KeyValuePair<string, string>(f.Path, f.File))]);
        var mod = new ModFiles("mod", "Mod", "", "", O("", (dance, "a.pap")), [new("Lips", "", ModGroupKind.Single, 0, [O("On", (AnimLibrary.PathOf("my_song", 101, 2), "lips.pap"), (AnimLibrary.PathOf("my_song", 801, 2), "b.pap")), O("Off")], []),
            new("Others", "", ModGroupKind.Single, 0, [O("On", (AnimLibrary.PathOf("else/my_song", 101, 2), "c.pap")), O("Off")], [])]);
        var part = new AnimPart("mod", "", new EmoteId(AnimPlace.Free, 1, "emote/dance01_loop"), new Dictionary<int, string> { [101] = "a.pap" }, PartSide.Unknown, 0f, "") { Shown = "a.pap" };
        var anim = new FoundAnim { Id = "a", Name = "A", Mod = "mod", ModName = "Mod", Author = "", Sure = 1f, Why = "", Adult = false, AdultWhy = "", Variants = [new AnimVariant("", [part])] };
        TileChoice Pick(string lips) => new(anim, new ModOptions(mod), new Dictionary<string, IReadOnlyList<string>> { ["Lips"] = [lips] }, (101, 0), new TileChoice.Reads(_ => ClipAsks.Nothing with { Library = "my_song" }, _ => []));
        var (on, off) = (Pick("On"), Pick("Off"));
        t.Check($"lips: on or off in the mod is a setting of its dance ({string.Join(", ", on.Settings.Select(s => s.Name))})", on.Settings is [{ Name: "Lips", Options.Count: 2 }] && on.Print != off.Print);
        t.Check("lips: and their file is the one that is picked", on.Of(AnimLibrary.PathOf("my_song", 101, 2)) is (CueFrom.File, "lips.pap") && off.Of(AnimLibrary.PathOf("my_song", 101, 2)).From == CueFrom.Off);
    }

    private static unsafe void OnAFace(T t, FakeCharacter fake, PoseEditor editor, FaceMotion moves)
    {
        const float dt = 1f / 60f;
        var (pose, time) = (new FacePose(), 0f);
        var game = Quaternion.Identity;
        float Frame(FaceMotion? does, float share = 1f, float mouth = 1f, bool pass = true)
        {
            fake.ResetPose();
            editor.Begin(fake.Skel);
            pose.Pass(dt);
            pose.Lay(editor, does, time, share, mouth);
            editor.End();
            time += pass ? dt : 0f;
            return Open();
        }

        // How far the jaw is turned from how the game has it, in degrees.
        float Open() => 2f * MathF.Acos(Math.Clamp(MathF.Abs(Quaternion.Dot(fake.Now("j_f_ago").Rot, fake.Rest("j_f_ago").Rot)), 0f, 1f)) * 180f / MathF.PI;
        float Off(string bone) => Vector3.Distance(fake.Now(bone).Pos, fake.Rest(bone).Pos) * 1000f;

        var (worst, most, last, step) = (0f, 0f, 0f, 0f);
        for (var i = 0; i < 110; i++)
        {
            var at = time;
            var now = Frame(moves);
            (most, step, last) = (MathF.Max(most, now), MathF.Max(step, MathF.Abs(now - last)), now);
            if (i > 12)
                worst = MathF.Max(worst, MathF.Abs(now - Sings(at)));
        }

        t.Check($"lips: the jaw goes with the song at every moment ({worst:F2} degrees off, {most:F0} at the most)", worst < 0.15f && most > 19f);
        t.Check($"lips: about its own place, and the rest of the face stays ({Off("j_f_ago"):F3} and {Off("j_f_hoho_l"):F3} mm)", Off("j_f_ago") < 0.01f && Off("j_f_hoho_l") < 0.01f && Off("j_kao") < 0.01f);
        var tongue = Vector3.Distance(fake.Now("j_f_bero_03").Pos - fake.Now("j_f_ago").Pos, Vector3.Transform(fake.Rest("j_f_bero_03").Pos - fake.Rest("j_f_ago").Pos, fake.Now("j_f_ago").Rot * Quaternion.Conjugate(fake.Rest("j_f_ago").Rot)));
        t.Check($"lips: what hangs on the jaw goes along ({tongue * 1000f:F3} mm)", tongue < 1e-5f);

        // From the second second on with a whole face under them.
        (worst, step) = (0f, 0f);
        while (time < 2.9f)
        {
            var at = time;
            var now = Frame(moves);
            (step, last) = (MathF.Max(step, MathF.Abs(now - last)), now);
            if (at > 2.25f)
                worst = MathF.Max(worst, MathF.Abs(now - Sings(at) - 8f));
        }

        t.Check($"lips: on top of a face of the mod's own, which is there too ({worst:F2} degrees off, the cheek {Off("j_f_hoho_l"):F2} mm up)", worst < 0.2f && MathF.Abs(Off("j_f_hoho_l") - 4f) < 0.05f && Off("j_kao") < 0.01f);
        t.Check($"lips: nothing snaps as it comes ({step:F2} degrees in a frame)", step < 3f);

        // What the game itself does to the face meanwhile, as to blink, is still there.
        time = 2.5f;
        for (var i = 0; i < 20; i++)
            Frame(moves, pass: false);
        fake.ResetPose();
        editor.Begin(fake.Skel);
        var cheek = editor.Find("j_f_hoho_l");
        editor.TryGet(cheek, out var blink);
        blink.Pos += new Vector3(0f, -0.002f, 0f);
        editor.Set(cheek, blink);
        pose.Pass(dt);
        pose.Lay(editor, moves, time, 1f, 1f);
        editor.End();
        t.Check($"lips: what the game does to the face meanwhile stays ({Off("j_f_hoho_l"):F2} mm up)", MathF.Abs(Off("j_f_hoho_l") - 2f) < 0.05f);

        var full = Frame(moves, pass: false);
        var half = Frame(moves, share: 0.5f, pass: false);
        var taken = Frame(moves, mouth: 0f, pass: false);
        t.Check($"lips: half as much beside a kiss, and none of it in a mouth that is taken, where the cheek stays ({full:F1}, {half:F1}, {taken:F1} degrees; {Off("j_f_hoho_l"):F2} mm)",
            MathF.Abs(half - full / 2f) < 0.1f && taken < 0.01f && MathF.Abs(Off("j_f_hoho_l") - 4f) < 0.05f);

        // Over: the face goes back, softly, and then nothing is written any more.
        last = Frame(moves, pass: false);
        step = 0f;
        for (var i = 0; i < 12; i++)
        {
            var now = Frame(null);
            (step, last) = (MathF.Max(step, MathF.Abs(now - last)), now);
        }

        t.Check($"lips: over, the face is the game's again, without a jump ({last:F3} degrees, {step:F1} in a frame)", last < 0.01f && step < 6f && !pose.Shows && fake.PoseIsUntouched(out _));
        time = 1f;
        Frame(moves);
        pose.Drop();
        t.Check("lips: let go of, it is at once", Frame(null) < 0.01f && fake.PoseIsUntouched(out _));

        // First nothing for a second, and then a whole face at once.
        time = 2.2f;
        for (var i = 0; i < 60; i++)
            last = Frame(null, pass: false);
        step = 0f;
        for (var i = 0; i < 12; i++)
        {
            var now = Frame(moves, pass: false);
            (step, last) = (MathF.Max(step, MathF.Abs(now - last)), now);
        }

        t.Check($"lips: the first face after a while without one comes in softly too ({step:F2} degrees in a frame, {last:F1} in the end)", step < 3f && last > 12f);

        // The body was away in the middle of it: nobody saw that, so it is there at once.
        time = 1f;
        Frame(moves);
        time = 2.5f;
        for (var i = 0; i < 30; i++)
            pose.Pass(dt);
        var back = Frame(moves, pass: false);
        t.Check($"lips: but a face that goes on while the body is away is there at once ({back:F1} degrees)", MathF.Abs(back - Sings(2.5f) - 8f) < 0.2f);
    }

    /// <summary> A mod's face that hides a bone by making it nothing, and moves what hangs on that one: the rest of the face is laid as ever. </summary>
    private static unsafe void Shrunk(T t, FakeCharacter fake, PoseEditor editor, ClipBody face)
    {
        var (jaw, tongue, cheek) = (face.IndexOf("j_f_ago"), face.IndexOf("j_f_bero_01"), face.IndexOf("j_f_hoho_l"));
        var whole = AnimsClipFiles.Interleaved([jaw, tongue, cheek], 1f, (track, _) => track switch
        {
            0 => face.Rest[jaw] with { Scale = Vector4.Zero },
            1 => AnimsClipFiles.At(V(face.Rest[tongue]) + new Vector3(0f, 0.001f, 0f), face.Rest[tongue].Rotation),
            _ => AnimsClipFiles.At(V(face.Rest[cheek]) + new Vector3(0f, 0.004f, 0f), face.Rest[cheek].Rotation),
        });
        var file = AnimsClipFiles.Pap(AnimsClipFiles.Havok(5, whole).Write(), 101, 0, (OwnFace, 0, 1));
        var moves = FaceMotion.Read(new FaceAsk("x", [new FacePlay(0f, 4f, 0f, OwnFace)]), face, [(file, true)]);
        var pose = new FacePose();
        for (var i = 0; i < 20; i++)
        {
            fake.ResetPose();
            editor.Begin(fake.Skel);
            pose.Pass(1f / 60f);
            pose.Lay(editor, moves, 0.5f, 1f, 1f);
            editor.End();
        }

        var up = Vector3.Distance(fake.Now("j_f_hoho_l").Pos, fake.Rest("j_f_hoho_l").Pos) * 1000f;
        t.Check($"lips: a bone made nothing does not keep the rest of the face from moving (the cheek {up:F2} mm up)", moves != null && MathF.Abs(up - 4f) < 0.05f);
    }
}
