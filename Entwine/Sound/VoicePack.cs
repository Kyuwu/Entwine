using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Entwine.Sound;

/// <summary> One moan found in a recording, one channel at the mixer's rate, and how it sounds: how loud, how high (0 for breath) and how bright. </summary>
internal sealed record VoicePiece(short[] Samples, float Loud, float Pitch, float Bright)
{
    public float Seconds => Samples.Length / (float)SoundVoice.MixRate;

    /// <summary> Where in the pack it comes, also counting those that were not taken: one higher than the moan right before it in the performance. </summary>
    public int Order { get; init; }
}

/// <summary> Makes a voice of a folder with recordings: long ones are cut at their silences into single moans, each goes to a part of the round by what its file or folder is called,
/// or by how it sounds, and those stay that sound most like one person. Kept as small WAV files with a note beside them. </summary>
internal static class VoicePack
{
    /// <summary> As many moans as a part of the round keeps, and as few as make a voice at all. </summary>
    public const int MostEach = 16, LeastInAll = 6;

    /// <summary> With fewer than this many of its own a part of the round also draws from the one nearest to it. </summary>
    public const int EnoughEach = 4;

    /// <summary> As long as a recording is read, in seconds, and as large as its file may be, in bytes. </summary>
    public const float LongestFile = 240f;
    public const long LargestFile = 128L * 1024 * 1024;

    /// <summary> How short and how long a single moan may be, in seconds; and how long a silence between two is at the least. </summary>
    public const float Shortest = 0.30f, Longest = 2.8f, Silence = 0.10f;

    /// <summary> How long the breath after a moan is at the most, and how short a sound of its own in it, in seconds. </summary>
    private const float Breath = 0.45f, ShortBreath = 0.20f;

    /// <summary> As many moans as are kept in one run of a performance; as many as are looked at in one stretch, so that a run finds room beside one that is refused; as many stretches as one file
    /// gives, and as many moans as are held to choose from for one part of the round. </summary>
    private const int Run = MostEach / 2, Stretch = 3 * Run / 2, StretchesEach = 4, KeptEach = 8 * Stretch;

    /// <summary> What the list of a voice is called, inside its folder. </summary>
    public const string NoteName = "voice.json";

    private const int Rate = SoundVoice.MixRate;

    /// <summary> What a voice of the user's own says of itself. </summary>
    internal sealed class Note
    {
        public int V { get; set; } = 1;
        public string Name { get; set; } = string.Empty;
    }

    // ---- which part of the round a file is for ----

    /// <summary> What holds no moans, by the name of a file or a folder, unless "no" or "without" goes before it. </summary>
    private static readonly string[] Leave =
    [
        "dialog", "adlib", "talk", "speech", "script", "sentence", "word", "words", "lines", "voiceline", "phrase", "quote", "spoken", "speak", "narrat", "dirtytalk", "pillowtalk", "sweettalk", "joi", "kiss", "lick", "slurp", "throatpie", "swallow",
        "gulp", "spit", "laugh", "giggl", "cry", "crying", "sob", "reaction", "blooper", "intro", "outro", "unedited", "music", "song", "bgm", "plap", "slap", "spank", "clap", "squelch", "vibrat", "burp", "cough",
        "sneez", "snor",
    ];

    /// <summary> The same, but only for a file: a folder called Samples is where the sounds are. </summary>
    private static readonly string[] LeaveFile = ["sample", "samples", "preview", "previews", "demo", "demos", "trailer", "promo", "teaser", "showcase"];

    /// <summary> A voice that is said to be young is never taken, nor what is said to be against somebody's will, nor any part of a pack that is called so. </summary>
    private static readonly string[] Young =
        ["young", "teen", "preteen", "tween", "child", "kid", "kids", "loli", "shota", "school", "highschool", "underage", "minor", "minors", "toddler", "kiddie", "kiddy", "littlegirl", "littleboy", "lala"];

    private static readonly string[] Unwilling = ["reluctant", "noncon", "dubcon", "rape", "rapes", "raped", "raping", "rapist", "forced", "unwilling", "molest", "yamete"];

    /// <summary> The same in Japanese and Chinese, found anywhere in a name; "○" stands for a letter that was left out on purpose. Students of a university (大学生) are adults. </summary>
    private static readonly Regex YoungSigns = new("ロリ|(?<![とぺぽちほそこけ])ろり|(?<!エ)ロ○|ショタ|しょた|幼|少女|少年|[女男園小]児|児童|未成年|小学|中学|高校|校生|学[校園]|女子[校高○]|(?<!大)学生|[小中高]○生|生徒|スクール|(?<!エイ|ナイン)ティーン|ガキ|子供|子ども|こども|(?<!姉)妹|萝莉|蘿莉|正太|[初高]中生|[女儿兒]童", RegexOptions.CultureInvariant);
    private static readonly Regex UnwillingSigns = new("無理|むりやり|ムリヤリ|(?<!機)嫌|いや(?!らし|し|す|さ|つ)|(?<![ァ-ヶー])イヤ(?!ホ|フォ|リング|ラシ)|だめ|ダメ(?!ージ)|駄目|やめ[てろ]|止めて|許して|ゆるして|助けて|たすけて|ひどい|酷い|痛|泣|強[制迫○]|[凌陵][辱○]|レ[イ○]プ|レイ○|[姦奸犯脅襲]|輪○|監禁|拉致|夜這い|催眠(?!音声)|リョナ", RegexOptions.CultureInvariant);

    /// <summary> Pupils by two letters, where a name is Japanese besides: anywhere else those are somebody's initials. </summary>
    private static readonly string[] YoungLetters = ["jk", "jks", "jc", "jcs", "js"];

    /// <summary> What holds no moans in Japanese packs, unless it says there is none of it ("セリフなし"), and which part of a round the others are for. イキ is no climax inside a name, as ダイキ. </summary>
    private static readonly Regex LeaveSigns = new("((?<!カ)フェラ|(?<!エ)キス(?!ト)|チュッ|舐め|しゃぶ|ゴックン|ごっくん|言いながら|台詞|セリフ|せりふ|会話|パイズリ|手コキ|寝息|笑[いう]|うふふ|あはは)(?!な[しい]|ナシ|無|抜き)", RegexOptions.CultureInvariant);
    private static readonly (Regex Sign, VoiceStage Stage)[] StageSigns =
    [
        (new("絶頂後|事後|呼吸|吐息", RegexOptions.CultureInvariant), VoiceStage.After), (new("絶頂(?!し(ちゃ|そう|て))|((?<![ァ-ヶー])|(?<=メス|ナカ|クリ))イキ(?![ャュョ])", RegexOptions.CultureInvariant), VoiceStage.Peak),
        (new("激し(?!く(?!喘|あえ|息)|いの|すぎ)", RegexOptions.CultureInvariant), VoiceStage.High), (new("潜め|控えめ", RegexOptions.CultureInvariant), VoiceStage.Soft), (new("ノーマル", RegexOptions.CultureInvariant), VoiceStage.Full),
    ];

    /// <summary> What a moan is called there, and what else says that a name is of a sound: not "my voice" or "my son" in the middle of a line. </summary>
    private static readonly Regex MoanSigns = new("喘(?![いがえ])|あえ[ぎぐ]|アエギ", RegexOptions.CultureInvariant), SoundSigns = new("息(?!子|を|が)|声(?![がをもはでっ出])|ピストン(?!し)|呻|うめ[きく]", RegexOptions.CultureInvariant);

    /// <summary> The letters of which "あっ" and "はぁはぁ" are made; what is written in the place of a letter left out on purpose; and a number in front of a name with who it is, as "（女性42）". </summary>
    private const string Gasps = "ぁあぃうぅえぇおぉんっはひふほゃゅァアィウゥエェオォンッハヒフホャュ";
    private static readonly Regex Hidden = new("[●〇◯×✕*]", RegexOptions.CultureInvariant), Numbered = new(@"^\s*\([^)]*\d\s*\)", RegexOptions.CultureInvariant);

    private static readonly Regex YoungAge = new(@"(?<!\d)(\d|1[0-7])[\s_-]*(yo\b|y/o|(yrs?|years?)[\s_-]*old|[歳才岁])|(?<!\d)1\d代|(thir|four|fif|six|seven)teen[\s_-]*(yo\b|(yrs?|years?)[\s_-]*old)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary> Words that are often written as two. </summary>
    private static readonly HashSet<string> Joined = new(StringComparer.Ordinal)
        { "blowjob", "blowjobs", "deepthroat", "deepthroats", "throatpie", "throatpies", "adlib", "adlibs", "highschool", "underage", "underaged", "noncon", "dubcon", "littlegirl", "littleboy" };

    private static readonly string[] BusyWords = ["blowjob", "bj", "bjs", "oral", "gag", "suck", "deepthroat"], ShutWords = ["muffl", "hum", "humming", "mmm"];
    private static readonly string[] MoanWords = ["moan", "pant", "pants", "panting", "grunt", "groan", "gasp", "whimper", "climax", "orgasm"];
    private static readonly string[] PeakWords = ["climax", "cum", "cumming", "peak", "finish", "squirt", "orgasm"];
    private static readonly string[] AfterWords = ["after", "post", "afterglow", "sigh", "pant", "pants", "panting", "breath", "breathe", "breathing", "breaths", "exhal", "inhal", "relax", "rest"];
    private static readonly string[] HighWords = ["loud", "fast", "hard", "intens", "wild", "high", "strong", "rough", "heavy"];
    private static readonly string[] SoftWords = ["soft", "quiet", "gentle", "gently", "light", "slow", "weak", "low", "whisper", "breathy", "calm", "small", "sensual"];
    private static readonly string[] FullWords = ["medium", "normal", "basic", "mid", "mixed"];

    /// <summary> Words that only count when they stand alone: "cumbersome" is no climax, and a gentleman need not be gentle. </summary>
    private static readonly HashSet<string> Alone = new(StringComparer.Ordinal)
    {
        "word", "words", "lines", "cry", "crying", "sample", "samples", "preview", "previews", "demo", "demos", "trailer", "promo", "teaser", "showcase", "kid", "kids", "minor", "minors", "forced", "rape", "rapes", "raped", "bj", "bjs", "oral", "hum", "humming", "pant", "pants", "panting", "cum", "cumming", "peak",
        "jk", "jks", "jc", "jcs", "js", "after", "post", "rest", "breath", "breathe", "breathing", "breaths", "hard", "fast", "high", "gentle", "gently", "light", "low", "mid",
    };

    /// <summary> Names of folders that say nothing of what is in them: then the one above does. </summary>
    private static readonly HashSet<string> Plain = new(StringComparer.Ordinal)
        { "wav", "wavs", "ogg", "mp", "flac", "audio", "file", "files", "sound", "sounds", "sfx", "vox", "voice", "voices", "sample", "samples", "bit", "hz", "khz", "k", "new", "folder", "export", "exports", "master", "masters" };

    /// <summary> Which part of the round a file is for, by its own name, then by its folders, the nearest first; null where nothing says. "leave": it holds no moans, as talk or kisses,
    /// or is not to be taken. The path is inside the pack. "shared", "samples", "lines": what <see cref="Shared"/>, <see cref="Real"/> and <see cref="Lines"/> say of the whole pack. </summary>
    public static VoiceStage? StageOf(string path, out bool leave, int shared = 0, bool samples = false, bool lines = false)
    {
        leave = false;
        var (parts, japanese) = (Parts(path), IsJapanese(path));
        VoiceStage? found = null;
        var (moans, mouth, sounds) = (false, false, false);
        for (var i = parts.Length - 1; i >= 0; i--)
        {
            var itself = i == parts.Length - 1;
            var name = Plainly(itself ? Path.GetFileNameWithoutExtension(parts[i]) : parts[i]);
            var words = WordsOf(name);
            var (moan, busy, all) = (Has(words, MoanWords), Has(words, BusyWords), i < shared);
            var (gasps, title) = (MoanSigns.IsMatch(name), !itself && PackSigns.IsMatch(name));
            moans |= moan || (gasps && !all && !title);

            // "Moans and dirty talk" over the whole pack leaves out nothing: the folders in it do.
            var talk = (Has(words, Leave, unlessNot: true) && !(all && moan)) || (LeaveSigns.IsMatch(name) && !(all && (moans || gasps)));

            // A mouth that is busy but does not moan makes other sounds than a voice.
            var slurps = busy && !moans && !(all && (found != null || mouth));
            if (Refused(name, words, japanese) != null || talk || slurps || (itself && !samples && Has(words, LeaveFile)))
            {
                leave = true;
                return null;
            }

            if (all)
                continue;
            mouth |= busy || Has(words, ShutWords) || (words.Contains("mouth") && !words.Contains("open"));
            found ??= Named(words, moans) ?? (Array.FindIndex(StageSigns, sign => sign.Sign.IsMatch(name)) is var at && at >= 0 ? StageSigns[at].Stage : null);
            sounds |= (SoundSigns.IsMatch(name) && !title) || (itself && Numbered.Replace(name, string.Empty).Where(IsJapanese).All(Gasps.Contains));
        }

        // Where others say what they are, a Japanese name without a word for a sound is what is said in it.
        leave = lines && !(sounds || moans || mouth || found != null);

        // "Moan 01" in a folder called Climax is of the climax; with nothing else said it is just a moan. A mouth that is full goes before how loud it is.
        return mouth ? VoiceStage.Mouth : found ?? (moans ? VoiceStage.Full : null);
    }

    /// <summary> True where the names of a pack tell its sounds from what is said in the others: some of them say which part of a round they are for, or that they are moans. </summary>
    internal static bool Lines(IReadOnlyList<string> names, int shared) => names.Any(name => StageOf(name, out _, shared, samples: true) != null);

    private static bool IsJapanese(char letter) => letter is (>= 'ぁ' and <= 'ヶ') or (>= '一' and <= '鿿');

    private static bool IsJapanese(string name) => name.Any(IsJapanese);

    /// <summary> A name with each letter written one way: "ＪＫ" as "JK", "ﾛﾘ" as "ロリ", "レ●プ" as "レ○プ", and one where the two dots of "ビ" are a sign of their own, as from a Mac. </summary>
    private static string Plainly(string name)
    {
        try
        {
            return Hidden.Replace(name.Normalize(NormalizationForm.FormKC), "○");
        }
        catch (ArgumentException)
        {
            // Half a letter in it, which Windows allows in a file's name.
            return name;
        }
    }

    private static string[] Parts(string path) => path.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);

    private static VoiceStage? Named(List<string> words, bool moans)
        => Has(words, "after", "post", "afterglow") && Has(words, PeakWords) ? VoiceStage.After
            : words.Contains("orgasmic") ? VoiceStage.High
            : Has(words, PeakWords) ? VoiceStage.Peak
            : Has(words, AfterWords) && !(words.Contains("breathy") && moans) ? VoiceStage.After
            : Has(words, HighWords) ? VoiceStage.High
            : Has(words, SoftWords) ? VoiceStage.Soft
            : Has(words, FullWords) ? VoiceStage.Full
            : null;

    /// <summary> Why nothing that is called so is ever taken, in words for the user; null for any other name. </summary>
    private static string? Refused(string name, List<string> words, bool japanese)
        => IsYoung(name, words, japanese) ? "By its name this is a young voice. Entwine takes none."
            : Has(words, Unwilling) || UnwillingSigns.IsMatch(name) ? "By its name this is against somebody's will. Entwine takes none."
            : null;

    private static bool IsYoung(string name, List<string> words, bool japanese)
        => Has(words, Young) || (words.Contains("little") && words.Exists(word => word is "girl" or "girls" or "boy" or "boys" or "sister" or "sisters" or "sis"))
            || (japanese && Has(words, YoungLetters)) || YoungAge.IsMatch(name) || YoungSigns.IsMatch(name);

    /// <summary> The same for a folder that was picked: by its own name and by those of the pack it is in, a few folders up. Above it only a folder of the user's own, called School or Kids, is none
    /// of this, unless it says it is a pack or nothing below it says anything, as "WAV". </summary>
    public static string? Refused(string folder)
    {
        var (at, says, japanese) = (Path.TrimEndingDirectorySeparator(folder), false, IsJapanese(folder));
        for (var up = 0; up < 5 && Path.GetFileName(at) is { Length: > 0 } last; up++)
        {
            // The user's own name is none of a pack's.
            var above = Path.GetDirectoryName(at) ?? string.Empty;
            if (up > 0 && string.Equals(Path.GetFileName(above), "Users", StringComparison.OrdinalIgnoreCase))
                return null;

            var name = Plainly(last);
            var words = WordsOf(name);
            var refused = Refused(name, words, japanese);
            if (refused != null && !(says && IsOwn(name, words, japanese)))
                return refused;
            says |= words.Exists(word => !Plain.Contains(word));
            at = above;
        }

        return null;
    }

    /// <summary> True where nothing of a name is refused but a school or children, and it says nothing of sounds: so a user may call a folder for other things. </summary>
    private static bool IsOwn(string name, List<string> words, bool japanese)
    {
        var rest = Own.Replace(name, " ");
        return Refused(rest, WordsOf(rest), japanese) == null && !Has(words, PackWords) && !Has(words, MoanWords) && Named(words, false) == null && !PackSigns.IsMatch(name) && !MoanSigns.IsMatch(name) && !SoundSigns.IsMatch(name);
    }

    private static readonly Regex Own = new(@"(?<![a-z])(school|kids?|child(ren)?)(?![a-z])|[小中高]?学校|(小学|中学|高校)(?![生○])|子供|子ども", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary> What the title of a pack has in it: of a folder called so the names inside tell more than it does. </summary>
    private static readonly string[] PackWords = ["voice", "vox", "asmr", "pack", "audio", "sound", "girl", "female", "sfx"];
    private static readonly Regex PackSigns = new("ボイス|音声|素材", RegexOptions.CultureInvariant);

    private static bool Has(List<string> words, params string[] any) => Has(words, any, unlessNot: false);

    /// <summary> True when one of these is among the words, as its beginning or, for some, only whole. "unlessNot": not where the name says there is none of it, as "no talk or music". </summary>
    private static bool Has(List<string> words, string[] any, bool unlessNot)
    {
        var (none, was) = (0, false);
        for (var i = 0; i < words.Count; i++)
        {
            var word = words[i];
            if (word is "no" or "without")
            {
                (none, was) = (i > 0 && words[i - 1] is "oh" or "yes" ? 0 : 2, false);
                continue;
            }

            if (word is "or" or "nor" or "and")
            {
                none = was ? 2 : 0;
                continue;
            }

            was = none-- > 0;
            if (!(unlessNot && was) && Array.Exists(any, wanted => word == wanted || (!Alone.Contains(wanted) && word.StartsWith(wanted, StringComparison.Ordinal))))
                return true;
        }

        return false;
    }

    /// <summary> The words of a name, in their order: split at everything that is no letter, before a capital that begins one ("BJs" stays whole), and between our letters and
    /// Japanese ones. </summary>
    internal static List<string> WordsOf(string name)
    {
        var words = new List<string>();
        var word = new StringBuilder();
        for (var i = 0; i <= name.Length; i++)
        {
            var letter = i < name.Length && char.IsLetter(name[i]);
            var begins = i > 0 && letter && char.IsUpper(name[i])
                && (char.IsLower(name[i - 1]) || (i + 1 < name.Length && char.IsLower(name[i + 1]) && !(name[i + 1] == 's' && (i + 2 == name.Length || !char.IsLower(name[i + 2])))));
            begins |= i > 0 && letter && IsJapanese(name[i]) != IsJapanese(name[i - 1]);
            if ((!letter || begins) && word.Length > 0)
            {
                words.Add(word.ToString());
                word.Clear();
            }

            if (letter)
                word.Append(char.ToLowerInvariant(name[i]));
        }

        // "Blow Job", "Ad-Libs", "Non-Consensual": one word, however it is written.
        for (var i = 0; i + 1 < words.Count; i++)
        {
            var one = words[i] is "non" or "dub" && words[i + 1].StartsWith("consen", StringComparison.Ordinal) ? words[i] + "con" : words[i] + words[i + 1];
            if (!Joined.Contains(one))
                continue;
            words[i] = one;
            words.RemoveAt(i + 1);
        }

        return words;
    }

    /// <summary> How many folders all of these recordings have in common, from the outside in. </summary>
    internal static int Shared(IReadOnlyList<string> names)
    {
        if (names.Count == 0)
            return 0;

        var folders = names.Select(name => Parts(name)[..^1]).ToList();
        var depth = 0;
        while (folders.All(one => one.Length > depth && string.Equals(one[depth], folders[0][depth], StringComparison.OrdinalIgnoreCase)))
            depth++;
        return depth;
    }

    // ---- cutting and measuring ----

    /// <summary> Any recording as one channel at the mixer's rate. </summary>
    internal static float[] OneChannel(SoundClip clip)
    {
        var (channels, frames) = (Math.Max(clip.Channels, 1), clip.Samples.Length / Math.Max(clip.Channels, 1));
        var made = new float[(int)((long)frames * Rate / Math.Max(clip.Rate, 1))];
        var step = clip.Rate / (double)Rate;
        for (var k = 0; k < made.Length; k++)
        {
            var at = k * step;
            var i = Math.Min((int)at, frames - 1);
            var (j, part) = (Math.Min(i + 1, frames - 1), (float)(at - i));
            var (one, two) = (0f, 0f);
            for (var c = 0; c < channels; c++)
            {
                one += clip.Samples[i * channels + c];
                two += clip.Samples[j * channels + c];
            }

            made[k] = (one + (two - one) * part) / channels;
        }

        return made;
    }

    /// <summary> Where the single sounds of a recording are, in samples: between silences, none shorter or longer than a moan. "End": as far as the breath after it goes, before
    /// anything else begins. </summary>
    internal static List<(int From, int To, int End)> Cuts(float[] samples)
    {
        const int frame = Rate / 100;
        var count = samples.Length / frame;
        var pieces = new List<(int, int, int)>();
        if (count < 10)
            return pieces;

        var level = new float[count];
        for (var i = 0; i < count; i++)
        {
            var sum = 0d;
            for (var k = i * frame; k < (i + 1) * frame; k++)
                sum += samples[k] * samples[k];
            level[i] = (float)Math.Sqrt(sum / frame);
        }

        var sorted = level.ToArray();
        Array.Sort(sorted);
        var loud = sorted[(int)(0.97f * (count - 1))];
        if (loud < 1e-4f)
            return pieces;

        // Quiet is 22 dB under the loud parts. What hisses all along lifts that, but never so far that the moans themselves go under.
        var quiet = MathF.Max(loud * 0.0794f, MathF.Min(sorted[(int)(0.03f * (count - 1))] * 2.2f, loud * 0.35f));
        var runs = new List<(int First, int Last)>();
        const int gap = (int)(Silence * 100f);
        for (var at = 0; at < count; at++)
        {
            if (level[at] <= quiet)
                continue;

            var last = at;
            for (var ahead = at; ahead < count && ahead - last <= gap; ahead++)
            {
                if (level[ahead] > quiet)
                    last = ahead;
            }

            runs.Add((at, last + 1));
            at = last + 1;
        }

        for (var i = 0; i < runs.Count; i++)
        {
            var (first, last) = runs[i];
            if ((last - first) / 100f is < Shortest or > Longest)
                continue;

            // A little of the quiet round it goes along, never any of its neighbours.
            var from = Math.Max(first - 3, i > 0 ? runs[i - 1].Last : 0);
            var to = Math.Min(last + 8, i + 1 < runs.Count ? runs[i + 1].First - 3 : count);
            pieces.Add((from * frame, to * frame, Math.Max(to, BreathAfter(i)) * frame));
        }

        return pieces;

        // What follows belongs to the breath only where it is short, over in time and far quieter than the moan; anything else is the next sound, and the breath ends before it.
        int BreathAfter(int i)
        {
            var end = Math.Min(runs[i].Last + (int)(Breath * 100f), count);
            for (var next = i + 1; next < runs.Count && runs[next].First - 3 < end; next++)
            {
                var (first, last) = runs[next];
                if (last - first >= ShortBreath * 100f || last + 5 > end || level[first..last].Max() > 0.5f * level[runs[i].First..runs[i].Last].Max())
                    return first - 3;
            }

            return end;
        }
    }

    /// <summary> One moan measured; null for one that is cut flat at the top, or that has clicks and spit in it: that is heard as a crackle. </summary>
    internal static VoicePiece? Measure(ReadOnlySpan<float> samples)
    {
        var peak = 0f;
        foreach (var sample in samples)
            peak = MathF.Max(peak, MathF.Abs(sample));
        if (samples.Length < Rate / 5 || peak < 0.003f)
            return null;

        // Cut flat: much of it at the very top, and there it stands still for eight samples or more, which no wave of a voice does.
        var (top, still, flats, jump) = (0, 0, 0, 0f);
        for (var i = 1; i < samples.Length; i++)
        {
            var step = MathF.Abs(samples[i] - samples[i - 1]);
            var high = MathF.Abs(samples[i]);
            jump = MathF.Max(jump, step);
            top += high >= 0.997f * peak ? 1 : 0;
            still = high >= 0.9f * peak && step <= 0.0005f * peak ? still + 1 : 0;
            flats += still == 7 ? 1 : 0;
        }

        if ((top > 0.0004f * samples.Length + 2 && flats >= 3) || jump > 0.62f * peak)
            return null;

        var (tops, bright) = Highs(samples);
        if (Enumerable.Range(0, tops.Length).Count(at => Clicks(tops, at, peak)) > 7f * samples.Length / Rate + 1f)
            return null;

        return new VoicePiece(As16Bit(samples), Loudest(samples), PitchOf(samples), bright);
    }

    /// <summary> Samples as they are kept, 16 bits each. </summary>
    private static short[] As16Bit(ReadOnlySpan<float> samples)
    {
        var made = new short[samples.Length];
        for (var i = 0; i < made.Length; i++)
            made[i] = (short)MathF.Round(Math.Clamp(samples[i], -1f, 1f) * short.MaxValue);
        return made;
    }

    /// <summary> What is above some 5 kHz: the most of it a millisecond at a time, and its share of the whole. </summary>
    private static (float[] Tops, float Bright) Highs(ReadOnlySpan<float> samples)
    {
        var tops = new float[samples.Length / Tick];
        var (first, second, energy, all) = (new HighPass(5000f), new HighPass(5000f), 0d, 1e-9);
        for (var i = 0; i < tops.Length * Tick; i++)
        {
            var high = second.Next(first.Next(samples[i]));
            tops[i / Tick] = MathF.Max(tops[i / Tick], MathF.Abs(high));
            energy += high * high;
            all += samples[i] * samples[i];
        }

        return (tops, (float)Math.Sqrt(energy / all));
    }

    private const int Tick = Rate / 1000;

    /// <summary> True for a millisecond that is a click: a spike far over its own surroundings. </summary>
    private static bool Clicks(float[] tops, int at, float peak)
    {
        if (tops[at] <= 0.01f * peak)
            return false;

        var near = tops[Math.Max(0, at - 15)..Math.Min(tops.Length, at + 16)];
        Array.Sort(near);
        return tops[at] > 5f * near[near.Length / 2];
    }

    /// <summary> How far a moan goes with the breath after it: up to the first click in that, if there is one. "to": where the moan itself ends. </summary>
    internal static int BeforeClick(ReadOnlySpan<float> samples, int to)
    {
        var peak = 0f;
        foreach (var sample in samples[..to])
            peak = MathF.Max(peak, MathF.Abs(sample));
        var tops = Highs(samples).Tops;
        for (var at = to / Tick; at < tops.Length; at++)
        {
            if (Clicks(tops, at, peak))
                return Math.Max(to, (at - 2) * Tick);
        }

        return samples.Length;
    }

    private static float Level(ReadOnlySpan<float> samples)
    {
        var sum = 0d;
        foreach (var sample in samples)
            sum += sample * sample;
        return samples.Length > 0 ? (float)Math.Sqrt(sum / samples.Length) : 0f;
    }

    /// <summary> The loudness of the loudest twentieth of a second. </summary>
    private static float Loudest(ReadOnlySpan<float> samples)
    {
        const int window = Rate / 20, step = Rate / 200;
        var most = 0f;
        for (var at = 0; at == 0 || at + window <= samples.Length; at += step)
            most = MathF.Max(most, Level(samples.Slice(at, Math.Min(window, samples.Length - at))));
        return most;
    }

    /// <summary> How high a voice is, in Hz, over the parts that have a pitch; 0 for breath. By how well the sound matches itself a moment later, at a quarter of the rate. </summary>
    internal static float PitchOf(ReadOnlySpan<float> samples)
    {
        const int less = 4, rate = Rate / less, window = 512, shortest = rate / 700, longest = rate / 70;
        var low = new float[samples.Length / less];
        for (var i = 0; i < low.Length; i++)
        {
            for (var k = 0; k < less; k++)
                low[i] += samples[i * less + k] / less;
        }

        var found = new List<float>();
        var match = new float[longest + 1];
        for (var at = 0; at + window + longest <= low.Length; at += window)
        {
            var own = 1e-9f;
            for (var i = 0; i < window; i++)
                own += low[at + i] * low[at + i];
            if (own / window < 1e-6f)
                continue;

            // Twice as late it matches about as well, and a growl even better: the earlier one counts for more.
            var (best, lagOf) = (0f, 0);
            for (var lag = shortest; lag <= longest; lag++)
            {
                var (both, other) = (0f, 1e-9f);
                for (var i = 0; i < window; i++)
                {
                    both += low[at + i] * low[at + i + lag];
                    other += low[at + i + lag] * low[at + i + lag];
                }

                match[lag] = both / MathF.Sqrt(own * other);
                var worth = match[lag] * (1f - lag / (float)window);
                if (worth > best)
                    (best, lagOf) = (worth, lag);
            }

            if (lagOf > shortest && match[lagOf] > 0.6f)
                found.Add(rate / (float)lagOf);
        }

        found.Sort();
        return found.Count > 0 ? found[found.Count / 2] : 0f;
    }

    private struct HighPass(float hertz)
    {
        private readonly float share = MathF.Exp(-2f * MathF.PI * hertz / Rate);
        private float before, made;

        public float Next(float sample)
        {
            made = share * (made + sample - before);
            before = sample;
            return made;
        }
    }

    // ---- choosing ----

    /// <summary> How much higher a voice is than when it is calm, by the part of a round. </summary>
    private static float LiftOf(VoiceStage stage) => stage switch { VoiceStage.Soft => 0.96f, VoiceStage.Full => 1.04f, VoiceStage.High => 1.16f, VoiceStage.Peak => 1.2f, VoiceStage.After => 0.92f, _ => 1f };

    /// <summary> Two moans this far apart, in octaves, may well be one person; and one this far from a voice's own pitch is most likely somebody else. </summary>
    private const float SamePerson = 0.25f, SomebodyElse = 0.35f;

    /// <summary> As high as a pitch can be measured (PitchOf), in Hz: that is the hiss of a breath, and says nothing of who it is. </summary>
    private const float Hiss = 690f;

    /// <summary> How high a voice is when it is calm, and how bright: the middle of its moans. What seems very high among them is breath.
    /// Of two people in one folder it is the one most of them are of: the middle of all would lie between the two. </summary>
    internal static (float Pitch, float Bright) HomeOf(IEnumerable<VoicePiece> moans)
    {
        var all = moans.ToList();
        var calm = all.FindAll(piece => piece.Pitch is > 90f and < 450f);
        if (calm.Count == 0)
            calm = all;
        if (calm.Count > 0)
        {
            var high = calm.ConvertAll(piece => MathF.Log2(MathF.Max(piece.Pitch, 90f)));
            var most = high.MaxBy(one => high.Count(other => MathF.Abs(other - one) <= SamePerson));
            calm = calm.Where((_, i) => MathF.Abs(high[i] - most) <= SamePerson).ToList();
        }

        return calm.Count == 0 ? (220f, 0.2f) : (MathF.Max(calm.Select(piece => piece.Pitch).Order().ElementAt(calm.Count / 2), 90f), MathF.Max(calm.Select(piece => piece.Bright).Order().ElementAt(calm.Count / 2), 0.01f));
    }

    /// <summary> How high this voice is in a part of the round: the middle of what there is for it, as long as that is still this person; higher the more worked up it is. </summary>
    private static float UsualOf(List<VoicePiece> from, (float Pitch, float Bright) home, VoiceStage stage)
    {
        var usual = home.Pitch * LiftOf(stage);
        var mine = from.Select(piece => piece.Pitch).Where(one => one > 90f && one < 2.2f * home.Pitch).Order().ToList();
        return mine.Count > 0 ? Math.Clamp(mine[mine.Count / 2], 0.95f * usual, 1.05f * usual) : usual;
    }

    /// <summary> The moans that are this person's: without those of somebody else in the folder, as long as half of what is wanted is left. All others stay, as each that goes
    /// leaves a hole in the performance. </summary>
    internal static List<VoicePiece> Steady(List<VoicePiece> from, int count, (float Pitch, float Bright) home, VoiceStage stage)
    {
        if (from.Count == 0)
            return [];

        var usual = UsualOf(from, home, stage);
        var off = from.ConvertAll(piece => piece.Pitch is <= 90f or >= Hiss || (stage == VoiceStage.After && piece.Pitch >= 2.2f * home.Pitch) ? 0f : MathF.Abs(MathF.Log2(piece.Pitch / usual)));
        var most = MathF.Max(SomebodyElse, off.Order().ElementAt(Math.Min(from.Count, count / 2) - 1));
        return from.Where((_, i) => off[i] <= most).ToList();
    }

    /// <summary> How far a moan is from how this voice usually sounds, in pitch and brightness; only after a climax is breath as good as a voice. </summary>
    private static float Far(VoicePiece piece, float usual, (float Pitch, float Bright) home, VoiceStage stage)
    {
        var breath = piece.Pitch <= 90f || piece.Pitch >= 2.2f * home.Pitch;
        return (!breath ? MathF.Abs(MathF.Log2(piece.Pitch / usual)) : stage == VoiceStage.After ? 0.25f : 1.5f) + 0.35f * MathF.Abs(MathF.Log2(MathF.Max(piece.Bright, 0.01f) / home.Bright));
    }

    /// <summary> Up to so many of them as they were performed: two runs of moans that follow each other, unbroken where there are any, the steadiest ones and those nearest to this voice. Picked one
    /// by one they sound like a machine. "far": how far one is from the voice. </summary>
    internal static List<VoicePiece> InOrder(List<VoicePiece> from, int count, Func<VoicePiece, float>? far = null)
    {
        var all = from.OrderBy(piece => piece.Order).ToList();
        if (all.Count <= count)
            return all;

        var each = Math.Max(count / 2, 1);
        var costs = new List<float>();
        for (var at = 0; at + each <= all.Count; at++)
        {
            var (run, steps, broken) = (all.GetRange(at, each), new List<float>(), 0f);
            foreach (var (one, next) in run.Zip(run.Skip(1)))
            {
                broken += (next.Order - one.Order) switch { 1 => 0f, 2 => 0.5f, _ => 1f };
                if (one.Pitch is > 90f and < Hiss && next.Pitch is > 90f and < Hiss)
                    steps.Add(MathF.Abs(MathF.Log2(next.Pitch / one.Pitch)));
            }

            steps.Sort();
            costs.Add(broken + (steps.Count > 0 ? 3f * steps[steps.Count / 2] : 1f) + (far != null ? run.Average(far) : 0f));
        }

        // Of two pairs about as good the one that lies farther apart: the end of a pack counts as much as its beginning.
        var (best, least) = ((One: 0, Two: each), float.MaxValue);
        for (var one = 0; one < costs.Count; one++)
        {
            for (var two = one + each; two < costs.Count; two++)
            {
                var cost = costs[one] + costs[two] - 0.1f * (two - one) / all.Count;
                if (cost < least)
                    (best, least) = ((one, two), cost);
            }
        }

        return [.. all.GetRange(best.One, each), .. all.GetRange(best.Two, each)];
    }

    /// <summary> Puts what no name said anything of where it belongs by how it sounds, and gives an empty part between soft and loud some of its neighbours'. </summary>
    internal static void SortUnnamed(Dictionary<VoiceStage, List<VoicePiece>> stages, List<VoicePiece> unnamed)
    {
        var (soft, full, high) = (stages[VoiceStage.Soft], stages[VoiceStage.Full], stages[VoiceStage.High]);

        // Only a climax, or only what comes after one, as where every file is called "orgasm": no round could begin with it.
        var (peak, after) = (stages[VoiceStage.Peak], stages[VoiceStage.After]);
        if (unnamed.Count + soft.Count + full.Count + high.Count == 0 && (peak.Count == 0) != (after.Count == 0) && peak.Count + after.Count >= 3 * EnoughEach)
        {
            var (all, calm) = (new List<VoicePiece>([.. peak, .. after]), new List<VoicePiece>());
            var stays = peak.Count > 0 ? 0.25f : 0f;
            peak.Clear();
            after.Clear();
            Spread(all, (1f - stays, calm), (1f, peak));
            Spread(calm, (0.33f, soft), (0.7f, full), (1f, high));
            return;
        }

        // All of one kind, as where a title has "soft" in it: that tells none from another, so how they sound does.
        var only = soft.Count + full.Count + high.Count;
        if (unnamed.Count == 0 && only >= 3 * EnoughEach && (soft.Count == only || full.Count == only || high.Count == only))
        {
            unnamed = [.. soft, .. full, .. high];
            soft.Clear();
            high.Clear();
            full.Clear();
        }

        if (soft.Count + full.Count + high.Count == 0 || (unnamed.Count > 0 && (soft.Count == 0 || full.Count == 0 || high.Count == 0)))
        {
            unnamed = [.. unnamed, .. full];
            full.Clear();
            Spread(unnamed, (0.33f, soft), (0.7f, full), (1f, high));
            return;
        }

        full.AddRange(unnamed);
        if (full.Count >= 3 * EnoughEach && (soft.Count == 0 || high.Count == 0))
        {
            var all = full.ToList();
            full.Clear();
            Spread(all, (soft.Count == 0 ? 0.333f : 0f, soft), (high.Count == 0 ? 0.667f : 1f, full), (1f, high));
        }
    }

    /// <summary> Shares moans out from the calmest to the most worked up, each part up to so far along. What was performed together stays together, in runs short enough that
    /// there are five at the least. </summary>
    private static void Spread(List<VoicePiece> from, params (float UpTo, List<VoicePiece> Part)[] parts)
    {
        // How loud and how high they are, against the others.
        var (loud, high) = (from.Select(piece => piece.Loud).Order().ToList(), from.Select(piece => piece.Pitch).Order().ToList());
        float Worked(VoicePiece piece) => Math.Max(loud.BinarySearch(piece.Loud), 0) + Math.Max(high.BinarySearch(piece.Pitch), 0);

        var before = 0;
        foreach (var run in RunsOf(from, Math.Clamp(from.Count / 5, 1, Run)).OrderBy(run => run.Average(Worked)).ThenBy(run => run.Average(piece => piece.Loud)))
        {
            var at = (before + 0.5f * run.Count) / from.Count;
            parts.First(part => at < part.UpTo).Part.AddRange(run);
            before += run.Count;
        }
    }

    /// <summary> Moans in the runs they were performed in, none longer than so many: each follows the one before it, or the one before that where one between them was not taken. </summary>
    private static List<List<VoicePiece>> RunsOf(List<VoicePiece> from, int most)
    {
        var runs = new List<List<VoicePiece>>();
        foreach (var piece in from.OrderBy(piece => piece.Order))
        {
            if (runs.Count == 0 || runs[^1].Count == most || piece.Order - runs[^1][^1].Order is not (1 or 2))
                runs.Add([]);
            runs[^1].Add(piece);
        }

        return runs;
    }

    /// <summary> How much louder than the calmest a part of the round is kept, in dB: as Entwine's own voices are (tools/soundpack). </summary>
    private static float LouderBy(VoiceStage stage) => stage switch { VoiceStage.Soft => 0f, VoiceStage.Full => 3f, VoiceStage.High => 4.5f, VoiceStage.Peak => 5.5f, VoiceStage.Mouth => 1f, _ => -3f };

    /// <summary> A moan as it is kept: with soft edges, and as loud against the others of its part of the round as it was given; only one far too quiet is brought nearer.
    /// "level": how loud those are. </summary>
    internal static short[] Finished(VoicePiece piece, VoiceStage stage, float level)
    {
        var samples = Array.ConvertAll(piece.Samples, sample => sample / (float)short.MaxValue);
        var (rise, fall) = (Math.Min(samples.Length, Rate / 100), Math.Min(samples.Length, Rate / 20));
        for (var i = 0; i < rise; i++)
            samples[i] *= i / (float)rise;
        for (var i = 0; i < fall; i++)
            samples[^(i + 1)] *= i / (float)fall;
        var peak = samples.Max(MathF.Abs);
        var own = MathF.Pow(level / MathF.Max(piece.Loud, 1e-5f), 0.35f);
        var gain = peak > 0f ? MathF.Min(MathF.Pow(10f, (LouderBy(stage) - 23f) / 20f) / MathF.Max(level, 1e-5f) * own, 0.891f / peak) : 1f;
        return As16Bit(Array.ConvertAll(samples, sample => sample * gain));
    }

    // ---- making one ----

    /// <summary> The collected moans of a pack, by the part of the round they are for, while its files are read one after the other. </summary>
    internal sealed class Maker
    {
        private readonly Dictionary<VoiceStage, Kept> stages = Enum.GetValues<VoiceStage>().ToDictionary(stage => stage, _ => new Kept());
        private readonly Kept unnamed = new();

        /// <summary> Up to so many of all that come, in whole stretches, evenly from the first to the last: once there are too many every other one goes, and from then on only
        /// every other one is taken. </summary>
        private sealed class Kept
        {
            private readonly List<(int Stretch, VoicePiece Piece)> kept = [];
            private int stretch = -1, length, last, each = 1;

            public List<VoicePiece> Pieces => kept.ConvertAll(one => one.Piece);

            public void Add(VoicePiece piece)
            {
                if (stretch < 0 || length == Stretch || piece.Order - last > 2)
                    (stretch, length) = (stretch + 1, 0);
                (last, length) = (piece.Order, length + 1);
                if (stretch % each == 0)
                    kept.Add((stretch, piece));
                if (kept.Count <= KeptEach)
                    return;

                each *= 2;
                kept.RemoveAll(one => one.Stretch % each != 0);
            }
        }

        /// <summary> Adds what one recording has. Says how many moans that were. </summary>
        public int Add(VoiceStage? stage, SoundClip clip)
        {
            var samples = OneChannel(clip);
            var cuts = Cuts(samples);

            // A short file is one moan as it is, also where it has a breath in the middle; and where the next one is one too, that follows it. Anything else is a performance of its own.
            var single = samples.Length <= Longest * Rate;
            if (single && samples.Length >= Shortest * Rate && cuts.Count != 1)
                cuts = [(0, samples.Length, samples.Length)];
            order += single && wasSingle ? 0 : 10;

            var (into, found) = (stage is { } named ? stages[named] : unnamed, 0);
            for (var i = 0; i < cuts.Count; i++)
            {
                // Of very many, whole stretches from all along the recording.
                if (cuts.Count > StretchesEach * Stretch && !Enumerable.Range(0, StretchesEach).Any(one => i - one * (cuts.Count - Stretch) / (StretchesEach - 1) is >= 0 and < Stretch))
                    continue;

                var (from, to, end) = cuts[i];
                if (Measure(samples.AsSpan(from, to - from)) is not { } piece)
                    continue;

                // The breath after it goes along.
                end = from + BeforeClick(samples.AsSpan(from, end - from), to - from);
                into.Add(piece with { Order = order + i, Samples = As16Bit(samples.AsSpan(from, end - from)) });
                found++;
            }

            order += single ? 1 : cuts.Count;
            wasSingle = single;
            return found;
        }

        private int order;
        private bool wasSingle;

        /// <summary> The moans that stay, as they are kept; empty where there are too few for a voice. </summary>
        public Dictionary<VoiceStage, List<short[]>> Finish()
        {
            var sorted = stages.ToDictionary(stage => stage.Key, stage => stage.Value.Pieces);
            SortUnnamed(sorted, unnamed.Pieces);
            if (sorted.Values.Sum(pieces => pieces.Count) < LeastInAll)
                return [];

            var calm = sorted[VoiceStage.Soft].Concat(sorted[VoiceStage.Full]).ToList();
            var home = HomeOf(calm.Count >= LeastInAll ? calm : sorted.Values.SelectMany(pieces => pieces));
            return sorted.Where(stage => stage.Value.Count > 0).ToDictionary(stage => stage.Key, stage =>
            {
                var usual = UsualOf(stage.Value, home, stage.Key);
                var stays = InOrder(Steady(stage.Value, MostEach, home, stage.Key), MostEach, piece => Far(piece, usual, home, stage.Key));
                var level = stays.Select(piece => piece.Loud).Order().ElementAt(3 * (stays.Count - 1) / 4);
                return stays.ConvertAll(piece => Finished(piece, stage.Key, level));
            });
        }
    }

    // ---- as it lies on the disk ----

    /// <summary> What a pack is known by, the same on every computer, so two who have the same one hear each other's voice: made of the marks of its recordings and of no names, as a zip unpacked
    /// on another computer may have other ones. This must never change: the voices pairs have are known by it. </summary>
    public static string IdOf(IEnumerable<string> marks)
        => Voices.OwnPrefix + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', marks.Order(StringComparer.Ordinal)))).AsSpan(0, 4));

    /// <summary> What a recording is known by, whatever it is called: its size, and a little of its middle, as clips of one length are all as large. This must never change either. </summary>
    public static string MarkOf(Stream file)
    {
        const int most = 4096;
        var size = file.Length;
        var middle = new byte[Math.Min(size, most)];
        file.Position = (size - middle.Length) / 2;
        file.ReadExactly(middle);
        return $"{size}|{Convert.ToHexStringLower(SHA256.HashData(middle).AsSpan(0, 8))}";
    }

    private static readonly Regex Sample = new("(?<![a-z])(sample|preview|demo|trailer|promo|teaser|showcase)s?(?![a-z])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary> The recordings a pack is judged and known by: without the samples and trailers that often lie beside them, unless there is nothing else. This and the next must
    /// never change either. </summary>
    public static List<T> Real<T>(List<T> files, Func<T, string> name)
    {
        var real = files.FindAll(file => !Sample.IsMatch(Path.GetFileNameWithoutExtension(Parts(name(file))[^1])));
        return real.Count > 0 ? real : files;
    }

    private static readonly Regex Format = new(@"\b((wav|mp3|ogg|flac|aiff?|aac)s?([\s_-]*\d{2,3}(\s*k(bps)?)?)?|\d+(\.\d+)?[\s_-]*(bit|k?hz|k|kbps)|lossless|lossy)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary> What a recording is called whatever its format: the same for "WAV/Moan 1.wav" and "MP3 320/Moan 1.mp3". </summary>
    public static string NameBesidesFormat(string path)
    {
        var parts = Parts(path);
        var folders = parts[..^1].Select(folder => Format.Replace(folder, string.Empty).Trim(' ', '_', '-', '(', ')', '[', ']', '.', '/')).Where(folder => folder.Length > 0);
        return string.Join('/', folders.Append(Path.GetFileNameWithoutExtension(parts[^1]))).ToLowerInvariant();
    }

    /// <summary> The name of the folder a voice of the user's own is kept in; empty for anything else, so no name that came from elsewhere is ever used as one. </summary>
    public static string FolderOf(string id) => Voices.IsOwn(id) ? id[Voices.OwnPrefix.Length..] : string.Empty;

    public static string FileName(VoiceStage stage, int number) => $"{stage.ToString().ToLowerInvariant()}.{number:00}.wav";

    public static byte[] Wav(short[] samples)
    {
        var data = new byte[44 + samples.Length * 2];
        "RIFF"u8.CopyTo(data);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(4), data.Length - 8);
        "WAVEfmt "u8.CopyTo(data.AsSpan(8));
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(16), 16);
        BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(20), 1);
        BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(22), 1);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(24), Rate);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(28), Rate * 2);
        BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(32), 2);
        BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(34), 16);
        "data"u8.CopyTo(data.AsSpan(36));
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(40), samples.Length * 2);
        for (var i = 0; i < samples.Length; i++)
            BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(44 + i * 2), samples[i]);
        return data;
    }

    /// <summary> Writes a voice into an empty folder, its note last: a folder without one is no voice. </summary>
    public static void Save(string folder, string name, Dictionary<VoiceStage, List<short[]>> moans)
    {
        Directory.CreateDirectory(folder);
        foreach (var (stage, sounds) in moans)
        {
            for (var i = 0; i < sounds.Count; i++)
                File.WriteAllBytes(Path.Combine(folder, FileName(stage, i + 1)), Wav(sounds[i]));
        }

        File.WriteAllBytes(Path.Combine(folder, NoteName), JsonSerializer.SerializeToUtf8Bytes(new Note { Name = name }));
    }

    /// <summary> What a kept voice says of itself; null for a folder that holds none. </summary>
    public static Note? ReadNote(string folder)
    {
        try
        {
            var file = new FileInfo(Path.Combine(folder, NoteName));
            var note = file is { Exists: true, Length: < 4096 } ? JsonSerializer.Deserialize<Note>(File.ReadAllBytes(file.FullName)) : null;
            return note is { V: 1 } ? note : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary> A kept voice, ready for the mixer, by the names its categories go by. A part of the round with few moans or none also has those of the parts nearest to it. </summary>
    public static Dictionary<string, float[][]> Load(string folder, VoiceKind voice, List<string> said)
    {
        var own = new Dictionary<VoiceStage, List<float[]>>();
        foreach (var stage in Enum.GetValues<VoiceStage>())
        {
            var sounds = own[stage] = [];
            for (var i = 1; i <= MostEach; i++)
            {
                var path = Path.Combine(folder, FileName(stage, i));
                if (!File.Exists(path))
                    break;
                foreach (var clip in SoundFiles.ReadFile(path, said))
                    sounds.Add(OneChannel(clip));
            }
        }

        var pools = new Dictionary<string, float[][]>(StringComparer.Ordinal);
        foreach (var stage in Enum.GetValues<VoiceStage>())
        {
            var sounds = new List<float[]>();
            foreach (var from in Nearest(stage))
            {
                if (sounds.Count < EnoughEach)
                    sounds.AddRange(stage == VoiceStage.Mouth && from != stage ? own[from].Select(Dull) : own[from]);
            }

            if (sounds.Count > 0)
                pools[Voices.Pool(voice, stage)] = sounds.ToArray();
        }

        return pools;
    }

    /// <summary> A moan as through a mouth that is full, for a voice that has none of those: its highs gone from some 1.2 kHz up. </summary>
    internal static float[] Dull(float[] samples)
    {
        var share = 1f - MathF.Exp(-2f * MathF.PI * 1200f / Rate);
        var (made, first, second) = (new float[samples.Length], 0f, 0f);
        for (var i = 0; i < made.Length; i++)
        {
            first += (samples[i] - first) * share;
            second += (first - second) * share;
            made[i] = second;
        }

        return made;
    }

    private static VoiceStage[] Nearest(VoiceStage stage) => stage switch
    {
        VoiceStage.Soft => [VoiceStage.Soft, VoiceStage.Full, VoiceStage.After, VoiceStage.High, VoiceStage.Mouth, VoiceStage.Peak],
        VoiceStage.Full => [VoiceStage.Full, VoiceStage.High, VoiceStage.Soft, VoiceStage.Peak, VoiceStage.Mouth, VoiceStage.After],
        VoiceStage.High => [VoiceStage.High, VoiceStage.Peak, VoiceStage.Full, VoiceStage.Soft, VoiceStage.Mouth, VoiceStage.After],
        VoiceStage.Peak => [VoiceStage.Peak, VoiceStage.High, VoiceStage.Full, VoiceStage.Soft, VoiceStage.Mouth, VoiceStage.After],
        VoiceStage.Mouth => [VoiceStage.Mouth, VoiceStage.Soft, VoiceStage.Full, VoiceStage.High, VoiceStage.After, VoiceStage.Peak],
        _ => [VoiceStage.After, VoiceStage.Soft, VoiceStage.Full, VoiceStage.High, VoiceStage.Mouth, VoiceStage.Peak],
    };
}
