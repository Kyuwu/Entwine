using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Entwine.Anims;

namespace Entwine.Tests;

/// <summary> Finding the animations for two in mods, on made-up mods built the way real ones are: every layout, the names, and files that are damaged or mean harm. </summary>
internal static partial class AnimsFindTests
{
    private static readonly int[] Tall = [101, 201, 301, 401, 501, 601, 701, 801, 901, 1001, 1301, 1401, 1501, 1601, 1701, 1801];
    private static readonly int[] Everybody = [101], Woman = [801], Man = [101], BigMan = [901];

    public static void Run(T t)
    {
        Paths(t);
        Phrases(t);
        TwoEmotes(t);
        OneEmote(t);
        TwoGroups(t);
        TwoMods(t);
        BySex(t);
        Numbered(t);
        Three(t);
        Makes(t);
        Packs(t);
        Copies(t);
        LeftOut(t);
        Sides(t);
        ShortNames(t);
        ForAdults(t);
        Picks(t);
        SameEveryTime(t);
        AfterScoring(t);
        Unforeseen(t);
        ForOne(t);
        Reads(t);
        ReadsNothingBad(t);
        Damaged(t);
    }

    // ---- made-up mods ----

    private static int made;

    /// <summary> Files for one emote ("j_pose01"), one for all these bodies; the ways in and out come with it where the game has them. </summary>
    private static Dictionary<string, string> F(string emote, int[]? races = null, bool own = false)
    {
        var files = new Dictionary<string, string>();
        var folder = emote.StartsWith("sp", StringComparison.Ordinal) ? "emote_sp" : "emote";
        var name = emote is "sit" or "jmn" or "dance" or "comfort" or "sulk" or "goodbye" ? emote : $"{emote}_loop";
        var tag = ++made;
        foreach (var race in races ?? Tall)
            files[$"chara/human/c{race:D4}/animation/a0001/bt_common/{folder}/{name}.pap"] = own ? $"files\\{tag}\\{race}\\{name}.pap" : $"files\\{tag}\\{name}.pap";
        return files;
    }

    private static Dictionary<string, string> Both(params Dictionary<string, string>[] all) => all.SelectMany(f => f).ToDictionary(f => f.Key, f => f.Value);

    private static ModOption O(string name, params Dictionary<string, string>[] files) => new(name, "", [.. Both(files)]);

    private static ModGroup G(string name, params ModOption[] options) => new(name, "", ModGroupKind.Single, 0, options, []);

    private static ModGroup Many(string name, params ModOption[] options) => new(name, "", ModGroupKind.Multi, 0, options, []);

    private static ModFiles M(string name, params ModGroup[] groups) => new(name.ToLowerInvariant(), name, "Somebody", "", new ModOption("", "", []), groups);

    private static ModFiles Plain(string name, params Dictionary<string, string>[] files) => M(name) with { Default = O("", files) };

    private static List<FoundAnim> Find(params ModFiles[] mods) => Finder.Find(mods);

    /// <summary> The finds that would be shown among the others. </summary>
    private static List<FoundAnim> Sure(params ModFiles[] mods) => Find(mods).Where(f => f.Sure >= FoundAnim.SureEnough).ToList();

    private static string Tell(IEnumerable<FoundAnim> found)
        => string.Join("; ", found.Select(f => $"{f.Name} {f.Sure:F2} [{string.Join(" + ", f.Parts.Select(p => $"{p.Side} {EmoteNames.Name(p.Emote)}"))}] x{f.Variants.Count}"));

    private static bool Pair(List<FoundAnim> found, string gives, string takes)
        => found is [{ People: 2 } one] && one.Parts.Single(p => p.Side == PartSide.Gives).Emote.Key == $"emote/{gives}" && one.Parts.Single(p => p.Side == PartSide.Takes).Emote.Key == $"emote/{takes}";

    // ---- the parts ----

    private static void Paths(T t)
    {
        const string man = "chara/human/c0101/animation/a0001/bt_common/";
        t.Check("animations, paths: an emote that keeps going, with its body", EmoteNames.TryRead(man + "emote/loop_emot18_loop.pap", out var race, out var emote) && race == 101 && emote.Place == AnimPlace.Free && EmoteNames.Name(emote) == "Shiver");
        t.Check("animations, paths: the poses by place and number", EmoteNames.TryRead(man + "emote/j_pose02_loop.pap", out _, out var ground) && ground is { Place: AnimPlace.Ground, Number: 2 }
            && EmoteNames.TryRead(man + "emote/s_pose01_loop.pap", out _, out var chair) && chair is { Place: AnimPlace.Chair, Number: 1 } && EmoteNames.TryRead(man + "emote/l_pose02_loop.pap", out _, out var bed) && bed is { Place: AnimPlace.Bed, Number: 2 }
            && EmoteNames.TryRead(man + "emote/jmn.pap", out _, out var first) && first is { Place: AnimPlace.Ground, Number: 0 } && EmoteNames.TryRead(man + "emote/pose03_loop.pap", out _, out var stand) && stand is { Place: AnimPlace.Stand, Number: 3 });
        t.Check("animations, paths: one that is over by itself says so", EmoteNames.TryRead(man + "emote/comfort.pap", out _, out var once) && !once.Loops);

        string[] not =
        [
            man + "emote/j_pose01_start.pap", man + "emote/u_hug.pap", man + "resident/idle.pap", man + "resident/move_a.pap", man + "ability/2gb_bgb/abl001.pap", man + "ornament_sp/m6001/onm_pose01_loop.pap",
            "chara/human/c0101/animation/a0001/bt_2sw_emp/emote/b_pose01_loop.pap", "chara/human/c0801/animation/f0002/nonresident/worry.pap", "chara/weapon/w1920/animation/a0001/wp_common/resident/idle.pap",
            "chara/monster/m0168/animation/a0001/bt_common/emote/hug.pap", "chara/human/c9999/animation/a0001/bt_common/emote/hug.pap", "chara/human/c401/animation/a0001/bt_common/emote/hug.pap", "notes/" + man + "emote/hug.pap",
            "", "chara/human/c", "chara/human/c0101/animation/a0001/bt_common/emote/", "chara/human/c0101/animation/a0001/bt_common/.pap",
        ];
        t.Check($"animations, paths: walks, fights, faces, weapons, things carried, monsters and broken paths are none ({string.Join(", ", not.Where(p => EmoteNames.TryRead(p, out _, out _)))})", not.All(p => !EmoteNames.TryRead(p, out _, out _)));
    }

    private static void Phrases(T t)
    {
        static string Played(string text) => string.Join(" / ", new Phrase(text).Played.Select(p => $"{p.Side.Side}:{string.Join("+", p.Emotes.Select(m => m.Key ?? $"{m.Place}{string.Join(",", m.Numbers)}"))}"));

        (string Text, string Says)[] told =
        [
            ("Standing hug (Dom-Sweep/Sub-Confirm)", "Gives:emote_sp/sp32_loop / Takes:emote/loop_emot20_loop"),
            ("/Hum for the giver, /Lean for the taker", "Gives:emote/loop_emot19_loop / Takes:emote/loop_emot23_loop"),
            ("replaces Gsit 1 for the top partner and Gsit2 for the bottom partner", "Gives:Ground1 / Takes:Ground2"),
            ("Top: Sit-ups, Bottom: Push-ups", "Gives:emote/loop_emot09_loop / Takes:emote/loop_emot08_loop"),
            ("Dom-chairSit1-2/Sub-ChairSit3-4", "Gives:Chair1,2 / Takes:Chair3,4"),
            ("Dom-G,Tdances/Sub-Beesknees", "Gives:emote/dance04_loop+emote/dance03_loop / Takes:emote/dance16_loop"),
            ("DomCsit2/SubCsit3", "Gives:Chair2 / Takes:Chair3"),
            ("(Receiver-Breathcontrol) (Giver-Squats)", "Takes:emote/loop_emot11_loop / Gives:emote/loop_emot10_loop"),
            ("Lifting: Ball Dance - Lifted: Step Dance", "Gives:emote/dance_elezen_loop / Takes:emote/dance_male_loop"),
        ];
        foreach (var (text, says) in told)
            t.Check($"animations, words: \"{text}\" is {says} ({Played(text)})", Played(text) == says);

        (string Text, int Bodies)[] matches = [("Mtall x Ftall", 2), ("MxF (Same Size)", 2), ("M x F (Big x Small)", 2), ("Standard M X Tall M/F", 2), ("FMiqo + FMiqo + FMiqo", 3), ("Spin FXFXF", 3), ("Au-Ra M x Au-Ra F", 2), ("Next text", 0), ("Big Hug", 0), ("Max fox", 0)];
        foreach (var (text, bodies) in matches)
            t.Check($"animations, words: \"{text}\" sets {bodies} bodies against each other ({new Phrase(text).Match.Count})", new Phrase(text).Match.Count == bodies);

        t.Check("animations, words: what one does says more than where one lies", new Phrase("Top (Receiver)").OneSide is { Side: PartSide.Takes } && new Phrase("Bottom (Giver)").OneSide is { Side: PartSide.Gives });
        t.Check("animations, words: both sides in one name are no side", new Phrase("Giver x Taker").OneSide == null);
        t.Check("animations, words: bodies out of words written as one", Bodies.TryRead("hyurmiqauraviera", out var many) && many.Fits(801) && many.Fits(101) && !many.Fits(501) && Bodies.TryRead("mroehroth", out var big) && big.Fits(901) && big.Fits(1501) && !big.Fits(1001)
            && !Bodies.TryRead("tallow", out _) && !Bodies.TryRead("hero", out _));
    }

    private static void TwoEmotes(T t)
    {
        var core = Sure(M("[Maker] Bench Hug [Gsit1_2]", G("Core", O("Core", F("j_pose01"), F("j_pose02"))), G("Sound Toggle", O("On"), O("Off"))));
        t.Check($"animations: two emotes in one option are one animation, each person a file for every body ({Tell(core)})", core is [{ Name: "Bench Hug", People: 2 } hug] && hug.Parts.All(p => p.Files.Count == Tall.Length) && hug.Parts[0].Option == "Core > Core");
        t.Check("animations: also without any option", Sure(Plain("Bench Hug", F("j_pose01"), F("j_pose02"))).Count == 1);

        var split = Sure(M("Long Hug [Gsit1_2]", G("Core", O("Core", F("j_pose02"))), G("Giver Expression", O("Smile", F("j_pose01")), O("Talking", F("j_pose01")))));
        t.Check($"animations: one part in the main option and the other among its faces belong together ({Tell(split)})", Pair(split, "j_pose01_loop", "j_pose02_loop") && split[0].Variants.Count == 2);

        var named = Sure(Plain("Hug (breathcontrol) (hdance)", F("loop_emot11", Woman), F("dance_female", Everybody), F("sp43", Tall)));
        t.Check($"animations: an emote that is over by itself is no person ({Tell(named)})", named is [{ People: 2 }]);
        var same = F("j_pose01");
        var twice = Find(Plain("Hug", same, same.ToDictionary(f => f.Key.Replace("pose01", "pose02"), f => f.Value)));
        t.Check($"animations: one file on two emotes is one person, who can pick where ({Tell(twice)})", twice.Count == 0);
    }

    private static void OneEmote(T t)
    {
        var pick = Sure(M("Laying Cuddle [Sit 1]", G("I want to be", O("On Top", F("s_pose01")), O("On Bottom", F("s_pose01")))));
        t.Check($"animations: two options on one emote are the two people ({Tell(pick)})", Pair(pick, "s_pose01_loop", "s_pose01_loop") && pick[0].Parts[0].Files[101] != pick[0].Parts[1].Files[101]);

        var speeds = Sure(M("Wall Hug [Lean]", G("Speed", O("Slow TOP", F("loop_emot23")), O("Fast TOP", F("loop_emot23")), O("Slow BOTTOM", F("loop_emot23")), O("Fast BOTTOM", F("loop_emot23")))));
        t.Check($"animations: with speeds it stays one, slow with slow and fast with fast ({Tell(speeds)})", speeds is [{ Variants.Count: 2 } one] && one.Variants.All(v => v.Parts.Select(p => p.Option.Contains("Slow")).Distinct().Count() == 1));

        var places = Sure(M("Long Cuddle", Many("Options Top", O("Doze Pose 1", F("l_pose01")), O("Guard", F("loop_emot25"))), Many("Options Bottom", O("Doze Pose 1", F("l_pose01")), O("Guard", F("loop_emot25")))));
        t.Check($"animations: the same on a bed and on an emote is one, and nobody is on the bed with somebody who is not ({Tell(places)})", places is [{ Variants.Count: 2 } both] && both.Variants.All(v => v.Parts[0].Emote == v.Parts[1].Emote));
    }

    private static void TwoGroups(T t)
    {
        var sizes = Sure(M("Lifted Hug",
            Many("Giver (Hum)", O("Standard M", F("loop_emot19", Everybody)), O("Tall M", F("loop_emot19", Everybody)), O("Big M", F("loop_emot19", BigMan))),
            Many("Receiver (Flamedance)", O("with Standard M", F("dance17", Everybody)), O("with Tall M", F("dance17", Everybody)), O("with Big M", F("dance17", Everybody)))));
        t.Check($"animations: two groups are the two people, and every size goes with its own ({Tell(sizes)})", Pair(sizes, "loop_emot19_loop", "dance17_loop") && sizes[0].Variants.Count == 3
            && sizes[0].Variants.All(v => v.Parts[1].Option.EndsWith(v.Parts[0].Option.Split("> ")[1], StringComparison.Ordinal)));
        t.Check($"animations: the plain size is the first pick ({sizes[0].Parts[0].Option})", sizes[0].Parts[0].Option.EndsWith("Standard M", StringComparison.Ordinal));

        ModOption[] Each(string emote, int[] races) => races.Select(r => O($"{(Bodies.IsFemale(r) ? "F" : "M")} {new[] { "Midlander", "Highlander", "Elezen", "Miqote", "Roe", "Lala", "Aura", "Hrothgar", "Viera" }[Bodies.Tribe(r)]}", F(emote, [r]))).ToArray();
        var bodies = Sure(M("Bench Cuddle", Many("TOP Option", Each("sit", Tall)), Many("Bottom Option", Each("sit", Tall))));
        t.Check($"animations: an option for each body is one person with a file for each ({Tell(bodies)})", bodies is [{ Variants.Count: 1 } bench] && bench.Parts.All(p => p.Files.Count == Tall.Length));
    }

    private static void TwoMods(T t)
    {
        var top = Plain("Couch Cuddle [Top] [Sit 1]", F("s_pose01"));
        var bottom = Plain("Couch Cuddle [Bottom] [Sit 2]", F("s_pose02"));
        var joined = Sure(top, bottom);
        t.Check($"animations: two mods with a part each are one, and each part knows its mod ({Tell(joined)})", Pair(joined, "s_pose01_loop", "s_pose02_loop") && joined[0].Parts.Select(p => p.Mod).SequenceEqual([top.Folder, bottom.Folder]));
        t.Check("animations: two mods of different people do not belong together", Find(top, bottom with { Author = "Another" }).Count == 0);
        t.Check("animations: half an animation is none", Find(top).Count == 0);
        t.Check("animations: two mods are for adults when one of them is", joined[0].Adult == false && Find(top, bottom with { Description = "nsfw" }) is [{ Adult: true }]);
    }

    private static void BySex(T t)
    {
        var actors = Sure(M("Standing Hug", Many("Actors", O("F", F("j_pose01")), O("M", F("j_pose01")), O("F (no sounds)", F("j_pose01")), O("M (no sounds)", F("j_pose01")))));
        t.Check($"animations: \"M\" and \"F\" on one emote of something two do are the two ({Tell(actors)})", Pair(actors, "j_pose01_loop", "j_pose01_loop") && actors[0].Variants.Count == 2);

        var idle = Find(M("Lazy Idle", Many("Actors", O("F", F("pose01", Woman)), O("M", F("pose01", Man)))));
        t.Check($"animations: of something one does alone they are a file for each body ({Tell(idle)})", idle.Count == 0);

        var sets = Sure(M("Slow Ride", Many("Female (talls)", O("Top (breathcontrol)", F("loop_emot11", Woman)), O("Bottom (pushups)", F("loop_emot08", Woman))), Many("Male (talls)", O("Top (breathcontrol)", F("loop_emot11", Man)), O("Bottom (pushups)", F("loop_emot08", Man)))));
        t.Check($"animations: a group for women and one for men, each with both parts, are one animation ({Tell(sets)})", sets is [{ Variants.Count: 1 } ride] && ride.Parts.All(p => p.Files.Count == 2));
    }

    private static void Numbered(T t)
    {
        var partners = Sure(M("Evening Cuddle [Chairsit1]", G("I am", O("Off"), O("Partner 1", F("s_pose01")), O("Partner 2", F("s_pose01")))));
        t.Check($"animations: numbered partners ({Tell(partners)})", partners is [{ People: 2 }]);
        var sides = Sure(M("Evening Cuddle", G("Person", O("Left", F("s_pose01")), O("Right", F("s_pose02")))));
        t.Check($"animations: left and right ({Tell(sides)})", sides is [{ People: 2 }]);
        var poses = Sure(M("Evening Cuddle", G("Choose", O("Pose 1", F("s_pose01")), O("Pose 2", F("s_pose01")))));
        t.Check($"animations: numbered poses of something two do ({Tell(poses)})", poses is [{ People: 2 }]);
        t.Check("animations: numbered poses of something else are only poses", Find(M("Evening Mood", G("Choose", O("Pose 1", F("s_pose01")), O("Pose 2", F("s_pose01"))))).Count == 0);
    }

    private static void Three(T t)
    {
        ModOption[] Set() => [O("None"), O("Bottom - F Miqo'te [Water]", F("sp60", Woman)), O("Top Hugging - F Miqo'te [Guard]", F("loop_emot25", Everybody)), O("Top Kissing - F Miqo'te [Bee's Knees]", F("dance16", Woman))];
        var tower = Sure(M("Tower", G("FMiqo + FMiqo + FMiqo", Set()), G("MHroth + FMiqo + FMiqo", Set()), G("FHyur + FHyur + FHyur", Set())));
        t.Check($"animations: three people, and the bodies they are made for are only makes of it ({Tell(tower)})", tower is [{ People: 3, Variants.Count: 3 } three] && three.Parts.Count(p => p.Side == PartSide.Gives) == 2 && three.Variants.All(v => v.Parts.Select(p => p.Option.Split(" >")[0]).Distinct().Count() == 1));

        var trio = Sure(M("Sofa Threesome", G("Size", O("Same size", F("dance_male", Everybody), F("dance_elezen", Everybody), F("dance03", Everybody)), O("Big", F("dance_male", BigMan), F("dance_elezen", BigMan), F("dance03", BigMan)))));
        t.Check($"animations: three emotes at once where the name says three ({Tell(trio)})", trio is [{ People: 3, Variants.Count: 2 }]);

        var pack = Sure(M("Party", Many("All of them", O("1 Train (Dom1,2-G,Tdances/Sub-Beesknees)", F("dance04", Everybody), F("dance03", Everybody), F("dance16", Everybody)), O("2 Long hug (Dom-Hum,Lean/Sub-Shiver)", F("loop_emot19", Everybody), F("loop_emot23"), F("loop_emot18")))));
        t.Check($"animations: \"Dom1,2\" are two people, \"Dom-Hum,Lean\" is one who can choose ({Tell(pack)})", pack.Count == 2 && pack.Any(p => p.People == 3) && pack.Any(p => p.People == 2 && p.Parts[0].Emote.Key == "emote/loop_emot19_loop"));

        var unsaid = Find(Plain("Something", F("j_pose01"), F("j_pose02"), F("j_pose03")));
        t.Check($"animations: three emotes and no word about people are not shown among the sure ones ({Tell(unsaid)})", unsaid.All(u => u.Sure < FoundAnim.SureEnough));
    }

    private static void Makes(T t)
    {
        ModOption Size(string name) => O(name, F("j_pose01"), F("j_pose02"));
        var plain = Sure(M("Deep Hug [GSit 1 2]", Many("Animation (Pick One)", Size("Big Size Difference"), Size("Small Size Difference"), Size("Slow"), Size("Fast (no sound)"), Size("Silly Version"), Size("Same Size (Default)"))));
        t.Check($"animations: sizes, speeds and versions are one tile, and the plain one is shown first ({Tell(plain)}: {plain[0].Variants[0].Note})", plain is [{ Variants.Count: 6 }] && plain[0].Variants[0].Note.StartsWith("Same Size", StringComparison.Ordinal));

        var acts = Sure(M("Lotus Pack", G("Version (Gsit 1, 2)", O("Off"), Size("Swaying Cuddle: same size"), Size("Swaying Cuddle: smaller"), Size("Hand Massage"), Size("Nap: slow"), Size("Nap: fast"))));
        t.Check($"animations: options that are different things are a tile each, with their own makes ({Tell(acts)})", acts.Count == 2 && acts.All(a => a.Variants.Count == 2) && acts.Any(a => a.Name.Contains("Cuddle", StringComparison.Ordinal)) && acts.Any(a => a.Name.Contains("Nap", StringComparison.Ordinal)));

        var groups = Sure(M("[Maker] Bored Pack V1",
            Many("Standing Arms Hug [Rage]", O("[Top] Standing Arms Hug", F("loop_emot30")), O("[Bottom] Standing Arms Hug", F("loop_emot30"))),
            Many("Sleepy Cuddle [Water]", O("[Top] Sleepy Cuddle", F("sp60")), O("[Bottom] Sleepy Cuddle", F("sp60"))),
            Many("Sleepy Cuddle Loop [Guard]", O("[Top] Loop", F("loop_emot25")), O("[Bottom] Loop", F("loop_emot25")))));
        t.Check($"animations: groups with a name of their own and both parts are a tile each, a loop of one is not ({Tell(groups)})", groups.Count == 2 && groups.Any(g => g.Name == "Sleepy Cuddle" && g.Variants.Count == 2));

        var shared = F("j_pose01");
        var second = F("j_pose02");
        var start = M("Deep Hug", G("Core", O("Core", shared, second))) with { Default = O("", shared, second) };
        t.Check($"animations: what a mod has without options and once more in them counts once ({Tell(Sure(start))})", Sure(start) is [{ Variants.Count: 1 }]);
    }

    private static void Packs(T t)
    {
        ModOption Two(string name, string a, string b) => O(name, F(a), F(b));
        var pack = Sure(M("Night Pack V3", Many("Cuddles",
                Two("011 [Dom&Sub] Bench Hug (Dom-Csit3/Sub-Csit2)", "s_pose03", "s_pose02"),
                Two("012 [Dom&Sub] [Maker] Wall Hug (Dom-Hum/Sub-Lean)", "loop_emot19", "loop_emot23"),
                O("013 [Solo] Curl Up, Belly Side (Gsit1,2)", F("j_pose01"), F("j_pose02")),
                Two("014 Bed Snuggles (Hugger-BedPose2/Hugged-BedPose1)", "l_pose02", "l_pose01"),
                O("015 Goodbye wave (Wave)", F("goodbye")),
                O("016 Unbearable (Hugger-Comfort/Hugged-Sulk)", F("comfort"), F("sulk"))),
            Many("Idles", O("001 Phone (Idle1)", F("pose01")), O("002 Lean (Idle2)", F("pose02")), O("003 Sway (Hum)", F("loop_emot19")), O("004 Two idles (Idle3,4)", F("pose03"), F("pose04")))));
        t.Check($"animations: a pack has a tile for each of its options that is for two, and none for the others ({Tell(pack)})", pack.Select(p => p.Name).Order().SequenceEqual(["Bed Snuggles", "Bench Hug", "Unbearable", "Wall Hug"]));
        t.Check("animations: in a pack the option says who plays what", pack.Single(p => p.Name == "Wall Hug").Parts.Single(p => p.Side == PartSide.Gives).Emote.Key == "emote/loop_emot19_loop" && pack.Single(p => p.Name == "Bed Snuggles").Parts.Single(p => p.Side == PartSide.Gives).Emote.Number == 2);

        var parted = Sure(M("Pack", Many("Hugs", O("1 [Dom] Table Hug (Hum/Lean)", F("loop_emot19"), F("loop_emot23")), O("2 [Sub] Table Hug (Shiver/Guard)", F("loop_emot18"), F("loop_emot25")), O("3 [Dom] Floor Hug (Gsit1)", F("j_pose01")), O("4 [Sub] Floor Hug (Gsit2)", F("j_pose02")))));
        t.Check($"animations: an option for each part, by the same name, are one ({Tell(parted)})", parted.Count == 2 && parted.All(p => p.People == 2));
    }

    private static void Copies(T t)
    {
        var own = M("[Maker] Table Hug V1.0 [Hum_Lean]", G("Core", O("Core", F("loop_emot19"), F("loop_emot23"))));
        var pack = M("Night Pack", Many("Hugs", O("154 [Dom&Sub] [Maker] Table Hug (Dom-Gdance/Sub-Tdance)", F("dance04"), F("dance03")), O("155 [Dom&Sub] [Maker] Couch Hug (Dom-Csit1/Sub-Csit2)", F("s_pose01"), F("s_pose02"))));
        var both = Sure(own, pack);
        t.Check($"animations: the same one in a pack and in its own mod is one tile that knows both ({Tell(both)})", both.Count == 2 && both.Single(b => b.Name == "Table Hug") is { AlsoIn.Count: 1, SameIds.Count: 1, Variants.Count: 2 });
        var alone = Find(own)[0].Id;
        var table = both.Single(b => b.Name == "Table Hug");
        t.Check("animations: a heart given before the other mod came still counts", table.Id == alone || table.SameIds.Contains(alone));

        var newer = own with { Folder = "elsewhere", Name = "[Maker] Table Hug V2.1 [Hum_Lean]" };
        var versions = Sure(own, newer);
        t.Check($"animations: two versions of a mod are one tile, the newer one first, with the id it always had ({versions[0].ModName})", versions is [{ AlsoIn.Count: 1 } kept] && kept.Mod == "elsewhere" && kept.Id == alone);
        var twins = Sure(own, own with { Folder = "other", Name = "[Weaver] Table Hug [Lean_Shiver]", Author = "Another", Groups = [G("Core", O("Core", F("loop_emot23"), F("loop_emot18")))] });
        t.Check($"animations: a second one of the same name gets its maker's name behind it ({string.Join(", ", twins.Select(w => w.Name))})", twins.Select(w => w.Name).Any(n => n == "Table Hug") && twins.Any(w => w.Name is "Table Hug (Weaver)" or "Table Hug (Maker)"));
        t.Check("animations: mods of different makers with the same name are two tiles, with a name each", Sure(own, own with { Folder = "other", Name = "[Others] Table Hug [Gsit1_2]", Author = "Another", Groups = [G("Core", O("Core", F("j_pose01"), F("j_pose02")))] }) is [var a, var b] && a.Name != b.Name && a.Id != b.Id);
    }

    private static void LeftOut(T t)
    {
        (string What, ModFiles Mod)[] none =
        [
            ("a dance", Plain("Hip Dance", F("dance16", Everybody))), ("a dance on two emotes", Plain("Hip Dance", F("dance16", Everybody), F("dance04", Everybody))), ("idles", Plain("Shy Idle Pack", F("pose01"), F("pose02"), F("pose03"))),
            ("idles with faces", M("Swing", G("Slow", O("Smile", F("pose02")), O("Shy", F("pose02"))), G("Fast", O("Smile", F("pose02"))))), ("a way to sit", Plain("Leg Kicks", F("s_pose01"))),
            ("hugging a plushie", M("Plushie Cuddle", Many("Animations", O("idle4", F("pose04")), O("groundsit 2", F("j_pose02"))))), ("one marked for one", M("Pack", Many("Hugs", O("[Solo] Hug (Hum,Lean)", F("loop_emot19"), F("loop_emot23")), O("[Dom&Sub] Hug (Dom-Gsit1/Sub-Gsit2)", F("j_pose01"), F("j_pose02")))) with { Groups = [Many("Hugs", O("[Solo] Hug (Hum,Lean)", F("loop_emot19"), F("loop_emot23")))] }),
            ("two groups with a name each", M("Rest", G("Phone Time", O("On", F("j_pose01"))), G("Book Time", O("On", F("j_pose02"))))), ("three ways to sit, an option each", M("Kitty", G("Miqo'te Female", O("/groundsit1", F("j_pose01", Woman)), O("/groundsit2", F("j_pose02", Woman)), O("/groundsit3", F("j_pose03", Woman))))),
            ("a monster and one person", M("Slime Hug", G("Core", O("Main", F("dance_elezen", Woman), F("sp43"))))),
        ];
        foreach (var (what, mod) in none)
            t.Check($"animations, left out: {what} ({Tell(Find(mod))})", Sure(mod).Count == 0);

        var elsewhere = new Dictionary<string, string>();
        foreach (var path in new[] { "resident/idle", "resident/move_a", "ability/2gb_bgb/abl001", "ability/2gb_bgb/abl002", "emote/j_pose01_start", "emote/j_pose02_start" })
            elsewhere[$"chara/human/c0101/animation/a0001/bt_common/{path}.pap"] = $"{path.Replace('/', '\\')}.pap";
        t.Check("animations, left out: walks, fights and ways into a pose alone", Find(Plain("Couple Hug", elsewhere)).Count == 0);
        t.Check("animations, left out: nothing at all", Find().Count == 0 && Find(M("Empty")).Count == 0);
    }

    private static void Sides(T t)
    {
        var described = Plain("Quiet Hug [Hum_Lean]", F("loop_emot19"), F("loop_emot23")) with { Description = "This one replaces:\r\n/Hum for the taker\r\n/Lean for the giver\r\n\r\nHave fun" };
        t.Check("animations, sides: the description tells them where the names do not", Pair(Sure(described), "loop_emot23_loop", "loop_emot19_loop"));

        var match = Sure(M("Tight Hug", G("Pair (Giver x Taker)", O("Mbig x Ftall", F("loop_emot08", BigMan), F("loop_emot18", Woman)), O("Mtall x Mtall", F("loop_emot08", Man), F("loop_emot18", Man)))));
        t.Check($"animations, sides: \"M x F\" with a file for him and one for her ({Tell(match)})", Pair(match, "loop_emot08_loop", "loop_emot18_loop") && match[0].Parts.All(p => p.SideSure is > 0.4f and < 0.8f));

        var rider = Sure(M("Shoulder Ride", G("Pick", O("Top", F("j_pose01")), O("Bottom", F("j_pose01")))));
        t.Check("animations, sides: the one on top of a ride is the one who rides, and that is less sure", rider is [{ } ride] && ride.Parts.Single(p => p.Label == "Top") is { Side: PartSide.Takes, SideSure: < 0.7f });

        var none = Sure(Plain("Quiet Hug", F("j_pose01"), F("j_pose02")));
        t.Check($"animations, sides: with nothing to go by they are hardly more than a guess ({none[0].Parts[0].SideSure:F1})", none[0].Parts.All(p => p.SideSure <= 0.3f));
        var name = Sure(Plain("Dom Hug [Gsit1_2]", F("j_pose01"), F("j_pose02")));
        t.Check($"animations, sides: one side in a name for both emotes says nothing ({Tell(name)})", name is [{ } dom] && dom.Parts[0].Side != dom.Parts[1].Side && dom.Parts.All(p => p.SideSure <= 0.3f));
    }

    private static void ShortNames(T t)
    {
        (string Mod, string Name)[] names =
        [
            ("[Maker] Sideways Hug [Gsit1_2]", "Sideways Hug"), ("somebody NSFW Going For A Hug (Tall Standard) IVCS", "Going For A Hug"), ("[Maker][IVCS] N&S Long Hug V1.0", "Long Hug"), ("[Lab] WoL - Floor Hug (breathcontrol) (hdance) v1.0", "Floor Hug"),
            ("[Maker] Seated Hug for Standard & Tall Races", "Seated Hug"), ("[Maker] Arm Pulling Hug Big M X Standard F ", "Arm Pulling Hug"), ("Hug [Sit2 Sit3] [Maker]", "Hug"), ("[Maker] Big Winter Hug [GSit 1 2]", "Big Winter Hug"),
            ("[Maker] - What A Hug !", "What A Hug"), ("CUDDLE TIME 2.0", "Cuddle Time"), ("[Maker] Stand-up Hug", "Stand-Up Hug"), ("Friend's Hug", "Friend's Hug"), ("Share It Hug", "Share It Hug"), ("quiet hug v2 [maker]", "Quiet Hug"),
            ("\u25BD\u250AEvening Hug", "Evening Hug"), ("Garden Hug For All [Sit 1]", "Garden Hug"),
        ];
        foreach (var (mod, name) in names)
        {
            var found = Find(Plain(mod, F("j_pose01"), F("j_pose02")));
            t.Check($"animations, names: \"{mod.Trim()}\" is \"{name}\" ({found.FirstOrDefault()?.Name})", found is [{ } one] && one.Name == name);
        }

        var many = Find(Enumerable.Range(0, 30).Select(i => Plain($"A Very Long And Winding Evening Hug On The Old Bench {(char)('a' + i % 26)}{(char)('a' + i / 26)}tumn [Gsit1_2]", F("j_pose01"), F("j_pose02"))).ToArray());
        t.Check($"animations, names: 30 of the same long name are there once each and fit their tiles (longest {many.Max(m => m.Name.Length)}: {many[0].Name}, {many[^1].Name})", many.Count == 30 && many.Select(m => m.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 30 && many.All(m => m.Name.Length <= 32));
        t.Check("animations, names: every one has a name that says nothing, once each", many.Select(m => m.Cover).Distinct().Count() == 30 && many.All(m => m.Cover.StartsWith("Floor ", StringComparison.Ordinal)));
        var odd = Find(Plain("\uD83D\uDC95 \uD83D\uDC95", F("j_pose01"), F("j_pose02")), Plain("[Gsit 1 2]", F("j_pose01"), F("j_pose02")), Plain("\u6E29\u6696\u62E5\u62B1", F("j_pose01"), F("j_pose02")));
        t.Check($"animations, names: names of signs, of emotes only and in other letters give a tile a name too ({string.Join(", ", odd.Select(o => $"\"{o.Name}\""))})", odd.Count == 3 && odd.All(o => o.Name.Length > 0));
    }

    private static void ForAdults(T t)
    {
        ModFiles Named(string name, string description = "") => Plain(name, F("j_pose01"), F("j_pose02")) with { Description = description };
        string[] everyday = ["Bench Hug", "Spoon Cuddles", "Slow Dance Together", "Sleeping Together [Doze1_2]", "Princess Carry", "Holding Hands", "Bed Snuggles (Dom-Gsit1/Sub-Gsit2)"];
        foreach (var name in everyday)
            t.Check($"animations, everyday: \"{name}\"", Find(Named(name)) is [{ Adult: false }]);

        string[] adult = ["Doggy", "Sleeping Missionary", "CuddleSex", "Cuddle [NSFW]", "The Mission", "Pinned", "Making Out", "Lap Dance", "Booba Cuddles", "Cuddle (IVCS)", "Something", "Evening", "Sleeping Qwert", "Dance Of Qwert", "Carry Qwert", "Holding Hands Qwert"];
        foreach (var name in adult)
            t.Check($"animations, for adults: \"{name}\", for it is not plainly everyday", Find(Named(name)).All(f => f.Adult));

        // Everyday words that are none together, and words for adults beside a plain "cuddle": sure of itself, for of one clip in eight nobody can see what it is.
        string[] together =
        [
            "Giving Head Cuddle", "Give Me Head Cuddle", "Head Giver Snuggle", "Face Sitting Cuddle", "FaceSitting Hug", "Sitting On Her Face Cuddle", "69 Cuddle", "Sleeping 69", "Standing Carry", "Wall Carry", "Carry", "Making Love Cuddle",
            "Cuddle Fap", "Cooch Cuddle", "Backshot Snuggle", "Snuggle and Finger", "Cuddle and Rub", "Nursing Cuddle", "Somno Cuddle", "Femdom Cuddle", "Legs Over Shoulder Cuddle", "Cuddle With Happy Ending", "Hand Job Cuddle", "All Fours Cuddle",
            "Bent Over Hug", "Cuddle Strap-On", "Wet Cuddle", "Rough Snuggles", "Tied Up Cuddle", "Dance On My Lap", "Sleeping Bottom", "Sleep With Me", "Threeway Cuddle", "Mistress Cuddle",
            "Cuddle R-18", "Mature Cuddle", "Cuddle Not Safe For Work", "Unclothed Cuddle", "Smexy Hug", "Cuddle Inside Her",
        ];
        Lists("for adults without a doubt", together.Select(n => Named(n)), f => f is { Adult: true, Doubt: false });
        string[] plain =
        [
            "Head Pats", "Giving Head Pats", "Head On Shoulder Cuddle", "Face To Face Cuddle", "Cuddling Out in the Rain", "Making Breakfast Cuddle", "Cheek To Cheek Cuddle", "Belly Rub Cuddle", "Hug From Behind", "Bridal Carry", "Piggyback Carry",
            "Princess Carry [Hum_Lean]", "Head Pat", "Cuddle On The Couch", "Big Spoon Little Spoon Cuddle", "Sleeping On The Couch", "Slow Dance (Dom-Gdance/Sub-Tdance)", "Hug [FDom&Sub]", "Nap Time", "Lap Pillow", "Kitty Cuddles", "Headpats and Cuddles",
        ];
        Lists("everyday, or for the clips to say", plain.Select(n => Named(n)), f => f is { Adult: false } or { Doubt: true });

        string[] ordinary =
        [
            "Check out my Discord for more!", "Making this took me two weeks", "Try it out with your partner", "Two who sit cheek to cheek", "For when you come in wet from the rain", "Do not edit this mod without explicit permission, and do not spread it",
            "Dom uses /gsit 1, sub uses /gsit 2", "So much passion went into this one", "Please enable IVCS on a male character", "Rough edges with small races", "Sit face to face and hold each other", "Give her head pats for as long as you like", "Clips a bit on thicc bodies", "I love making these, please do not spread them",
            "Best with breast and butt physics off", "If you get head clipping, turn the camera",
            "It is a bit rough. Force a redraw if it does not load", "The finger bones are next, and are harder than they look", "Do not spread my files. My desire is to make more of these", "Lean on the railing and watch the stars", "Safe for work", "Safe inside her arms",
            "Version 1.69 fixes the hands", "Made out of an old idle", "Sitting on the edge of the bed, her head on his shoulder", "An intimate hug for two who missed each other", "This sucks less than my first one",
        ];
        Lists("everyday with an ordinary description", ordinary.Select(d => Named("Long Hug", d)), f => f is { Adult: false });
        string[] telling =
        [
            "The two make out on the bench", "She gives him head", "He is sitting on her face", "69 for two", "Get rough with your sub", "Tied up with rope", "Contains explicit content", "A toggle for wet noises", "18+ only", "Two make love slowly", "A hand job under the blanket",
            "Spread her legs", "Needs a body with genitals", "Contains mature content", "R-18", "This mod is not safe for work", "You have to be 18 or older", "Lewdness toggle", "He is inside her the whole time", "Private parts are animated", "Sixty-nine for two", "Uses the shaft and balls bones", "For adults", string.Join(' ', Enumerable.Repeat("A long and quiet hug.", 90)) + " NSFW",
        ];
        Lists("for adults by what is said of it", telling.Select(d => Named("Long Hug", d)), f => f is { Adult: true, Doubt: false });

        ModFiles With(string group, string option, string file) => M("Long Hug", new ModGroup("Pose", group, ModGroupKind.Single, 0, [new ModOption("On", option, [.. Both(F("j_pose01"), F("j_pose02")).Select(f => new KeyValuePair<string, string>(f.Key, file + f.Value))])], []));
        t.Check("animations, for adults: also when an option, its group or the place of its files says so, and only then", Find(With("NSFW, for two", "", "")) is [{ Adult: true }] && Find(With("", "The two have sex", "")) is [{ Adult: true }] && Find(With("", "", "nsfw\\")) is [{ Adult: true }]
            && Find(With("For big ones too", "Needs IVCS for the toes", "sub\\")) is [{ Adult: false }]);
        ModOption Counted(string name) => O($"{name} (Dom-Gsit1/Sub-Gsit2)", F("j_pose01"), F("j_pose02"));
        t.Check("animations, everyday: the 69th of a long list is no 69", Find(M("Pack", Many("Hugs", Counted("68. Bench Hug"), Counted("69. Wall Hug"), Counted("70. Floor Hug")))) is { Count: 3 } counted && counted.All(f => !f.Adult)
            && Find(M("Pack", Many("Hugs", Counted("68. Bench Hug"), Counted("69. Wall 69"), Counted("70. Floor Hug")))).Count(f => f.Adult) == 1);

        // Of switches that go together the files are kept by their mix, but what is said stands with the switch.
        ModFiles Mixed(string said) => M("Pack", Many("Hugs", Counted("Bench Hug"), Counted("Wall Hug")), new ModGroup("Hug", "", ModGroupKind.Combining, 0, [new ModOption("Sofa Hug", said, [])], [O(""), O("Sofa Hug", F("s_pose01"), F("s_pose02"))]));
        t.Check($"animations, for adults: also when the switch of a mix says so ({string.Join(", ", Find(Mixed("NSFW")).Select(f => $"{f.Name} {f.Adult}"))})", Find(Mixed("NSFW")).Count(f => f.Adult) == 1 && Find(Mixed("For two")) is { Count: 3 } mixed && mixed.All(f => !f.Adult));

        void Lists(string what, IEnumerable<ModFiles> mods, Func<FoundAnim, bool> right)
        {
            var wrong = mods.Where(m => Find(m) is not [{ } one] || !right(one)).Select(m => $"\"{m.Name}\" {m.Description}").ToList();
            t.Check($"animations, {what}: {mods.Count()} names ({string.Join(", ", wrong)})", wrong.Count == 0);
        }

        t.Check("animations, for adults: also when only the description says so", Find(Named("Bench Hug", "Has a toggle for nsfw sounds")) is [{ Adult: true }]);
        foreach (var tags in new string[][] { ["Animation", "NSFW"], ["18+"], ["Emote", "adult animation"] })
            t.Check($"animations, for adults: also when only its tags say so ({string.Join(", ", tags)})", Find(Named("Bench Hug") with { Tags = tags }) is [{ Adult: true, Doubt: false }]);
        t.Check("animations, everyday: whoever is called \"Spicy Cat\" can make a hug too, but not \"NSFW Cat\"", Find(Named("Bench Hug") with { Author = "Spicy Cat" }) is [{ Adult: false }] && Find(Named("Bench Hug") with { Author = "NSFW Cat" }) is [{ Adult: true }]);
        t.Check("animations, everyday: also with tags that say nothing of it", Find(Named("Bench Hug") with { Tags = ["Animation", "Emotes", "SFW", "Couple", ""] }) is [{ Adult: false }]);
        t.Check("animations, for adults: also when only another option of the mod says so", Find(M("Bench Hug", G("Core", O("Core", F("j_pose01"), F("j_pose02"))), G("More", O("Off"), O("Moans")))) is [{ Adult: true }]);
        var one = Named("Bench Hug [Maker]");
        t.Check("animations, for adults: a tile is, when one of its copies is", Find(one, one with { Folder = "b", Description = "18+ nsfw" }) is [{ Adult: true }]);
    }

    private static void Picks(T t)
    {
        var sizes = Find(M("Tight Hug", G("Pair", O("Mtall x Ftall", F("loop_emot08", Man), F("loop_emot18", Woman)), O("Mbig x Ftall", F("loop_emot08", BigMan), F("loop_emot18", Woman)), O("Mbig x Mbig", F("loop_emot08", BigMan), F("loop_emot18", BigMan)))))[0];
        t.Check($"animations, picks: the make for the bodies there are ({sizes.For(901, 801).Note}, {sizes.For(901, 901).Note}, {sizes.For(101, 801).Note})", sizes.For(901, 801).Note == "Mbig x Ftall" && sizes.For(901, 901).Note == "Mbig x Mbig" && sizes.For(101, 801).Note == "Mtall x Ftall");

        // One file for everybody, and only the words tell for whom.
        var words = Find(M("Lifted Hug", Many("Giver (Hum)", O("Standard M", F("loop_emot19", Everybody)), O("Tall M (Elezen)", F("loop_emot19", Everybody)), O("Standard F", F("loop_emot19", Everybody))),
            Many("Receiver (Flamedance)", O("Standard F with Standard M", F("dance17", Everybody)), O("Standard F with Tall M", F("dance17", Everybody)), O("Tall F with Standard F", F("dance17", Everybody)))))[0];
        string Picked(int his, int hers) => string.Join(" + ", words.For(his, hers).Parts.Select(p => p.Option.Split("> ")[1]));
        t.Check($"animations, picks: also where everybody plays one file ({Picked(501, 801)}; {Picked(101, 1401)}; {Picked(801, 601)})",
            Picked(501, 801) == "Tall M (Elezen) + Standard F with Tall M" && Picked(101, 1401) == "Standard M + Standard F with Standard M" && Picked(801, 601) == "Standard F + Tall F with Standard F");

        var part = sizes.For(101, 801).Parts[1];
        t.Check("animations, picks: a body without a file of its own plays the nearest", part.FileFor(801) == part.Files[801] && part.FileFor(1801) == part.Files[801]);
        t.Check("animations, picks: with no files at all there is none", new AnimPart("m", "", part.Emote, new Dictionary<int, string>(), PartSide.Unknown, 0f, "").FileFor(101) == null);
    }

    private static void SameEveryTime(T t)
    {
        var mods = Enumerable.Range(0, 40).Select(i => i % 4 == 0 ? Plain($"[Maker] Hug {i} [Gsit1_2]", F("j_pose01"), F("j_pose02")) : M($"Pack {i}", Many("Hugs",
            O($"1 Couch {i} Hug (Dom-Csit1/Sub-Csit2)", F("s_pose01"), F("s_pose02")), O("2 Wall Hug (Dom-Hum/Sub-Lean)", F("loop_emot19"), F("loop_emot23")), O("3 Wave (Wave)", F("goodbye"))))).ToArray();
        string Print(IEnumerable<ModFiles> list) => JsonSerializer.Serialize(Finder.Find(list.ToList()));
        var first = Print(mods);
        var random = new Random(5);
        t.Check("animations: the same mods give the very same list, in whatever order they come", Enumerable.Range(0, 5).All(_ => Print(mods.OrderBy(_ => random.Next())) == first));
        t.Check("animations: every id is there once", Find(mods) is var all && all.Select(a => a.Id).Distinct().Count() == all.Count);
    }

    /// <summary> What mods sorted by hand showed to go wrong, each on a made-up mod built the same way. </summary>
    private static void AfterScoring(T t)
    {
        static bool Has(FoundAnim f, string a, string b) => f.Variants.Any(v => v.Parts.Any(p => p.Option.EndsWith(a, StringComparison.Ordinal)) && v.Parts.Any(p => p.Option.EndsWith(b, StringComparison.Ordinal)));

        // Two words for one person, the weaker one next to the emote.
        var rider = Sure(M("Rider", G("Masculine Receiver (Top) (Gsit 1)", O("Middie", F("j_pose01", Man))), G("Fem Top (Receiver) (Gsit 1)", O("Miqo", F("j_pose01", Man))), G("Bottom (Giver) (Gsit 2)", O("Enabled", F("j_pose02", Man)))));
        t.Check($"animations: \"Receiver (Top) (Gsit 1)\" is one who takes, whichever word is nearer to the emote ({Tell(rider)})",
            rider is [{ People: 2 } r] && r.Parts.Single(p => p.Side == PartSide.Gives).Emote.Number == 2 && r.Parts.Single(p => p.Side == PartSide.Takes).Emote.Number == 1);

        // Every size with its own size, whichever of the two its name puts first.
        var tall = Sure(M("Lift", G("Giver", O("Standard M for Tall MF", F("loop_emot10", Man)), O("Tall M for Standard MF", F("loop_emot10", Man))), G("Receiver", O("Standard M X Tall MF", F("loop_emot12", Man)), O("Tall M X Standard MF", F("loop_emot12", Man)))));
        t.Check($"animations: \"Tall M x Standard MF\" on the one who takes is for a tall giver ({Tell(tall)})",
            tall is [{ Variants.Count: 2 } l] && Has(l, "Standard M for Tall MF", "Standard M X Tall MF") && Has(l, "Tall M for Standard MF", "Tall M X Standard MF"));
        var each = Sure(M("Lift", G("Giver", O("Tall x Standard", F("loop_emot10", Man))), G("Receiver", O("Standard x Tall", F("loop_emot12", Man)))));
        t.Check($"animations: or for a standard one, where each puts itself first ({Tell(each)})", each is [{ Variants.Count: 1 } e] && (e.Parts.Single(p => p.Side == PartSide.Takes).MadeFor & Entwine.Anims.Bodies.Bit(101)) != 0 && (e.Parts.Single(p => p.Side == PartSide.Takes).MadeFor & Entwine.Anims.Bodies.Bit(501)) == 0);

        // A group for each giver that names its own body again in every option, and one receiver whose options are a body each.
        int[] men = [101, 301, 701, 1301, 1701], women = [201, 401, 801, 1401, 1801], tallMen = [501], tallWomen = [601, 1001, 1601];
        var seated = Sure(M("Seated Hold for Standard & Tall Races",
            Many("Receiver [Sitting Cpose 1 (s_pose01_loop)]", O("Standard M (HyurMiqAuraViera)", F("s_pose01", men)), O("Standard F (HyurMiqAuraViera)", F("s_pose01", women)), O("Tall M (Elezen)", F("s_pose01", tallMen)), O("Tall F (ElezenRoeHroth)", F("s_pose01", tallWomen))),
            Many("Standard M Giver [Sitting Cpose 2 (s_pose02_loop)] Choose One", O("Standard M X Standard MF", F("s_pose02", men)), O("Standard M  X Tall MF", F("s_pose02", men))),
            Many("Standard F Giver [Sitting Cpose 2 (s_pose02_loop)] Choose One", O("Standard F X Standard MF", F("s_pose02", women)), O("Standard F X Tall MF", F("s_pose02", women))),
            Many("Tall M Giver [Sitting Cpose 2 (s_pose02_loop)] Choose One", O("Tall M X Standard MF", F("s_pose02", tallMen)), O("Tall M X Tall MF", F("s_pose02", tallMen))),
            Many("Tall F Giver [Sitting Cpose 2 (s_pose02_loop)] Choose One", O("Tall F X Standard MF", F("s_pose02", tallWomen)), O("Tall F X Tall MF", F("s_pose02", tallWomen)))));
        string Seated(int gives, int takes) => seated is [{ } s] && s.For(gives, takes) is var make && make.Parts.Single(p => p.Side == PartSide.Takes).FileFor(takes) is { } file
            ? $"{make.Note.Replace("  ", " ")}{(make.Parts.Single(p => p.Side == PartSide.Takes).Files.ContainsKey(takes) ? "" : $", borrowed {file}")}" : "none";
        t.Check($"animations: \"Standard M giver: Standard M x Standard MF\" is for a standard partner, a woman as well as a man ({Seated(101, 801)}; {Seated(101, 1401)}; {Seated(801, 201)}; {Seated(101, 101)})",
            Seated(101, 801) == "Standard M X Standard MF" && Seated(101, 1401) == "Standard M X Standard MF" && Seated(801, 201) == "Standard F X Standard MF" && Seated(101, 101) == "Standard M X Standard MF");
        t.Check($"animations: and \"x Tall MF\" only for a tall one ({Seated(101, 601)}; {Seated(1401, 501)}; {Seated(501, 801)}; {Seated(1001, 1601)})",
            Seated(101, 601) == "Standard M X Tall MF" && Seated(1401, 501) == "Standard F X Tall MF" && Seated(501, 801) == "Tall M X Standard MF" && Seated(1001, 1601) == "Tall F X Tall MF");

        // Every race of the partner, not only the first.
        var races = Sure(M("Dance", G("Giver", O("Standard M x Standard F", F("dance04", Man)), O("Tall M x Tall F", F("dance04", Man))), G("Receiver (Miqote F)", O("Size M", F("dance03", Man)), O("Size L", F("dance03", Man))), G("Receiver (Elezen F)", O("Size M", F("dance03", Man)), O("Size L", F("dance03", Man)))));
        t.Check($"animations: each make of the partner that goes as well is a make of its own ({Tell(races)}: {string.Join("; ", races.SelectMany(f => f.Variants).Select(v => string.Join(" + ", v.Parts.Select(p => p.Option))))})", races is [{ } d] && d.Variants.Count == 4
            && d.Variants.Count(v => v.Parts.Any(p => p.Option.EndsWith("Tall M x Tall F", StringComparison.Ordinal)) && v.Parts.Any(p => p.Option.StartsWith("Receiver (Elezen F)", StringComparison.Ordinal))) == 2);

        // An option with everybody in it, beside groups that have one each.
        var both = Sure(M("Lift", G("Giver", O("Standard M x Tall F", F("loop_emot10", Man))), G("Receiver", O("Tall F for Standard M", F("loop_emot12", Man))), G("Big M x Big M", O("On", F("loop_emot10", BigMan), F("loop_emot12", BigMan)))));
        t.Check($"animations: an option with both parts in it is a make of the same animation ({Tell(both)})", both is [{ Variants.Count: 2 } two] && two.Variants.Any(v => v.Parts.All(p => p.Files.ContainsKey(901))));

        // A side beats a number, and left goes with left.
        var sofa = Sure(M("Sofa cuddle", G("Top", O("Both", F("s_pose01", Man)), O("Right", F("s_pose01", Man)), O("Left", F("s_pose01", Man))), G("Bottom", O("Left", F("s_pose02", Man)), O("Right", F("s_pose02", Man)), O("Lap", F("s_pose02", Man)))));
        t.Check($"animations: \"Left\" in the group \"Top\" is still the top, and goes with the other's left ({Tell(sofa)})", sofa is [{ } c] && c.Parts.Any(p => p.Side == PartSide.Gives) && Has(c, "Top > Left", "Bottom > Left") && Has(c, "Top > Right", "Bottom > Right")
            && !c.Parts[0].Option.EndsWith("Both", StringComparison.Ordinal));

        // Two options of a pack that are one animation.
        ModOption Pair(string name) => O(name, F("j_pose01"), F("j_pose02"));
        var pack = Sure(M("Megapack", Many("Misc poses", Pair("001 cuddle nap"), O("002 tug of war (pose 1) - csit 1", F("s_pose01")), O("003 tug of war (pose 2) - csit 1", F("s_pose01")), O("004 human seat (sat on) - gsit 1", F("j_pose01")), O("005 human seat (sitting) - gsit 1", F("j_pose01")),
            O("006 bench hug", F("s_pose01"), F("s_pose02")), O("007 thinking - gsit 1", F("j_pose01")))));
        t.Check($"animations: \"(pose 1)\" and \"(pose 2)\", \"(sat on)\" and \"(sitting)\" of a pack are a pair each, and what stands alone is none ({Tell(pack)})", pack.Count == 4 && pack.Count(f => f.Parts.Select(p => p.Option).Distinct().Count() == 2) == 2
            && pack.Any(f => f.Parts.Any(p => p.Option.Contains("sat on", StringComparison.Ordinal) && p.Side == PartSide.Takes)));

        // Two poses to choose from.
        var choice = Sure(M("Party", Many("All of them", O("1 Kitten cuddle (Dom-Gsit3/Sub-Gsit1,2)", F("j_pose03"), F("j_pose01"), F("j_pose02")), O("2 Long hug (Dom-Hum/Sub-Shiver)", F("loop_emot19"), F("loop_emot18")))));
        t.Check($"animations: \"Sub-Gsit1,2\" can choose, and the first is shown ({Tell(choice)})", choice.Any(f => f is { People: 2, Variants.Count: 2 } && f.Variants.All(v => v.Parts[0].Emote.Number == 3) && f.Parts[1].Emote.Number == 1 && f.Variants[1].Parts[1].Emote.Number == 2));

        // Three.
        var three = Sure(M("Standing Threesome", G("Giver", O("Standard M (rrpa brpa)", F("loop_emot01", Man), F("loop_emot03", Man)), O("Tall M (rrpb brpb)", F("loop_emot04", Man), F("loop_emot06", Man))), G("Receiver yrpa", O("for Standard M", F("loop_emot02", Man)), O("for Tall M", F("loop_emot02", Man)))));
        t.Check($"animations: two givers out of one option and who takes out of another are three ({Tell(three)}: {string.Join("; ", three.SelectMany(f => f.Variants).Select(v => string.Join(" + ", v.Parts.Select(p => p.Option))))})", three is [{ People: 3 } h] && h.Parts.Count(p => p.Side == PartSide.Gives) == 2 && Has(h, "Standard M (rrpa brpa)", "for Standard M") && Has(h, "Tall M (rrpb brpb)", "for Tall M")
            && h.Parts.All(p => p.Option.Contains("Standard M", StringComparison.Ordinal)));
        var plus = Sure(M("Megapack", Many("Poses for 2", Pair("001 nap"), O("002 bench hug", F("s_pose01"), F("s_pose02")), O("003 dance", F("dance04"), F("dance03"))), Many("3+ poses", O("080 pile - gsit1/2 hum", F("j_pose01"), F("j_pose02"), F("loop_emot19")))));
        t.Check($"animations: \"3+ poses\" are for three, also at two places at once ({Tell(plus)})", plus.Any(f => f.People == 3 && f.Name.StartsWith("Pile", StringComparison.Ordinal)));
    }

    // ---- the files ----

    private static void InFolder(Action<string> act)
    {
        var folder = Path.Combine(Path.GetTempPath(), $"entwine-anims-{Environment.ProcessId}");
        try
        {
            Directory.CreateDirectory(folder);
            act(folder);
        }
        finally
        {
            if (Directory.Exists(folder))
                Directory.Delete(folder, true);
        }
    }

    private static string Mod(string root, string name, params (string File, string Text)[] files)
    {
        var folder = Path.Combine(root, name);
        Directory.CreateDirectory(folder);
        foreach (var (file, text) in files)
            File.WriteAllText(Path.Combine(folder, file), text, new UTF8Encoding(false));
        return folder;
    }

    private const string Head = "chara/human/c0101/animation/a0001/bt_common/emote/";
    private const string Newer = $$"""
        { "FileVersion": 4, "Identifier": "x", "Name": "[Maker] Bench Hug", "Author": "Somebody", "Description": "For two", "Version": "1.0",
          "DefaultData": { "Files": { "{{Head}}pose01_loop.pap": "a\\pose01_loop.pap", "chara/human/c0101/obj/x.mdl": "x.mdl" }, "FileSwaps": {}, "Manipulations": [] },
          "Groups": [
            { "Type": "Single", "Name": "Core", "DefaultSettings": 1, "Options": [ { "Name": "Off" }, { "Name": "Core", "Files": { "{{Head}}j_pose01_loop.pap": "b\\1.pap", "{{Head}}j_pose02_loop.pap": "b\\2.pap" } } ] },
            { "Type": "Combining", "Name": "Mix", "Options": [ { "Name": "Hat" }, { "Name": "Coat" } ], "Containers": [ {}, { "Files": { "{{Head}}hug.pap": "h.pap" } }, {}, { "Files": { "{{Head}}hug.pap": "hc.pap" } } ] },
            { "Type": "Imc", "Name": "Rings", "Identifier": {}, "Options": [ { "Name": "On", "AttributeMask": 1 } ] } ] }
        """;

    private static void Reads(T t) => InFolder(root =>
    {
        var newer = ModFiles.Read(Mod(root, "newer", ("meta.json", Newer), ("meta.json.bak", "{ broken"), ("group_009_old.json.bak", "{ \"Name\": \"Old\" }")), ".pap");
        t.Check("animations, reading: a mod of today: name, author, what it has without options, groups, options and mixes", newer is { Name: "[Maker] Bench Hug", Author: "Somebody", Description: "For two", Folder: "newer", Groups.Count: 3 }
            && newer.Default.Files is [{ Value: "a\\pose01_loop.pap" }] && newer.Groups[0] is { Kind: ModGroupKind.Single, Options.Count: 2 } core && core.OnAtFirst(1) && !core.OnAtFirst(0) && core.Options[1].Files.Count == 2
            && newer.Groups[1] is { Kind: ModGroupKind.Combining, Containers.Count: 4 } mix && mix.Containers[1].Name == "Hat" && mix.Containers[3].Name == "Hat + Coat" && newer.Groups[2].Kind == ModGroupKind.Other);
        t.Check("animations, reading: every file, where that is asked", ModFiles.Read(Path.Combine(root, "newer"))!.Default.Files.Count == 2);

        var older = Mod(root, "older", ("meta.json", """{ "FileVersion": 3, "Name": "[Maker] Bench Hug", "Author": "Somebody", "Description": "For two", "ModTags": [] }"""),
            ("default_mod.json", """{ "Name": "", "Files": {}, "FileSwaps": {}, "Manipulations": [] }"""),
            ("group_002_sound.json", """{ "Name": "Sound", "Type": "Multi", "DefaultSettings": 2, "Options": [ { "Name": "A" }, { "Name": "B" } ] }"""),
            ("group_001_core.json", $$"""{ "Name": "Core", "Type": "Single", "Options": [ { "Name": "Core", "Files": { "{{Head}}j_pose01_loop.pap": "b\\1.pap", "{{Head}}j_pose02_loop.pap": "b\\2.pap" } } ] }"""),
            ("group_001_core.json.bak", "{"));
        var read = ModFiles.Read(older, ".pap");
        t.Check("animations, reading: a mod of before, its groups in order and no copies", read is { Name: "[Maker] Bench Hug", Groups: [{ Name: "Core" }, { Name: "Sound", Kind: ModGroupKind.Multi } sound] } && sound.OnAtFirst(1) && !sound.OnAtFirst(0));

        string Tags(string file, string tags) => string.Join('|', ModFiles.Read(Mod(root, file, ("meta.json", Newer.Replace("\"FileVersion\"", $"\"ModTags\": {tags}, \"FileVersion\"", StringComparison.Ordinal))), ".pap")?.Tags ?? ["not read"]);
        var odd = Tags("tagged", """[ "NSFW", 5, null, " Hug ", "", [ "x" ], { "a": 1 }, "\ud83d" ]""");
        var (many, none) = (Tags("tagged", $"[ {string.Join(", ", Enumerable.Repeat("\"x\"", 5000))} ]"), Tags("tagged", "\"NSFW\""));
        Directory.Delete(Path.Combine(root, "tagged"), true);
        t.Check($"animations, reading: its tags, whatever else stands between them ({odd})", odd == "NSFW|Hug" && many.Length < 1000 && none.Length == 0 && newer.Tags.Count == 0 && read.Tags.Count == 0);

        var all = ModFiles.ReadAll(root);
        var (before, today) = (Finder.Find([read!]), Finder.Find([newer!]));
        t.Check($"animations, reading: both give the same animation, with the same id for its heart ({Tell(before)}, {Tell(today)})", all.Count == 2 && before is [{ } a] && today is [{ } b] && a.Id == b.Id && a.Name == b.Name);

        Mod(root, "clothes", ("meta.json", """{ "FileVersion": 4, "Name": "Hat", "DefaultData": { "Files": { "chara/x.mdl": "x.mdl" } } }"""));
        Mod(root, ".hidden", ("meta.json", Newer));
        Directory.CreateDirectory(Path.Combine(root, "empty"));
        t.Check("animations, reading: folders without a list, hidden ones and mods without an animation are passed by", ModFiles.ReadAll(root).Count == 2);
        using (new FileStream(Path.Combine(root, "newer", "meta.json"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var shut = new List<string>();
            t.Check("animations, reading: a list that somebody else has open is told of, and the others are read", ModFiles.ReadAll(root, shut: shut.Add).Count == 1 && shut is [var one] && one == Path.Combine(root, "newer", "meta.json"));
        }

        using (new FileStream(Path.Combine(root, "newer", "meta.json"), FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
            t.Check("animations, reading: one that is only open in an editor is read all the same", ModFiles.ReadAll(root).Count == 2);

        t.Check("animations, reading: a folder that is not there has no mods", ModFiles.ReadAll(Path.Combine(root, "nowhere")).Count == 0 && ModFiles.ReadAll("").Count == 0 && ModFiles.Read(Path.Combine(root, "nowhere")) == null);

        File.WriteAllBytes(Path.Combine(root, "newer", "meta.json"), [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(Newer.Replace("For two", "For\ntwo", StringComparison.Ordinal).Replace("\"Author\"", "/* note */ \"Author\"", StringComparison.Ordinal))]);
        t.Check("animations, reading: a mark at the start, a note and a line end inside a text are no trouble", ModFiles.Read(Path.Combine(root, "newer"), ".pap") is { Author: "Somebody", Groups.Count: 3 });
    });

    private static void ReadsNothingBad(T t) => InFolder(root =>
    {
        var paths = new[] { @"..\\..\\secret.pap", @"C:\\secret.pap", @"\\\\server\\x.pap", "/etc/x.pap", @"a\\..\\..\\x.pap", @"a\\.\\x.pap", @"a\\\\x.pap", "", @"a\u0000b.pap", "a?.pap", "a:b.pap" };
        var bad = string.Join(", ", paths.Select((p, i) => $"\"{Head}bad{i}_loop.pap\": \"{p}\""));
        var read = ModFiles.Read(Mod(root, "escape", ("meta.json", $$"""{ "FileVersion": 4, "Name": "x", "DefaultData": { "Files": { {{bad}}, "{{Head}}good_loop.pap": "a\\good.pap", "{{Head}}deep_loop.pap": "a/b/c.pap" } } }""")), ".pap");
        t.Check($"animations, reading: a file outside the mod's own folder is not taken over ({string.Join(", ", read?.Default.Files.Select(f => f.Value) ?? [])})", read?.Default.Files.Select(f => f.Value).SequenceEqual(["a\\good.pap", "a\\b\\c.pap"]) == true);

        (string What, string Text)[] odd =
        [
            ("nothing", ""), ("no json", "hello .pap"), ("half a file", Newer[..(Newer.Length / 2)]), ("a list", "[ \".pap\" ]"), ("a word", "\".pap\""), ("wrong kinds everywhere", $$"""{ "FileVersion": "4", "Name": 7, "Author": [], "Description": {}, "DefaultData": [ ".pap" ], "Groups": { "a": 1 } }"""),
            ("groups of odd things", $$"""{ "FileVersion": 4, "Groups": [ 1, null, "x", [], { "Options": 5 }, { "Type": 3, "Options": [ 1, null, { "Files": [] }, { "Files": { "{{Head}}hug.pap": 5, "{{Head}}hug2.pap": null } } ], "DefaultSettings": -5 }, { "Containers": "x.pap" } ] }"""),
            ("a number too big", """{ "FileVersion": 99999999999999999999999, "Name": ".pap", "Groups": [ { "DefaultSettings": 1e400 } ] }"""), ("half a letter", """{ "FileVersion": 4, "Name": "\ud83d .pap", "DefaultData": { "Files": { "\ud83d.pap": "\ud83d.pap" } } }"""),
            ("half a letter in a key as long as one that is looked for", """{ "FileVersion": 4, "Name": ".pap", "DefaultData": { "Files": {}, "\udc00": 1 }, "\ud800abcdefghijk": 1 }"""),
            ("a hole as deep as it goes", string.Concat(Enumerable.Repeat("{\"Groups\":[", 5000)) + ".pap"),
        ];
        foreach (var (what, text) in odd)
        {
            var folder = Mod(root, $"odd{Array.IndexOf(odd, (what, text))}", ("meta.json", text));
            string? threw = null;
            try
            {
                if (ModFiles.Read(folder, ".pap") is { } got)
                    Finder.Find([got]);
            }
            catch (Exception e)
            {
                threw = e.GetType().Name;
            }

            t.Check($"animations, reading: {what} in place of a list is passed by ({threw ?? "no trouble"})", threw == null);
        }
    });

    private static void Damaged(T t) => InFolder(root =>
    {
        // A whole mod with a few of its letters changed or cut, many times over: read or passed by, never a fault, and never long.
        var whole = Encoding.UTF8.GetBytes(Newer);
        var random = new Random(11);
        var (faults, reads, folder) = (new HashSet<string>(), 0, Mod(root, "broken"));
        for (var turn = 0; turn < 1500; turn++)
        {
            var bytes = whole.ToArray();
            for (var k = random.Next(1, 6); k > 0; k--)
                bytes[random.Next(bytes.Length)] = (byte)random.Next(256);
            if (turn % 5 == 0)
                bytes = bytes[..random.Next(bytes.Length)];
            File.WriteAllBytes(Path.Combine(folder, "meta.json"), bytes);
            try
            {
                if (ModFiles.Read(folder) is { } mod)
                {
                    reads++;
                    Finder.Find([mod]);
                }
            }
            catch (Exception e)
            {
                faults.Add($"{e.GetType().Name} {e.StackTrace?.Split('\n').FirstOrDefault()?.Trim()}");
            }
        }

        t.Check($"animations, damaged: 1500 broken lists, {reads} still read, no fault ({string.Join("; ", faults.Take(3))})", faults.Count == 0 && reads > 100);

        // Names made of the words the finder knows, thrown together: whatever they say, it has an answer.
        string[] words = ["Dom", "Sub", "Top", "Bottom", "x", "M", "F", "+", "/", "(", ")", "[", "]", "Gsit", "1", "2", "3", "_", ",", "-", "Hug", "Big", "Tall", "Csit", "Bed", "Pose", "v", "1.0", "G", "dances", "and", "for", "the", "Giver", "Taker", "with", "Partner", "Lean", "\u2665", "\uD83D", "Au Ra", "#", "Hugger", "Hugged", "left", "a"];
        string[] emotes = ["j_pose01", "j_pose02", "j_pose03", "s_pose01", "loop_emot19", "loop_emot23", "dance04", "pose01", "sp60", "comfort", "sit"];
        string Name() => string.Join(random.Next(3) == 0 ? "" : " ", Enumerable.Range(0, random.Next(0, 12)).Select(_ => words[random.Next(words.Length)]));
        var found = 0;
        for (var turn = 0; turn < 1500; turn++)
        {
            ModOption Any() => O(Name(), Enumerable.Range(0, random.Next(0, 4)).Select(_ => emotes[random.Next(emotes.Length)]).Distinct().Select(e => F(e, random.Next(3) switch { 0 => Tall, 1 => Woman, _ => Man })).ToArray());
            var mod = M(Name(), Enumerable.Range(0, random.Next(0, 4)).Select(_ => G(Name(), Enumerable.Range(0, random.Next(0, 6)).Select(_ => Any()).ToArray())).ToArray()) with { Default = Any(), Description = Name() + "\n" + Name() };
            try
            {
                foreach (var one in Finder.Find([mod]))
                {
                    found++;
                    if (one.Name.Length == 0 || one.Cover.Length == 0 || one.People < 2 || one.Variants.Any(v => v.Parts.Count != one.People || v.Parts.Any(p => p.Files.Count == 0)) || one.Sure is < 0f or > 1f)
                        faults.Add($"an odd find in \"{mod.Name}\"");
                }
            }
            catch (Exception e)
            {
                faults.Add($"{e.GetType().Name} {e.StackTrace?.Split('\n').FirstOrDefault()?.Trim()}");
            }
        }

        // A mod made to keep it busy: thousands of options with long names, all for the same emotes, and as many emotes that do not exist.
        var longName = string.Join(' ', Enumerable.Range(0, 60).Select(i => words[i % words.Length]));
        var busy = M("Giver Hug", Enumerable.Range(0, 4).Select(g => Many($"{longName} {g}", Enumerable.Range(0, 1500).Select(o => O($"{longName} {o}", F(g % 2 == 0 ? "j_pose01" : "j_pose02", Man), F($"loop_x{o}", Man))).ToArray())).ToArray());
        var began = System.Diagnostics.Stopwatch.GetTimestamp();
        Finder.Find([busy]);
        var took = System.Diagnostics.Stopwatch.GetElapsedTime(began).TotalSeconds;
        t.Check($"animations, damaged: a mod of 6000 options with long names does not keep it busy ({took:F1} s)", took < 15);

        t.Check($"animations, damaged: 1500 mods with names of random words, {found} finds, all whole ({string.Join("; ", faults.Take(3))})", faults.Count == 0 && found > 100);
    });
}
