using System;
using System.Collections.Generic;

namespace Entwine.Anims;

/// <summary> Where an animation comes from, for whoever wants to know under the mouse: its mod, and the option in it that it is. </summary>
internal static class AnimSource
{
    /// <summary> Options that only switch a mod on say nothing of the animation. </summary>
    private static readonly HashSet<string> Nothing = new(StringComparer.Ordinal)
        { "on", "off", "yes", "enable", "enabled", "default", "defaults", "active", "install", "installed", "main", "animation", "animations", "option", "all", "files" };

    /// <summary> The mod's own name, and the option or the two of them that the shown make is; empty where that would only say again what the name or the mod says already. </summary>
    public static (string Mod, string Option) Of(AnimTile tile)
    {
        var mod = tile.Anim.ModName.Trim();
        var (first, second) = (string.Empty, string.Empty);
        foreach (var part in tile.Anim.Parts)
        {
            var option = part.Option.Trim();
            var bare = Bare(option);
            if (bare.Length == 0 || Nothing.Contains(bare) || bare == Bare(tile.Name) || bare == Bare(mod) || bare == Bare(first) || bare == Bare(second))
                continue;
            if (first.Length == 0)
                first = option;
            else if (second.Length == 0)
                second = option;
        }

        return (mod, second.Length > 0 ? $"{first} \u00b7 {second}" : first);
    }

    /// <summary> Letters and digits alone, small: "Slow-Dance (F)" and "slow dance f" are the same. </summary>
    private static string Bare(string text)
    {
        Span<char> kept = text.Length <= 256 ? stackalloc char[text.Length] : new char[text.Length];
        var count = 0;
        foreach (var letter in text)
        {
            if (char.IsLetterOrDigit(letter))
                kept[count++] = char.ToLowerInvariant(letter);
        }

        return new string(kept[..count]);
    }
}
