using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Entwine.Anims;

namespace Entwine.Preview;

/// <summary> More everyday ones, for a wall of many: with those there are, every way two people can be is there more than once. </summary>
internal static partial class MadeUpAnims
{
    /// <summary> The ones above and these, each made for the place it looks like. </summary>
    public static (AnimTile Tile, IReadOnlyList<PreviewClip> Clips)[] Many() =>
        [.. OwnAnims.All.Select(made => (Tile(made.Name, made.Name == "Couch cuddle" ? AnimPlace.Chair : AnimPlace.Free), (IReadOnlyList<PreviewClip>)Clips(made))), .. OwnAnims.More.Select(more => (Tile(more.Made.Name, more.Place), (IReadOnlyList<PreviewClip>)Clips(more.Made)))];

    /// <summary> The same movement, one round of it in so many times the seconds. </summary>
    public static IReadOnlyList<PreviewClip> Paced(IReadOnlyList<PreviewClip> clips, float times)
    {
        var numbers = typeof(PreviewClip).GetField("numbers", BindingFlags.NonPublic | BindingFlags.Instance)!;
        return [.. clips.Select(clip => Clip((int[])numbers.GetValue(clip)!, clip.Shown * times, clip.Keys))];
    }
}
