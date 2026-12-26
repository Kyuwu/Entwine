using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Entwine.Anims;

namespace Entwine.Tests;

internal static partial class AnimsFindTests
{
    /// <summary> What nobody thought of at first: names that are odd, that say too little or say more, and lists that are too long. </summary>
    private static void Unforeseen(T t)
    {
        // Digits of other scripts, wherever a name can stand.
        var good = Plain("Bench Hug", F("j_pose01"), F("j_pose02"));
        foreach (var digit in new[] { '\u0662', '\u0968', '\u0e53', '\uff12' })
        {
            var odd = new ModFiles("odd", $"Long Hug v{digit}.{digit}", $"Somebody{digit}", $"Pose {digit} for the giver\nGsit {digit}", O("", F("s_pose01")),
                [G($"Partner {digit}", O($"Pose {digit}", F("s_pose01")), O($"Gsit {digit} / Top {digit}", F("s_pose02")))]);
            var said = new List<string>();
            var both = Finder.Find([good, odd], default, said.Add);
            t.Check($"animations, odd: the digit U+{(int)digit:X4} costs nothing ({string.Join("; ", said)})", both.Any(f => f.Name == "Bench Hug") && said.Count == 0);
        }

        var why = new List<string>();
        var others = Finder.Find([good, good with { Folder = "broken", Name = null! }], default, why.Add);
        t.Check($"animations, odd: a mod nobody could foresee is left out by itself, and that is said without its name ({string.Join("; ", why)})", others is [{ Name: "Bench Hug" }] && why is [var one] && one.Contains("Exception in ", StringComparison.Ordinal) && !one.Contains("broken", StringComparison.Ordinal));

        var (sets, strange) = (4000, new System.Collections.Concurrent.ConcurrentDictionary<string, byte>());
        System.Threading.Tasks.Parallel.For(0, 4, worker => Odd(new Random(77 + worker), sets / 4, said => strange.TryAdd(said, 0)));
        t.Check($"animations, odd: {sets} lists of mods with names out of the strangest signs, and none is left out ({string.Join("; ", strange.Keys.Take(3))})", strange.IsEmpty);

        // One option with more emotes than the game has: what is too much is cut, so ten times as many take hardly longer.
        static double Crowd(int many)
        {
            var files = Enumerable.Range(0, many).Select(i => new KeyValuePair<string, string>($"chara/human/c0101/animation/a0001/bt_common/emote/e{i}_loop.pap", $"{i}.pap")).ToList();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            Finder.Find([M("Long Hug", G("Core", new ModOption("All (Top)", "", files)))]);
            return clock.Elapsed.TotalMilliseconds;
        }

        Crowd(4000);
        var (some, crowd) = (Crowd(4000), Crowd(40_000));
        t.Check($"animations, odd: 40,000 emotes in one option take hardly longer than 4,000 ({crowd:F0} and {some:F0} ms)", crowd < 8 * some + 200);
        var stopped = false;
        try
        {
            Finder.Find([good], new System.Threading.CancellationToken(true));
        }
        catch (OperationCanceledException)
        {
            stopped = true;
        }

        t.Check("animations: looking for them can be stopped", stopped);

        // A mix of switches is called by what is on, and there are thousands of mixes.
        var folder = Path.Combine(Path.GetTempPath(), $"entwine-mixes-{Environment.ProcessId}");
        try
        {
            Directory.CreateDirectory(folder);
            var switches = string.Join(", ", Enumerable.Range(0, 10).Select(i => $"{{ \"Name\": \"{i}{new string('n', 4000)}\" }}"));
            var mixed = string.Join(", ", Enumerable.Repeat("{ \"Files\": { \"a.pap\": \"a.pap\" } }", 1024));
            File.WriteAllText(Path.Combine(folder, "meta.json"), $"{{ \"FileVersion\": 4, \"Name\": \"Mixes\", \"Groups\": [ {{ \"Name\": \"G\", \"Type\": \"Combining\", \"Options\": [ {switches} ], \"Containers\": [ {mixed} ] }} ] }}");
            var mixes = ModFiles.Read(folder)!.Groups[0].Containers;
            t.Check($"animations, odd: the name of a mix stays short ({mixes.Max(m => m.Name.Length)} letters)", mixes.Count == 1024 && mixes.All(m => m.Name.Length <= 170) && mixes[1].Name.StartsWith("0n", StringComparison.Ordinal));
        }
        finally
        {
            Directory.Delete(folder, true);
        }

        // Everyday only when every word is known, or when somebody looks at the clips.
        foreach (var name in new[] { "R18 Cuddle", "18+ Cuddles", "Smut Cuddle", "Lapdance Hug", "Insertion Cuddle", "Postcoital Cuddles", "Hug Pound", "Cuddle Fcking", "Pinned Cuddle", "Frotting Hug" })
            t.Check($"animations, adults: \"{name}\" is for adults, and no clip changes that", Find(Plain(name, F("j_pose01"), F("j_pose02"))) is [{ Adult: true, Doubt: false }]);
        foreach (var (a, b) in new[] { ("Inserter", "Receiver"), ("Penetrator", "Receiver"), ("Giver - inserted", "Receiver") })
            t.Check($"animations, adults: \"{a}\" and \"{b}\" say more than \"cuddles\"", Find(M("Bed Cuddles", G("Role", O(a, F("l_pose01")), O(b, F("l_pose02"))))) is [{ Adult: true, Doubt: false }]);
        t.Check("animations, adults: a word nobody knows beside an everyday one is a doubt, in the mod's name or an option's", Find(Plain("Xanthu Cuddle", F("j_pose01"), F("j_pose02"))) is [{ Adult: true, Doubt: true }]
            && Find(M("Bed Cuddles", G("Version", O("Zorble", F("l_pose01"), F("l_pose02")), O("Slow", F("l_pose01"), F("l_pose02"))))) is [{ Adult: true, Doubt: true }]);
        foreach (var name in new[] { "Bench Hug", "Lifting Hug", "Lap Pillow", "Lapcat Sit", "Lovey-Dovey", "Spoon Cuddles", "Campfire Cuddle" })
            t.Check($"animations, adults: \"{name}\" is an everyday one", Find(Plain(name, F("j_pose01"), F("j_pose02"))) is [{ Adult: false }]);

        // Words that say nothing about what happens tell nothing, and "foot" and "hand" are not nothing.
        ModOption Two(string name, string a, string b) => O(name, F(a), F(b));
        var pack = M("Night Pack", Many("All", Two("137 [Dom&Sub] [Tired] Giving Head Female (Dom-Bdance/Sub-Hdance)", "dance_elezen", "dance_female"), Two("293 [Dom&Sub] [Tired] Female (Dom-Hum/Sub-Lean)", "loop_emot19", "loop_emot23"),
            Two("259 [Dom&Sub] Foot Job (Dom-Gsit1/Sub-Gsit2)", "j_pose01", "j_pose02"), Two("305 [Dom&Sub] Hand Job (Dom-Confirm/Sub-Guard)", "loop_emot20", "loop_emot25"),
            Two("174 [Dom&Sub] Doggy Style! (Dom-Csit1/Sub-Csit2)", "s_pose01", "s_pose02")), Many("Threesome+", O("224 [Dom&Sub-3] Doggy Style (Dom-Hdance/DomOral-Sdance/Sub-Bdance)", F("dance_female"), F("dance_male"), F("dance_elezen"))));
        var six = Sure(pack);
        t.Check($"animations, names: each of six options is one of its own ({Tell(six)})", six.Count == 6 && six.All(f => f.Variants.Count == 1) && six.Select(f => f.Id).Distinct().Count() == 6 && six.Count(f => f.People == 3) == 1);
        t.Check($"animations, names: covers are there once, also over several kinds of emotes ({string.Join(", ", Covers().Select(f => f.Cover))})", Covers().Select(f => f.Cover).Distinct().Count() == Covers().Count);
        List<FoundAnim> Covers() => Find(Plain("Bench Hug", F("loop_emot19"), F("loop_emot23")), Plain("Long Hug", F("comfort"), F("sulk")), Plain("Wall Hug", F("pose01"), F("pose02")), pack);

        var party = Find(M("Evening Hugs", G("Party", O("All of them", F("loop_emot19"), F("loop_emot23"), F("loop_emot18"), F("loop_emot25"), F("dance_male"), F("dance_female")))));
        t.Check($"animations: any two out of six are marked as such ({Tell(party)})", party.All(p => p.Crowd) && !Find(good)[0].Crowd);

        string[] emotes = ["loop_emot19", "loop_emot23", "loop_emot18", "loop_emot25", "loop_emot20", "loop_emot21", "loop_emot24", "loop_emot26", "loop_emot30", "loop_emot11", "loop_emot12", "loop_emot10", "loop_emot08", "loop_emot09"];
        string[] deeds = ["Kiss", "Hug", "Cuddle", "Snuggle", "Nap", "Waltz", "Headpat", "Embrace", "Carry", "Tango", "Massage", "Spoon", "Lick", "Bite"];
        var many = Sure(M("Wall Life", emotes.Select((e, i) => Many($"{deeds[i]} [{i}]", O($"[Top] {deeds[i]}", F(e)), O($"[Bottom] {deeds[i]}", F(e)))).ToArray()));
        t.Check($"animations, names: a pack's own name is not put before one of its many ({string.Join(", ", many.Select(m => m.Name))})", many.Count == 14 && !many.Any(m => m.Name.Contains("Life", StringComparison.Ordinal)));
        t.Check($"animations, adults: one group of many stands for itself, and in a mod with a few every word counts ({string.Join(", ", many.Where(m => !m.Adult).Select(m => m.Name))})", many.Single(m => m.Name == "Hug") is { Adult: false } && many.Single(m => m.Name == "Lick").Adult
            && Sure(M("Two Things", Many("Hug", O("[Top] Hug", F("loop_emot19")), O("[Bottom] Hug", F("loop_emot19"))), Many("Lick", O("[Top] Lick", F("loop_emot23")), O("[Bottom] Lick", F("loop_emot23"))))) is { Count: 2 } both2 && both2.All(f => f.Adult));
        var few = Sure(M("Sideways Hug", G("On Bed", O("Core", F("l_pose01"), F("l_pose02"))), G("On Couch", O("Core", F("s_pose01"), F("s_pose02")))));
        t.Check($"animations, names: \"On Bed\" alone is no name ({Tell(few)})", few.Count == 2 && few.All(f => f.Name.StartsWith("Sideways Hug", StringComparison.Ordinal)));

        var typo = Sure(M("Two Poses", Many("Poses", O("001 bench cuddles (top)", F("s_pose01")), O("002 bench cuddles (bottom)", F("s_pose01")), O("003 leaning makeout (top)", F("loop_emot23")), O("004 leaning makout (bottom)", F("loop_emot23")))));
        t.Check($"animations: two in one group are two, also when one is not spelled alike ({Tell(typo)})", typo.Count == 2 && typo.All(f => f.Variants.Count == 1 && f.Parts[0].Emote == f.Parts[1].Emote));

        // For whom it is made: nothing for Lalafells is even read.
        var small = Find(M("Couch Cuddle", G("Size", O("Everybody", F("s_pose01", [101, 1101]), F("s_pose02", [101, 1201])), O("Lala", F("s_pose01", [1101]), F("s_pose02", [1201])))));
        t.Check($"animations: files for bodies that have no part in this are left out ({Tell(small)})", small is [{ Variants.Count: 1 }] && small[0].Parts.All(p => p.Files.Keys.SequenceEqual([101])));
    }

    /// <summary> Lists of mods whose every name is put together out of words that mean something here and signs that are hard on whoever reads them. </summary>
    private static void Odd(Random random, int sets, Action<string> left)
    {
        string[] bits =
        [
            "Pose", "pose", "1", "2", "12", "007", "99999999999999999999", "\u0662", "\u0663", "\u06f2", "\uff12", "\u00b2", "\u2461", "\u0969", "\u0e53", "(", ")", "[", "]", "((", "-", "/", "&", "+", ",", ".", "_", "v", "ver", "Dom", "Sub", "Top", "Bottom", "Partner", "Giver", "x", "X",
            "Gsit", "Csit", "Doze", "Hum", "Lean", "Cuddle", "Hug", "Ride", "M", "F", "Tall", "Standard", "Miqo", "\u2665", "\ud83d\ude00", "\u0130", "\u00df", "\ufb03", "\u1e9e", "\u200d", "\u0301", "\0", "\ud800", "\udc00", "\u3000", "Part", "position", "anim", "#", "some", "18", "r18", "\n",
        ];
        string[] emotes = ["j_pose01", "j_pose02", "j_pose03", "s_pose01", "s_pose02", "dance05", "loop_emot19", "loop_emot23", "pose05", "l_pose01", "j_pose99999999", "s_pose\u0663"];
        string Name(int most) => string.Concat(Enumerable.Range(0, random.Next(0, most)).Select(_ => bits[random.Next(bits.Length)] + (random.Next(3) == 0 ? "" : " ")));
        ModOption Option() => new(Name(12), "", [.. Enumerable.Range(0, random.Next(0, 4)).Select(_ => new KeyValuePair<string, string>($"chara/human/c{random.Next(1, 19):D2}01/animation/a0001/bt_common/emote/{emotes[random.Next(emotes.Length)]}_loop.pap", $"{random.Next(9)}.pap")).DistinctBy(f => f.Key)]);
        ModGroup Group() => new(Name(8), "", (ModGroupKind)random.Next(4), (ulong)random.Next(9), [.. Enumerable.Range(0, random.Next(1, 8)).Select(_ => Option())], []);
        for (var i = 0; i < sets; i++)
        {
            ModFiles[] mods = [.. Enumerable.Range(0, random.Next(1, 4)).Select(m => new ModFiles($"m{m}", Name(12), Name(random.Next(20) == 0 ? 3000 : 5), Name(60), Option(), [.. Enumerable.Range(0, random.Next(0, 5)).Select(_ => Group())]))];
            Finder.Find(mods, default, left);
            foreach (var lone in Finder.Alone(mods, (_, file) => file[0] == '3', default, left))
                if (Finder.TitleOf(lone, i % 2 == 0, i % 3 == 0, i % 5 == 0).Length is 0 or > 40)
                    left($"\"{Finder.TitleOf(lone, i % 2 == 0, i % 3 == 0, i % 5 == 0)}\" is no name");
        }
    }
}
