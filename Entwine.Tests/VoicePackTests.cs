using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using Entwine.Deform;
using Entwine.Sound;

namespace Entwine.Tests;

/// <summary> Voices the user brings along: which part of the round a file is for by its name, the cutting of long recordings, what is left out, and the shelf they are kept on. </summary>
internal static class VoicePackTests
{
    private const int Rate = SoundVoice.MixRate;

    public static void Run(T t)
    {
        Names(t);
        JapaneseNames(t);
        Folders(t);
        Cutting(t);
        Tails(t);
        Sorting(t);
        Performed(t);
        Ids(t);
        var root = Path.Combine(Path.GetTempPath(), $"entwine-voices-{Environment.ProcessId}");
        try
        {
            TheShelf(t, root);
        }
        finally
        {
            Voices.Own = [];
            if (Directory.Exists(root))
                Directory.Delete(root, true);
        }

        RealPacks(t);
    }

    private static void Names(T t)
    {
        (string Path, VoiceStage? Stage)[] kept =
        [
            ("Quiet Moans A.wav", VoiceStage.Soft), ("SoftMoan01.wav", VoiceStage.Soft), ("Loud Moans B.wav", VoiceStage.High), ("Orgasmic Moans.wav", VoiceStage.High), ("Fast Hard Moans 1.wav", VoiceStage.High),
            ("Build Up To Climax 1.wav", VoiceStage.Peak), ("VOX_Climax_Bottom_Moaning_03.wav", VoiceStage.Peak), ("Closed Mouth Climax A.wav", VoiceStage.Mouth), ("Gagged OTN Moans A.wav", VoiceStage.Mouth),
            ("OTN Gagged Climax B.wav", VoiceStage.Mouth), ("BJ Moans.wav", VoiceStage.Mouth), ("Fingers In Mouth Moans.wav", VoiceStage.Mouth), ("Post Sex Moans A.wav", VoiceStage.After), ("Sensual Breathing.wav", VoiceStage.After),
            ("VOX_Panting_Bottom_Subby_04.wav", VoiceStage.After), ("Basic Moans 2.wav", VoiceStage.Full), ("VOX_Grunting_Top_Gutteral_11.wav", VoiceStage.Full), ("Breathy moan 3.wav", VoiceStage.Soft),
            ("Climax/01.wav", VoiceStage.Peak), ("Loud/take 2/07.ogg", VoiceStage.High), ("After\\x1.mp3", VoiceStage.After), ("017.wav", null), ("Mia/take 4.wav", null), ("DemonMoan2.wav", VoiceStage.Full), ("Humanoid 3.wav", null),
            ("Loud/moan_01.wav", VoiceStage.High), ("Climax\\Moan_01.wav", VoiceStage.Peak), ("After/moan_02.wav", VoiceStage.After), ("Gagged/moan_01.wav", VoiceStage.Mouth), ("Blowjob/moan_01.wav", VoiceStage.Mouth),
            ("Soft/Set 2/Moan 03.wav", VoiceStage.Soft), ("Climax/Soft moan 1.wav", VoiceStage.Soft), ("Post Orgasm Moans 1.wav", VoiceStage.After), ("Post Orgasmic Moans.wav", VoiceStage.After), ("After Climax/01.wav", VoiceStage.After),
            ("Loud Moans (No Dialogue).wav", VoiceStage.High), ("Moans without any talking 1.wav", VoiceStage.Full), ("VOX_NoTalking_Moan.wav", VoiceStage.Full), ("WAV Samples/Loud/03.wav", VoiceStage.High),
            ("Gagged/Loud moan 01.wav", VoiceStage.Mouth), ("Gagged/Soft moan 01.wav", VoiceStage.Mouth), ("Blowjob/Loud moan 01.wav", VoiceStage.Mouth), ("Closed Mouth/Climax/moan 02.wav", VoiceStage.Mouth),
            ("Muffled/Climax 01.wav", VoiceStage.Mouth), ("Open mouth moan 1.wav", VoiceStage.Full), ("Moans (No Dialogue or Music) 1.wav", VoiceStage.Full), ("Moans Without Kisses or Talking 1.wav", VoiceStage.Full),
            ("So Bad Moan 1.wav", VoiceStage.Full), ("Little Girlfriend moan.wav", VoiceStage.Full), ("Fifteen Moans/01.wav", VoiceStage.Full), ("non-contact moan.wav", VoiceStage.Full), ("Loud 10 years anniversary.wav", VoiceStage.High),
            ("Gentleman_Moan_01.wav", VoiceStage.Full), ("Forceful moan.wav", VoiceStage.Full), ("Between/7.wav", null),
            ("（人妻1）「喘ぎ」ノーマル5秒.wav", VoiceStage.Full), ("（人妻4）「喘ぎ」声を潜める5秒.wav", VoiceStage.Soft), ("（人妻9）「喘ぎ」激しい30秒.wav", VoiceStage.High), ("（人妻40）絶頂「あーーー！」.wav", VoiceStage.Peak), ("（人妻45）「息」絶頂後の呼吸20秒.wav", VoiceStage.After),
        ];
        string[] left =
        [
            "NSFW DIALOGUE A.wav", "KISSING B.wav", "BLOWJOB DEEPTHROAT.wav", "FEM BJ A.wav", "Open Mouth BJ.wav", "THROATPIE SWALLOWS.wav", "Moans With Adlibs A.wav", "Reluctant Moans 1.wav", "(MID) Non-Con 3.wav",
            "Reactions And Sounds A.wav", "Dialogue/moan 1.wav", "Young voice/Loud Moans.wav", "teen_moan_01.wav", "Loli/01.wav", "VOX_Moaning_Subby_Unedited_01.wav", "Preview.mp3", "Demo.wav", "Loud sample.wav",
            "Preteen moans 01.wav", "highschool girl moan.wav", "Little girl moan.wav", "littlegirl_moan.wav", "Lalafell Moan 01.wav", "minors/moan.wav", "Rape moans 1.wav", "Forced moans.wav", "Dubcon moan.wav",
            "Dirty Words 01.wav", "Words/Yes 03.wav", "Voice Lines/fuck me 01.wav", "Phrases/yes daddy.wav", "BJs/01.wav", "Blowjob/01.wav",
            "Blowjob/Fast 01.wav", "Oral/Loud 01.wav", "BlowJob_01.wav", "Blow Job 01.wav", "Deep Throat 02.wav", "ThroatPie 1.wav", "Ad-Libs 01.wav", "Moans With Ad-Libs A.wav", "dirtytalk_01.wav", "Oh no, dirty talk/01.wav",
            "Little_Girls/01.wav", "LittleGirls moan.wav", "little boys moan.wav", "Non-Consensual Moans 01.wav", "NonConsent moan.wav", "Dub-Con moans 01.wav", "DubCon_Moan_01.wav", "Raped moans 1.wav", "Under-age moan.wav",
            "UnderAge moan.wav", "Kiddie moan.wav", "sixteen year old moan.wav", "16yo moan.wav", "12 years old/moan.wav", "ロリ 01.wav", "萝莉/01.wav", "少女の喘ぎ 1.wav", "（人妻10）「喘ぎ」無理矢理されて嫌がる5秒.wav", "（人妻20）「喘ぎ」と言いながら喘ぎ（泣きながら）20秒.wav", "（人妻13）「喘ぎ」（あなた）と言いながら5秒.wav", "（人妻21）「フェラ」ノーマル5秒.wav", "（人妻53）「キス」静か10秒.wav",
        ];
        var wrong = kept.Where(one => VoicePack.StageOf(one.Path, out var leave) != one.Stage || leave).Select(one => $"{one.Path} is {VoicePack.StageOf(one.Path, out _)?.ToString() ?? "unnamed"}").ToList();
        t.Check($"voice pack: a file's name, else its folder's, says which part of the round it is for ({kept.Length} names{(wrong.Count > 0 ? "; wrong: " + string.Join(", ", wrong) : string.Empty)})", wrong.Count == 0);
        var taken = left.Where(path => VoicePack.StageOf(path, out var leave) != null || !leave).ToList();
        t.Check($"voice pack: talk, kisses, other sounds of a mouth, what is against somebody's will and voices said to be young are left out ({left.Length} names{(taken.Count > 0 ? "; taken: " + string.Join(", ", taken) : string.Empty)})", taken.Count == 0);
        t.Check("voice pack: the words of a name", VoicePack.WordsOf("VOX_SoftMoans-02 (BJTake) BJs").SequenceEqual(["vox", "soft", "moans", "bj", "take", "bjs"]));
        t.Check("voice pack: a folder that has all the recordings in it tells none from another, though what is never taken is not taken there either",
            VoicePack.StageOf("Soft Voice Pack/Loud 1.wav", out _, 1) == VoiceStage.High && VoicePack.StageOf("Soft Voice Pack/01.wav", out _, 1) == null && VoicePack.StageOf("Soft Voice Pack/01.wav", out _) == VoiceStage.Soft
            && VoicePack.StageOf("Teen Pack/01.wav", out var never, 1) == null && never
            && VoicePack.StageOf("Moans & Dirty Talk/Moans/01.wav", out var titled, 1) == VoiceStage.Full && !titled && VoicePack.StageOf("Moans & Dirty Talk/Dirty Talk/01.wav", out var spoken, 1) == null && spoken
            && VoicePack.StageOf("Dialogue/01.wav", out var talks, 1) == null && talks && VoicePack.StageOf("Blowjob/01.wav", out var slurps, 1) == null && slurps
            && VoicePack.StageOf("Moan sample 01.wav", out var sampled, samples: true) == VoiceStage.Full && !sampled && VoicePack.Shared(["a/b/1.wav", "A\\b\\2.wav", "a/b/c/3.wav"]) == 2 && VoicePack.Shared(["1.wav", "a/2.wav"]) == 0 && VoicePack.Shared([]) == 0);
    }

    /// <summary> The names of a real Japanese pack, all of one folder, and how others of that kind are called. </summary>
    private static void JapaneseNames(T t)
    {
        string[] lines =
        [
            "（女性55）好き", "（女性56）大好きよ", "（女性57）ずっと一緒に居てね", "（女性58）愛してる", "（女性59）もう、エッチ", "（女性60）馬鹿、変態", "（女性61）どうしようもない変態くんね", "（女性62）だめ、コンドームつけてぇ", "（女性63）中出しはだめ",
            "（女性64）はぁはぁ、今日はもう許して", "（女性65）あんたのおちんちん最高", "（女性66）あんたのおちんちん好き", "（女性67）あんたのおちんちんでもっと突いてぇ", "（女性68）もっとしてぇ、もっとおちんちん欲しい", "（女性69）もう1回、しよ？", "（女性70）セックスして",
            "（女性71）今日もいっぱいしようね", "（女性72）エッチして、いっぱいオマンコして", "（女性73）もっといじめてほしいのぉ", "（女性74）今後はいつ会える？", "（女性75）オマンコが疼くの、おちんちんで突いて", "（女性76）いっぱい精子出たね", "（女性77）嫌、嫌よ、やめて",
            "（女性78）ひどいわ、こんなの", "（女性79）気持ちよかった", "（女性80）気持ちよかった？うふふ、嬉しい",
            "（人妻55）好きよ", "（人妻56）大好き", "（人妻57）あなたが居ないと私だめなの", "（人妻58）愛してるわ、あなた", "（人妻59）もう、エッチ", "（人妻60）やん、スケベ", "（人妻61）小作りセックスしてぇ", "（人妻62）妊娠させてぇ", "（人妻63）子供が欲しいのぉ", "（人妻64）はぁはぁ、今日はもう無理よ",
            "（人妻65）あなたのおちんちん最高", "（人妻66）あなたのおちんちん好き", "（人妻67）あなたのおちんちんでもっと突いてぇ", "（人妻68）もっとしてぇ、もっとおちんちん欲しい", "（人妻69）ああん、2回戦お願いします", "（人妻70）抱いて", "（人妻71) もうたまらないの", "（人妻72）夫には内緒よ（嬉しそう）",
            "（人妻73）夫には内緒にして下さい（嫌がり）", "（人妻74）今後はいつ会えるの？", "（人妻75）嫌です、もう会えません", "（人妻76）夫のおちんちんより大きい", "（人妻77）嫌、嫌です、やめてください", "（人妻78）ご飯にする？お風呂にする？それとも・・・私？", "（人妻79）おはよう、今日も頑張ってね、チュッ",
            "（人妻80）お休みなさい、今日もお疲れさま、チュッ", "（女性35）口を離す音", "もっと激しくして", "声が出ちゃう", "息子には内緒", "絶頂しちゃう",
        ];
        (string Name, VoiceStage? Stage)[] moans =
        [
            ("（人妻1）「喘ぎ」ノーマル5秒", VoiceStage.Full), ("（女性42）ピストンに合わせて「あっ」20秒", null), ("（人妻43）「息」静かな呼吸20秒", VoiceStage.After), ("（女性39）絶頂「いくーーー！」", VoiceStage.Peak), ("あっ、あっ", null), ("（女性5）はぁはぁ", null), ("んっ 03", null), ("ｱｯ 01", null),
            ("うめき声 2", null), ("あえぎ_02", VoiceStage.Full), ("激しく喘ぐ 1", VoiceStage.High), ("喘ぎ（セリフなし）01", VoiceStage.Full), ("ミア_Moan_01", VoiceStage.Full), ("017", null),
        ];
        var pack = lines.Concat(moans.Select(one => one.Name)).Select(name => name + ".wav").ToList();
        var said = VoicePack.Lines(pack, 0);
        var taken = lines.Where(name => VoicePack.StageOf(name + ".wav", out var leave, 0, true, said) != null || !leave).ToList();
        t.Check($"voice pack: what is said in a Japanese pack is left out, by the names of a real one ({lines.Length} names{(taken.Count > 0 ? "; taken: " + string.Join(", ", taken) : string.Empty)})", said && taken.Count == 0);
        var lost = moans.Where(one => VoicePack.StageOf(one.Name + ".wav", out var leave, 0, true, said) != one.Stage || leave).Select(one => one.Name).ToList();
        t.Check($"voice pack: its moans stay, by a word for a sound or as nothing but one ({moans.Length} names{(lost.Count > 0 ? "; wrong: " + string.Join(", ", lost) : string.Empty)})", lost.Count == 0);
        string[] nameless = ["あいり_01.wav", "あいり_02.wav", "女性 3.wav"];
        t.Check("voice pack: where no name in the pack says anything of a sound, a Japanese one is no line", !VoicePack.Lines(nameless, 0) && nameless.All(name => VoicePack.StageOf(name, out var leave, lines: VoicePack.Lines(nameless, 0)) == null && !leave));
        string[] against = ["嫌、嫌よ、やめて", "嫌です", "嫌だ", "嫌", "いやぁ", "イヤッ", "ひどいわ", "犯されて喘ぎ", "犯し", "輪姦", "やめろ", "陵辱", "レ○プ", "レ●プ", "無理やり喘ぎ", "痛い", "だめぇ", "助けて", "yamete 01", "\u30EC\u30A4\u30D5\u309A 1"];
        string[] willing = ["ご機嫌な喘ぎ", "いやらしい喘ぎ", "使いやすい喘ぎ", "イヤホン推奨 喘ぎ", "ダイヤ 喘ぎ", "やめないで 喘ぎ"];
        var wrong = against.Where(name => VoicePack.StageOf(name + ".wav", out var leave) != null || !leave).Concat(willing.Where(name => VoicePack.StageOf(name + ".wav", out _) != VoiceStage.Full)).ToList();
        t.Check($"voice pack: whatever says no is never taken, in any spelling and whatever else is in the pack; words that only look like it are ({against.Length} and {willing.Length}{(wrong.Count > 0 ? "; wrong: " + string.Join(", ", wrong) : string.Empty)})", wrong.Count == 0);

        string[] young =
        [
            "女子校生の喘ぎ 01", "女子高生の喘ぎ 01", "高校生の喘ぎ 01", "JKの喘ぎ 01", "ＪＫの喘ぎ 01", "現役JK_喘ぎ", "jk 喘ぎ", "JCの喘ぎ 1", "JS喘ぎ", "女児/喘ぎ 01", "園児/01", "児童 喘ぎ", "幼い喘ぎ", "未成年 喘ぎ", "JK/喘ぎ 01", "ﾛﾘ 喘ぎ", "ろり喘ぎ", "女子○生 喘ぎ", "女子●生 喘ぎ", "小○生 喘ぎ",
            "15歳の喘ぎ", "１７才 喘ぎ", "10代の喘ぎ", "学生服 喘ぎ", "妹の喘ぎ", "スクール水着 喘ぎ", "現役teenの喘ぎ", "little sister moan", "高中生 喘ぎ",
        ];
        string[] grown = ["女子大生の喘ぎ 01", "大学生の喘ぎ 01", "JDの喘ぎ 01", "20代の喘ぎ", "18歳の喘ぎ", "人妻の喘ぎ", "成人女性/喘ぎ 01"];
        var missed = young.Where(name => VoicePack.StageOf(name + ".wav", out var leave) != null || !leave).Concat(grown.Where(name => VoicePack.StageOf(name + ".wav", out var leave) != VoiceStage.Full || leave)).ToList();
        t.Check($"voice pack: a name that says young is never taken, however it is written; students of a university are adults, and J.C. are somebody's initials where nothing is Japanese ({young.Length} and {grown.Length}{(missed.Count > 0 ? "; wrong: " + string.Join(", ", missed) : string.Empty)})",
            missed.Count == 0 && VoicePack.StageOf("JC_moan_01.wav", out var initials) == VoiceStage.Full && !initials && VoicePack.StageOf("half\uD83D moan.wav", out _) == VoiceStage.Full);

        (string Path, VoiceStage? Stage)[] foldered =
        [
            ("絶頂/01.wav", VoiceStage.Peak), ("激しい/01.wav", VoiceStage.High), ("激しい/喘ぎ 01.wav", VoiceStage.High), ("控えめ/セット2/喘ぎ 03.wav", VoiceStage.Soft), ("絶頂/控えめ 1.wav", VoiceStage.Soft), ("喘ぎ/01.wav", VoiceStage.Full), ("事後/01.wav", VoiceStage.After),
            ("ダイキ_控えめ喘ぎ_01.wav", VoiceStage.Soft), ("ダイキ_激しい喘ぎ_01.wav", VoiceStage.High), ("マイキャラ喘ぎ_01.wav", VoiceStage.Full), ("ダイキ/01.wav", null), ("イキ声 01.wav", VoiceStage.Peak), ("メスイキ 2.wav", VoiceStage.Peak), ("連続イキ/01.wav", VoiceStage.Peak), ("テキスト/喘ぎ 1.wav", VoiceStage.Full),
        ];
        var strayed = foldered.Where(one => VoicePack.StageOf(one.Path, out var leave) != one.Stage || leave).Select(one => one.Path)
            .Concat(new[] { "キス/01.wav", "フェラ/01.wav", "台詞/01.wav", "キス/激しい 01.wav" }.Where(path => VoicePack.StageOf(path, out var leave) != null || !leave)).ToList();
        t.Check($"voice pack: Japanese folders say what is in them as the file's own name does, and イキ inside another name is no climax ({foldered.Length + 4} names{(strayed.Count > 0 ? "; wrong: " + string.Join(", ", strayed) : string.Empty)})", strayed.Count == 0);
        t.Check("voice pack: but not a folder that has all the recordings in it: a title with kisses in it leaves out no moans, and one that says wild makes none wild",
            VoicePack.StageOf("激しいボイス素材集/01.wav", out var wild, 1) == null && !wild && VoicePack.StageOf("キス＆喘ぎ声素材集/01.wav", out var both, 1) == null && !both && VoicePack.StageOf("キス＆喘ぎ声素材集/キス/01.wav", out var kisses, 1) == null && kisses
            && VoicePack.StageOf("フェラ音声集/喘ぎ 01.wav", out var besides, 1) == VoiceStage.Full && !besides && VoicePack.StageOf("喘ぎ声素材集/人妻/好きよ.wav", out var line, 0, true, true) == null && line);
    }

    /// <summary> The folder that is picked, and those above it. </summary>
    private static void Folders(T t)
    {
        (string Folder, bool Taken)[] picked =
        [
            (@"D:\Packs\Mia moans", true), (@"D:\Packs\Teen Moans", false), (@"D:\Packs\Teen Moans\WAV", false), (@"D:\Packs\Teen Moans\24 bit\wav", false), (@"D:\SCHOOL\Mia moans", true), (@"D:\kids\Mia\WAV", true),
            (@"D:\Packs\Non-Con", false), (@"D:\Packs\Reluctant\", false), (@"D:\Packs\Lalafell voice", false), (@"D:\", true),
            (@"D:\Teen Voice Pack\Voice A", false), (@"D:\Teen Moans\Loud", false), (@"D:\Teen Moans\Audio Files\Female", false), (@"D:\Teen Voice Pack\Girl 1", false), (@"D:\Non-Con\Mia", false), (@"D:\Teens\WAV", false),
            (@"C:\Users\Young\sounds", true), (@"C:\Users\Kid\Music\Mia moans", true), (@"D:\School\Work\Mia\Set 1", true),
            (@"D:\Voices\女子校生ボイス素材集", false), (@"D:\Voices\ロリボイス素材集\喘ぎ", false), (@"D:\Voices\ロリ\喘ぎ", false), (@"D:\Voices\JK\喘ぎ", false), (@"D:\Voices\子供の声\喘ぎ", false), (@"D:\Teens\Mia moans", false), (@"D:\Loli\Mia", false),
            (@"D:\Voices\無理矢理\喘ぎ", false), (@"D:\高校\音楽\Mia moans", true), (@"D:\Voices\人妻ボイス素材集\喘ぎ", true), (@"D:\Voices\女子大生ボイス\喘ぎ", true), (@"D:\JC\Moans", true),
        ];
        var astray = picked.Where(one => VoicePack.Refused(one.Folder) == null != one.Taken).Select(one => one.Folder).ToList();
        t.Check($"voice pack: what is never taken is seen by the folder that is picked, or the one above where that is only called WAV; not by where the user keeps it ({(astray.Count == 0 ? "all" : string.Join(", ", astray))})", astray.Count == 0);
    }

    /// <summary> Something like a voice: a pitch with overtones that swells and goes. </summary>
    private static float[] Tone(float hertz, float seconds, float loud = 0.3f, int rate = Rate)
    {
        var made = new float[(int)(seconds * rate)];
        for (var i = 0; i < made.Length; i++)
        {
            var (at, whole) = (i / (float)rate, 0f);
            for (var over = 1; over <= 5; over++)
                whole += MathF.Sin(2f * MathF.PI * hertz * over * at + over) / (over * over);
            made[i] = loud * whole / 1.4f * MathF.Pow(MathF.Sin(MathF.PI * i / made.Length), 0.6f);
        }

        return made;
    }

    private static float[] Row(params float[][] parts) => parts.SelectMany(part => part).ToArray();

    private static float[] Quiet(float seconds, float hiss = 0.0004f, int rate = Rate)
    {
        var random = new Random(5);
        return Enumerable.Range(0, (int)(seconds * rate)).Select(_ => hiss * (2f * (float)random.NextDouble() - 1f)).ToArray();
    }

    private static void Cutting(T t)
    {
        var moans = new[] { 0.5f, 1.2f, 0.8f, 2.4f, 0.4f };
        var recording = Row([Quiet(0.4f), .. moans.SelectMany(seconds => new[] { Tone(240f, seconds), Quiet(0.35f) }), Tone(240f, 0.12f), Quiet(0.4f), Tone(240f, 4.5f), Quiet(0.4f)]);
        var cuts = VoicePack.Cuts(recording);
        var lengths = cuts.Select(cut => (cut.To - cut.From) / (float)Rate).ToList();
        t.Check($"voice pack: a long recording is cut at its silences into its moans ({string.Join(", ", lengths.Select(s => $"{s:F2}"))} s), without the click and the long drone in it",
            cuts.Count == moans.Length && lengths.Zip(moans).All(two => MathF.Abs(two.First - two.Second) < 0.16f) && cuts.Zip(cuts.Skip(1)).All(two => two.Second.From >= two.First.To));
        var hissing = VoicePack.Cuts(Row(Quiet(0.4f, 0.02f), Tone(240f, 0.8f), Quiet(0.35f, 0.02f), Tone(240f, 0.8f), Quiet(0.4f, 0.02f)));
        var dull = VoicePack.Dull(Quiet(0.5f, 0.3f));
        var (dullHighs, openHighs) = (dull.Zip(dull.Skip(1)).Average(two => MathF.Abs(two.Second - two.First)), Quiet(0.5f, 0.3f).Zip(Quiet(0.5f, 0.3f).Skip(1)).Average(two => MathF.Abs(two.Second - two.First)));
        t.Check($"voice pack: a mouth that is full leaves a moan without its highs ({dullHighs:F4} against {openHighs:F4})", dullHighs < 0.1f * openHighs);
        t.Check($"voice pack: with a hiss under it as well ({hissing.Count} of 2); of silence and of next to nothing there are none", hissing.Count == 2 && VoicePack.Cuts(new float[Rate]).Count == 0 && VoicePack.Cuts(new float[10]).Count == 0);

        var pitches = new[] { 110f, 180f, 260f, 420f }.Select(hertz => (hertz, Found: VoicePack.PitchOf(Tone(hertz, 0.8f)))).ToList();
        t.Check($"voice pack: how high a voice is ({string.Join(", ", pitches.Select(p => $"{p.hertz:F0} as {p.Found:F0}"))}), and none of a breath", pitches.All(p => MathF.Abs(p.Found / p.hertz - 1f) < 0.06f) && VoicePack.PitchOf(Quiet(0.8f, 0.2f)) == 0f);

        var clean = Tone(240f, 0.8f);
        var flat = clean.Select(s => Math.Clamp(s * 3f, -0.4f, 0.4f)).ToArray();
        var clicks = clean.ToArray();
        for (var i = 3000; i < clicks.Length; i += 1900)
            clicks[i] += 0.25f;
        t.Check("voice pack: a clean moan is taken; one cut flat at the top, one full of clicks, and one that is hardly there are not",
            VoicePack.Measure(clean) != null && VoicePack.Measure(flat) == null && VoicePack.Measure(clicks) == null && VoicePack.Measure(clean.Select(s => s * 0.004f).ToArray()) == null);

        var stereo = new SoundClip(Tone(200f, 1f, 0.3f, 44100).SelectMany(s => new[] { s, s * 0.5f }).ToArray(), 2, 44100);
        var one = VoicePack.OneChannel(stereo);
        t.Check($"voice pack: two channels at 44.1 kHz become one at 48, as long and as high ({one.Length}, {VoicePack.PitchOf(one):F0} Hz)", Math.Abs(one.Length - Rate) <= 1 && MathF.Abs(VoicePack.PitchOf(one) - 200f) < 10f);

        var soft = VoicePack.Finished(VoicePack.Measure(clean)!, VoiceStage.Soft, VoicePack.Measure(clean)!.Loud);
        var peak = VoicePack.Finished(VoicePack.Measure(clean)!, VoiceStage.Peak, VoicePack.Measure(clean)!.Loud);
        t.Check($"voice pack: kept with soft edges, louder toward the climax, never over the top ({soft.Max(Math.Abs)} and {peak.Max(Math.Abs)} of 32767)",
            soft[0] == 0 && soft[^1] == 0 && peak.Max(s => Math.Abs((int)s)) > 1.5f * soft.Max(s => Math.Abs((int)s)) && peak.Max(s => Math.Abs((int)s)) < 0.9f * short.MaxValue);
    }

    /// <summary> The breath after a moan goes along, but nothing of what comes next. </summary>
    private static void Tails(T t)
    {
        // From no silence to speak of up to more than the breath takes, a hundredth of a second at a time: no two share any of it.
        var shared = Enumerable.Range(6, 50).Where(gap => VoicePack.Cuts(Row(Quiet(0.4f), Tone(240f, 0.8f), Quiet(gap / 100f), Tone(240f, 0.7f), Quiet(gap / 100f), Tone(240f, 0.6f), Quiet(0.4f))) is var cuts
            && cuts.Zip(cuts.Skip(1)).Any(two => two.First.To > two.Second.From || two.First.End > two.Second.From || two.First.End < two.First.To)).ToList();
        t.Check($"voice pack: however short the silence between two moans, none holds the beginning of the next ({(shared.Count == 0 ? "0.06 to 0.55 s" : "not at " + string.Join(", ", shared.Select(gap => $"0.{gap:00}")))})", shared.Count == 0);

        static float After(float[] next, float gap = 0.15f) => VoicePack.Cuts(Row(Quiet(0.4f), Tone(240f, 0.8f), Quiet(gap), next, Quiet(0.6f), Tone(240f, 0.8f), Quiet(0.6f)))[0].End / (float)Rate - 1.2f;
        var tails = new[] { After(Quiet(0.5f)), After(Tone(240f, 4f)), After(Tone(240f, 0.12f)), After(Tone(240f, 0.25f, 0.05f)), After(Tone(240f, 0.19f, 0.06f), 0.3f), After(Tone(240f, 0.12f, 0.06f)) };
        t.Check($"voice pack: a drone, a short loud sound, one that goes on and one that is not over in time end the breath before them; a short quiet breath is part of it ({string.Join(", ", tails.Select(s => $"{s:F2}"))} s)",
            tails[0] > 0.4f && tails[1..4].All(s => s is > 0.05f and < 0.15f) && tails[4] is > 0.2f and < 0.3f && tails[5] > 0.4f);

        var clean = Row(Tone(240f, 0.8f), Quiet(0.4f));
        var clicks = clean.ToArray();
        clicks[(int)(1.0f * Rate)] += 0.02f;
        var (whole, until) = (VoicePack.BeforeClick(clean, (int)(0.8f * Rate)), VoicePack.BeforeClick(clicks, (int)(0.8f * Rate)) / (float)Rate);
        t.Check($"voice pack: a click ends the breath too, however quiet ({until:F3} s of 1.000)", whole == clean.Length && until is > 0.99f and < 1f);
    }

    private static VoicePiece Piece(float loud, float pitch, float seconds = 0.8f) => new(new short[(int)(seconds * Rate)], loud, pitch, 0.2f);

    private static void Sorting(T t)
    {
        static Dictionary<VoiceStage, List<VoicePiece>> Empty() => Enum.GetValues<VoiceStage>().ToDictionary(stage => stage, _ => new List<VoicePiece>());
        var unnamed = Enumerable.Range(0, 30).Select(i => Piece(0.02f + 0.01f * i, 180f + 8f * i)).Reverse().ToList();
        var stages = Empty();
        VoicePack.SortUnnamed(stages, unnamed);
        var (soft, full, high) = (stages[VoiceStage.Soft], stages[VoiceStage.Full], stages[VoiceStage.High]);
        t.Check($"voice pack: with no names at all they are sorted by how they sound ({soft.Count} soft, {full.Count} full, {high.Count} high)",
            soft.Count + full.Count + high.Count == 30 && soft.Count >= 8 && full.Count >= 8 && high.Count >= 8 && soft.Max(p => p.Loud) < full.Min(p => p.Loud) && full.Max(p => p.Loud) < high.Min(p => p.Loud));

        var named = Empty();
        named[VoiceStage.Full].AddRange(unnamed);
        VoicePack.SortUnnamed(named, []);
        t.Check($"voice pack: where all of them are only called moans, the calm ones are for the beginning and the loud ones for later ({named[VoiceStage.Soft].Count}, {named[VoiceStage.Full].Count}, {named[VoiceStage.High].Count})",
            named.Values.Sum(of => of.Count) == 30 && named[VoiceStage.Soft].Count >= 8 && named[VoiceStage.Full].Count >= 8 && named[VoiceStage.High].Count >= 8 && named[VoiceStage.Soft].Max(p => p.Loud) < named[VoiceStage.High].Min(p => p.Loud));

        var title = Empty();
        title[VoiceStage.Soft].AddRange(unnamed.Take(14));
        title[VoiceStage.Peak].Add(Piece(0.5f, 400f));
        VoicePack.SortUnnamed(title, []);
        t.Check("voice pack: where a title makes all of them soft, they are sorted by how they sound; what has a part of its own stays", title[VoiceStage.Soft].Count >= 3 && title[VoiceStage.Full].Count >= 3 && title[VoiceStage.High].Count >= 3 && title[VoiceStage.Peak].Count == 1);

        var peaks = Empty();
        peaks[VoiceStage.Peak].AddRange(unnamed);
        VoicePack.SortUnnamed(peaks, []);
        t.Check($"voice pack: where every one is called a climax the round still begins calmly, and the most worked up stay for the climax ({peaks[VoiceStage.Soft].Count}, {peaks[VoiceStage.Full].Count}, {peaks[VoiceStage.High].Count}, {peaks[VoiceStage.Peak].Count})",
            peaks.Values.Sum(of => of.Count) == 30 && peaks[VoiceStage.Soft].Count >= 6 && peaks[VoiceStage.High].Count >= 5 && peaks[VoiceStage.Peak].Count >= 6 && peaks[VoiceStage.Soft].Max(p => p.Loud) < peaks[VoiceStage.Peak].Min(p => p.Loud));

        // One moan a file, three hundred of them, longer and longer: those that stay come from all along it.
        var maker = new VoicePack.Maker();
        for (var i = 0; i < 300; i++)
            maker.Add(VoiceStage.Mouth, new SoundClip(Tone(220f, 0.35f + 0.004f * i), 1, Rate));
        var lengths = maker.Finish()[VoiceStage.Mouth].Select(sounds => sounds.Length / (float)Rate).ToList();
        t.Check($"voice pack: of three hundred single files the last count as much as the first ({lengths.Min():F2} to {lengths.Max():F2} s of 0.35 to 1.55)", lengths.Count == 16 && lengths.Min() < 0.55f && lengths.Max() > 1.3f && lengths.Count(l => l > 1.15f) >= 3);

        // One person: a voice that jumps an octave from one moan to the next sounds like somebody else each time.
        var mixedUp = Enumerable.Range(0, 60).Select(i => Piece(0.1f, i % 3 == 0 ? 250f + i : i % 3 == 1 ? 560f : 120f, 0.5f + 0.02f * i)).ToList();
        var (at, one) = (VoicePack.HomeOf(mixedUp.Where(p => p.Pitch is > 240f and < 320f)), VoicePack.Steady(mixedUp, 8, (270f, 0.2f), VoiceStage.Soft));
        var two = Enumerable.Range(0, 40).Select(i => Piece(0.1f, (i % 2 == 0 ? 215f : 340f) * (1f + 0.004f * (i / 2)), 0.5f + 0.02f * i)).Append(Piece(0.1f, 218f)).ToList();
        var kept = VoicePack.Steady(two, VoicePack.MostEach, VoicePack.HomeOf(two), VoiceStage.Soft);
        t.Check($"voice pack: of two people in one folder it takes the one most of it is of ({kept.Count(p => p.Pitch < 280f)} and {kept.Count(p => p.Pitch > 280f)} of 21 and 20)", kept.Count(p => p.Pitch < 280f) >= 18 && kept.All(p => p.Pitch < 280f));
        var far = Enumerable.Range(0, 32).Select(i => Piece(0.1f, (i % 8 < 5 ? 120f : 300f) * (1f + 0.003f * (i / 2)), 0.5f + 0.02f * i)).ToList();
        var his = VoicePack.Steady(far, VoicePack.MostEach, VoicePack.HomeOf(far), VoiceStage.Full);
        t.Check($"voice pack: also where the other one is more than twice as high ({his.Count(p => p.Pitch < 200f)} and {his.Count(p => p.Pitch > 200f)})", his.Count >= VoicePack.MostEach && his.All(p => p.Pitch < 200f));
        var all = VoicePack.Steady(mixedUp, VoicePack.MostEach, (270f, 0.2f), VoiceStage.Soft);
        t.Check($"voice pack: and as many as the plugin asks for are of one person too ({all.Count}, {all.Min(p => p.Pitch):F0} to {all.Max(p => p.Pitch):F0} Hz)", all.Count >= VoicePack.MostEach && all.All(p => p.Pitch is > 200f and < 340f));
        t.Check($"voice pack: those stay that sound like one person ({one.Min(p => p.Pitch):F0} to {one.Max(p => p.Pitch):F0} Hz of 120 to 560, around {at.Pitch:F0})", one.Count >= 16 && one.All(p => p.Pitch is > 240f and < 320f) && at.Pitch is > 270f and < 290f
            && VoicePack.HomeOf([]).Pitch > 0f && VoicePack.Steady([], 8, (270f, 0.2f), VoiceStage.Peak).Count == 0);

        var some = Empty();
        some[VoiceStage.Soft].Add(Piece(0.1f, 200f));
        some[VoiceStage.High].Add(Piece(0.3f, 300f));
        some[VoiceStage.Full].Add(Piece(0.2f, 250f));
        VoicePack.SortUnnamed(some, unnamed);
        t.Check("voice pack: with every part named, what has no name goes between soft and loud", some[VoiceStage.Full].Count == 31 && some[VoiceStage.Soft].Count == 1 && some[VoiceStage.High].Count == 1);

        // Runs as they were performed: neighbours stay neighbours, and where the voice leaps about is left out.
        var many = Enumerable.Range(0, 60).Select(i => Piece(0.1f, i is > 20 and < 40 ? i % 2 == 0 ? 200f : 380f : 250f + 2f * (i % 5)) with { Order = i }).Reverse().ToList();
        var runs = VoicePack.InOrder(many, 16);
        t.Check($"voice pack: what stays are runs in the order they were performed ({string.Join(" ", runs.Select(piece => piece.Order))})",
            runs.Count == 16 && runs.Zip(runs.Skip(1)).Count(two => two.Second.Order == two.First.Order + 1) >= 14 && runs.Zip(runs.Skip(1)).All(two => two.Second.Order > two.First.Order) && !runs.Exists(piece => piece.Order is > 20 and < 40)
            && VoicePack.InOrder([many[0]], 16).Count == 1 && VoicePack.InOrder([], 16).Count == 0);
    }

    /// <summary> A voice is a performance in its own order, as Entwine's own are: runs of moans that were neighbours. Every moan here is a little longer than the one before, so its length tells its place. </summary>
    private static void Performed(T t)
    {
        static (int Next, int Steps) Neighbours(List<short[]> moans, float longer) => (moans.Zip(moans.Skip(1)).Count(two => MathF.Abs((two.Second.Length - two.First.Length) / (float)Rate - longer) < 0.55f * longer), moans.Count - 1);
        static SoundClip Hundred(Func<int, float> pitch, Func<int, float> loud) => new(Row([Quiet(0.5f), .. Enumerable.Range(0, 100).SelectMany(i => new[] { Tone(pitch(i), 0.4f + 0.02f * i, loud(i)), Quiet(0.6f) })]), 1, Rate);

        var maker = new VoicePack.Maker();
        maker.Add(VoiceStage.Mouth, Hundred(i => 240f + 3f * (i * 7 % 10), _ => 0.3f));
        var kept = maker.Finish()[VoiceStage.Mouth];
        var (next, steps) = Neighbours(kept, 0.02f);
        t.Check($"voice pack: of a recording with a hundred moans it keeps runs of neighbours ({next} of {steps} steps)", kept.Count == VoicePack.MostEach && next >= 14);

        // Every ninth is somebody else, and every eleventh is full of clicks.
        var mixed = Hundred(i => i % 9 == 4 ? 520f : 240f + 3f * (i * 7 % 10), _ => 0.3f);
        var at = (int)(0.5f * Rate);
        for (var i = 0; i < 100; at += (int)((0.4f + 0.02f * i) * Rate) + (int)(0.6f * Rate), i++)
        {
            for (var k = at + 2000; i % 11 == 7 && k < at + (int)(0.4f * Rate); k += 1900)
                mixed.Samples[k] += 0.25f;
        }

        maker = new VoicePack.Maker();
        var found = maker.Add(VoiceStage.Mouth, mixed);
        kept = maker.Finish()[VoiceStage.Mouth];
        (next, steps) = Neighbours(kept, 0.02f);
        var others = kept.Count(moan => VoicePack.PitchOf(Array.ConvertAll(moan, s => s / 32768f)) > 400f);
        t.Check($"voice pack: what is refused on the way does not break them up, and somebody else stays out ({next} of {steps} steps, {others} of somebody else)", found is > 30 and < 44 && kept.Count == VoicePack.MostEach && next >= 9 && others == 0);

        // With no name they are sorted by how they sound, and still in runs: here a wild one goes before every calm one.
        maker = new VoicePack.Maker();
        maker.Add(null, Hundred(_ => 240f, i => i % 26 < 13 ? 0.3f : 0.1f));
        var parts = maker.Finish();
        var runs = parts.Values.Select(moans => Neighbours(moans, 0.02f)).ToList();
        t.Check($"voice pack: sorted by how they sound they stay in runs as well ({string.Join(", ", parts.Keys.Zip(runs, (stage, run) => $"{stage} {run.Next} of {run.Steps}"))})", parts.Count == 3 && runs.All(run => run.Next >= 0.7f * run.Steps));

        // One moan a file, with a breath in the middle: the next file goes on where it was.
        maker = new VoicePack.Maker();
        for (var i = 0; i < 100; i++)
            maker.Add(VoiceStage.Mouth, new SoundClip(Row(Tone(220f, 0.3f + 0.02f * i), Quiet(0.15f), Tone(220f, 0.32f)), 1, Rate));
        (next, steps) = Neighbours(maker.Finish()[VoiceStage.Mouth], 0.02f);
        t.Check($"voice pack: so are single files that follow each other ({next} of {steps} steps)", next >= 14);

        var before = GC.GetTotalMemory(true);
        maker = new VoicePack.Maker();
        var one = new SoundClip(Tone(220f, 0.4f), 1, Rate);
        for (var i = 0; i < 1500; i++)
            maker.Add(VoiceStage.Mouth, one);
        var held = (GC.GetTotalMemory(true) - before) / 1048576f;
        t.Check($"voice pack: however many files there are, only so many moans are held ({held:F1} MB of {1500 * one.Samples.Length * 2 / 1048576f:F0})", held < 10f && maker.Finish()[VoiceStage.Mouth].Count == VoicePack.MostEach);
    }

    /// <summary> What <see cref="VoicePack.IdOf"/> made of two made-up recordings as voice packs came: with another number no pair would hear a voice brought along before. </summary>
    private const string Number = "own:1cb87b0c";

    private static void Ids(T t)
    {
        static string Mark(int size, byte fill) => VoicePack.MarkOf(new MemoryStream(Enumerable.Repeat(fill, size).ToArray()));
        var id = VoicePack.IdOf([Mark(9000, 1), Mark(200, 2)]);
        t.Check($"voice pack: known by its recordings alone, whatever they are called and in any order ({id}); another recording, also one just as large, is another pack; by a number that must never change",
            Voices.IsOwn(id) && id == VoicePack.IdOf([Mark(200, 2), Mark(9000, 1)]) && id != VoicePack.IdOf([Mark(9000, 1), Mark(200, 3)]) && id != VoicePack.IdOf([Mark(9001, 1), Mark(200, 2)]) && VoicePack.MarkOf(new MemoryStream()).StartsWith("0|", StringComparison.Ordinal)
            && id == Number);
        List<string> lying = ["x/SAMPLE.wav", "x/y/Demoness_moan_1.wav", "x/y/Trailer.mp3", "x/y/2.wav"];
        t.Check("voice pack: judged and known without the samples and trailers beside it, unless there is nothing else", VoicePack.Real(lying, name => name).SequenceEqual(["x/y/Demoness_moan_1.wav", "x/y/2.wav"]) && VoicePack.Real(["sample 1.wav"], name => name).Count == 1);
        string[][] alike = [["WAV/Moan 1.wav", "MP3/moan 1.mp3", "Moan 1.ogg", "WAV 16bit/Moan 1.wav", "MP3 320/Moan 1.mp3", "24-bit 48kHz/Moan 1.wav"], ["Mia (WAV)/Soft/01.wav", "Mia (MP3)/Soft/01.mp3", "Mia/Soft/01.wav"]];
        t.Check("voice pack: the same recording in another format is the same one; another number or another folder is not", alike.All(names => names.Select(VoicePack.NameBesidesFormat).Distinct().Count() == 1)
            && new[] { "WAV/Moan 1.wav", "WAV/Moan 2.wav", "Loud/Moan 1.wav", "Set 1/Moan 1.wav", "Set 2/Moan 1.wav", "Moan 1 24bit.wav" }.Select(VoicePack.NameBesidesFormat).Distinct().Count() == 6);
        string?[] odd = ["own:", "own:..\\..\\ab", "own:../../abc", "own:ABCDEF01", "own:1234567", "own:123456789", "mine:12345678", "", null, "own:1234567\0"];
        t.Check("voice pack: nothing but that is one of these ids, so no name from outside ever becomes a folder", odd.All(one => !Voices.IsOwn(one) && VoicePack.FolderOf(one ?? string.Empty).Length == 0) && VoicePack.FolderOf(id).Length == 8);

        var setup = new CharacterSetup { Voice = id };
        setup.Sanitize();
        var gets = ShareCode.TryDecode(ShareCode.EncodeForPairs(setup), out var got, out _) ? got.Voice : "?";
        t.Check($"voice pack: a pair is told the id and nothing else; without the pack here the character has the voice it has by itself", gets == id && Voices.Of(id, true, "Somebody") == Voices.Of("", true, "Somebody") && Voices.Find(id) == null);
        t.Check("voice pack: names for the list are one line and not too long", VoiceShelf.Clean("  My_voice\r\n pack ") == "My voice pack" && VoiceShelf.Clean(new string('x', 90)).Length == VoiceShelf.LongestName && VoiceShelf.Clean(" \t") == "My voice" && VoiceShelf.Clean(null) == "My voice");
    }

    private static void Put(string folder, string name, float[] samples)
    {
        var path = Path.Combine(folder, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, VoicePack.Wav(Array.ConvertAll(samples, s => (short)(Math.Clamp(s, -1f, 1f) * short.MaxValue))));
    }

    private static VoiceBrought? Bring(VoiceShelf shelf, string folder)
    {
        if (!shelf.Bring(folder, "Mina"))
            return null;
        var clock = Stopwatch.StartNew();
        while (shelf.Busy && clock.Elapsed.TotalSeconds < 60)
            Thread.Sleep(5);
        return shelf.Take();
    }

    /// <summary> A made-up pack: long recordings with a name, single ones in folders, some talk, and a file that is no sound. </summary>
    private static string APack(string at, string name, int more = 0)
    {
        var folder = Path.Combine(at, name);
        var random = new Random(3);
        float[] Long(float hertz, int count) => Row(Enumerable.Range(0, count).SelectMany(i => new[] { Tone(hertz * (0.85f + 0.3f * (float)random.NextDouble()), 0.4f + 0.12f * i, 0.1f + 0.02f * i), Quiet(0.3f) }).Prepend(Quiet(0.3f)).ToArray());
        Put(folder, "Quiet Moans.wav", Long(210f, 8));
        Put(folder, "Loud Moans.wav", Long(330f, 10));
        for (var i = 0; i < 6 + more; i++)
            Put(folder, $"Climax/{i:00}.wav", Tone(300f + 20f * i, 0.9f + 0.1f * i));
        Put(folder, "Dialogue.wav", Long(250f, 5));
        File.WriteAllText(Path.Combine(folder, "broken moan.wav"), "this is no sound at all, only words in a file");
        File.WriteAllText(Path.Combine(folder, "read me.txt"), "terms");
        return folder;
    }

    private static string Marks(string folder) => string.Join('\n', Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal).Select(file => $"{file}|{Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file)))}|{File.GetLastWriteTimeUtc(file).Ticks}"));

    private static void TheShelf(T t, string root)
    {
        var (kept, packs, log) = (Path.Combine(root, "kept"), Path.Combine(root, "packs"), new List<string>());
        using var shelf = new VoiceShelf(kept, log.Add);
        shelf.Look();
        t.Check("voice shelf: with nothing brought along there is nothing on it, and no folder is made", Voices.Own.Length == 0 && !Directory.Exists(kept));

        var pack = APack(packs, "Mina_VA pack");
        var before = Marks(pack);
        var got = Bring(shelf, pack);
        var voice = got?.Voice;
        t.Check($"voice shelf: a pack becomes a voice, called as its folder is (\"{voice?.Name}\", {got?.Said}; {log.LastOrDefault()})", voice is { Name: "Mina VA pack" } && got is { For: "Mina" } && Voices.Own.Length == 1 && Voices.Find(voice.Id) == voice);
        t.Check("voice shelf: how it went is told once, and the user's own files are as they were", shelf.Take() == null && Marks(pack) == before);
        if (voice == null)
            return;

        var said = new List<string>();
        var pools = shelf.Load(voice, said);
        var sizes = Enum.GetValues<VoiceStage>().Select(stage => $"{stage} {(pools.TryGetValue(Voices.Pool(voice, stage), out var sounds) ? sounds.Length : 0)}");
        t.Check($"voice shelf: every part of a round has its moans, one with none those nearest to it ({string.Join(", ", sizes)})",
            said.Count == 0 && Enum.GetValues<VoiceStage>().All(stage => pools.TryGetValue(Voices.Pool(voice, stage), out var sounds) && sounds.Length >= VoicePack.EnoughEach && sounds.All(one => one.Length > 0.25f * Rate && one.Max(MathF.Abs) is > 0.02f and < 0.95f))
            && pools.Keys.All(pool => Voices.IdOf(pool) == voice.Id && SoundRecipes.GroupOf(pool) == SoundGroup.Voice));
        t.Check("voice shelf: it is what a character that picked it moans with, whatever its body", Voices.Of(voice.Id, true, "A") == voice && Voices.Of(voice.Id, false, "A") == voice && SoundRecipes.Moan(voice, 1f, 0.5f, coming: true).Pool == Voices.Pool(voice, VoiceStage.Peak));

        var elsewhere = Path.Combine(root, "other place", "renamed");
        Directory.CreateDirectory(Path.GetDirectoryName(elsewhere)!);
        Copy(pack, elsewhere);
        var again = Bring(shelf, elsewhere);
        t.Check($"voice shelf: the same pack from another folder is the same voice, not a second one, with its new name (\"{again?.Voice?.Name}\")", again?.Voice?.Id == voice.Id && Voices.Own.Length == 1 && Voices.Own[0].Name == "renamed");
        var bigger = Bring(shelf, APack(packs, "Bigger", more: 2));
        t.Check("voice shelf: another pack is another voice", bigger?.Voice is { } other && other.Id != voice.Id && Voices.Own.Length == 2);

        // The same recordings once more as another format would lie beside them, a sample above, and other names: the same voice, with nothing in it twice.
        var twice = Path.Combine(packs, "Both formats");
        Copy(pack, Path.Combine(twice, "WAV"));
        Copy(pack, Path.Combine(twice, "WAV 16bit"));
        Put(twice, "Preview.wav", Tone(200f, 1f));
        var both = Bring(shelf, twice);
        var renamed = Path.Combine(packs, "Other names");
        foreach (var file in Directory.EnumerateFiles(pack, "*.wav", SearchOption.AllDirectories))
            Copy(Path.GetDirectoryName(file)!, Path.Combine(renamed, "Übé" + Path.GetFileName(Path.GetDirectoryName(file))), Path.GetFileName(file));
        var other2 = Bring(shelf, renamed);
        t.Check($"voice shelf: a pack in two formats with a preview beside it is that same voice, each moan once ({both?.Said}), and so is one whose folders were unpacked under other names",
            both?.Voice?.Id == voice.Id && both.Said == got!.Said && other2?.Voice?.Id == voice.Id && Voices.Own.Length == 2);

        (string Why, string Folder)[] bad =
        [
            ("not there", Path.Combine(packs, "nowhere")), ("the shelf itself", kept), ("inside the shelf", Path.Combine(kept, VoicePack.FolderOf(voice.Id))), ("empty", Directory.CreateDirectory(Path.Combine(packs, "empty")).FullName),
            ("only talk", Only("Dialogue 1.wav")), ("too few", Only("moan.wav")), ("young", APack(packs, "Young girl moans")), ("young, by the folder in it", Path.GetDirectoryName(APack(Path.Combine(packs, "Teen moans", "WAV"), "x"))!), ("no sounds", Broken()),
        ];
        var answers = bad.Select(one => (one.Why, Got: Bring(shelf, one.Folder))).ToList();
        t.Check($"voice shelf: a folder it can make nothing of is no voice, and it says why ({string.Join(" | ", answers.Select(a => $"{a.Why}: {a.Got?.Said}"))})",
            answers.All(a => a.Got is { Voice: null, Said.Length: > 10 }) && answers.Select(a => a.Got!.Said).Distinct().Count() >= 6 && Voices.Own.Length == 2 && !Directory.Exists(Path.Combine(kept, "making")));

        // One flat folder with more recordings than are read: the user picked the pack itself, so the answer names the limit.
        var crowded = Directory.CreateDirectory(Path.Combine(packs, "crowded")).FullName;
        for (var i = 0; i <= VoiceShelf.MostRecordings; i++)
            File.WriteAllBytes(Path.Combine(crowded, $"moan {i}.wav"), []);
        var limit = Bring(shelf, crowded);
        t.Check($"voice shelf: a pack with more recordings than are read says how many it has and how many may be ({limit?.Said})", limit is { Voice: null } && limit.Said.Contains($"{VoiceShelf.MostRecordings + 1}", StringComparison.Ordinal) && limit.Said.Contains($"up to {VoiceShelf.MostRecordings}", StringComparison.Ordinal));

        var first = shelf.Bring(pack, "Mina");
        var second = shelf.Bring(pack, "Mina");
        while (shelf.Busy)
            Thread.Sleep(5);
        t.Check("voice shelf: one at a time", first && !second && shelf.Take()?.Voice != null);

        // The names of the whole pack tell what is a line in it.
        var spoken = Path.Combine(packs, "Aoi");
        Put(spoken, "喘ぎ ノーマル.wav", Row(Enumerable.Range(0, 12).SelectMany(i => new[] { Tone(240f, 0.5f + 0.05f * i), Quiet(0.5f) }).Prepend(Quiet(0.4f)).ToArray()));
        Put(spoken, "（1）好き.wav", Tone(240f, 1f));
        Put(spoken, "（2）あっ.wav", Tone(240f, 1f));
        var aoi = Bring(shelf, spoken);
        t.Check($"voice shelf: of a pack that names its moans the lines are left out ({log.LastOrDefault()})", aoi?.Voice != null && log[^1].Contains("3 recordings: 1 left out", StringComparison.Ordinal) && shelf.Remove(aoi.Voice));

        // What the user or something else put into the folder of a voice is none of ours.
        var place = Path.Combine(kept, VoicePack.FolderOf(voice.Id));
        File.WriteAllText(Path.Combine(place, "notes of mine.txt"), "keep");
        var removed = shelf.Remove(Voices.Find(voice.Id)!);
        t.Check("voice shelf: taking one away deletes what was made for it and nothing else", removed && Voices.Find(voice.Id) == null && Voices.Own.Length == 1 && Directory.GetFiles(place) is [var left] && left.EndsWith("notes of mine.txt", StringComparison.Ordinal) && Marks(pack) == before);
        var back = Bring(shelf, pack);
        t.Check($"voice shelf: brought in again it is there, also with something else in its folder, which stays ({back?.Said})", back?.Voice?.Id == voice.Id && shelf.Load(voice, said).Count == 6 && File.Exists(Path.Combine(place, "notes of mine.txt")) && !Directory.Exists(Path.Combine(kept, "making")));
        shelf.Remove(voice);
        t.Check("voice shelf: one of Entwine's own can not be taken away, nor one that is gone load", !shelf.Remove(Voices.All[0]) && shelf.Load(voice, said).Count == 0);

        // A recording larger than is read: its beginning is taken, and of anything else nothing.
        var large = Path.Combine(root, "large.wav");
        File.WriteAllBytes(large, VoicePack.Wav(new short[2 * Rate]));
        var begins = SoundFiles.ReadFile(large, [], null, 100f, 44 + 2 * Rate);
        File.WriteAllBytes(large, [.. "OggS"u8, .. new byte[4000]]);
        t.Check("voice shelf: of a WAV that is too large the beginning is read, another kind is not read at all", begins is [{ Seconds: > 0.99f and < 1.01f }] && SoundFiles.ReadFile(large, [], null, 100f, 1000).Count == 0);

        // Folders that are no voices: a wrong name, no note, a note that is broken or of a later kind.
        foreach (var (name, note) in new[] { ("not hex!", "{\"V\":1,\"Name\":\"a\"}"), ("0000aaaa", ""), ("0000bbbb", "{ broken"), ("0000cccc", "{\"V\":9,\"Name\":\"later\"}"), ("0000dddd", "{\"V\":1,\"Name\":\"fine\"}") })
        {
            Directory.CreateDirectory(Path.Combine(kept, name));
            File.WriteAllText(Path.Combine(kept, name, VoicePack.NoteName), note);
        }

        shelf.Look();
        t.Check($"voice shelf: only whole ones are listed ({string.Join(", ", Voices.Own.Select(one => one.Name))})", Voices.Own.Select(one => one.Name).Order().SequenceEqual(["Bigger", "fine"]));
        t.Check("voice shelf: one with a note and no sounds is silent and breaks nothing", shelf.Load(Voices.Own.First(one => one.Name == "fine"), said).Count == 0);

        // The plugin goes in the middle of it: nothing half made stays.
        var stopped = new VoiceShelf(Path.Combine(root, "stopped"), log.Add);
        stopped.Bring(pack, "Mina");
        stopped.Dispose();
        t.Check("voice shelf: let go of in the middle, it stops soon and leaves nothing half made", !stopped.Busy && !stopped.Bring(pack, "Mina") && (!Directory.Exists(Path.Combine(root, "stopped")) || Directory.GetDirectories(Path.Combine(root, "stopped")).All(folder => VoicePack.ReadNote(folder) != null)));

        string Only(string file)
        {
            var folder = Path.Combine(packs, "only " + file);
            Put(folder, file, Tone(240f, 0.8f));
            return folder;
        }

        string Broken()
        {
            var folder = Directory.CreateDirectory(Path.Combine(packs, "broken")).FullName;
            File.WriteAllText(Path.Combine(folder, "moan.wav"), "no sound, but long enough to look at");
            return folder;
        }
    }

    private static void Copy(string from, string to, string only = "*")
    {
        foreach (var file in Directory.EnumerateFiles(from, only, SearchOption.AllDirectories))
        {
            var target = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }
    }

    /// <summary> Packs that were bought or downloaded, where they are on this computer: folders named in ENTWINE_VOICE_PACKS, with ';' between them. </summary>
    private static void RealPacks(T t)
    {
        var named = (Environment.GetEnvironmentVariable("ENTWINE_VOICE_PACKS") ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries);
        if (named.Length == 0)
        {
            Console.WriteLine("note  voice packs: ENTWINE_VOICE_PACKS is not set");
            return;
        }

        var root = Path.Combine(Path.GetTempPath(), $"entwine-real-voices-{Environment.ProcessId}");
        try
        {
            foreach (var folder in named)
            {
                var log = new List<string>();
                using var shelf = new VoiceShelf(root, log.Add);
                var clock = Stopwatch.StartNew();
                var got = Bring(shelf, folder);
                var took = clock.Elapsed.TotalSeconds;
                var pools = got?.Voice is { } voice ? shelf.Load(voice, []) : [];
                var size = Directory.Exists(root) ? Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Sum(file => new FileInfo(file).Length) / 1048576f : 0f;
                t.Check($"voice pack {Path.GetFileName(folder)}: {got?.Said} in {took:F1} s, {size:F1} MB kept so far ({log.LastOrDefault()})", got?.Voice != null && pools.Count == 6 && pools.Values.All(sounds => sounds.Length >= VoicePack.EnoughEach));
                if (got?.Voice is { } made && Environment.GetEnvironmentVariable("ENTWINE_VOICE_OUT") is { Length: > 0 } target)
                    Copy(Path.Combine(root, VoicePack.FolderOf(made.Id)), Path.Combine(target, made.Name));
            }
        }
        finally
        {
            Voices.Own = [];
            if (Directory.Exists(root))
                Directory.Delete(root, true);
        }
    }
}
