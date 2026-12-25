using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Threading;
using Entwine.Anims;

namespace Entwine.Tests;

/// <summary>
/// What every file of an animation has to say, not only the two that are shown: who is who in each make, which makes are another animation, what is for adults, which bodies get nothing at
/// all, and what one bad file or a skeleton that changed does to the list. On made-up mods with clips written here.
/// </summary>
internal static class AnimsMakesTests
{
    private const string Head = "chara/human/c0101/animation/a0001/bt_common/emote/";

    public static void Run(T t)
    {
        Movements(t);
        TwoAnimations(t);
        Grown(t);
        NoPart(t);
        Doubts(t);
        Skeletons(t);
        Locked(t);
        OneBad(t);
        ManyOnScreen(t);
    }

    // ---- made-up mods with options ----

    private static readonly Vector3 Front = new(0f, 0f, -0.15f), Back = new(0f, 0f, 0.15f);

    private static byte[] Pap(Vector3 at, float turn, float seconds = 4f, float lie = 0f, float sway = 0.01f, float? bent = null, short model = 101) => AnimsLibraryTests.Pap(at, turn, seconds, lie, sway, model: model, bent: bent);

    /// <summary> Two who stand and face each other, and two who lie side by side. </summary>
    private static readonly byte[] One = Pap(Front, 0f), Two = Pap(Back, 180f), LieOne = Pap(new Vector3(-0.15f, -0.9f, 0f), 0f, lie: -90f), LieTwo = Pap(new Vector3(0.15f, -0.9f, 0f), 0f, lie: -90f);

    /// <summary> A mod with one group, in which each option has a file for some emotes. The files are for a man of every body, or for the body that stands before the emote ("0501/j_pose01"). </summary>
    private static void Mod(string root, string folder, string name, params (string Option, (string Emote, byte[] Pap)[] Files)[] options)
    {
        var place = Directory.CreateDirectory(Path.Combine(root, folder)).FullName;
        var list = new List<string>();
        for (var o = 0; o < options.Length; o++)
        {
            var files = new List<string>();
            foreach (var (emote, pap) in options[o].Files)
            {
                var (race, own) = emote.Split('/') is [var r, var e] ? (r, e) : ("0101", emote);
                File.WriteAllBytes(Path.Combine(place, $"{o}-{race}-{own}.pap"), pap);
                files.Add($"\"{Head.Replace("0101", race)}{own}_loop.pap\": \"{o}-{race}-{own}.pap\"");
            }

            list.Add($$"""{ "Name": "{{options[o].Option}}", "Files": { {{string.Join(", ", files)}} } }""");
        }

        File.WriteAllText(Path.Combine(place, "meta.json"), $$"""{ "FileVersion": 4, "Name": "{{name}}", "Author": "Somebody", "Groups": [ { "Name": "Version", "Type": "Single", "Options": [ {{string.Join(", ", list)}} ] } ] }""", new UTF8Encoding(false));
    }

    private static (string, (string, byte[])[]) O(string name, params (string, byte[])[] files) => (name, files);

    private static string Tell(AnimLibrary library) => AnimsLibraryTests.Tell(library);

    // ---- movement ----

    private static void Movements(T t)
    {
        ClipFacts Facts(byte[] pap)
        {
            var clip = ClipFile.Read(pap).Clips[0];
            var tracks = ClipTracks.Open(clip, AnimsLibraryTests.Body)!;
            return new ClipFacts(null, PreviewCache.Key(pap, 0), clip.Duration, 101, 0f, 0f, 0f) { Shape = ClipShape.Of(clip, tracks, AnimsLibraryTests.Body) };
        }

        var (one, two, lie, late) = (Facts(One), Facts(Two), Facts(LieOne), Facts(Pap(Front + new Vector3(3f, 0.4f, 2f), 0f)));
        t.Check($"movement: the same somewhere else is the same ({one.Shape!.Off(late.Shape!) * 100f:F2} cm)", one.Shape!.Same(late.Shape!) && Makes.Same(one, late));
        t.Check($"movement: standing and lying are two things ({one.Shape!.Off(lie.Shape!) * 100f:F0} cm)", !one.Shape.Same(lie.Shape!) && one.Shape.Off(lie.Shape!) > Makes.Unlike);
        t.Check("movement: another length is not the same clip", !Makes.Same(one, Facts(Pap(Front, 0f, 6f))));
        t.Check("movement: two makes with the same clips are the same, whoever is first", Makes.Same([one, two], [Facts(Two), late]) && !Makes.Same([one, two], [one, one]) && !Makes.Same([one, two], [one, lie]));

        t.Check("movement: who is who in another make", Makes.Order([one, two], [two, late], out var off).SequenceEqual([1, 0]) && off.Max() < 0.01f && Makes.Order([one, two], [late, two], out _).SequenceEqual([0, 1]));
        t.Check("movement: of three as well", Makes.Order([one, two, lie], [lie, one, two], out _).SequenceEqual([1, 2, 0]));
        Makes.Order([one, two], [lie, lie], out off);
        t.Check($"movement: nobody moves like the picture, so it is another animation ({off[0]:F2}, {off[1]:F2})", Makes.Another(off));
        Makes.Order([one, two], [one, lie], out off);
        t.Check("movement: one of the two does, so it is a make of it", !Makes.Another(off));
        t.Check("movement: a clip nobody could measure is believed by its name", !Makes.Another(OffOf([one, two], [lie with { Shape = null }, lie with { Shape = null }])));

        static float[] OffOf(ClipFacts[] a, ClipFacts[] b)
        {
            Makes.Order(a, b, out var off);
            return off;
        }
    }

    private static void TwoAnimations(T t)
    {
        // The same words, and the second option is something else.
        AnimsLibraryTests.InFolder((mods, kept) =>
        {
            Mod(mods, "hug", "Long Hug [Gsit 1 2]", O("Standard", ("j_pose01", One), ("j_pose02", Two)), O("Tall", ("j_pose01", LieOne), ("j_pose02", LieTwo)), O("Slow", ("j_pose01", Pap(Front, 0f, 8f)), ("j_pose02", Pap(Back, 180f, 8f))));
            using var library = AnimsLibraryTests.Open(mods, kept);
            t.Check($"makes: one that moves in another way is a tile of its own, one that is only slower is not ({Tell(library)})", library.Tiles.Count == 2 && library.Tiles.Select(x => x.Anim.Variants.Count).Order().SequenceEqual([1, 2])
                && library.Tiles.Select(x => x.Id).Distinct().Count() == 2 && library.Tiles.Select(x => x.Name).Distinct().Count() == 2);
        });

        // The same words by the same people in two mods, and it is not the same thing; and in a third it is.
        AnimsLibraryTests.InFolder((mods, kept) =>
        {
            AnimsLibraryTests.Mod(mods, "a", "Bench Hug v1 [Gsit 1 2]", ("j_pose01", One), ("j_pose02", Two));
            AnimsLibraryTests.Mod(mods, "b", "Bench Hug v2 [Gsit 1 2]", ("j_pose01", LieOne), ("j_pose02", LieTwo));
            AnimsLibraryTests.Mod(mods, "c", "Bench Hug v3 [Gsit 1 2]", ("j_pose01", Pap(Front, 0f, 6f)), ("j_pose02", Pap(Back, 180f, 6f)));
            using var library = AnimsLibraryTests.Open(mods, kept);
            t.Check($"makes: the same name in two mods is one only when they move alike ({Tell(library)})", library.Tiles.Count == 2 && library.Tiles.Any(x => x.Anim.AlsoIn.Count == 1 && x.Anim.Mod is "a" or "c") && library.Tiles.Any(x => x.Anim is { Mod: "b", AlsoIn.Count: 0 }));
        });

        // One mod has them the other way round, and neither says who is who.
        AnimsLibraryTests.InFolder((mods, kept) =>
        {
            AnimsLibraryTests.Mod(mods, "a", "Bench Hug [Gsit 1 2]", ("j_pose01", One), ("j_pose02", Two));
            Mod(mods, "b", "Bench Hug [Gsit 1 2]", O("Slow", ("0501/j_pose01", Pap(Back, 180f, 6f)), ("0501/j_pose02", Pap(Front, 0f, 6f))));
            using var library = AnimsLibraryTests.Open(mods, kept);
            var (_, own) = library.FilesFor(library.Tiles[0], [101, 101]);
            var (_, tall) = library.FilesFor(library.Tiles[0], [501, 501]);
            t.Check($"makes: the first of the two is the same person in every make ({Tell(library)}; {string.Join(" + ", own.Concat(tall).Select(Path.GetFileName))})", library.Tiles is [{ Anim.Variants.Count: 2 }] && own[0]!.Contains("j_pose01") != tall[0]!.Contains("j_pose01") && own.Concat(tall).All(f => f != null));
        });

        // Once for the bed and once for the floor, and another name for it in a third.
        AnimsLibraryTests.InFolder((mods, kept) =>
        {
            AnimsLibraryTests.Mod(mods, "a", "Evening Hug [Doze 1 2]", ("l_pose01", Pap(Front + new Vector3(0f, 0.5f, 0f), 0f)), ("l_pose02", Pap(Back + new Vector3(0f, 0.5f, 0f), 180f)));
            Mod(mods, "b", "Rain Cuddle [Gsit 1 2]", O("Standard", ("j_pose01", Pap(Front, 0f, 3f)), ("j_pose02", Pap(Back, 180f, 3f))), O("Slow", ("j_pose01", One), ("j_pose02", Two)));
            using var library = AnimsLibraryTests.Open(mods, kept);
            t.Check($"makes: the same movement on a bed and on the floor is one, also when it is not the one shown ({Tell(library)})", library.Tiles is [{ Anim.Variants.Count: 3, Anim.AlsoIn.Count: 1 }]);
        });
    }

    // ---- for adults ----

    private static void Grown(T t) => AnimsLibraryTests.InFolder((mods, kept) =>
    {
        // Only the tall ones' files bend a bone that only bodies for adults have.
        (string, byte[])[] plain = [("j_pose01", Pap(Front, 0f, bent: 0f)), ("j_pose02", Pap(Back, 180f, bent: 0f))], bent = [("0501/j_pose01", Pap(Front, 0f, bent: 40f)), ("0501/j_pose02", Pap(Back, 180f, bent: 40f))];
        Mod(mods, "hug", "Long Hug [Gsit 1 2]", O("Standard", plain), O("Tall", bent));
        Mod(mods, "cuddle", "Bench Cuddle [Gsit 1 2]", O("Standard", [("j_pose01", Pap(Front, 0f, 5f, bent: 0f)), ("j_pose02", Pap(Back, 180f, 5f, bent: 0f))]));
        using var library = AnimsLibraryTests.Open(mods, kept, _ => AnimsLibraryTests.Modded);
        var hug = library.Tiles.Single(x => x.Name == "Long Hug");
        t.Check($"adults: one file of one make is enough, also when it is not shown ({Tell(library)})", hug.Adult && !library.Tiles.Single(x => x.Name == "Bench Cuddle").Adult && hug.Clips.All(c => !c.Lewd));

        // Whoever calls it an everyday one in spite of that still gets none of those files.
        var wrong = hug with { Anim = hug.Anim with { Adult = false } };
        t.Check("adults: an everyday tile never gives such a file", library.FilesFor(hug, [501, 501]).Files.All(f => f != null) && library.FilesFor(wrong, [501, 501]).Files.All(f => f == null) && library.FilesFor(wrong, [101, 101]).Files.All(f => f != null));
        t.Check("adults: nor one that was never looked at", library.FilesFor(hug with { Files = new Dictionary<string, ClipFacts?>() }, [101, 101]).Files.All(f => f == null));
    });

    private static void NoPart(T t)
    {
        int[] none = [1101, 1201, 104, 204, 1104, 1804];
        t.Check("no part: Lalafells and children, and nobody else", none.All(Bodies.TakesNoPart) && Bodies.All.Where(Bodies.TakesNoPart).SequenceEqual([1101, 1201]) && Bodies.All.Concat(none).All(b => Bodies.TakesNoPart(b) == Elsewhere(b)));
        var part = new AnimPart("m", "", new EmoteId(AnimPlace.Ground, 1, "emote/j_pose01_loop"), new Dictionary<int, string> { [101] = "a.pap", [1101] = "b.pap" }, PartSide.Unknown, 0f, "");
        t.Check("no part: such a body is given no file, not its own and not another's", none.All(b => part.FileFor(b) == null) && part.FileFor(101) == "a.pap");

        AnimsLibraryTests.InFolder((mods, kept) =>
        {
            Mod(mods, "ride", "Doggystyle [Gsit 1 2]", O("Standard", ("j_pose01", One), ("j_pose02", Two), ("1101/j_pose01", One), ("1201/j_pose02", Two)));
            Mod(mods, "only", "Missionary [Sit 1 2]", O("Standard", ("1101/s_pose01", LieOne), ("1201/s_pose02", LieTwo)));
            Mod(mods, "made", "Cowgirl [Doze 1 2]", O("Standard", ("l_pose01", Pap(Front, 0f, 7f, model: 1101)), ("l_pose02", Pap(Back, 180f, 7f, model: 1101))));
            using var library = AnimsLibraryTests.Open(mods, kept, _ => AnimsLibraryTests.Body);
            t.Check($"no part: files for such a body and clips made on one are left out ({Tell(library)})", library.Tiles is [{ Name: "Doggystyle", Adult: true }] && library.Tiles[0].Anim.Variants.All(v => v.Parts.All(p => !p.Files.Keys.Any(Bodies.TakesNoPart))));
            t.Check("no part: with such a body in it nobody gets a file", library.FilesFor(library.Tiles[0], [801, 101]).Files.All(f => f != null)
                && none.All(b => library.FilesFor(library.Tiles[0], [101, b]).Files.All(f => f == null) && library.FilesFor(library.Tiles[0], [b, 101]).Files.All(f => f == null)));
        });
    }

    /// <summary> The rule the rest of Entwine goes by (Deformer.TakesNoPart), by the code alone. </summary>
    private static bool Elsewhere(int code) => code / 100 is 11 or 12 || code % 100 == 4;

    private static void Doubts(T t) => AnimsLibraryTests.InFolder((mods, kept) =>
    {
        // A word nobody knows beside "cuddle": somebody's name, or anything else.
        byte[] own = Pap(Front, 0f, bent: 0f), their = Pap(Back, 180f, bent: 0f);
        AnimsLibraryTests.Mod(mods, "a", "Xanthu Cuddle [Gsit 1 2]", ("j_pose01", own), ("j_pose02", their));
        AnimsLibraryTests.Mod(mods, "b", "Zorble Hug [Sit 1 2]", ("s_pose01", Pap(Front, 0f, 5f, bent: 0f)), ("s_pose02", Pap(Back, 180f, 5f, bent: 30f)));
        AnimsLibraryTests.Mod(mods, "c", "Rainy Hug Pound [Doze 1 2]", ("l_pose01", Pap(Front, 0f, 6f, bent: 0f)), ("l_pose02", Pap(Back, 180f, 6f, bent: 0f)));
        using (var library = AnimsLibraryTests.Open(mods, kept, _ => AnimsLibraryTests.Modded))
            t.Check($"doubt: clips that leave those bones alone make it an everyday one, clips that do not and a word for more never ({Tell(library)})", library.Tiles.Count == 3 && library.Tiles.Where(x => !x.Adult).Select(x => x.Anim.Mod).SequenceEqual(["a"]));

        // Without the body mod its clips move bones that nobody can name.
        using var blind = AnimsLibraryTests.Open(mods, kept + "2");
        t.Check($"doubt: on a skeleton without these bones it stays for adults ({Tell(blind)})", blind.Tiles.Count == 3 && blind.Tiles.All(x => x.Adult));
    });

    // ---- what the list was made with ----

    private static void Skeletons(T t) => AnimsLibraryTests.InFolder((mods, kept) =>
    {
        // One bends a bone that only bodies for adults have, one has it in its clips and leaves it alone, and one knows nothing of it.
        AnimsLibraryTests.Mod(mods, "hug", "Long Hug [Gsit 1 2]", ("j_pose01", Pap(Front, 0f, bent: 40f)), ("j_pose02", Pap(Back, 180f, bent: 40f)));
        AnimsLibraryTests.Mod(mods, "bench", "Bench Cuddle [Sit 1 2]", ("s_pose01", Pap(Front, 0f, 5f, bent: 0f)), ("s_pose02", Pap(Back, 180f, 5f, bent: 0f)));
        AnimsLibraryTests.Mod(mods, "rest", "Evening Hug [Doze 1 2]", ("l_pose01", Pap(Front, 0f, 6f)), ("l_pose02", Pap(Back, 180f, 6f)));
        static string Everyday(AnimLibrary library) => $"{library.Tiles.Count}: {string.Join(", ", library.Tiles.Where(x => !x.Adult).Select(x => x.Name).Order())}";
        ClipBody? now = null;
        using (var library = AnimsLibraryTests.Open(mods, kept, _ => now))
        {
            t.Check("skeleton: without any bones there is nothing to show", library is { Ready: true, Tiles.Count: 0 });
            now = AnimsLibraryTests.Body;
            library.Refresh().Wait();
            t.Check($"skeleton: once they are there the list is made, though no mod changed, and on one without the bones for adults whatever moves bones it does not have is for adults ({Tell(library)})", Everyday(library) == "3: Evening Hug");
            var hug = library.Tiles.Single(x => x.Name == "Long Hug");
            t.Check("skeleton: nor does anybody get its files who calls it an everyday one in spite of that", library.FilesFor(hug, [101, 101]).Files.All(f => f != null) && library.FilesFor(hug with { Anim = hug.Anim with { Adult = false } }, [101, 101]).Files.All(f => f == null));
            now = AnimsLibraryTests.Modded;
            library.Refresh().Wait();
            t.Check($"skeleton: on one that has them only what moves them is ({Tell(library)})", Everyday(library) == "3: Bench Cuddle, Evening Hug");
            var (list, opened) = (library.Tiles, library.Opened);
            library.Refresh().Wait();
            t.Check("skeleton: the same one again does nothing", ReferenceEquals(list, library.Tiles) && library.Opened == opened);
        }

        using var plain = AnimsLibraryTests.Open(mods, kept);
        t.Check($"skeleton: what was kept with one is not believed with another ({Tell(plain)})", Everyday(plain) == "3: Evening Hug" && plain.Opened == 6);
        t.Check("skeleton: its print is the same for the same bones, and another for one bone more, one with another name or one that rests elsewhere", AnimsClipFiles.Person(4, 101).Print == AnimsLibraryTests.Body.Print && AnimsClipFiles.Person(5, 101).Print != AnimsLibraryTests.Body.Print
            && AnimsClipFiles.Person(6, 101).Print != AnimsLibraryTests.Modded.Print && Moved().Print != AnimsLibraryTests.Body.Print);

        static ClipBody Moved()
        {
            var body = AnimsClipFiles.Person(4, 101);
            body.Rest[50] = body.Rest[50] with { Translation = new Vector4(0.2f, 0f, 0f, 0f) };
            return body;
        }
    });

    private static void Locked(T t) => AnimsLibraryTests.InFolder((mods, kept) =>
    {
        AnimsLibraryTests.Mod(mods, "hug", "Long Hug [Gsit 1 2]", ("j_pose01", One), ("j_pose02", Two));
        AnimsLibraryTests.Mod(mods, "bench", "Bench Hug [Sit 1 2]", ("s_pose01", LieOne), ("s_pose02", LieTwo));
        using var library = new AnimLibrary(mods, kept, _ => AnimsLibraryTests.Body);
        using (new FileStream(Path.Combine(mods, "hug", "j_pose01.pap"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            library.Refresh().Wait();
            t.Check($"held open: the others are there ({Tell(library)})", library is { Ready: true, Failed: null, Tiles: [{ Name: "Bench Hug" }] });
            var list = library.Tiles;
            library.Refresh(onlyMods: true).Wait();
            library.Refresh().Wait();
            t.Check("held open: nothing is read again as long as no mod changed and it is still open", ReferenceEquals(list, library.Tiles));
        }

        // The next start, and the next look of a tab that is still open.
        using (var next = AnimsLibraryTests.Open(mods, kept))
            t.Check($"held open: found by the next start ({Tell(next)})", next.Tiles.Count == 2);
        library.Refresh(onlyMods: true).Wait();
        t.Check($"held open: and by a tab that stays open, though no mod changed ({Tell(library)})", library.Tiles.Count == 2);
    });

    private static void OneBad(T t) => AnimsLibraryTests.InFolder((mods, kept) =>
    {
        // Digits of other scripts are digits to C#, and no number can be made of them.
        AnimsLibraryTests.Mod(mods, "good", "Bench Hug [Sit 1 2]", ("s_pose01", One), ("s_pose02", Two));
        Mod(mods, "odd", "Long Hug \u0968", O("Pose \u0662", ("j_pose01", LieOne), ("j_pose02", LieTwo)), O("Pose \u0663 for 2", ("j_pose01", LieOne)));
        using (var library = AnimsLibraryTests.Open(mods, kept))
            t.Check($"one bad: a digit of another script in a name costs nothing ({Tell(library)})", library is { Ready: true, Failed: null, Tiles.Count: 2 });

        // Something nobody thought of, in one file. The log says so without the name of a mod, and names none for adults at all.
        AnimsLibraryTests.Mod(mods, "wild", "Evening Hug [Doze 1 2]", ("l_pose01", Pap(Front, 0f, 7f, model: 301)), ("l_pose02", Pap(Back, 180f, 7f, model: 301)));
        AnimsLibraryTests.Mod(mods, "wilder", "Evening Pound [Doze 1 2]", ("l_pose01", Pap(Front, 0f, 8f, model: 301)), ("l_pose02", Pap(Back, 180f, 8f, model: 301)));
        using var other = AnimsLibraryTests.Open(mods, kept + "2", m => m == 301 ? throw new NotSupportedException("no such thing") : AnimsLibraryTests.Body);
        t.Check($"one bad: what goes wrong in one animation leaves out that one, and says so ({Tell(other)})", other is { Ready: true, Failed: null, Tiles.Count: 2, Notes.Count: 2 } && other.Notes.All(n => n.Contains("NotSupportedException", StringComparison.Ordinal))
            && other.Notes.Count(n => n.Contains("Evening Hug", StringComparison.Ordinal)) == 1 && !other.Notes.Any(n => n.Contains("wild", StringComparison.Ordinal) || n.Contains("Pound", StringComparison.Ordinal)));
    });

    private static void ManyOnScreen(T t) => AnimsLibraryTests.InFolder((mods, kept) =>
    {
        AnimsLibraryTests.Mod(mods, "hug", "Long Hug [Gsit 1 2]", ("j_pose01", One), ("j_pose02", Two));
        using var library = AnimsLibraryTests.Open(mods, kept);
        var tiles = Enumerable.Range(0, 150).Select(_ => library.Tiles[0] with { Clips = [.. library.Tiles[0].Clips] }).ToArray();
        var there = 0;
        for (var frame = 0; frame < 400 && there < tiles.Length; frame++)
        {
            there = tiles.Count(x => library.Preview(x) != null);
            Thread.Sleep(5);
        }

        t.Check($"previews: a screen with 150 of them gets every one ({there})", there == tiles.Length && tiles.All(x => library.Preview(x) != null));

        // Another clip under the same id: the picture is the new one's.
        AnimsLibraryTests.Mod(mods, "hug", "Long Hug [Gsit 1 2]", ("j_pose01", Pap(Front, 0f, 5f)), ("j_pose02", Pap(Back, 180f, 5f)));
        File.SetLastWriteTimeUtc(Path.Combine(mods, "hug", "meta.json"), DateTime.UtcNow.AddSeconds(5));
        var old = library.Tiles[0];
        library.Preview(old);
        library.Refresh().Wait();
        IReadOnlyList<PreviewClip>? clips = null;
        for (var i = 0; clips == null && i < 400; i++)
        {
            clips = library.Preview(library.Tiles[0]);
            Thread.Sleep(5);
        }

        t.Check("previews: a mod that changed gets a new picture under the same id", library.Tiles[0].Id == old.Id && clips is [{ Duration: 5f }, _]);
    });
}
