using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Entwine.Anims;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> The faces of the tab's animations: read out of a file's timeline, and played as the game plays them, without the game. </summary>
internal static class AnimFaceTests
{
    private const ushort Plain = 604, Smile = 605, Worry = 620, Shut = 611, Own = 612;

    /// <summary> A timeline as the game writes it: its parts one after another, and the names behind them. </summary>
    private static byte[] Timeline(params (short At, int Lasts, string Name)[] faces)
    {
        const int part = 40;
        var names = faces.Select(f => Encoding.ASCII.GetBytes(f.Name + "\0")).ToArray();
        var parts = 12 + 16 + faces.Length * part;
        var bytes = new byte[parts + names.Sum(n => n.Length)];
        void Int(int at, int value) => BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(at), value);
        "TMLB"u8.CopyTo(bytes);
        (_, _) = (0, 0);
        Int(4, bytes.Length);
        Int(8, faces.Length + 1);
        "TMDH"u8.CopyTo(bytes.AsSpan(12));
        Int(16, 16);
        var text = parts;
        for (var i = 0; i < faces.Length; i++)
        {
            var at = 28 + i * part;
            "C010"u8.CopyTo(bytes.AsSpan(at));
            Int(at + 4, part);
            BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(at + 10), faces[i].At);
            Int(at + 12, faces[i].Lasts);
            Int(at + 32, text - at - 8);
            names[i].CopyTo(bytes, text);
            text += names[i].Length;
        }

        return bytes;
    }

    private sealed class Game : IFaceGame
    {
        public ushort Face = Plain;
        public nint Draw = 7;
        public readonly List<ushort> Played = [];

        public FaceAt Where(Member who, bool inGPose) => new(5, 1, 9, Draw);
        public nint Find(in FaceAt at) => at.Place;

        public bool TryRead(nint place, out ushort face, out bool plays)
        {
            (face, plays) = (Face, true);
            return true;
        }

        public void Play(nint place, ushort face)
        {
            Played.Add(face);
            Face = face;
        }
    }

    public static void Run(T t)
    {
        var one = Timeline((0, 120, "cfxf_worry"), (150, 60, "xf_smile"), (30, 300, "cbem_loop_emot08_2lp"));
        var cues = ClipFaces.Read(one, .., 0);
        t.Check($"faces: out of a timeline, in their own seconds, and the movement of a body is none ({string.Join(", ", cues)})",
            cues.SequenceEqual([new FaceCue(0f, 4f, "worry"), new FaceCue(5f, 7f, "smile")]));
        t.Check("faces: which one at a moment, and none between", ClipFaces.At(cues, 1f) == "worry" && ClipFaces.At(cues, 4.5f) == "" && ClipFaces.At(cues, 6f) == "smile" && ClipFaces.At(cues, 9f) == "");
        byte[] two = [.. Timeline((0, 30, "cfxf_bad")), .. one];
        t.Check("faces: of the second movement in a file its own", ClipFaces.Read(two, .., 0) is [{ Name: "bad" }] && ClipFaces.Read(two, .., 1).SequenceEqual(cues) && ClipFaces.Read(two, .., 2).Count == 0);

        // Broken files: nothing is thrown and nothing read from beside them.
        var random = new Random(4);
        var threw = 0;
        for (var i = 0; i < 20000; i++)
        {
            var broken = (byte[])one.Clone();
            for (var k = random.Next(1, 6); k > 0; k--)
                broken[random.Next(broken.Length)] = (byte)random.Next(256);
            try
            {
                var some = ClipFaces.Read(broken.AsSpan(0, random.Next(broken.Length + 1)), .., random.Next(2));
                threw += some.All(c => float.IsFinite(c.At) && c.Until > c.At && c.Name.Length is > 0 and < 48) ? 0 : 1;
            }
            catch (Exception)
            {
                threw++;
            }
        }

        t.Check($"faces: 20,000 broken timelines throw nothing ({threw})", threw == 0);

        var rows = new Dictionary<string, ushort> { ["base"] = Plain, ["smile"] = Smile, ["worry"] = Worry, ["bow"] = Shut, ["ouch_st"] = 616 };
        t.Check("faces: by name, by what is before its ending, and by what is like it; an unknown one is none",
            AnimFace.RowOf(rows, "smile") == Smile && AnimFace.RowOf(rows, "smile_lp") == Smile && AnimFace.RowOf(rows, "sleep") == Shut && AnimFace.RowOf(rows, "ouch") == 616 && AnimFace.RowOf(rows, "ouch_st") == 616
            && AnimFace.RowOf(rows, "nothing_like_it") == 0 && AnimFace.RowOf(rows, "") == 0);

        var game = new Game();
        var face = new AnimFace { Game = game, Rows = rows, Plain = Plain, Shut = Shut };
        var who = new Member(new CharacterSetup { Name = "Mira Sol", Plugs = [], Sockets = [], Hands = [] }, "Mira Sol");
        var scene = new List<Member> { who };
        var now = 10_000L;
        void Frames(int count, bool fresh = true)
        {
            for (var i = 0; i < count; i++, now += 16)
                face.Tick(scene, fresh, false, now);
        }

        who.FaceCue = "smile";
        Frames(5);
        t.Check("faces: nobody in an animation of the tab has none", game.Played.Count == 0 && face.Count == 0);
        who.Animated = true;
        Frames(60);
        t.Check("faces: it is played once and stays", game.Played.SequenceEqual([Smile]) && game.Face == Smile);
        who.FaceCue = "worry";
        Frames(3);
        t.Check("faces: the next one takes its place at once", game.Played.SequenceEqual([Smile, Worry]));
        who.FaceCue = "";
        Frames(3);
        t.Check("faces: and where the animation asks for none it is plain again", game.Face == Plain && face.Count == 0);
        who.FaceCue = "smile";
        Frames(3);
        game.Face = Own;
        var before = game.Played.Count;
        Frames(120);
        t.Check("faces: the user's own expression wins", game.Played.Count == before && game.Face == Own);
        game.Face = Plain;
        Frames(60);
        t.Check("faces: and once that is over the animation's is back", game.Face == Smile);
        game.Draw = 8;
        game.Face = 0;
        Frames(60);
        t.Check("faces: drawn anew it has it again", game.Face == Smile);
        // A mod's own face is laid on bone by bone: none of the game's is played then, and one of the user's own is seen.
        (who.FaceMoves, who.FaceMoved) = (true, true);
        var played = game.Played.Count;
        Frames(20);
        t.Check("faces: where the mod moves the face itself the game's own goes, and none is the user's", game.Face == Plain && game.Played.Count == played + 1 && !who.OwnFace);
        game.Face = Own;
        Frames(3);
        var soon = who.OwnFace;
        Frames(10);
        t.Check("faces: one of the user's own wins over that too, once it stays", !soon && who.OwnFace);
        (who.FaceMoved, game.Face) = (false, Plain);
        Frames(3);
        t.Check("faces: with only the lips moved the game's face is played, and is not the user's", game.Face == Smile && !who.OwnFace);
        Frames(20);
        t.Check("faces: nor later on", game.Face == Smile && !who.OwnFace);
        who.FaceMoves = false;
        who.EyesShutByFace = true;
        game.Face = Shut;
        Frames(60);
        t.Check("faces: a kiss has the eyes", game.Face == Shut);
        (who.EyesShutByFace, game.Face) = (false, Plain);
        Frames(60);
        who.Animated = false;
        Frames(3);
        t.Check("faces: the animation over, the face is plain and nobody is kept", game.Face == Plain && face.Count == 0);
        who.Animated = true;
        Frames(3);
        Frames(3, fresh: false);
        t.Check("faces: Entwine off, plain as well", game.Face == Plain && face.Count == 0);
        Frames(3);
        face.DropAll();
        t.Check("faces: unloading, plain as well", game.Face == Plain && face.Count == 0);
        Frames(3);
        scene.Clear();
        Frames(3);
        t.Check("faces: gone out of the scene, plain as well", game.Face == Plain && face.Count == 0);
    }
}
