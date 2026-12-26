using System;
using System.Collections.Generic;
using System.Linq;
using Entwine.Anims;

namespace Entwine.Tests;

internal static partial class AnimsFindTests
{
    // ---- for one ----

    /// <summary> What is for one by the names, after those for two that are shown took theirs. </summary>
    private static List<Finder.Lone> Alone(params ModFiles[] mods)
    {
        var taken = Sure(mods).SelectMany(f => f.Variants).SelectMany(v => v.Parts).SelectMany(p => p.Files.Values.Select(f => (p.Mod, f))).ToHashSet();
        return Finder.Alone(mods, (mod, file) => taken.Contains((mod, file)));
    }

    private static string Tell(IEnumerable<Finder.Lone> found) => string.Join("; ", found.Select(f => $"{Call(f)} [{EmoteNames.Name(f.Part.Emote)}]{(f.Dance == DanceBy.Nothing ? "" : $" dance by {f.Dance}")}"));

    /// <summary> What it is called where nothing else has its name. </summary>
    private static string Call(Finder.Lone lone) => Finder.TitleOf(lone, false, true, true);

    private static void ForOne(T t)
    {
        ModOption Two(string name, string a, string b) => O(name, F(a), F(b));

        // Each on an emote of its own, in the words of real ones.
        (string What, ModFiles Mod, int Count)[] some =
        [
            ("a dance", Plain("Hip Dance", F("dance16", Everybody)), 1), ("idles, a tile for each", Plain("Shy Idle Pack", F("pose01"), F("pose02"), F("pose03")), 3), ("a way to sit", Plain("Qwert Kicks", F("s_pose01")), 1),
            ("hugging a plushie is hugging nobody", M("Plushie Cuddle", Many("Animations", O("idle4", F("pose04")), O("groundsit 2", F("j_pose02")))), 2), ("\"Subby\" is how somebody looks", Plain("Subby Qwert Idle [Idle 3]", F("pose03")), 1),
            ("something two do as well", Plain("Slow Grind", F("loop_emot19")), 1), ("a dance can be called anything", M("Pack", Many("Dirty Dancing", O("1 Lick It (Hum)", F("loop_emot19")), O("2 Night (Lean)", F("loop_emot23")), O("3 Day (Guard)", F("loop_emot25")))), 3),
            ("what one emote of several is says nothing about the others", M("Pack", Many("All", O("1 Kitty (Yawn-Hum/Spank-Lean/Wave-Guard)", F("loop_emot19"), F("loop_emot23"), F("loop_emot25")))), 3), ("one marked for one", M("Pack", Many("All", O("[Solo] Hug (Hum)", F("loop_emot19")), O("[Solo] Kiss (Lean)", F("loop_emot23")), O("[Solo] Wave (Guard)", F("loop_emot25")))), 3),
        ];
        foreach (var (what, mod, count) in some)
            t.Check($"for one: {what} ({Tell(Finder.Alone([mod], (_, _) => false))})", Finder.Alone([mod], (_, _) => false).Count == count);

        (string What, ModFiles Mod)[] none =
        [
            ("half a hug", Plain("Couch Cuddle [Sit 1]", F("s_pose01"))), ("one side of something", Plain("Evening [Top] [Sit 1]", F("s_pose01"))), ("\"[Sub] Idle\"", Plain("[Sub] Idle [Idle 3]", F("pose03"))), ("\"M x F\"", Plain("Evening M x F", F("s_pose01"))),
            ("the second partner", M("Evening", G("I am", O("Partner 2", F("s_pose01"))))), ("something two do", Plain("Slow Ride", F("dance04"))), ("one of three", Plain("Evening Threesome", F("dance04"))), ("whoever is stepped on", Plain("Step On Me", F("j_pose01"))),
            ("half of a 69", Plain("Evening 69", F("j_pose01"))), ("a monster's other half", Plain("Goblin Lust Qwert", F("loop_emot11"))), ("walks and fights", Plain("Hip Dance", new Dictionary<string, string> { ["chara/human/c0101/animation/a0001/bt_common/resident/idle.pap"] = "a.pap", ["chara/human/c0101/animation/a0001/bt_2sw_emp/ability/x.pap"] = "b.pap" })),
            ("a Lalafell's", Plain("Hip Dance", F("dance16", [1101, 1201]))), ("nothing", M("Empty")),
        ];
        foreach (var (what, mod) in none)
            t.Check($"for one: not {what} ({Tell(Alone(mod))})", Alone(mod).Count == 0);

        // What is left of something for two is no solo, unless the mod says so; but out of a pack each stands for itself.
        var left = M("Evening", G("Core", O("Dom", F("s_pose01")), O("Sub", F("s_pose02"))), G("Afterwards", O("Slow", F("loop_emot19"))));
        t.Check($"for one: not a stage of something for two ({Tell(Alone(left))})", Sure(left).Count == 1 && Alone(left).Count == 0);
        var pack = M("Night Pack", Many("All", Two("1 Bench Hug (Dom-Csit1/Sub-Csit2)", "s_pose01", "s_pose02"), O("2 Phone (Idle1)", F("pose01")), O("3 [Dom&Sub] Wall Hug (Dom-Hum)", F("loop_emot19")), O("4 Curl Up (Gsit1)", F("j_pose01")), O("5 Fan (Idle2)", F("pose02"))));
        t.Check($"for one: of a pack what is for one, and not the hug nor half of one ({Tell(Alone(pack))})", Alone(pack).Select(Call).Order().SequenceEqual(["Curl Up", "Fan", "Phone"]));
        t.Check("for one: and nothing changes about those for two", Sure(pack).Select(f => (f.Id, f.Name)).SequenceEqual([(Sure(pack)[0].Id, "Bench Hug")]) && Alone(pack).All(l => l.Anim is { People: 1 } a && a.Parts[0].Side == PartSide.Unknown && a.Id != Sure(pack)[0].Id));

        // A name for each emote of an option that has as many.
        (string Option, string[] Emotes, string[] Names)[] listed =
        [
            ("023 [Maker] Sway+Phone+Fan (Idle3-4-5)", ["pose03", "pose04", "pose05"], ["Sway", "Phone", "Fan"]), ("24 Nap1&2, Yawn (Gsit1,2, Hum)", ["j_pose01", "j_pose02", "loop_emot19"], ["Nap1", "Nap2", "Yawn"]),
            ("25 Sway, Phone (Idle1,2,3)", ["pose01", "pose02", "pose03"], ["Sway, Phone", "Sway, Phone", "Sway, Phone"]), ("26 Whip (Hum,Lean) SOUND", ["loop_emot19", "loop_emot23"], ["Whip", "Whip"]), ("27 hip shake - hum", ["loop_emot19"], ["Hip Shake"]),
        ];
        var lists = M("Pack", Many("Idles", listed.Select(l => O(l.Option, l.Emotes.Select(e => F(e)).ToArray())).Append(O("28 Lamp (Rage)", F("loop_emot30"))).ToArray()));
        foreach (var (option, emotes, names) in listed)
        {
            var own = Finder.Alone([lists], (_, _) => false).Where(l => l.Anim.Variants[0].Note == option).OrderBy(l => Array.FindIndex(emotes, e => l.Part.Emote.Key == $"emote/{e}_loop")).Select(Call).ToList();
            t.Check($"for one, names: \"{option}\" is {string.Join(" / ", names)} ({string.Join(" / ", own)})", own.SequenceEqual(names));
        }

        // Called like an emote of the game that it does not stand in for; on that one it is only the emote's name.
        var heart = M("Pack", Many("All", O("29 [Maker] Love Heart PLUS+ (B,Hdance)", F("dance04")), O("30 Lamp (Hum)", F("loop_emot19")), O("31 Phone (Lean)", F("loop_emot23"))));
        t.Check($"for one, names: \"Love Heart PLUS\" on another emote is all of that ({Tell(Alone(heart))})", Alone(heart).Select(Call).SequenceEqual(["Love Heart Plus", "Lamp", "Phone"]));
        var counted = Finder.NamedAlone(new[] { "Cute Dance 10", "Cute Dance 2", "Cute Dance 1" }.Select((name, i) => (Alone(Plain("Lamp", F("loop_emot19")))[0].Anim with { Id = $"{i}", Title = name }, true)), []);
        t.Check($"for one, names: the tenth comes after the second ({string.Join(", ", counted.Select(a => a.Name))})", counted.Select(a => a.Name).SequenceEqual(["Cute Dance 1", "Cute Dance 2", "Cute Dance 10"]) && counted[2].Cover == "Dance 3");

        // Which it is, when a mod has several: by the words only it has, or by its number. And whose, when it is only called "Idle".
        Finder.Lone One(ModFiles mod, int nth = 0) => Alone(mod)[nth];
        var dances = M("Cute Loop", G("Style", O("Dance 1", F("dance16")), O("Dance 2", F("dance16"))));
        t.Check($"for one, names: what sets it apart goes behind the mod's name ({Finder.TitleOf(One(dances, 1), true, true, false)}, {Finder.TitleOf(One(dances, 1), true, false, false)})", Finder.TitleOf(One(dances, 1), true, true, false) == "Cute Dance 2" && Finder.TitleOf(One(dances, 1), true, false, false) == "Cute");
        t.Check("for one, names: \"Idle\" is somebody's", Call(One(Plain("Idle", F("pose01")))) == "Somebody Idle" && Call(One(Plain("Shy Idle", F("pose01")))) == "Shy Idle");
        var echo = M("Many Things", Many("Evening Sway", O("Miqote: Idle 1", F("pose01")), O("Miqote: Idle 2", F("pose02")), O("Miqote: Idle 3", F("pose03"))), Many("All", O("Lamp (Hum)", F("loop_emot19")), O("Phone (Lean)", F("loop_emot23")), O("Fan (Rage)", F("loop_emot30"))));
        t.Check($"for one, names: a group of options that are only counted has their name ({string.Join(", ", Alone(echo).Select(Call))})", Alone(echo).Select(Call).Distinct().SequenceEqual(["Evening Sway", "Lamp", "Phone", "Fan"]));

        // A dance by its emote or its name. The clip has the last word.
        t.Check("for one: a dance by the emote it stands in for, or by its name", One(Plain("Electric", F("dance04"))).Dance == DanceBy.Emote && One(Plain("Boogie", F("loop_emot19"))).Dance == DanceBy.Name && One(Plain("Phone", F("loop_emot19"))).Dance == DanceBy.Nothing
            && One(Plain("Dance Of Joy", F("loop_emot19"))).Dance == DanceBy.Name && One(Plain("Phone [Harvest Dance]", F("loop_emot19"))).Dance == DanceBy.Nothing);

        // As strictly as for two, and nothing in doubt that a clip could make an everyday one.
        foreach (var name in new[] { "Slow Dance", "Sleeping", "Plushie Cuddle", "Napping On The Couch" })
            t.Check($"for one, everyday: \"{name}\"", One(Plain(name, F("loop_emot19"))).Anim is { Adult: false, Doubt: false });
        foreach (var name in new[] { "Quick Schmovin", "Dance Of Qwert", "Phone", "Slow Dance [NSFW]", "Twerk", "Lap Pole Dance", "Plushie Qwert Cuddle", "Pole Spin Dance", "Lap Bunny Dance" })
            t.Check($"for one, for adults: \"{name}\"", Alone(Plain(name, F("loop_emot19"))).All(l => l.Anim is { Adult: true, Doubt: false }));
        bool Grown(string option) => One(M("Slow Dance", G("Speed", O(option, F("loop_emot19"))))).Anim.Adult;
        t.Check("for one, for adults: also by an option whose name is not known, as that can be anything", Grown("Qwert") && Grown("On My Pole") && !Grown("Fast") && !Grown("With Music"));
        t.Check("for one, for adults: also by what is said of it", One(Plain("Slow Dance", F("loop_emot19")) with { Description = "nsfw" }).Anim.Adult && One(Plain("Slow Dance", F("loop_emot19")) with { Tags = ["NSFW"] }).Anim.Adult);

        // The same every time, one id each, and names that are hard to read stop nobody.
        var mods = Enumerable.Range(0, 30).Select(i => i % 3 == 0 ? pack with { Folder = $"p{i}" } : Plain($"Hip Dance {i}", F("dance16"))).ToArray();
        string Print(IEnumerable<ModFiles> list) => string.Join('|', Alone(list.ToArray()).Select(l => $"{l.Anim.Id} {Call(l)} {l.Option}"));
        t.Check("for one: the same mods give the same, in whatever order, with an id each", Print(mods) == Print(mods.Reverse()) && Alone(mods) is { Count: 50 } all && all.Select(l => l.Anim.Id).Distinct().Count() == 50);
        var said = new List<string>();
        t.Check($"for one: a mod nobody could foresee is left out by itself ({string.Join("; ", said)})", Finder.Alone([mods[1], mods[1] with { Folder = "broken", Tags = null! }], (_, _) => false, default, said.Add).Count == 1 && said is [var why] && !why.Contains("broken", StringComparison.Ordinal));
    }
}
