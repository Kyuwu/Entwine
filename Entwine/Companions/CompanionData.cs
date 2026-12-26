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

/// <summary> Whether a companion turns toward the user, with its head and eyes too. </summary>
public enum CompanionGaze
{
    /// <summary> It looks where its animation has it look, and keeps facing where it is. </summary>
    Never,

    /// <summary> Only in older settings: while it was picked in Entwine. Read as <see cref="Always"/>. </summary>
    WhenTargeted,

    /// <summary> Whenever the user is in front of it or beside it. </summary>
    Always,
}

/// <summary> One companion as it is saved: a character of the user's own making that can be summoned beside them. </summary>
[Serializable]
public class CompanionConfig
{
    /// <summary> As many companions as can be saved. </summary>
    public const int MaxSaved = 12;

    /// <summary> As many as can be out at once. </summary>
    public const int MaxOut = 4;

    /// <summary> The companion's name in the game. </summary>
    public string Name { get; set; } = string.Empty;

    public CompanionLook Look { get; set; } = CompanionLook.Me;

    /// <summary> The Glamourer design while <see cref="Look"/> is a design, and its name as it was when chosen, to show while Glamourer is away. </summary>
    public Guid Design { get; set; }

    public string DesignName { get; set; } = string.Empty;

    public CompanionCollection Collection { get; set; } = CompanionCollection.Mine;

    public Guid CollectionId { get; set; }

    public string CollectionName { get; set; } = string.Empty;

    /// <summary> The Customize+ profile of its body. Companions made since it can be picked take the user's own (see CompanionService.New), as their look and collection do; ones saved before keep Customize+'s own choice. </summary>
    public CompanionProfile Profile { get; set; } = CompanionProfile.Leave;

    public Guid ProfileId { get; set; }

    public string ProfileName { get; set; } = string.Empty;

    /// <summary> Keeps a spot near the user and walks along. </summary>
    public bool Follows { get; set; } = true;

    /// <summary> How far the user gets before it comes along, in metres, and how far it then trails behind them. </summary>
    public float FollowDistance { get; set; } = FollowLeast;

    /// <summary> The least and the most that can be. </summary>
    public const float FollowLeast = 2f, FollowMost = 10f;

    /// <summary> A follow distance brought within what it can be. </summary>
    public static float FollowWithin(float distance) => float.IsFinite(distance) ? Math.Clamp(distance, FollowLeast, FollowMost) : FollowLeast;

    /// <summary> Plays the emotes the user's own character starts. </summary>
    public bool Mirrors { get; set; }

    /// <summary> The emote or pose last picked for it, by its row in the game's Emote sheet; 0 for none. </summary>
    public uint Emote { get; set; }

    /// <summary> When it turns its head toward the user. </summary>
    public CompanionGaze LooksAtMe { get; set; } = CompanionGaze.Always;

    /// <summary> Whenever the user starts an emote, it is put exactly where the user stands. </summary>
    public bool StandsInMe { get; set; }

    /// <summary> The MCDF file its look comes from while <see cref="Look"/> is <see cref="CompanionLook.File"/>: a full path on this computer. </summary>
    public string LookFile { get; set; } = string.Empty;

    /// <summary> What it does when somebody pets it on this screen: nothing, a lean of its head into the hand, or that and now and then a small happy emote. </summary>
    public CompanionReaction Reacts { get; set; } = CompanionReaction.Lean;

    /// <summary> While it follows, it walks right beside the user's free hand and holds it, at the user's pace, and keeps holding when they stop. </summary>
    public bool HandInHand { get; set; }

    /// <summary> The emotes and poses on its wheel, by their rows in the game's Emote sheet, in order; null for the ready-made ones. </summary>
    public List<uint>? Wheel { get; set; }

    /// <summary> Entwine assigned a collection to this companion's name in Penumbra, which Penumbra remembers. </summary>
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
        if (LooksAtMe != CompanionGaze.Never)
            LooksAtMe = CompanionGaze.Always;
        if (!Enum.IsDefined(Reacts))
            Reacts = CompanionReaction.Lean;
        FollowDistance = FollowWithin(FollowDistance);
        LookFile = (LookFile ?? string.Empty).Trim();
        if (LookFile.Length > 1024)
            LookFile = string.Empty;
        Wheel = CompanionWheel.Tidy(Wheel);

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

    /// <summary> Tidies a saved list: no empty entries, no name twice, no name that is no name, and no more than can be saved. </summary>
    public static List<CompanionConfig> SanitizeAll(List<CompanionConfig>? list)
    {
        var kept = new List<CompanionConfig>();
        foreach (var entry in list ?? [])
        {
            if (entry == null || kept.Count >= MaxSaved)
                continue;

            entry.Sanitize();
            if (!CompanionNames.IsAny(entry.Name) || kept.Exists(other => CompanionNames.Same(other.Name, entry.Name)))
                continue;

            kept.Add(entry);
        }

        return kept;
    }
}

/// <summary> What a player's name looks like in the user's game. Glamourer and Customize+ only take a companion whose name is one. </summary>
public enum NameRule
{
    /// <summary> A first and a last name in plain letters: Mira Sol. </summary>
    TwoWords,

    /// <summary> The Chinese game: one word of up to six characters, Chinese ones or plain letters. </summary>
    OneWord,
}

/// <summary> Names for companions. </summary>
public static class CompanionNames
{
    /// <summary> The most characters of a name of one word. </summary>
    public const int OneWordMost = 6;

    /// <summary> The game's own limits for a player's name. </summary>
    public const int MostLetters = 20;

    public const int WordLeast = 2;
    public const int WordMost = 15;

    private static readonly string[] Ready = ["Companion One", "Companion Two", "Companion Three", "Companion Four", "Companion Five", "Companion Six",
        "Companion Seven", "Companion Eight", "Companion Nine", "Companion Ten", "Companion Eleven", "Companion Twelve"];

    /// <summary> The same for a game whose names are one word. The last ones are Chinese, should a game take no plain letters alone. </summary>
    private static readonly string[] ReadyOneWord = ["Luna", "Mira", "Aria", "Nova", "Lina", "Rosa", "Vera", "Nina", "Iris", "Juno", "Mina", "Yuna",
        "\u5C0F\u6708", "\u5C0F\u96EA", "\u5C0F\u661F", "\u5C0F\u82B1", "\u5C0F\u96E8", "\u5C0F\u4E91", "\u5C0F\u96C5", "\u5C0F\u6674", "\u5C0F\u590F", "\u5C0F\u79CB", "\u5C0F\u51AC", "\u5C0F\u6625"];

    /// <summary> Which names a game has, by asking it about a few; null when it takes none of them, so nothing can be told. </summary>
    public static NameRule? RuleOf(Func<string, bool> takes)
        => takes(Ready[0]) ? NameRule.TwoWords : Array.Exists(ReadyOneWord, name => takes(name)) ? NameRule.OneWord : null;

    private static bool IsChinese(char letter) => letter is >= '\u4E00' and <= '\u9FFF' or '\u00B7';

    public static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary> What was typed, made into a name as far as that goes: only letters, Chinese characters, apostrophes and hyphens, single spaces, and a capital at the start of each word. </summary>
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

            var plain = letter is >= 'a' and <= 'z' or >= 'A' and <= 'Z' || IsChinese(letter);
            if (!plain && (letter is not ('\'' or '-') || startOfWord))
                continue;

            text.Append(startOfWord ? char.ToUpperInvariant(letter) : letter);
            startOfWord = false;
            if (text.Length >= 32)
                break;
        }

        return text.ToString().TrimEnd();
    }

    /// <summary> True for a name the game would give a player: two words of 2 to 15 letters, 20 letters at most without the space, or one word by the other rule. </summary>
    public static bool IsValid(string name, NameRule rule = NameRule.TwoWords) => Problem(name, rule).Length == 0;

    /// <summary> True for a name of either kind: what is saved or comes from a pair is kept, whichever game it was made in. </summary>
    public static bool IsAny(string name) => IsValid(name) || IsValid(name, NameRule.OneWord);

    /// <summary> What keeps a name from being one, in words for the window; empty when it is fine. </summary>
    public static string Problem(string name, NameRule rule = NameRule.TwoWords)
    {
        if (rule == NameRule.OneWord)
        {
            return name.Length is 0 or > OneWordMost || name != Tidy(name) || name.AsSpan().ContainsAny(' ', '\'', '-')
                ? "One word of up to six characters, like names in your game: Luna."
                : string.Empty;
        }

        if (name != Tidy(name) || name.AsSpan().ContainsAnyExceptInRange(' ', 'z'))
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

    /// <summary> A ready-made name none of these has yet, and that the game takes where it is asked. </summary>
    public static string Suggest(IEnumerable<string> taken, NameRule rule = NameRule.TwoWords, Func<string, bool>? takes = null)
    {
        var used = new List<string>(taken);
        var ready = rule == NameRule.OneWord ? ReadyOneWord : Ready;
        foreach (var name in ready)
        {
            if (!used.Exists(other => Same(other, name)) && takes?.Invoke(name) != false)
                return name;
        }

        return ready[0];
    }
}
