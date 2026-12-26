using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Entwine.Anims;

namespace Entwine.Preview;

/// <summary> Animations for two that nobody has: everyday poses that loop, as tiles and previews like those out of a mod. For the pictures and checks where there are no mods. </summary>
internal static partial class MadeUpAnims
{
    /// <summary> All of them, each with the figures of its two. </summary>
    public static (AnimTile Tile, IReadOnlyList<PreviewClip> Clips)[] Tiles() => [.. OwnAnims.All.Select(made => (Tile(made.Name), Clips(made)))];

    /// <summary> A tile by its name alone, as if a mod of that name had it. <paramref name="adult"/>: said to be no everyday one, for where the two kinds are held apart; the figures are everyday all the same. </summary>
    public static AnimTile Tile(string name, AnimPlace place = AnimPlace.Free, bool adult = false)
    {
        AnimPart Part(PartSide side) => new(name, "", new EmoteId { Place = place }, new Dictionary<int, string>(), side, 1f, "");
        var facts = new ClipFacts(null, name, 3f, 101, 0f, 0f, 0f);
        return new AnimTile(new FoundAnim
        {
            Id = name, Name = name, Title = name, Mod = name, ModName = $"Evening pack, volume {1 + name.Length % 3}", Author = "", Sure = 1f, Why = "made up", Adult = adult, AdultWhy = "",
            Variants = [new AnimVariant("", [Part(PartSide.Gives), Part(PartSide.Takes)])],
        }, [facts, facts with { }], false);
    }

    /// <summary> The two as previews: 48 moments of one round, in the numbers a preview is kept in. </summary>
    private static PreviewClip[] Clips(OwnAnims.Made made)
    {
        const int keys = PreviewClip.MostKeys;
        var numbers = new int[2][];
        var places = new Vector3[PreviewClip.Joints];
        for (var person = 0; person < 2; person++)
        {
            numbers[person] = new int[3 * keys * PreviewClip.Joints];
            for (var k = 0; k < keys; k++)
            {
                var (a, b) = made.At(made.Seconds * k / keys);
                OwnAnims.Joints(person == 0 ? a : b, places);
                for (var i = 0; i < 3 * places.Length; i++)
                    numbers[person][3 * places.Length * k + i] = (int)MathF.Round(places[i / 3][i % 3] / 0.002f);
            }
        }

        return [.. numbers.Select(own => Clip(own, made.Seconds, keys))];
    }

    // A preview is only ever made from a clip or read from the disk, so the way in is by its own constructor.
    private static PreviewClip Clip(int[] numbers, float seconds, int keys)
    {
        var clip = (PreviewClip)typeof(PreviewClip).GetConstructor(BindingFlags.NonPublic | BindingFlags.Instance, [typeof(int[])])!.Invoke([numbers]);
        foreach (var (name, value) in new (string, object)[] { (nameof(PreviewClip.Duration), seconds), (nameof(PreviewClip.Shown), seconds), (nameof(PreviewClip.Model), 101), (nameof(PreviewClip.Keys), keys) })
            typeof(PreviewClip).GetProperty(name)!.SetValue(clip, value);
        return clip;
    }
}
