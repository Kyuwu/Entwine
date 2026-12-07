using System;
using System.Collections.Generic;
using System.Text;

namespace Entwine.Companions;

/// <summary> What a companion wears and how its body is made. </summary>
public enum CompanionLook
{
    /// <summary> A copy of the user's own character as it looks at the moment the companion is summoned. </summary>
    Me,

    /// <summary> One of the user's Glamourer designs. </summary>
    Design,

    /// <summary> Left alone: the game's own copy of the user's character, and whatever Glamourer does by itself for the companion's name. </summary>
    Leave,

    /// <summary> A look somebody saved to a file for the user (an MCDF from Lightless or Mare): its mods, its glamour and its body (see <see cref="CompanionConfig.LookFile"/>). </summary>
    File,
}

/// <summary> Which Penumbra collection a companion's mods come from. </summary>
public enum CompanionCollection
{
    /// <summary> The collection the user's own character uses. </summary>
    Mine,

    /// <summary> One of the user's collections. </summary>
    Chosen,

    /// <summary> Left alone: whatever Penumbra assigns to the companion's name by itself. </summary>
    Leave,
}

/// <summary> Which Customize+ profile shapes a companion's body. </summary>
public enum CompanionProfile
{
    /// <summary> None from here: whatever Customize+ does by itself for the companion's name. </summary>
    Leave,

    /// <summary> The profile that is active on the user's own character. </summary>
    Mine,

    /// <summary> One of the user's profiles. </summary>
    Chosen,
}

/// <summary> When a companion turns its head toward the user. </summary>
public enum CompanionGaze
{
    /// <summary> It looks where its animation has it look. </summary>
    Never,

    /// <summary> While it is the user's target. </summary>
    WhenTargeted,

    /// <summary> Whenever the user is in front of it or beside it. </summary>
    Always,
}

/// <summary>
/// One companion as it is saved: a character of the user's own making that can be summoned beside them. Its parts
/// for linking are an ordinary setup saved under its name (Configuration.SetupFor); this is everything else.
/// </summary>
[Serializable]
public class CompanionConfig
{
    /// <summary> As many companions as can be saved. </summary>
    public const int MaxSaved = 12;

    /// <summary> As many as can be out at once. </summary>
    public const int MaxOut = 4;

    /// <summary> The companion's name in the game. Glamourer and Penumbra know it by this name too. </summary>
    public string Name { get; set; } = string.Empty;

    public CompanionLook Look { get; set; } = CompanionLook.Me;

    /// <summary> The Glamourer design while <see cref="Look"/> is a design, and its name as it was when chosen, to show while Glamourer is away. </summary>
    public Guid Design { get; set; }

    public string DesignName { get; set; } = string.Empty;

    public CompanionCollection Collection { get; set; } = CompanionCollection.Mine;

    public Guid CollectionId { get; set; }

    public string CollectionName { get; set; } = string.Empty;

    public CompanionProfile Profile { get; set; } = CompanionProfile.Leave;

    public Guid ProfileId { get; set; }

    public string ProfileName { get; set; } = string.Empty;

    /// <summary> Keeps a spot near the user and walks along. Off: it stays where it is. </summary>
    public bool Follows { get; set; } = true;

    /// <summary> Comes back by itself after a zone change, which removes every character made on this computer. </summary>
    public bool StaysThroughZones { get; set; } = true;

    /// <summary> Plays the emotes the user's own character starts. </summary>
    public bool Mirrors { get; set; }

    /// <summary> The emote or pose last picked for it, by its row in the game's Emote sheet; 0 for none. </summary>
    public uint Emote { get; set; }

    /// <summary> When it turns its head toward the user. </summary>
    public CompanionGaze LooksAtMe { get; set; } = CompanionGaze.WhenTargeted;

    /// <summary>
    /// Whenever the user starts an emote, it is put exactly where the user stands, facing the same way, and plays its
    /// emote from the start (the user's own with <see cref="Mirrors"/>, otherwise the one picked for it), so that
    /// animations made for two characters line up. Off until the user switches it on.
    /// </summary>
    public bool StandsInMe { get; set; }

    /// <summary> The MCDF file its look comes from while <see cref="Look"/> is <see cref="CompanionLook.File"/>: a full path on this computer. </summary>
    public string LookFile { get; set; } = string.Empty;

    /// <summary> What it does when somebody pets it on this screen: nothing, a lean of its head into the hand, or that and now and then a small happy emote. </summary>
    public CompanionReaction Reacts { get; set; } = CompanionReaction.Lean;

    /// <summary> While it follows, it walks right beside the user's free hand and holds it, at the user's pace, and keeps holding when they stop. </summary>
    public bool HandInHand { get; set; }

    /// <summary> The emotes and poses on its wheel, by their rows in the game's Emote sheet, in order; null for the ready-made ones. </summary>
    public List<uint>? Wheel { get; set; }

    /// <summary>
    /// Entwine assigned a collection to this companion's name in Penumbra, which Penumbra remembers. With the choice
    /// back on "Penumbra's own choice", that assignment is taken away again the next time the companion is out.
    /// </summary>
    public bool CollectionAssigned { get; set; }

    /// <summary> Forces every value into a safe range, as for anything that comes from a file. </summary>
    public void Sanitize()
    {
        Name = CompanionNames.Tidy(Name);
        DesignName = Short(DesignName);
        CollectionName = Short(CollectionName);
        ProfileName = Short(ProfileName);
        if (!Enum.IsDefined(Look))
            Look = CompanionLook.Me;
        if (!Enum.IsDefined(Collection))
            Collection = CompanionCollection.Mine;
        if (!Enum.IsDefined(Profile))
            Profile = CompanionProfile.Leave;
        if (!Enum.IsDefined(LooksAtMe))
            LooksAtMe = CompanionGaze.WhenTargeted;
        if (!Enum.IsDefined(Reacts))
            Reacts = CompanionReaction.Lean;
        LookFile = (LookFile ?? string.Empty).Trim();
        if (LookFile.Length > 1024)
            LookFile = string.Empty;
        Wheel = CompanionWheel.Tidy(Wheel);

        // A choice without the thing chosen is no choice.
        if (Look == CompanionLook.Design && Design == Guid.Empty)
            Look = CompanionLook.Me;
        if (Look == CompanionLook.File && LookFile.Length == 0)
            Look = CompanionLook.Me;
        if (Collection == CompanionCollection.Chosen && CollectionId == Guid.Empty)
            Collection = CompanionCollection.Mine;
        if (Profile == CompanionProfile.Chosen && ProfileId == Guid.Empty)
            Profile = CompanionProfile.Leave;
    }

    private static string Short(string? text)
    {
        text = (text ?? string.Empty).Trim();
        return text.Length > 80 ? text[..80] : text;
    }

    /// <summary>
    /// Tidies a saved list: no empty entries, no name twice, no name that is no name, and no more than can be saved.
    /// The first of two with one name stays.
    /// </summary>
    public static List<CompanionConfig> SanitizeAll(List<CompanionConfig>? list)
    {
        var kept = new List<CompanionConfig>();
        foreach (var entry in list ?? [])
        {
            if (entry == null || kept.Count >= MaxSaved)
                continue;

            entry.Sanitize();
            if (!CompanionNames.IsValid(entry.Name) || kept.Exists(other => CompanionNames.Same(other.Name, entry.Name)))
                continue;

            kept.Add(entry);
        }

        return kept;
    }
}

/// <summary>
/// Names for companions. A companion is a player character to the game and to Glamourer and Penumbra, which only
/// know a character by a name shaped like a player's: two words of letters, each beginning with a capital. So a
/// companion's name is kept to that shape, and Glamourer and Penumbra then list it like any other character.
/// </summary>
public static class CompanionNames
{
    /// <summary> The game's own limits for a player's name. </summary>
    public const int MostLetters = 20;

    public const int WordLeast = 2;
    public const int WordMost = 15;

    private static readonly string[] Ready = ["Companion One", "Companion Two", "Companion Three", "Companion Four", "Companion Five", "Companion Six",
        "Companion Seven", "Companion Eight", "Companion Nine", "Companion Ten", "Companion Eleven", "Companion Twelve"];

    public static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// What was typed, made into a name as far as that goes: only letters, apostrophes and hyphens, single spaces, and
    /// a capital at the start of each word. It may still be no name (one word, say); <see cref="IsValid"/> tells.
    /// </summary>
    public static string Tidy(string? typed)
    {
        var text = new StringBuilder();
        var startOfWord = true;
        foreach (var letter in typed ?? string.Empty)
        {
            if (letter == ' ')
            {
                if (text.Length > 0 && text[^1] != ' ')
                    text.Append(' ');
                startOfWord = true;
                continue;
            }

            // The game allows the plain letters, an apostrophe and a hyphen, and nothing else.
            var plain = letter is >= 'a' and <= 'z' or >= 'A' and <= 'Z';
            if (!plain && (letter is not ('\'' or '-') || startOfWord))
                continue;

            text.Append(startOfWord ? char.ToUpperInvariant(letter) : letter);
            startOfWord = false;
            if (text.Length >= 32)
                break;
        }

        return text.ToString().TrimEnd();
    }

    /// <summary> True for a name the game would give a player: two words of 2 to 15 letters, 20 letters at most without the space. </summary>
    public static bool IsValid(string name) => Problem(name).Length == 0;

    /// <summary> What keeps a name from being one, in words for the window; empty when it is fine. </summary>
    public static string Problem(string name)
    {
        if (name != Tidy(name))
            return "Only letters, with a capital at the start of each word.";

        var words = name.Split(' ');
        if (words.Length != 2)
            return "Two words, like a character's name: Mira Sol.";

        foreach (var word in words)
        {
            if (word.Length < WordLeast)
                return "Each word needs at least two letters.";
            if (word.Length > WordMost)
                return "Each word can have fifteen letters at most.";
        }

        return words[0].Length + words[1].Length > MostLetters ? "Twenty letters at most." : string.Empty;
    }

    /// <summary> A ready-made name none of these has yet. </summary>
    public static string Suggest(IEnumerable<string> taken)
    {
        var used = new List<string>(taken);
        foreach (var name in Ready)
        {
            if (!used.Exists(other => Same(other, name)))
                return name;
        }

        return Ready[0];
    }
}
