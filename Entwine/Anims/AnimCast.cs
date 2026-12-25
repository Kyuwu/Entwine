using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace Entwine.Anims;

/// <summary> Somebody an animation is opened for. </summary>
/// <param name="Bones"> Their bones as they stand there (<see cref="AnimPose.BonesOf"/>). </param>
/// <param name="Size"> How large they are drawn: the scale of their root. </param>
/// <param name="TakesPart"> False for a body that has no part in animations, however it is known: then there is none for anybody. </param>
internal readonly record struct AnimBody(ClipBody Bones, float Size, bool TakesPart);

/// <summary> Opens an animation for the bodies that are to play it: finds everybody's file, reads the movement out of it and makes it to measure. Everything slow is here, so this is for a
/// worker; what comes of it is given to <see cref="AnimPlay"/> as it is. </summary>
internal static class AnimCast
{
    /// <summary> What each body does, in the order of the bodies; null when it cannot be played, with why in a few words for the log. </summary>
    /// <param name="parts"> Which part of the animation each body plays; the two of a pair change parts with the numbers the other way round. The first body, the user, stays where the
    /// movement has it, and the others come to it. </param>
    /// <param name="bodyOf"> The bones of a body by its model, as the library was given them: whose clip it is says which. Asked from several threads at once. </param>
    public static IReadOnlyList<FittedMotion>? Open(AnimLibrary library, AnimTile tile, IReadOnlyList<AnimBody> bodies, IReadOnlyList<int> parts, Func<int, ClipBody?> bodyOf, out string why)
    {
        why = string.Empty;
        var people = tile.People;
        if (bodies.Count != people || parts.Count != people)
        {
            why = $"it is for {people}, not for {bodies.Count}";
            return null;
        }

        var (races, by) = (new int[people], new int[people]);
        Array.Fill(by, -1);
        for (var b = 0; b < people; b++)
        {
            if (!bodies[b].TakesPart || Bodies.TakesNoPart(bodies[b].Bones.Model))
                why = "a body that has no part in this";
            else if ((uint)parts[b] >= (uint)people || by[parts[b]] >= 0)
                why = "two bodies for one part";
            if (why.Length > 0)
                return null;
            (races[parts[b]], by[parts[b]]) = (bodies[b].Bones.Model, b);
        }

        var files = library.FilesFor(tile, races).Files;
        var (roles, seen) = (new AnimRole[people], new PreviewClip?[people]);
        // Everybody's at the same time: packing a long movement takes a while.
        var whys = new string[people];
        Parallel.For(0, people, p => whys[p] = files[p] is { } path ? Read(path, p) : $"there is no file for c{races[p]:D4}");
        foreach (var said in whys)
        {
            if (said.Length == 0)
                continue;
            why = said;
            return null;
        }

        var opposite = seen is [{ } one, { } two] ? new PairView([one, two], true).Opposite : null;
        if (FittedMotion.For(roles, opposite, parts[0]) is not { } fitted)
        {
            why = "a body that has no part in this";
            return null;
        }

        var cast = new FittedMotion[people];
        for (var b = 0; b < people; b++)
            cast[b] = fitted[parts[b]];
        return cast;

        string Read(string path, int p)
        {
            // A file for adults is not named: people pass the log on.
            var name = tile.Adult ? "a file" : Path.GetFileName(path);
            try
            {
                var bytes = new ClipReader().Load(path);
                var file = ClipFile.Read(bytes);
                var at = Array.FindIndex(file.Pap.Entries, e => e.Face == 0);
                if (!library.IsSeen(tile, path, bytes.Span, at))
                    return $"{name} is another one than was looked at";
                if (at < 0 || bodyOf(file.Pap.ModelId) is not { } made)
                    return $"{name} is for a body that is not known";

                var clip = file.Of(file.Pap.Entries[at]);
                var tracks = ClipTracks.Open(clip, made);
                tracks?.Check();
                if (tracks == null || BoneMotion.Make(clip, tracks, made, adult: tile.Adult) is not { } motion)
                    return $"{name} moves no whole body, or lasts too long";

                roles[p] = new AnimRole(motion, made, bodies[by[p]].Bones, bodies[by[p]].Size, !tile.Adult);
                seen[p] = tile.OwnSpots ? PreviewClip.Make(clip, tracks, made) : null;
                return string.Empty;
            }
            catch (InvalidDataException e)
            {
                return $"{name}: {e.Message}";
            }
        }
    }
}
