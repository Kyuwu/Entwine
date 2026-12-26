using System;
using System.Collections.Generic;
using Entwine.Deform;

namespace Entwine.Anims;

/// <summary> Somebody who is to play a part, as far as it says which one. </summary>
/// <param name="Race"> Whose body it is (801 for c0801); 0 while that is not known. </param>
/// <param name="Role"> What they do (see <see cref="PlayRole"/>), and <paramref name="Picked"/> whether somebody picked that for them. </param>
/// <param name="Body"> What their body has for adults, as far as it could be read. </param>
internal readonly record struct AnimSide(int Race, PlayRole Role, bool Picked, BodyHas Body);

/// <summary> Who of two plays which part of an animation, so that nobody has to be asked. </summary>
internal static class AnimParts
{
    /// <summary> Names that are less sure than this only guess who gives: then whom the files are made for says more. </summary>
    private const float Told = 0.4f;

    /// <summary>
    /// The part the user plays: 0 for the first, who gives as far as that is known (<see cref="AnimTile"/>). By the roles somebody picked, then by what the two bodies have, then by whom the
    /// files are made for; and where nothing tells, the first.
    /// </summary>
    public static int Of(AnimTile tile, in AnimSide me, in AnimSide other)
    {
        // Made for a man and a woman, say: as many points as it fits better this way round than the other.
        var files = tile.Anim.Fits(me.Race, other.Race) - tile.Anim.Fits(other.Race, me.Race);
        if (files != 0 && tile.Anim.Parts[0].SideSure < Told)
            return files > 0 ? 0 : 1;

        // Roles are about what is for adults: who hugs whom has nothing to do with them.
        if (tile.Adult)
        {
            var gives = Picked(me) - Picked(other);
            if (gives == 0)
                gives = Built(me) - Built(other);
            if (gives != 0)
                return gives > 0 ? 0 : 1;
        }

        return files < 0 ? 1 : 0;
    }

    /// <summary> The user is the giver of the two, wherever no animation says it better: by the role somebody picked, then by what the two bodies have. With two alike the user is, or
    /// not (<paramref name="alike"/>). </summary>
    public static bool Gives(in AnimSide me, in AnimSide other, bool alike = true)
    {
        var gives = Picked(me) - Picked(other);
        if (gives == 0)
            gives = Built(me) - Built(other);
        return gives != 0 ? gives > 0 : alike;
    }

    /// <summary> The user is the giver in this one, where they play the part <paramref name="mine"/>. In one for adults whose names say who gives, that is who does it there, swapped or not. In every
    /// other one nobody gives anything, so the two are what they are to each other anyway. </summary>
    public static bool Gives(AnimTile tile, int mine, in AnimSide me, in AnimSide other)
        => NamesSay(tile) ? (mine == 0) == (tile.Anim.Parts[0].Side == PartSide.Gives) : Gives(me, other);

    /// <summary> It is one for adults, and its names say who gives in it. </summary>
    public static bool NamesSay(AnimTile tile) => tile.Adult && tile.Anim.Parts is [{ Side: not PartSide.Unknown, SideSure: >= Told }, ..];

    private static int Picked(in AnimSide side) => !side.Picked ? 0 : side.Role switch { PlayRole.Give => 1, PlayRole.Receive => -1, _ => 0 };

    private static int Built(in AnimSide side) => !side.Body.Read ? 0 : side.Body.Penis ? 1 : -1;

    /// <summary> The words that say which opening an animation is made for. </summary>
    private static readonly Dictionary<string, string> Openings = new(StringComparer.Ordinal)
    {
        ["vaginal"] = PartTemplates.Vagina, ["vagina"] = PartTemplates.Vagina, ["pussy"] = PartTemplates.Vagina,
        ["anal"] = PartTemplates.Anus, ["anus"] = PartTemplates.Anus,
        ["oral"] = PartTemplates.Mouth, ["blowjob"] = PartTemplates.Mouth, ["blowjobs"] = PartTemplates.Mouth, ["bj"] = PartTemplates.Mouth, ["deepthroat"] = PartTemplates.Mouth,
        ["facefuck"] = PartTemplates.Mouth, ["throatfuck"] = PartTemplates.Mouth,
    };

    /// <summary> Words for something done without a penis, or not in an opening: then none of the others is believed. </summary>
    private static readonly HashSet<string> Other = new(StringComparer.Ordinal)
        { "cunnilingus", "cunninlingus", "eating", "rimming", "rimjob", "facesit", "facesitting", "lick", "licks", "licking", "fingering", "handjob", "handjobs", "hj", "footjob", "thighjob", "titjob", "titfuck", "boobjob", "paizuri", "scissoring", "tribbing" };

    /// <summary> The ready-made opening of the one who takes that a make of an animation is meant for, by the words of its name and options; empty when they name none, or more than one. </summary>
    public static string OpeningOf(FoundAnim anim, AnimVariant make)
    {
        if (!anim.Adult)
            return string.Empty;

        var found = string.Empty;
        if (!Look(anim.Title) || !Look(make.Note))
            return string.Empty;
        foreach (var part in make.Parts)
            if (!Look(part.Option))
                return string.Empty;

        // The name of a pack says what all of its animations are about, and of a mod with one what that one is.
        return found.Length > 0 || anim.Pack || Look(anim.ModName) ? found : string.Empty;

        bool Look(string text)
        {
            foreach (var token in new Phrase(text).Tokens)
            {
                if (Other.Contains(token.Text))
                    return false;
                if (!Openings.TryGetValue(token.Text, out var opening) || opening == found)
                    continue;
                if (found.Length > 0)
                    return false;
                found = opening;
            }

            return true;
        }
    }
}
