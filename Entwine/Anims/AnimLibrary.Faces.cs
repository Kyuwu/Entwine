using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Entwine.Anims;

/// <summary> The face a body is drawn with: its bones, and the folder the game looks in for what it does ("c0801/animation/f0002"). Many faces share one folder. </summary>
internal sealed record FaceBody(ClipBody Bones, int Model, int Folder);

internal sealed partial class AnimLibrary
{
    /// <summary> Where the game's own lips are, and faces every character always has. </summary>
    private const string Always = "resident/face";

    /// <summary> Which file the user's mods have in the place of one of the game's right now: a whole path, or null where none does. Asked by workers. </summary>
    public Func<string, string?>? WornFile { get; init; }

    /// <summary> What an animation file itself does to a face, for the face that is to play it; null for nothing. <paramref name="said"/>: what came of it, for the log; empty where it asks for
    /// nothing. Reads files, so it is for a worker. </summary>
    public FaceMotion? FacesOf(string file, FaceAsk? ask, FaceBody? face, TileChoice? choice, out string said)
    {
        said = string.Empty;
        if (ask == null || face == null)
            return null;

        var (mod, files) = (Inside(file).Mod, new List<(byte[] Bytes, bool OfMod)>());
        if (ask.Library.Length > 0)
            Look(ask.Library);
        if (ask.Library != Always && ask.Plays.Any(play => play.Lips))
            Look(Always);

        var made = FaceMotion.Read(ask, face.Bones, files);
        // Whether the game plays the rest is for the one who plays faces to say.
        var lips = made?.Pieces.Count(piece => piece.Play.Lips) ?? 0;
        said = $"{made?.Pieces.Count ?? 0} of {ask.Plays.Count} faces are the mod's own or lips ({lips} lips), out of {files.Count(f => f.OfMod)} files of mods and {files.Count(f => !f.OfMod)} of the game for c{face.Model:D4} f{face.Folder:D4}";
        return made;

        void Look(string library)
        {
            var path = PathOf(library, face.Model, face.Folder);
            var (from, inside) = Of(choice, mod, path);
            var own = from == CueFrom.File;
            var game = own ? null : GameFile?.Invoke(path);
            if ((own ? Path.Combine(mods, mod, inside) : WornFile?.Invoke(path)) is { } place && Bytes(place) is { } bytes)
                // One that a mod the user has on put in the place of the game's: the game plays that as its own.
                files.Add((bytes, game == null));
            else if (game != null)
                files.Add((game, false));
        }
    }

    /// <summary> The body and the folder of faces that the skeleton of a face is for, by what its file is called (801 and 2 for "skl_c0801f0002.sklb"); nothing for a file of another name. </summary>
    internal static (int Model, int Folder) FaceRigOf(string file)
    {
        var at = file.LastIndexOf("skl_c", StringComparison.OrdinalIgnoreCase);
        return at >= 0 && file.Length >= at + 14 && file[at + 9] is 'f' or 'F' && int.TryParse(file.AsSpan(at + 5, 4), out var model) && int.TryParse(file.AsSpan(at + 10, 4), out var folder)
            ? (model, folder) : default;
    }

    /// <summary> Where the game looks for a file of faces. </summary>
    internal static string PathOf(string library, int model, int folder)
        => $"chara/human/c{model:D4}/animation/f{folder:D4}/{(library.StartsWith("resident/", StringComparison.Ordinal) ? string.Empty : "nonresident/")}{library}.pap";

    private static byte[]? Bytes(string path)
    {
        try
        {
            return new FileInfo(path) is { Exists: true, Length: <= ClipFile.LargestFile } ? File.ReadAllBytes(path) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }
}
