using System.Collections.Generic;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> The game's shut-eyes face in a kiss (ShutEyesFace), on a made-up game: on while the kiss shuts the eyes, off after, and a face of the character's own wins. </summary>
internal static class ShutEyesFaceTests
{
    private const ushort Shut = 611, Plain = 604, Smile = 605;
    private static readonly FaceAt Here = new(0x10, 5, 55, 0x110), Copy = new(0x20, 210, 77, 0x120);

    private sealed class Game : IFaceGame
    {
        public readonly Dictionary<nint, ushort> Faces = new();
        public readonly List<(nint Place, ushort Face)> Played = new();
        public FaceAt At = Here;
        public bool Plays = true;

        public FaceAt Where(Member who, bool inGPose) => At;

        public nint Find(in FaceAt at) => Faces.ContainsKey(at.Place) ? at.Place : 0;

        public bool TryRead(nint place, out ushort face, out bool plays)
        {
            plays = Plays;
            return Faces.TryGetValue(place, out face);
        }

        /// <summary> False to have a played face not show yet, as a game that has not taken it. </summary>
        public bool Takes = true;

        public void Play(nint place, ushort face)
        {
            Played.Add((place, face));
            if (Takes)
                Faces[place] = face;
        }
    }

    public static void Run(T t)
    {
        var game = new Game();
        var face = new ShutEyesFace { Game = game, Shut = Shut, Plain = Plain };
        var who = new Member(new CharacterSetup { Name = "Mira Sol", Plugs = [], Sockets = [], Hands = [] }, "Mira Sol");
        var scene = new List<Member> { who };
        var now = 10_000L;
        void Frames(int count, bool fresh = true)
        {
            for (var i = 0; i < count; i++, now += 16)
                face.Tick(scene, fresh, false, now);
        }
        void Kiss(bool on) => (who.KissEyesWanted, who.KissEyes) = (on, on ? 1f : 0.4f);

        game.Faces[Here.Place] = 0;
        Kiss(true);
        Frames(30);
        t.Check("shut-eyes face: the kiss shuts the eyes, the face is played once and shows, and the lids are its own",
            game.Played.Count == 1 && game.Played[0] == (Here.Place, Shut) && who.EyesShutByFace);

        game.Faces[Here.Place] = Plain;
        Frames(70);
        t.Check("shut-eyes face: gone back to the plain face by itself while the kiss lasts, it is played again", game.Played.Count == 2 && who.EyesShutByFace);

        game.Faces[Here.Place] = Smile;
        Frames(70);
        t.Check("shut-eyes face: a face of its own wins: nothing is played over it, and the lids are turned as before", game.Played.Count == 2 && !who.EyesShutByFace);

        Kiss(false);
        Frames(2);
        who.KissEyes = 0f;
        Frames(2);
        t.Check("shut-eyes face: the kiss over, a face of its own is left as it is", game.Played.Count == 2 && game.Faces[Here.Place] == Smile && face.Count == 0);

        game.Faces[Here.Place] = 0;
        Kiss(true);
        Frames(5);
        Kiss(false);
        Frames(1);
        var (last, kept) = (game.Played[^1], who.EyesShutByFace);
        who.KissEyes = 0f;
        Frames(1);
        t.Check("shut-eyes face: the kiss over, the plain face is played once; the lids stay the face's while the eyes open, and then nothing is worn",
            last == (Here.Place, Plain) && kept && game.Played.Count == 4 && face.Count == 0 && !who.EyesShutByFace);

        Kiss(true);
        Frames(5);
        game.At = Copy;
        game.Faces[Copy.Place] = 0;
        Frames(5);
        t.Check("shut-eyes face: GPose begins, the face goes back to plain on the body outside it and is played on its copy",
            game.Faces[Here.Place] == Plain && game.Faces[Copy.Place] == Shut && who.EyesShutByFace);

        scene.Clear();
        Frames(1);
        t.Check("shut-eyes face: taken out of the scene, the face goes back to plain where it was", game.Faces[Copy.Place] == Plain && face.Count == 0);

        scene.Add(who);
        game.At = Here;
        Frames(5);
        Frames(1, fresh: false);
        t.Check("shut-eyes face: Entwine off, the face goes back to plain at once", game.Faces[Here.Place] == Plain && face.Count == 0 && !who.EyesShutByFace);

        var before = game.Played.Count;
        game.Faces[Here.Place] = 0;
        game.Plays = false;
        Frames(5);
        t.Check("shut-eyes face: a body whose animations stand still gets none, and the lids are turned as before", game.Played.Count == before && !who.EyesShutByFace);
        game.Plays = true;

        who.React.Peak = 0.5f;
        Frames(5);
        who.React.Peak = 0f;
        who.Setup.KissEyes = false;
        Frames(5);
        who.Setup.KissEyes = true;
        t.Check("shut-eyes face: at a climax, or with the eyes switched off for the kiss, nothing is played", game.Played.Count == before);

        game.Faces[Here.Place] = Shut;
        Frames(5);
        var own = who.EyesShutByFace;
        Kiss(false);
        who.KissEyes = 0f;
        Frames(2);
        t.Check("shut-eyes face: its own shut eyes have the lids, and are not taken off as the kiss ends", own && game.Played.Count == before && game.Faces[Here.Place] == Shut);

        // Wanted again while the plain face has not taken yet: the shut face is the kiss's again, and the kiss's end still takes it off.
        Kiss(false);
        who.KissEyes = 0f;
        Frames(3);
        game.Faces[Here.Place] = 0;
        Kiss(true);
        Frames(5);
        game.Takes = false;
        Kiss(false);
        who.KissEyes = 0.4f;
        Frames(1);
        Kiss(true);
        Frames(3);
        game.Takes = true;
        Kiss(false);
        who.KissEyes = 0f;
        Frames(3);
        t.Check("shut-eyes face: wanted again before the plain face took, it is the kiss's again, and the kiss's end still plays the plain face", game.Played[^1] == (Here.Place, Plain) && face.Count == 0);

        // Drawn anew on the same body mid-kiss: the face is played once more on the new model.
        game.Faces[Here.Place] = 0;
        Kiss(true);
        Frames(5);
        var count = game.Played.Count;
        game.At = Here with { Draw = 0x111 };
        Frames(5);
        t.Check("shut-eyes face: drawn anew mid-kiss, the face is played once more", game.Played.Count == count + 1 && game.Played[^1] == (Here.Place, Shut));
    }
}
