using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Anims;

namespace Entwine.Preview;

/// <summary> And everyday ones for one person that nobody has: dances, and what somebody does alone. </summary>
internal static partial class MadeUpAnims
{
    /// <summary> All of them, each with its one figure. </summary>
    public static (AnimTile Tile, IReadOnlyList<PreviewClip> Clips)[] Solos() => [.. OwnAnims.Singles.Select(one => Solo(one.Name, one.Folder, one.Place, Clips(one)))];

    /// <summary> A tile for one person by its name alone, as the finder makes them: one part, which nobody gives or takes, and its folder. </summary>
    public static (AnimTile Tile, IReadOnlyList<PreviewClip> Clips) Solo(string name, AnimFolder folder, AnimPlace place, IReadOnlyList<PreviewClip> clips, bool adult = false)
    {
        var two = Tile(name, place, adult);
        var part = two.Anim.Parts[0] with { Side = PartSide.Unknown, SideSure = 0f };
        return (two with { Anim = two.Anim with { Variants = [new AnimVariant("", [part])] }, Clips = [two.Clips[0]], Kind = new AnimKind(folder, AnimKind.Of(place, false, clips).Ways, true) }, clips);
    }

    private static PreviewClip[] Clips(OwnAnims.Alone one)
    {
        const int keys = PreviewClip.MostKeys;
        var numbers = new int[3 * keys * PreviewClip.Joints];
        var places = new Vector3[PreviewClip.Joints];
        for (var k = 0; k < keys; k++)
        {
            OwnAnims.Joints(one.At(one.Seconds * k / keys), places);
            for (var i = 0; i < 3 * places.Length; i++)
                numbers[3 * places.Length * k + i] = (int)MathF.Round(places[i / 3][i % 3] / 0.002f);
        }

        return [Clip(numbers, one.Seconds, keys)];
    }
}
