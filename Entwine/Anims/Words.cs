using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Entwine.Anims;

/// <summary> What a word in the name of a mod, a group or an option tells. One word can tell several things. </summary>
[Flags]
internal enum WordKind : uint
{
    None = 0,

    /// <summary> Who goes in, holds or leads; and who takes, is held or follows. </summary>
    Gives = 1 << 0,
    Takes = 1 << 1,

    /// <summary> Who is on top or in charge; and who is below. Most of the time that is who gives and who takes, but not always. </summary>
    Top = 1 << 2,
    Bottom = 1 << 3,
    Male = 1 << 4,
    Female = 1 << 5,

    /// <summary> A word for a person that says nothing about which: partner, player, character. </summary>
    Who = 1 << 6,

    /// <summary> The body it was made for. </summary>
    Size = 1 << 7,
    Race = 1 << 8,

    /// <summary> Another make of the same animation: its version, pace, sound, faces, or how far along it is. </summary>
    Version = 1 << 9,
    Pace = 1 << 10,
    Sound = 1 << 11,
    Stage = 1 << 12,
    Look = 1 << 13,

    /// <summary> An option that is nothing. </summary>
    Off = 1 << 14,

    /// <summary> Words about mods, not about what is in them. </summary>
    Tool = 1 << 15,

    /// <summary> Small words that hold others together. </summary>
    Join = 1 << 16,

    /// <summary> Something plainly everyday; and something mild, that is everyday only where every other word is known and harmless too. </summary>
    Everyday = 1 << 17,
    Mild = 1 << 18,

    /// <summary> Something two people do with each other, for adults; and any other word for adults. </summary>
    Act = 1 << 19,
    Lewd = 1 << 20,

    /// <summary> Something one does alone. </summary>
    Solo = 1 << 21,

    /// <summary> Words for two people together, and for three or more. </summary>
    Two = 1 << 22,
    Many = 1 << 23,

    /// <summary> The other one is no person. </summary>
    Creature = 1 << 24,

    /// <summary> The make most people want, and one that is there for a few. </summary>
    Usual = 1 << 25,
    Rare = 1 << 26,

    /// <summary> Part of the name of an emote. </summary>
    Emote = 1 << 27,
    Number = 1 << 28,

    /// <summary> A word for adults only where it is a name. In a sentence it is of every day as often as not: "wet from the rain", "do not spread it". </summary>
    InNames = 1 << 29,
}

/// <summary> The words mods are named with, and what each tells. Entwine's own list, for English and the spelling mistakes people make. </summary>
internal static class Words
{
    /// <summary> What one does with nobody else, whatever it is called besides. </summary>
    public static bool AloneForSure(string word)
        => word is "solo" or "selfie" or "selfies" or "self" or "myself" or "yourself" or "alone" || word.StartsWith("plush", StringComparison.Ordinal) || word.StartsWith("masturbat", StringComparison.Ordinal) || word.StartsWith("dildo", StringComparison.Ordinal);

    /// <summary> Everything that only tells one make of an animation from another. </summary>
    public const WordKind Variant = WordKind.Size | WordKind.Race | WordKind.Version | WordKind.Pace | WordKind.Sound | WordKind.Stage | WordKind.Look | WordKind.Off
        | WordKind.Usual | WordKind.Rare;

    /// <summary> Words that tell who is meant. </summary>
    public const WordKind Side = WordKind.Gives | WordKind.Takes | WordKind.Top | WordKind.Bottom;

    public const WordKind Sex = WordKind.Male | WordKind.Female;

    private static readonly (WordKind Kind, string Words)[] Lists =
    [
        (WordKind.Gives, "giver givers giving gives give inserter penetrator"),
        (WordKind.Takes, "receiver receivers receiving receives receive reciever recievers recieving reciver reciving recipient taker takers taking"),
        (WordKind.Top, "top tops topping dom doms domme dominant dominator master mistress seme fdom mdom femdom maledom doral dhole dhand danal"),
        (WordKind.Bottom, "bottom bottoms bottoming bot sub subs subby submissive uke fsub msub femsub malesub"),
        (WordKind.Male, "m male males man men boy boys guy guys masc masculine husband him his mhyur"),
        (WordKind.Female, "f female females woman women girl girls gal fem fems femme feminine lady ladies wife her fmiqo"),
        (WordKind.Who, "partner partners person persons player players actor actors character characters char chars participant participants role roles side sides i want be"),
        (WordKind.Size, "big bigger biggest small smaller smallest tall talls taller short shorter shorties standard standart std size sizes sized difference different differences "
            + "height heights scale scaled scaling large larger huge giant tiny average adjusted adjustment low med same similar equal slightly medium proportions"),
        (WordKind.Race, "midlander midlanders mid highlander highlanders high hyur hyurs elezen elezens elez miqo miqote miqotes miqos miqoite roe roes roegadyn roegadyns hrothgar hrothgars "
            + "hroth hroths aura auras xaela raen viera vieras lala lalas lalafell lalafells race races raced all gender genders unisex tribe clan others futa futanari femroe femhroth"),
        (WordKind.Version, "v ver version versions dt dawntrail ew endwalker update updated upgrade upgraded remaster remastered remake fix fixed fixes hotfix beta alpha wip final new old "
            + "legacy original og res resolution hd test testing demo edit edited rework reworked redux prerelease release pre vol volume rev revision"),
        (WordKind.Pace, "slow slower slowest fast faster fastest speed speeds quick quicker rapid pace tempo bpm"),
        (WordKind.Sound, "sound sounds sfx voice voices voiced moan moans moaning audio music muted mute silent silence noise noises scd song songs ost bgm"),
        (WordKind.Stage, "orgasm orgasms climax climaxes climaxing cum cums cumming cumshot finish finisher finale finishing ending end start starts startup starting intro outro loop loops "
            + "looped looping base basic exhausted aftermath stage phase action transition gpose full part minute minutes min sec seconds"),
        (WordKind.Look, "ear ears tail tails wiggle wiggles static expression expressions face faces facial smile smiling grin smug content talking teeth eye eyes closed bulge bulges vfx effect "
            + "effects breast breasts physics phys head movement movements motion animated unanimated custom vanilla color colour visible hidden texture textures dripping skele skeleton skeletons "
            + "body bodies options hand hands leg legs arm arms feet foot peace sign"),
        (WordKind.Off, "none off disable disabled skip omit nothing empty deactivate deactivated no without"),
        (WordKind.Tool, "animation animations anim anims animated emote emotes pose poses posing pack packs megapack modpack pair pairs selection select options option choose pick only core main mod mods "
            + "group groups on enable enabled active activate install installer installation file files toggle toggles setting settings ivcs yab yas bibo skeleton skeletons nsfw sfw wol xiv ffxiv based "
            + "complete required requires optional mode modes type types feature default replacement replaces replace info exclusive edition collection set sets variant variants variation variations "
            + "alternate alternative alt"),
        (WordKind.Join, "with for and or of the a an to in at by from vs as over your my me you x n s is it its on into while when if"),
        (WordKind.Everyday, "hug hugs hugging cuddle cuddles cuddling cuddly cuddler cuddled hugger hugged snuggle snuggles snuggling snug lapcat lappillow lovey dovey sleep sleeps sleeping sleepy asleep nap naps napping slumber slumbering "
            + "carry carries carrying carrier carried piggyback dance dances dancing waltz waltzing tango slowdance ballroom handhold handholding headpat headpats headpatting pat pats"),
        (WordKind.Mild, "embrace embraces embracing princess bridal sleep sleeps sleeping sleepy asleep nap naps napping slumber slumbering carry carries carrying dance dances dancing time long slow big sit sits sitting seated rest resting rests lounge lounging relax relaxed relaxing chill chilling lap laps bench couch sofa chair bed ground lean leaning comfort comforting comfy "
            + "cozy cosy sweet warm soft hold holding holds hands hand together close closer couple couples lovers friend friends love loving laying lying lay standing stand side back front wall "
            + "floor blanket pillow evening morning night shoulder arms head stargazing picnic tea reading cute "
            + "kitty kitten cat cats bunny puppy kitties swaying sway rocking lifting lift lifted leaned huddle huddled campfire fireside fireplace beach rain snow winter summer spring autumn moonlight star stars birthday christmas "
            + "valentine valentines family sibling siblings reunion greeting greet comfortable lazy tired gentle tender happy sad crying glomp glomps glomping twirl spin spinning lounger hammock"),
        (WordKind.Act, "sex sexo fuck fucks fucking fucked fucker missionary doggy doggystyle cowgirl cowgirls cowboy riding ride rides rider ridden blowjob blowjobs bj bjs handjob handjobs hj footjob "
            + "thighjob titjob titfuck boobjob paizuri job oral anal vaginal penetration penetrating penetrated breeding breed breeds bred mating press pound pounds pounding pounded plap plaps "
            + "plapping slam slams slamming rail railing railed bang bangs banging thrust thrusts thrusting cunnilingus cunninlingus lick licks licking licked fingering scissor scissors scissoring trib tribbing "
            + "tribadism nelson facesitting facesit facefuck throat throatfuck deepthroat rimming rimjob prone grind grinding hump humping straddle straddling mount mounting mounted pin pinned pinning "
            + "spank spanking choke choking suck sucking sucks kiss kisses kissing makeout smooch smooching groping grope fondle fondling foreplay pegging spoon spooning lotus "
            + "hold carryfuck cuddlesex kissing thigh thighs eating wreck ram ramming railer clap clapping doggo tribute stuffing stuffed impale impaled bounce bouncing"),
        (WordKind.Lewd, "sex sexo sexy fuck fucks fucking fucked fucker missionary doggy doggystyle cowgirl cowgirls blowjob blowjobs bj bjs handjob handjobs hj footjob thighjob titjob titfuck boobjob "
            + "paizuri oral anal vaginal penetration penetrating penetrated breeding breed breeds bred mating pounding pounded plap plaps plapping railing railed banging thrust thrusts thrusting cunnilingus "
            + "cunninlingus lick licks licking licked fingering scissoring trib tribbing tribadism facesitting facesit facefuck throat throatfuck deepthroat rimming rimjob grind grinding hump humping straddle "
            + "straddling spank spanking spanked choke choking sucking kiss kisses kissing makeout smooch smooching groping grope fondle fondling foreplay pegging creampie "
            + "pussy pussies cock cocks dick dicks penis cunt clit ass asses asshole tit tits titty titties boob boobs booba nipple nipples nude naked lewd nsfw slut slutty whore horny bitch bratty "
            + "cum cums cumming cumshot orgasm orgasms climax squirt squirting ahegao masturbate masturbating masturbation jerking jacking dildo dildos vibrator buttplug hitachi fleshlight "
            + "bdsm bondage shibari shackles shackled slave kinky kink fetish erotic porn hentai xxx adult adults "
            + "stripper striptease twerk twerking teabag panty panties impregnate impregnation pregnant oviposition tentacle tentacles domme dominant subby submissive "
            + "futa futanari erp bareback naughty aroused arousal ivcs yab threesome foursome orgy gangbang spitroast hooker brothel seduce "
            + "seductive sensual lust lustful smut smutty inserter inserters penetrator penetrators penetrate penetrates lapdance lapdances lapdancing lapdancer coitus coital "
            + "postcoital precoital aftersex afterglow frot frotting knotting cockwarming cockwarmer edging edged rut rutting milking lewds uncensored ecchi hanky panky fornicate fornication intercourse "
            + "copulate copulation tiddy tiddies bonk bonking bonked moan moans moaning crotch bulge sperm semen groin vagina anus "
            + "fap faps fapping fapped fingered fingerbang fingerblast fingerblasting cooch coochie cooter cunny cunts clits clitoris labia vulva backshot backshots somno somnophilia noncon dubcon cnc rape raped "
            + "raping molest molested molesting groped rawdog rawdogging dicking dicked creampied creampies breeder impregnated cumflation bukkake gokkun rimmed analingus anilingus fisting fisted pegged strapon "
            + "strapons gloryhole blowbang boner boners erection hardcore milf dilf cuck cuckold cuckolding femdom maledom femsub malesub doral danal dhole dominatrix nudes nudity topless orgies squirted "
            + "squirter dp dvp threesomes foursomes threeway doubleteam spitroasted eiffel lovemaking lactation lactating breastfeeding breastfeed suckling seducing seduced seduction flogging hogtied ballgag "
            + "petplay prostitute humped dryhump spanks yiff nsft smexy genitalia schlong schlongs jizz vag testicles phallus phallic"),
        (WordKind.Lewd | WordKind.InNames, "wet rough spread cheek cheeks explicit passion passionate desire force forced bound strip plug toy toys balls rope collar collared leash leashed chained chains tease teasing teased suck sucks knot "
            + "knotted struggle struggling dom doms sub subs insert inserted inserting insertion insertions jack jerk captured captive escort gag gagged milk milked intimate breast breasts butt booty thicc virgin feral finger rub "
            + "rubs rubbing rubbed nursing worship topping bottoming mistress aftercare aftermath fdom mdom fsub msub quickie nooky hookup frisky steamy spicy dirty filthy nasty freaky pervert perverted harder "
            + "tied restrained restraints blindfold blindfolded handcuffs handcuffed cuffed whip whipped whipping suspended suspension dripping swallow swallowing swallowed pleasure pleasuring pleasured undress "
            + "undressed undressing lingerie hickey hickeys spreading spreads mature unclothed shaft dong plow plows plowing plowed ravage ravaged ravaging"),
        (WordKind.Solo, "solo selfie selfies idle idles pole walk walking walks run running stretch stretching masturbate masturbating masturbation dildo dildos twerk twerking alone phone smoking smoke "
            + "stripper striptease tease teasing struggle struggling shackles suspension waiter plush plushie plushies jerking myself self yourself dance dances dancing dancer"),
        (WordKind.Two, "partner partners couple couples duo duet duets together lovers paired hug hugs hugging hugger hugged cuddle cuddles cuddling snuggle snuggles snuggling embrace embraces embracing "
            + "carry carries carrying carried piggyback waltz waltzing tango slowdance handhold handholding headpat headpats headpatting lap laps kiss kisses kissing makeout smooch spoon spooning nuzzle "
            + "nuzzling massage"),
        (WordKind.Many, "threesome threesomes threeway trio foursome foursomes orgy gangbang spitroast spitroasted eiffel triple dp ffm fmm mmf mfm fmf mff fff mmm sandwich sandwiched foursomes doubleteam "
            + "bukkake"),
        (WordKind.Creature, "tentacle tentacles dog wolf horse horses monster monsters goblin goblins slime slimes golem mimic carbuncle machine machines tonberry morbol malboro ahriman amaljaa amalj orc "
            + "orcs minotaur beast beasts ghost robot chocobo cactuar magitek insect spider dragon vampire demon ultros summon minion"),
        (WordKind.Usual, "standard standart std same similar normal default regular usual recommended basic main core equal medium"),
        (WordKind.Rare, "alt alternate alternative silly test old legacy static exhausted orgasm orgasms climax cum cumming cumshot finish end ending start intro gpose aftermath edge meme feral extra bonus both"),
    ];

    private static readonly Dictionary<string, WordKind> Known = Build();

    /// <summary> The beginnings of words for adults that are looked for inside longer words too: people write them as one word, or make new ones. </summary>
    private static readonly string[] LewdInside =
        ["fuck", "pussy", "blowjob", "handjob", "footjob", "sexual", "masturbat", "dildo", "threesome", "cowgirl", "doggystyle", "cumshot", "creampie", "bondage", "nsfw", "slut", "whore", "futanari", "orgasm", "ahegao", "penetrat", "fck", "fuk", "smut", "lapdanc", "poledanc", "stripdanc", "coital", "insertion", "erotic", "hentai", "cockwarm",
            "facesit", "makingout", "makinglove", "lovemak", "givinghead", "gangbang", "gloryhole", "impregnat", "bdsm", "strapon", "lewd", "genital"];

    /// <summary> Words that tell something only side by side: with others each of them is as ordinary as any. </summary>
    /// <param name="Kind"> What they tell then; none for two that take away what one of them tells alone: "explicit permission". </param>
    /// <param name="Between"> Small words that can stand between them. </param>
    /// <param name="Unless"> Not with one of these right before or behind: "giving head pats", "sitting face to face". </param>
    private sealed record Pair(WordKind Kind, string[] First, string[] Between, string[] Then, string[] Unless);

    private static readonly Dictionary<string, List<Pair>> Pairs = BuildPairs(
    [
        (WordKind.Act | WordKind.Lewd, "make makes making", "", "out", "of"),
        (WordKind.Act | WordKind.Lewd, "make makes making made", "", "love", ""),
        (WordKind.Lewd | WordKind.InNames, "love", "", "making", "i we you they who really just"),
        (WordKind.Lewd, "give gives giving gave get gets getting got receive receives receiving", "him her me you some good great sloppy", "head", "a pat pats patting patted scratch scratches scratching scritches rub rubs rubbing massage massages pet petting start clip clips clipping bone bones tracking tilt movement movements"),
        (WordKind.Lewd, "head", "", "giver giving receiver", ""),
        (WordKind.Lewd, "face faces", "", "sit sits sitting sitter seat ride rides riding rider", "to"),
        (WordKind.Lewd, "sit sits sitting sat seat seated ride rides riding", "on his her him my your their the a", "face faces", "to"),
        (WordKind.Lewd, "leg legs", "on over around his her my your their the", "shoulder shoulders", ""),
        (WordKind.Lewd, "spread spreads spreading", "his her my your their the", "leg legs thighs cheeks", ""),
        (WordKind.Lewd, "leg legs thighs cheeks", "", "spread", ""),
        (WordKind.Lewd, "clap claps clapping clapped", "his her my your their the", "cheeks", ""),
        (WordKind.Lewd, "hand blow foot feet boob tit titty rim nose thigh", "", "job jobs", ""),
        (WordKind.Lewd, "dance dances dancing dancer", "on in his her my your their the a", "lap pole", ""),
        (WordKind.Lewd | WordKind.InNames, "bend bends bending bent", "", "over", ""),
        (WordKind.Lewd, "bend bends bending bent", "him her me you", "over", ""),
        (WordKind.Lewd | WordKind.InNames, "all", "", "fours", ""),
        (WordKind.Lewd | WordKind.InNames, "happy", "", "end ending endings", ""),
        (WordKind.Lewd | WordKind.InNames, "dance dances dancing", "for", "him her me you", ""),
        (WordKind.Lewd | WordKind.InNames, "sleep sleeps sleeping", "with", "him her me you", ""),
        (WordKind.Lewd, "morning", "", "wood", ""),
        (WordKind.Lewd, "balls", "", "deep", ""),
        (WordKind.Lewd | WordKind.InNames, "strap", "", "on ons", ""),
        (WordKind.Lewd, "wet", "", "sound sounds noise noises", ""),
        (WordKind.Lewd, "explicit", "", "content scene scenes material animation animations", ""),
        (WordKind.Lewd, "mature", "", "content audience audiences theme themes", ""),
        (WordKind.Lewd, "18", "and or years", "older over up above", ""),
        (WordKind.Lewd, "sixty", "", "nine", ""),
        (WordKind.Lewd, "not", "", "safe", ""),
        (WordKind.Lewd, "private", "", "parts", ""),
        (WordKind.Lewd, "inside", "of", "her him", "arms embrace hug coat jacket cloak tent house room"),
        (WordKind.None, "explicit", "written prior", "permission consent approval", ""),
        (WordKind.None, "force", "a the", "redraw", ""),
        (WordKind.None, "finger", "", "bone bones", ""),
        (WordKind.None, "harder", "", "than to", ""),
        (WordKind.None, "rough", "", "edge edges idea ideas", ""),
        (WordKind.None, "not dont", "", "spread", ""),
        (WordKind.None, "on against over", "the a", "railing", ""),
        (WordKind.None, "cheek", "to", "cheek", ""),
        (WordKind.None, "belly tummy back neck shoulder head ear", "", "rub rubs rubbing", ""),
    ]);

    private static Dictionary<string, List<Pair>> BuildPairs((WordKind Kind, string First, string Between, string Then, string Unless)[] pairs)
    {
        var made = new Dictionary<string, List<Pair>>(StringComparer.Ordinal);
        foreach (var (kind, first, between, then, unless) in pairs)
        {
            var pair = new Pair(kind, first.Split(' '), between.Split(' '), then.Split(' '), unless.Split(' '));
            foreach (var word in pair.First)
                (made.TryGetValue(word, out var from) ? from : made[word] = []).Add(pair);
        }

        return made;
    }

    /// <summary> Gives the words of a text what they tell together. </summary>
    public static void ReadPairs(List<Token> tokens, string text)
    {
        for (var i = 0; i + 1 < tokens.Count; i++)
        {
            if (!Pairs.TryGetValue(tokens[i].Text, out var pairs))
                continue;

            foreach (var pair in pairs)
            {
                var to = i + 1;
                while (to + 1 < tokens.Count && to < i + 4 && Array.IndexOf(pair.Between, tokens[to].Text) >= 0 && Beside(to))
                    to++;
                if (!Beside(to) || Array.IndexOf(pair.Then, tokens[to].Text) < 0 || i > 0 && Array.IndexOf(pair.Unless, tokens[i - 1].Text) >= 0 || to + 1 < tokens.Count && Array.IndexOf(pair.Unless, tokens[to + 1].Text) >= 0)
                    continue;

                // It is said once, by the first of them; but what two people do is called by both.
                tokens[i] = Told(tokens[i], pair.Kind);
                if ((pair.Kind & WordKind.Lewd) == 0 || (pair.Kind & WordKind.Act) != 0)
                    tokens[to] = Told(tokens[to], pair.Kind);
                break;
            }
        }

        static Token Told(Token token, WordKind kind) => token with { Kind = token.Kind & ~(WordKind.InNames | (kind == WordKind.None ? WordKind.Lewd : WordKind.None)) | kind };

        // Nothing between them that ends a sentence or a name.
        bool Beside(int token) => text.AsSpan(tokens[token - 1].End, tokens[token].Start - tokens[token - 1].End).IndexOfAny(".,;:!?/|()[]{}&+\n") < 0;
    }

    private static Dictionary<string, WordKind> Build()
    {
        var made = new Dictionary<string, WordKind>(StringComparer.Ordinal);
        foreach (var (kind, words) in Lists)
            foreach (var word in words.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                made[word] = made.GetValueOrDefault(word) | kind;
        return made;
    }

    /// <summary> A word as text, and what it tells. The known ones are there already: names are full of them, and by the ten thousand. </summary>
    public static (string Word, WordKind Kind) Read(ReadOnlySpan<char> word)
    {
        if (Known.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(word, out var known, out var kind))
            return (known, kind);

        var made = word.ToString();
        return (made, Of(made));
    }

    /// <summary> What a single word tells; none for one not known. </summary>
    public static WordKind Of(string word)
    {
        if (Known.TryGetValue(word, out var kind))
            return kind;
        if (Bodies.TryRead(word, out var body))
            return body.Kind;

        foreach (var inside in LewdInside)
            if (word.Contains(inside, StringComparison.Ordinal))
                return WordKind.Lewd | (inside is "fuck" or "blowjob" or "handjob" or "footjob" or "cowgirl" or "doggystyle" ? WordKind.Act : WordKind.None);
        if (word.Length >= 6 && (word.EndsWith("sex", StringComparison.Ordinal) || word.StartsWith("sex", StringComparison.Ordinal)))
            return WordKind.Lewd | WordKind.Act;
        return WordKind.None;
    }

    /// <summary> Only the letters and digits, small, without accents: how words are looked up and compared. </summary>
    public static string Squeeze(string text)
    {
        text = Plain(text);
        var made = text.Length <= 256 ? stackalloc char[text.Length] : new char[text.Length];
        var count = 0;
        foreach (var c in text)
            if (char.IsLetterOrDigit(c))
                made[count++] = char.ToLowerInvariant(c);
        return made[..count].ToString();
    }

    /// <summary> The text with accents and the wide letters some write their names in taken off. </summary>
    public static string Plain(string text)
    {
        var plain = true;
        foreach (var c in text)
            plain &= c < 0x80;
        if (plain)
            return text;

        string parted;
        try
        {
            parted = text.Normalize(NormalizationForm.FormKD);
        }
        catch (ArgumentException)
        {
            // Half of a character that takes two.
            return text;
        }

        var made = new StringBuilder(parted.Length);
        foreach (var c in parted)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                made.Append(c);
        return made.ToString();
    }

    /// <summary>
    /// The one who does it and the one it is done to, by the word's own ending: "hugger" or "hugging" and "hugged", "eating" and "eaten".
    /// +1 when <paramref name="a"/> does what is done to <paramref name="b"/>, -1 the other way round, 0 when they have nothing to do with each other.
    /// </summary>
    public static int DoesTo(string a, string b)
    {
        var (stemA, endA) = Verb(a);
        var (stemB, endB) = Verb(b);
        return endA * endB >= 0 || stemA != stemB ? 0 : endA;
    }

    private static readonly (string End, int Does)[] VerbEnds = [("ing", 1), ("er", 1), ("ed", -1), ("en", -1)];

    /// <summary> What a word is about, and by its ending who it speaks of: +1 whoever does it, -1 whoever it is done to, 0 neither. </summary>
    public static (string Stem, int Does) Verb(string word)
    {
        if (word is "held")
            return ("hold", -1);
        if (word is "sat")
            return ("sit", -1);

        foreach (var (end, does) in VerbEnds)
        {
            if (word.Length < end.Length + 3 || !word.EndsWith(end, StringComparison.Ordinal))
                continue;

            var stem = word[..^end.Length];
            if (stem[^1] == 'i')
                stem = stem[..^1] + "y";
            else if (stem.Length > 3 && stem[^1] == stem[^2])
                stem = stem[..^1];
            return stem.Length < 3 ? ("", 0) : (stem, does);
        }

        return ("", 0);
    }
}
