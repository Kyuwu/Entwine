using System;
using System.Collections.Generic;
using System.Globalization;

namespace Entwine.Anims;

/// <summary> Where an animation is played, by the emote it stands in for: what fits together is at one place. </summary>
internal enum AnimPlace
{
    /// <summary> On an emote that keeps going, standing or anywhere. </summary>
    Free,

    /// <summary> Sitting on the ground. </summary>
    Ground,

    /// <summary> Sitting on a chair or bench. </summary>
    Chair,

    /// <summary> Lying on a bed. </summary>
    Bed,

    /// <summary> A way of standing about ("change pose"). </summary>
    Stand,

    /// <summary> On an emote that is over by itself. </summary>
    Once,
}

/// <summary> The emote a file stands in for: its place, its number among the poses there, and the game's name for the animation ("emote/j_pose01_loop"). </summary>
internal readonly record struct EmoteId(AnimPlace Place, int Number, string Key)
{
    /// <summary> True for one that goes on until its player moves. </summary>
    public bool Loops => Place != AnimPlace.Once;
}

/// <summary> The emotes by the game's file for them, and by the names people write in their mods. Made from the game's own Emote sheet (7.4). </summary>
internal static class EmoteNames
{
    /// <summary>
    /// The animation, the emote's name, and its short commands where they differ from the name. A star: the game has no copy of it for women, who play the men's,
    /// so a mod's file for a man (c0101) is everybody's.
    /// </summary>
    private const string Table = """
        emote/amazed=Surprised;emote/angry=Angry;emote/angry_st=Furious;emote/blush=Blush;emote/bow=Bow;emote/cheer=Cheer;emote/clap=Clap;emote/comeon=Beckon
        emote/comfort=Comfort;emote/cry=Cry;emote/dance=Dance;emote/doubt=Doubt;emote/doze=Doze;emote/fume=Fume;emote/goodbye=Goodbye;emote/goodbye_st=Wave
        emote/huh=Huh;emote/joy=Joy;emote/kneel=Kneel;emote/laugh=Chuckle;emote/laugh_st=Laugh;emote/lookout=Lookout;emote/me=Me;emote/no=No;emote/no_st=Deny
        emote/panic=Panic;emote/point=Point;emote/poke=Poke;emote/praise=Congratulate;emote/psych=Psych;emote/salute=Salute;emote/shocked=Shocked
        emote/shrug=Shrug;emote/slap=Rally;emote/soothe=Soothe;emote/stagger=Stagger;emote/stretch=Stretch;emote/sulk=Sulk;emote/think=Think;emote/upset=Upset
        emote/welcome=Welcome;emote/yes=Yes;emote/yes_st=Thumbs Up;emote/make_act=Examine Self;emote/posing=Pose;emote/blowkiss=Blow Kiss;emote/dogeza=Grovel
        emote/joy_st=Happy;emote/orz=Disappointed;emote/airquotes=Air Quotes;emote/salute_gca=Storm Salute:gcsalute;emote/salute_gcb=Serpent Salute:gcsalute
        emote/salute_gcc=Flame Salute:gcsalute;emote/pray=Pray;emote/salute_emp=*Imperial Salute;emote_sp/sp08=*Megaflare;emote/act_emot16=*Crimson Lotus
        emote_sp/sp09_loop=Charmed;emote_sp/sp10_loop=*Cheer On: Blue:cheerob;emote_sp/sp11_loop=*Cheer Wave: Yellow:cheerwy,cheerwave,hiphophurray
        emote_sp/sp12_loop=*Cheer Jump: Red:cheerjr,cheerjump,jumparound;emote_sp/throw_snow_no_vfx=*Throw;emote_sp/throw_snow=*Snowball
        emote/dance_male_loop=*Step Dance:sdance;emote/dance_female_loop=*Harvest Dance:hdance;emote/dance_elezen_loop=Ball Dance:bdance
        emote/dance_lalafell_loop=*Manderville Dance:mdance;emote/stroke_top=Pet:stroke;emote/hand_over=Hand Over;emote/dance01_loop=*Bomb Dance
        emote/battle01=Huzzah:hurray;emote/hirate=Slap;emote/hug=Hug;emote/wedding_hug=Embrace;emote_sp/sp01_loop=Most Gentlemanly:hildibrand,hildy
        emote/fistbump=Fist Bump:fist,brofist;emote/dance03_loop=Thavnairian Dance:thavdance,tdance;emote/dance04_loop=*Gold Dance:gdance
        emote/dance02_loop=Sundrop Dance:sundance;emote/battle02=Battle Stance:bstance;emote/battle03=Victory:victorypose,vpose
        emote/act_emot05=*Backflip:bflip;emote/act_emot04=Eastern Greeting:egreeting;emote_sp/sp02=Eureka;emote/dance05_loop=Moogle Dance:mogdance
        emote/act_emot07=Haurchefant:hknight;emote/act_emot06=Eastern Stretch:estretch;emote/dance06_loop=*Eastern Dance:edance
        emote/loop_emot01_loop=*Red Ranger Pose A:rangerpose1r,rpose1r,rrpa;emote/loop_emot03_loop=*Black Ranger Pose A:rangerpose2r,rpose2r,brpa
        emote/loop_emot02_loop=*Yellow Ranger Pose A:rangerpose3r,rpose3r,yrpa;emote/loop_emot04_loop=*Red Ranger Pose B:rangerpose1l,rpose1l,rrpb
        emote/loop_emot06_loop=*Black Ranger Pose B:rangerpose2l,rpose2l,brpb;emote/loop_emot05_loop=*Yellow Ranger Pose B:rangerpose3l,rpose3l,yrpb
        emote/act_emot02=Facepalm;emote/battle04=Zantetsuken:ztk;emote/act_emot10=Flex;emote/act_emot09=Pay Respects:respect
        emote/act_emot08=Pretty Please:pplease;emote/loop_emot07_loop=Play Dead:pdead;emote_sp/sp03=Diamond Dust:iceheart
        emote/dance07_loop=*Moonlift Dance:moonlift;emote_sp/sp04=Dote;emote/act_emot03=Spectacles;emote_sp/sp05_loop=Songbird;emote_sp/sp06=*Power Up
        emote/act_emot11=Eastern Bow:ebow;emote/loop_emot10_loop=*Squats;emote/loop_emot08_loop=Push-ups;emote/loop_emot09_loop=*Sit-ups
        emote/loop_emot11_loop=Breath Control;emote/act_emot12=Converse;emote/loop_emot12_loop=*Attention;emote/loop_emot13_loop=*At Ease
        emote/loop_emot14_loop=*Box;emote_sp/sp07_loop=Ritual Prayer;emote/loop_emot15_loop=Tremble;emote/loop_emot16_loop=Winded;emote/act_emot13=Aback
        emote/act_emot14=Greeting:greet;emote/dance09_loop=*Box Step:2legit;emote/dance10_loop=*Side Step;emote_sp/sp13=*Ultima;emote/dance08_loop=*Yol Dance
        emote_sp/sp14=Splash;emote/loop_emot17_loop=*Sweat:tillyoubleed;emote/loop_emot18_loop=Shiver;emote/act_emot15=Elucidate;emote/dance11_loop=*Get Fantasy
        emote/dance12_loop=*Popoto Step;emote/loop_emot19_loop=*Hum;emote/loop_emot20_loop=Confirm;emote/loop_emot21_loop=Scheme;emote_sp/sp16=Tomestone
        emote/dance13_loop=*Heel Toe;emote/dance14_loop=*Goobbue Do:mysterymachine;emote_sp/sp15=*Gratuity:makeithail;emote/act_emot17=*Fist Pump
        emote/loop_emot22_loop=Reprimand:youknowyourname;emote/act_emot18=*Senor Sabotender:sabotender;emote/dance15_loop=*Manderville Mambo:mmambo
        emote/act_emot19=Lali-ho;emote_sp/sp17_loop=Simulation M;emote_sp/sp18_loop=Simulation F;emote_sp/sp19=Toast;emote/loop_emot23_loop=Lean
        emote/act_emot20=Headache;emote_sp/sp21=Snap;emote_sp/sp22=Break Fast:bread;emote_sp/sp23=Read;emote/act_emot21=Insist;emote_sp/sp20=Consider:hmm
        emote_sp/sp24_loop=*Wasshoi;emote_sp/sp25=Flower Shower:petals;emote/dance17_loop=*Flame Dance;emote/act_emot22=*High Five:hifive
        emote/loop_emot25_loop=*Guard;emote/loop_emot26_loop=*Malevolence;emote/dance16_loop=Bee's Knees;emote/dance18_loop=*Lali Hop
        emote_sp/sp27=Eat Rice Ball:riceball;emote_sp/sp28=Eat Apple:apple;emote/loop_emot24_loop=*Wring Hands;emote_sp/sp32_loop=Sweep Up:sweep,broom
        emote_sp/sp33=Paint It Black:paintblack;emote_sp/sp34=Paint It Red:paintred;emote_sp/sp35=Paint It Yellow:paintyellow
        emote_sp/sp36=Paint It Blue:paintblue;emote/act_emot24=Pantomime:mime;emote_sp/sp37=Vexed;emote/act_emot23=Shush:shh;emote_sp/sp38=Eat Pizza:pizza
        emote/act_emot25=Clutch Head;emote_sp/sp30=Eat Chocolate:choco;emote_sp/sp31=Eat Egg:egg;emote_sp/sp39=Drink Tea:tea;emote/act_emot26=Determined
        emote_sp/sp40_loop=*Show Right;emote_sp/sp41_loop=*Show Left;emote/act_emot27=Deride:pagaga;emote_sp/sp42=Wow;emote_sp/sp29=Eat Pumpkin Cookie:cookie
        emote/loop_emot27_loop=Spirit;emote_sp/sp43=Magic Trick;emote_sp/sp44=Little Ladies' Dance:ladance;emote/act_emot28=Linkpearl;emote_sp/sp50=Ear Wiggle
        emote_sp/sp51=*Frighten;emote_sp/sp52=Advent of Light:advent;emote/act_emot31=*Jump for Joy 1:jj1;emote/act_emot32=*Jump for Joy 2:jj2
        emote/act_emot33=*Jump for Joy 3:jj3;emote/act_emot34=*Jump for Joy 4:jj4;emote/act_emot35=*Jump for Joy 5:jj5;emote/act_emot29=Hand to Heart
        emote_sp/sp47_loop=*Cheer On: Bright:cheerow;emote_sp/sp48_loop=*Cheer Wave: Violet:cheerwv;emote_sp/sp49_loop=*Cheer Jump: Green:cheerjg
        emote_sp/sp53=All Saints' Charm;emote/dance19_loop=*Lop Hop;emote_sp/sp26=Reference;emote_sp/sp54=Eat Chicken;emote_sp/sp46_loop=Sundering:exodus
        emote/loop_emot28_loop=Slump;emote_sp/sp55_loop=Love Heart:heart;emote/act_emot37=Humble Triumph:waitforit;emote/act_emot36=Victory Reveal:vreveal
        emote_sp/sp45=Fry Egg;emote_sp/sp56=Uchiwasshoi:bigfan;emote/loop_emot29_loop=Attend;emote_sp/sp60_loop=Water;emote_sp/sp61_loop=Shake Drink
        emote/act_emot38=Pose of the Unbound:unbound;emote_sp/sp62_loop=Bouquet;emote_sp/sp63=Blow Bubbles;emote/act_emot39=Ohokaliy
        emote_sp/sp59=Visage Capture:visage;emote_sp/sp69=Photograph;emote/act_emot40=Overreact;emote/act_emot42=Twirl;emote_sp/sp64_loop=*Dazed
        emote/loop_emot30_loop=Rage;emote_sp/sp70_loop=Tomescroll;emote_sp/sp71_loop=Study;emote/dance20=Breaking:breakdance;emote_sp/sp72=Gridanian Sip
        emote_sp/sp72_uldaha=Ul'dahn Sip;emote_sp/sp72_limsa=Lominsan Sip;emote_sp/sp72_loop=Gridanian Gulp;emote_sp/sp72_uldaha_loop=Ul'dahn Gulp
        emote_sp/sp72_limsa_loop=Lominsan Gulp;emote/act_emot41=Limber Up:limber;emote_sp/sp77=Drink Green Tea:greentea;emote_sp/sp77_loop=Savor Tea
        emote_sp/sp65_loop=Pen;emote/act_emot43=Blown Away;emote/act_emot44=Stomp;emote_sp/sp73_loop=*Cheer Rhythm: Red:cheerrr
        emote_sp/sp74_loop=*Cheer Light: Yellow:cheerly;emote/act_emot45=Delighted:delight;emote/act_emot46=Runway Walk:runway
        emote_sp/sp78_loop=*Cheer On: Orange:cheeroo;emote_sp/sp79_loop=*Cheer Wave: Pink:cheerwp;emote_sp/sp80_loop=*Cheer Jump: Indigo:cheerji
        emote_sp/sp67_loop=Carry Book;emote/battle07=Divine Arm;emote/battle08=Divine Disk;emote/battle09=Divine Tiara
        emote_sp/sp86_loop=*Cheer Rhythm: Violet:cheerrv;emote_sp/sp87_loop=*Cheer Rhythm: Bright:cheerrw;emote_sp/sp88_loop=*Cheer Light: Blue:cheerlb
        emote_sp/sp89_loop=*Cheer Light: Green:cheerlg;emote_sp/sp75=Navigate:checkmap;emote_sp/sp82=Magitype;emote/loop_emot31_loop=Cackle
        emote_sp/sp68_loop=Conduct;emote_sp/sp91=Eat Taco:taco;emote_sp/sp91_loop=Devour Taco;emote/loop_emot32_loop=Look Back
        """;

    /// <summary> Emotes that keep going with nothing in their file's name to say so. </summary>
    private static readonly string[] LoopsUnmarked = ["emote/dance", "emote/doze"];

    private static readonly Dictionary<string, string> NameOf;
    private static readonly Dictionary<string, string> KeyOf;
    private static readonly HashSet<string> ForAll;

    /// <summary> The most letters any name here has: no longer run of words is worth looking up. </summary>
    public static readonly int Longest;

    static EmoteNames()
    {
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        var keys = new Dictionary<string, string>(StringComparer.Ordinal);
        var all = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in Table.Split([';', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var (key, rest) = (entry[..entry.IndexOf('=')], entry[(entry.IndexOf('=') + 1)..]);
            if (rest[0] == '*')
                (rest, _) = (rest[1..], all.Add(key));

            // "Cheer On: Blue" has the sign in its name; its short commands come after the last one and have no capitals.
            var last = rest.LastIndexOf(':');
            string[] parts = last > 0 && last + 1 < rest.Length && char.IsLower(rest[last + 1]) ? [rest[..last], rest[(last + 1)..]] : [rest];

            names.TryAdd(key, parts[0]);
            keys.TryAdd(Words.Squeeze(parts[0]), key);
            if (parts.Length > 1)
                foreach (var command in parts[1].Split(','))
                    keys.TryAdd(command, key);
        }

        // What players call them.
        foreach (var (word, command) in new[]
                 {
                     ("bcontrol", "breathcontrol"), ("breathecontrol", "breathcontrol"), ("beeknees", "beesknees"), ("beekness", "beesknees"), ("bees", "beesknees"),
                     ("pushup", "pushups"), ("situp", "situps"), ("squat", "squats"), ("wringhand", "wringhands"), ("sweeping", "sweep"), ("goldendance", "golddance"),
                     ("thavnairiandance", "tdance"), ("imperialsalute", "imperialsalute"), ("wringinghands", "wringhands"), ("flamedancing", "flamedance"),
                     ("sundance", "sundance"), ("goobuedo", "goobbuedo"), ("goobbuedance", "goobbuedo"), ("harvest", "harvestdance"),
                 })
            if (keys.TryGetValue(command, out var key))
                keys.TryAdd(word, key);

        (NameOf, KeyOf, ForAll) = (names, keys, all);
        foreach (var word in keys.Keys)
            Longest = Math.Max(Longest, word.Length);
    }

    /// <summary> The animation behind a name or a command, both without spaces and signs; null where no emote is called that. </summary>
    public static string? Find(ReadOnlySpan<char> squeezed) => KeyOf.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(squeezed, out var key) ? key : null;

    /// <summary> True for an emote men and women play the same file of: whom a mod's file is for does not show there. </summary>
    public static bool SameForAll(EmoteId emote) => ForAll.Contains(emote.Key);

    /// <summary> What the emote of an animation is called in English. </summary>
    public static string Name(EmoteId emote) => emote.Place switch
    {
        AnimPlace.Ground => Pose("Ground sit", emote.Number),
        AnimPlace.Chair => Pose("Sit", emote.Number),
        AnimPlace.Bed => Pose("Doze", emote.Number),
        AnimPlace.Stand => Pose("Stand", emote.Number),
        _ => NameOf.GetValueOrDefault(emote.Key, NameOf.GetValueOrDefault(emote.Key.EndsWith("_loop", StringComparison.Ordinal) ? emote.Key[..^5] : emote.Key, emote.Key)),
    };

    // The poses are counted from 0 by the game's "change pose", and so by everybody.
    private static string Pose(string word, int number) => string.Create(CultureInfo.InvariantCulture, $"{word} {number}");

    private static readonly (string Start, AnimPlace Place)[] PoseFiles = [("j_pose", AnimPlace.Ground), ("s_pose", AnimPlace.Chair), ("l_pose", AnimPlace.Bed), ("pose", AnimPlace.Stand)];

    /// <summary> The way into an emote that goes on ("emote/j_pose01_start"): whose body it is for, and the emote it leads to. False for every other file. </summary>
    public static bool TryReadStart(string gamePath, out int race, out EmoteId emote)
    {
        (race, emote) = (0, default);
        const string start = "_start.pap";
        if (!gamePath.EndsWith(start, StringComparison.Ordinal))
            return false;
        var bare = gamePath[..^start.Length];
        return TryRead(bare + "_loop.pap", out race, out emote) || TryRead(bare + ".pap", out race, out emote);
    }

    /// <summary>
    /// The race code and the emote of a player's animation file, from its game path. False for everything that is no emote of the whole body: faces, walks,
    /// fights, weapons, things carried, monsters, the way into or out of a pose, and the half-body copies the game plays while walking.
    /// </summary>
    public static bool TryRead(string gamePath, out int race, out EmoteId emote)
    {
        (race, emote) = (0, default);
        const string head = "chara/human/c", body = "/bt_common/";
        if (!gamePath.StartsWith(head, StringComparison.Ordinal) || !gamePath.EndsWith(".pap", StringComparison.Ordinal) || gamePath.Length < 40)
            return false;
        if (!int.TryParse(gamePath.AsSpan(head.Length, 4), NumberStyles.None, CultureInfo.InvariantCulture, out race) || race is < 101 or > 1804 || race % 100 != 1)
            return false;

        var at = head.Length + 4;
        if (string.CompareOrdinal(gamePath, at, "/animation/a", 0, 12) != 0 || string.CompareOrdinal(gamePath, at + 16, body, 0, body.Length) != 0)
            return false;

        // An emote's name is one text for all the files there are of it: they come by the ten thousand.
        var whole = gamePath.AsSpan((at + 16 + body.Length)..^4);
        var slash = whole.IndexOf('/');
        if (slash < 0 || slash != whole.LastIndexOf('/') || whole[..slash] is not ("emote" or "emote_sp"))
            return false;

        var key = NameOf.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(whole, out var known, out _) ? known : whole.ToString();
        var name = key.AsSpan(slash + 1);
        emote = name switch
        {
            "sit" => new EmoteId(AnimPlace.Chair, 0, key),
            "jmn" => new EmoteId(AnimPlace.Ground, 0, key),
            "bed_liedown_loop" => new EmoteId(AnimPlace.Bed, 0, key),
            _ => default,
        };
        if (emote.Key != null)
            return true;

        if (name.EndsWith("_loop", StringComparison.Ordinal))
        {
            var pose = name[..^5];
            foreach (var (start, place) in PoseFiles)
            {
                if (pose.StartsWith(start) && int.TryParse(pose[start.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var number))
                {
                    emote = new EmoteId(place, number, key);
                    return true;
                }
            }
        }

        // Everything else the game has twice or more: for a part of the body, or on the way in and out.
        if (name.EndsWith("_start", StringComparison.Ordinal) || name.EndsWith("_end", StringComparison.Ordinal) || name.StartsWith("u_", StringComparison.Ordinal)
            || name.StartsWith("add_", StringComparison.Ordinal) || name.StartsWith("j_", StringComparison.Ordinal) || name.StartsWith("s_", StringComparison.Ordinal)
            || name.StartsWith("b_", StringComparison.Ordinal))
            return false;

        var loops = name.EndsWith("_loop", StringComparison.Ordinal) || Array.IndexOf(LoopsUnmarked, key) >= 0;
        emote = new EmoteId(loops ? AnimPlace.Free : AnimPlace.Once, 0, key);
        return true;
    }
}
