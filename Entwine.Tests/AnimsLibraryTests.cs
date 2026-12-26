using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using Entwine.Anims;
using Entwine.Cum;

namespace Entwine.Tests;

/// <summary> The list for the tab, on a folder of made-up mods with clips written here: what the clips settle, what is kept, and what happens when files are missing, broken or changed. </summary>
internal static partial class AnimsLibraryTests
{
    private const string Head = "chara/human/c0101/animation/a0001/bt_common/emote/";

    public static void Run(T t)
    {
        Fits(t);
        Settles(t);
        Views(t);
        Whole(t);
        Stirs(t);
        Kept(t);
        Late(t);
        Swapped(t);
        Away(t);
        Unwritten(t);
        Damaged(t);
        ForOne(t);
    }

    // ---- made-up people ----

    internal static readonly ClipBody Body = AnimsClipFiles.Person(4, 101);

    /// <summary> The same with a body mod, whose bones after the game's are others. </summary>
    internal static readonly ClipBody Modded = With("iv_ochinko_a");

    private static ClipBody With(string bone)
    {
        var body = AnimsClipFiles.Person(6, 101);
        body.Names[^1] = bone;
        return body;
    }

    /// <summary> Somebody standing at a place, turned this many degrees, lying when told so, whose hips go this far to and fro. <paramref name="bent"/>: with a body mod, whose last bone is turned this many degrees; <paramref name="goes"/>: to and fro. </summary>
    internal static byte[] Pap(Vector3 at, float turn, float seconds = 2f, float lie = 0f, float sway = 0.01f, int face = 0, short model = 101, float? bent = null, bool goes = false)
    {
        var body = bent == null ? Body : Modded;
        var bones = Enumerable.Range(0, body.Names.Length).ToArray();
        var hips = body.IndexOf("n_hara");
        var recipe = AnimsClipFiles.Interleaved(bones, seconds, (bone, time) =>
        {
            var rest = body.Rest[bone];
            if (bent is { } degrees && bone == bones[^1])
                return rest with { Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, degrees * (goes ? MathF.Sin(MathF.Tau * time / seconds) : 1f) * MathF.PI / 180f) };
            if (bone != hips)
                return rest;
            var q = Quaternion.CreateFromAxisAngle(Vector3.UnitY, turn * MathF.PI / 180f) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, lie * MathF.PI / 180f);
            return AnimsClipFiles.At(at + new Vector3(0f, 1f, sway * MathF.Sin(MathF.Tau * time / seconds)), q);
        });
        return AnimsClipFiles.Pap(AnimsClipFiles.Havok(5, recipe).Write(), model, 0, ("cbem_x_2lp", 0, face));
    }

    private static (ClipFacts Facts, PreviewClip Preview) Look(byte[] pap)
    {
        var file = ClipFile.Read(pap);
        var clip = file.Clips[0];
        return (new ClipFacts(null, PreviewCache.Key(pap, 0), clip.Duration, 101, 0f, 0f, 0f), PreviewClip.Make(clip, ClipTracks.Open(clip, Body)!, Body)!);
    }

    private static PairFit Fit(byte[] a, byte[] b)
    {
        var (one, two) = (Look(a), Look(b));
        return PairFit.Of(one.Preview, two.Preview, one.Facts, two.Facts);
    }

    private static void Fits(T t)
    {
        var (front, back) = (Pap(new Vector3(0f, 0f, -0.15f), 0f), Pap(new Vector3(0f, 0f, 0.15f), 180f));
        var hug = Fit(front, back);
        t.Check($"clips of two: they meet and are not in each other ({hug})", hug is { Touch: true, OwnSpots: false } && !hug.SamePerson(false) && MathF.Abs(hug.Trunk - 0.3f) < 0.03f);
        t.Check("clips of two: the same clip twice is the same person", Fit(front, front) is { Same: < 0.001f } same && same.SamePerson(false) && same.SamePerson(true));
        var alone = Fit(front, Pap(new Vector3(0f, 0f, 3f), 180f));
        t.Check($"clips of two: three metres apart they do not touch ({alone.Gap:F2} m)", !alone.Touch && !alone.OwnSpots);
        t.Check("clips of two: on one spot, turned to each other, each has a spot of its own", Fit(Pap(default, 0f), Pap(default, 180f)) is { OwnSpots: true } own && !own.SamePerson(false));

        // One behind the other: who has the other in front of the hips gives, and it does not matter in which order they are asked.
        var (behind, before) = (Pap(new Vector3(0f, 0f, -0.2f), 0f, sway: 0.04f), Pap(new Vector3(0f, 0f, 0.2f), 0f));
        var (one, two) = (Fit(behind, before), Fit(before, behind));
        t.Check($"clips of two: whoever stands behind and moves gives ({one.Lead:F2}, {one.LeadSure:F2})", one.Lead > 1f && one.LeadSure > 0.7f && MathF.Abs(one.Lead + two.Lead) < 0.01f);

        t.Check("clips of two: equally long, or a whole number of times", PairFit.InTime(4f, 4.02f) && PairFit.InTime(4f, 8f) && PairFit.InTime(9f, 3f) && !PairFit.InTime(4f, 5f) && !PairFit.InTime(40.8f, 41.2f) && !PairFit.InTime(4f, 0f) && !PairFit.InTime(0.1f, 3f));
    }

    // ---- what they settle ----

    private static readonly Dictionary<int, string> File1 = new() { [101] = "a.pap" };

    private static FoundAnim Found(float sure, bool adult, params AnimPart[] parts) => new()
    {
        Id = "x", Mod = "m", ModName = "m", Author = "a", Name = "X", Title = "X", Sure = sure, Why = "because", Adult = adult, AdultWhy = "", Variants = [new AnimVariant("", parts)],
    };

    private static AnimPart Part(int pose, PartSide side = PartSide.Unknown, float sure = 0f, AnimPlace place = AnimPlace.Ground) => new("m", $"o{pose}", new EmoteId(place, pose, $"emote/j_pose0{pose}_loop"), File1, side, sure, "");

    private static ClipFacts Facts(float seconds, float shaft = 0f) => new(null, $"{seconds}", seconds, 101, shaft, shaft, 0f) { Seen = true };

    private static void Settles(T t)
    {
        var (together, twice, far) = (new PairFit(0.05f, 0.3f, 0.5f, 2.5f), new PairFit(0f, 0.01f, 0.03f, 0f), new PairFit(0.9f, 1.2f, 1.3f, 0f));
        ClipFacts[] same = [Facts(4f), Facts(4f)], other = [Facts(4f), Facts(5.1f)];

        t.Check("settled: a guess whose clips are equally long and meet is let in", Settle.With(Found(0.3f, true, Part(1), Part(2)), same, (_, _) => together).Sure >= FoundAnim.SureEnough);
        t.Check("settled: not when it sits on the ground and on a chair, or when the other is nobody", Settle.With(Found(0.3f, true, Part(1), Part(1, place: AnimPlace.Chair)), same, (_, _) => together).Sure < 0.5f
            && Settle.With(Found(0.3f, true, Part(1), Part(2)) with { Alone = true }, same, (_, _) => together).Sure < 0.5f);
        t.Check("settled: any two out of a party for seven are not let in, however well they fit", Settle.With(Found(0.3f, true, Part(1), Part(2)) with { Crowd = true }, same, (_, _) => together).Sure < 0.5f);
        t.Check("settled: a guess whose clips are two lengths, one person or far apart is left out", Settle.With(Found(0.55f, true, Part(1), Part(2)), other, (_, _) => together).Sure < 0.5f
            && Settle.With(Found(0.55f, true, Part(1), Part(2)), same, (_, _) => twice).Sure < 0.5f && Settle.With(Found(0.55f, true, Part(1), Part(2)), same, (_, _) => far).Sure < 0.5f);
        t.Check("settled: plain names are only doubted", Settle.With(Found(0.96f, true, Part(1), Part(2)), other, (_, _) => together) is { Sure: < 0.96f and >= 0.5f });

        var three = Settle.With(Found(0.45f, true, Part(1), Part(2), Part(3)), [Facts(4f), Facts(4f), Facts(4f)], (a, b) => (a, b) == (1, 2) ? twice : together);
        t.Check($"settled: three poses of which two are one person are for two, with a make for each ({three.People}, {three.Variants.Count})", three is { People: 2, Variants.Count: 2, Sure: >= 0.5f } && three.Variants[1].Parts[1].Emote.Number == 3);

        var guess = Settle.With(Found(0.55f, true, Part(1, PartSide.Takes, 0.2f), Part(2, PartSide.Gives, 0.2f)), same, (_, _) => together);
        t.Check("settled: who gives, by the clip where the names only guess", guess.Parts[0] is { Side: PartSide.Gives, SideSure: > 0.9f, Emote.Number: 1 } && guess.Parts[1].Side == PartSide.Takes);
        var named = Settle.With(Found(0.96f, true, Part(1, PartSide.Takes, 0.95f), Part(2, PartSide.Gives, 0.95f)), same, (_, _) => together);
        t.Check("settled: a name that says so stays, and is less sure when the clip shows the opposite", named.Parts.Single(p => p.Emote.Number == 1) is { Side: PartSide.Takes, SideSure: 0.6f });
        t.Check("settled: who gives is the first of the two", named.Parts[0] is { Side: PartSide.Gives, Emote.Number: 2 });
        t.Check("settled: a hug's sides are left as they are", Settle.With(Found(0.9f, false, Part(1, PartSide.Takes, 0.2f), Part(2, PartSide.Gives, 0.2f)), same, (_, _) => together).Parts.Single(p => p.Emote.Number == 1).Side == PartSide.Takes);
        t.Check("settled: an everyday one becomes one for adults by what its clips move, never the other way", Settle.Adults(Found(0.9f, false, Part(1), Part(2)), [Facts(4f), Facts(4f, 30f)]).Adult
            && !Settle.Adults(Found(0.9f, false, Part(1), Part(2)), same).Adult && Settle.Adults(Found(0.9f, true, Part(1), Part(2)), same).Adult);
        ClipFacts blind = Facts(4f) with { Seen = false }, unread = blind with { Why = "it only moves a face" };
        t.Check("settled: and by a clip that moves a bone nobody can name here; one that cannot be read says nothing", Settle.Adults(Found(0.9f, false, Part(1), Part(2)), [Facts(4f), blind]).Adult
            && !Settle.Adults(Found(0.9f, false, Part(1), Part(2)), [Facts(4f), unread]).Adult && Settle.Adults(Found(0.9f, true, Part(1), Part(2)) with { Doubt = true }, [Facts(4f), blind]).Adult);
    }

    private static void Views(T t)
    {
        PreviewClip Of(byte[] pap) => Look(pap).Preview;
        var stand = new PairView([Of(Pap(new Vector3(0f, 0f, -0.2f), 0f)), Of(Pap(new Vector3(0f, 0f, 0.2f), 180f))], false);
        var side = MathF.Abs(MathF.Sin(stand.Round));
        t.Check($"view: two who face each other are looked at from the side, whole ({stand.Round * 57.3f:F0} degrees, {stand.BoxSize.X:F1} by {stand.BoxSize.Y:F1} m)", side > 0.6f && stand.BoxSize.Y is > 1.4f and < 2.2f && stand.High < 0.3f);

        var lie = new PairView([Of(Pap(new Vector3(-0.15f, -0.9f, 0f), 0f, lie: -90f)), Of(Pap(new Vector3(0.15f, -0.9f, 0f), 0f, lie: -90f))], false);
        t.Check($"view: who lies is looked at from above, and lies across the picture ({lie.BoxSize.X:F1} by {lie.BoxSize.Y:F1} m)", lie.High > 0.5f && lie.BoxSize.X > lie.BoxSize.Y);

        // Made for a bench, which is not there in the clip: hips at half a metre, or lying as high.
        PairView On(AnimPlace place, float down, float turned) => new([Of(Pap(new Vector3(-0.15f, down, 0f), 0f, lie: turned)), Of(Pap(new Vector3(0.15f, down, 0f), 0f, lie: turned))], false, place);
        var bench = On(AnimPlace.Chair, -0.5f, -90f);
        t.Check($"view: who lies on a bench has one, and is still looked at from above ({bench.Seat}, {bench.High:F2})", bench.Seat is { } seat && seat.To.Y is > 0.35f and < 0.45f && seat.From.X < -0.15f && seat.To.X > 0.15f && bench.High > 0.5f && bench.BoxSize.X > bench.BoxSize.Y);
        t.Check("view: none on the floor, for an emote, or on a bed whose top is the floor", On(AnimPlace.Ground, -0.5f, -90f).Seat == null && On(AnimPlace.Free, -0.5f, 0f).Seat == null && On(AnimPlace.Bed, -0.95f, -90f).Seat == null);

        var lies = On(AnimPlace.Bed, -0.95f, -90f);
        Span<Vector3> joints = stackalloc Vector3[PreviewClip.Joints];
        lies.At(0, 0f, joints);
        var (head, hips) = (joints[(int)FigureJoint.Head], joints[(int)FigureJoint.Hips]);
        t.Check($"view: who lies in a bed has one under them, with the pillow where their heads are, and nobody else has one ({lies.Bed})", lies.Bed is { } bed && bed.To.Y == 0f && bed.From.Y < -0.1f
            && head.X > bed.From.X && head.X < bed.To.X && head.Z > bed.From.Z && head.Z < bed.To.Z && hips.X > bed.From.X && hips.X < bed.To.X && Vector3.Dot(bed.Head, head - hips) > 0.3f
            && bed.Pillow.From.Z >= bed.From.Z && bed.Pillow.To.Z <= bed.To.Z && Vector3.Distance((bed.Pillow.From + bed.Pillow.To) * 0.5f, head with { X = 0f }) < 0.5f && bench.Bed == null && On(AnimPlace.Ground, -0.95f, -90f).Bed == null);

        var own = new PairView([Of(Pap(default, 0f)), Of(Pap(default, 0f))], true);
        Span<Vector3> one = stackalloc Vector3[PreviewClip.Joints], two = stackalloc Vector3[PreviewClip.Joints];
        own.At(0, 0f, one);
        own.At(1, 0f, two);
        var apart = Vector3.Distance(one[(int)FigureJoint.Hips], two[(int)FigureJoint.Hips]);
        t.Check($"view: two on spots of their own are put opposite each other, as near as in a hug ({apart * 100f:F0} cm)", apart is > 0.15f and < 0.6f && MathF.Sign(one[(int)FigureJoint.ToesL].Z - one[(int)FigureJoint.FootL].Z) != MathF.Sign(two[(int)FigureJoint.ToesL].Z - two[(int)FigureJoint.FootL].Z));
    }

    // ---- the whole list ----

    internal static void InFolder(Action<string, string> act)
    {
        var folder = Path.Combine(Path.GetTempPath(), $"entwine-library-{Environment.ProcessId}-{Guid.NewGuid().ToString("N")[..6]}");
        try
        {
            Directory.CreateDirectory(Path.Combine(folder, "mods"));
            act(Path.Combine(folder, "mods"), Path.Combine(folder, "kept"));
        }
        finally
        {
            if (Directory.Exists(folder))
                Directory.Delete(folder, true);
        }
    }

    internal static void Mod(string root, string folder, string name, params (string Emote, byte[]? Pap)[] files)
    {
        var place = Directory.CreateDirectory(Path.Combine(root, folder)).FullName;
        foreach (var (emote, pap) in files)
            if (pap != null)
                File.WriteAllBytes(Path.Combine(place, $"{emote}.pap"), pap);
        var list = string.Join(", ", files.Select(f => $"\"{Head}{f.Emote}_loop.pap\": \"{f.Emote}.pap\""));
        File.WriteAllText(Path.Combine(place, "meta.json"), $$"""{ "FileVersion": 4, "Name": "{{name}}", "Author": "Somebody", "DefaultData": { "Files": { {{list}} } }, "Groups": [] }""", new UTF8Encoding(false));
    }

    internal static readonly byte[] Left = Pap(new Vector3(0f, 0f, -0.15f), 0f, 4f), Right = Pap(new Vector3(0f, 0f, 0.15f), 180f, 4f);

    internal static AnimLibrary Open(string mods, string kept, Func<int, ClipBody?>? bodies = null)
    {
        var library = new AnimLibrary(mods, kept, bodies ?? (m => m == 101 ? Body : null));
        library.Refresh().Wait();
        return library;
    }

    internal static string Tell(AnimLibrary library) => $"{string.Join(", ", library.Tiles.Select(a => $"{a.Name} {(a.Adult ? "adult" : "everyday")} {a.Sure} x{a.Anim.Variants.Count}"))}{library.Failed?.Message}{string.Join("; ", library.Notes)}";

    private static void Whole(T t) => InFolder((mods, kept) =>
    {
        Mod(mods, "hug", "Long Hug [Gsit 1 2]", ("j_pose01", Left), ("j_pose02", Right));
        Mod(mods, "copy", "Endless Cuddle [Gsit 1 2]", ("j_pose01", Left), ("j_pose02", Right));
        Mod(mods, "chair", "Bench Cuddle [Sit 1 2]", ("s_pose01", Pap(new Vector3(-0.16f, 0f, 0f), 0f, 3f)), ("s_pose02", Pap(new Vector3(0.16f, 0f, 0f), 0f, 3f)));
        Mod(mods, "twice", "Sitting pretty [Sit 1 2]", ("s_pose01", Left), ("s_pose02", Left));
        Mod(mods, "gone", "Couch Cuddle [Sit 1 2]", ("s_pose01", Left), ("s_pose02", null));
        Mod(mods, "broken", "Sofa Cuddle [Sit 1 2]", ("s_pose01", Left), ("s_pose02", Encoding.ASCII.GetBytes("pap and then nothing that is one")));
        Mod(mods, "face", "Cheek Cuddle [Sit 1 2]", ("s_pose01", Left), ("s_pose02", Pap(default, 0f, 4f, face: 1)));
        using var library = Open(mods, kept);
        t.Check($"library: the pairs whose clips are there, whole and fit, one tile for the same clips in two mods ({Tell(library)})", library is { Ready: true, Progress: 1f, Failed: null, Tiles.Count: 2 });
        var hug = library.Tiles.FirstOrDefault(a => a.Anim.AlsoIn.Count == 1);
        t.Check("library: the copy's id still finds it, for a heart", hug != null && hug.Anim.SameIds is [var other] && hug.Is(other) && hug.Is(hug.Id) && !hug.Is("nobody"));
        t.Check("library: its files for two bodies are on the disk, the nearest body's where it has none", library.FilesFor(hug!, [101, 801]) is { Files: [{ } a, { } b] } && File.Exists(a) && File.Exists(b) && a != b);

        var clips = Figures(library, hug!);
        t.Check("library: its preview comes a moment after it is asked for, a clip for each", clips is { Count: 2 } && clips[0].Duration == 4f);
        t.Check("library: why something is left out can be asked", Finder.Find(ModFiles.ReadAll(mods)).Where(f => f.Mod is "gone" or "broken" or "face").Select(library.WhyNot).ToList() is { Count: 3 } why && why.All(w => w.Length > 5) && why.Any(w => w.Contains("not there", StringComparison.Ordinal)));
    });

    /// <summary> What a tile is drawn from, once it is there; null when it does not come in two seconds. </summary>
    private static IReadOnlyList<PreviewClip>? Figures(AnimLibrary library, AnimTile tile)
    {
        IReadOnlyList<PreviewClip>? clips = null;
        for (var i = 0; clips == null && i < 400; i++)
        {
            clips = library.Preview(tile);
            System.Threading.Thread.Sleep(5);
        }

        return clips;
    }

    /// <summary> A name that says nothing of it, and one bone in the clip that only a body mod has. </summary>
    private static void Stirs(T t) => InFolder((mods, kept) =>
    {
        bool Adult(string bone, float bent, bool goes)
        {
            Mod(mods, "hug", "Long Hug [Gsit 1 2]", ("j_pose01", Pap(new Vector3(0f, 0f, -0.15f), 0f, 4f, bent: bent, goes: goes)), ("j_pose02", Pap(new Vector3(0f, 0f, 0.15f), 180f, 4f, bent: 0f)));
            using var library = Open(mods, Path.Combine(kept, $"{bone} {bent} {goes}"), _ => With(bone));
            return library.Tiles.Single().Adult;
        }

        t.Check("adults: a bone only body mods have that goes to and fro is enough", Adult("iv_shiri_l", 12f, true) && Adult("iv_c_mune_r", 12f, true) && Adult("iv_ochinko_a", 4f, true));
        t.Check("adults: not one that only lies elsewhere than here, as another version of the mod has it, nor a finger, a toe or an arm", !Adult("iv_shiri_l", 12f, false) && !Adult("iv_hito_c_l", 30f, true) && !Adult("iv_asi_oya_a_r", 30f, true) && !Adult("iv_nitoukin_l", 30f, true));
    });

    private static void Kept(T t) => InFolder((mods, kept) =>
    {
        Mod(mods, "hug", "Long Hug [Gsit 1 2]", ("j_pose01", Left), ("j_pose02", Right));
        using (var first = Open(mods, kept))
            t.Check($"library, kept: the first time every clip is opened ({first.Opened})", first is { Tiles.Count: 1, Opened: 2 });

        using var library = Open(mods, kept);
        var list = library.Tiles;
        t.Check($"library, kept: later none is ({library.Opened})", library is { Tiles.Count: 1, Opened: 0 });
        library.Refresh().Wait();
        t.Check("library, kept: nothing changed, so it is the very same list", ReferenceEquals(list, library.Tiles));

        // Another movement in the same place: seen when the mod's list is written again, as Penumbra does.
        Mod(mods, "hug", "Long Hug [Gsit 1 2]", ("j_pose01", Pap(new Vector3(0f, 0f, -0.15f), 0f, 5f)), ("j_pose02", Pap(new Vector3(0f, 0f, 0.15f), 180f, 5f)));
        File.SetLastWriteTimeUtc(Path.Combine(mods, "hug", "meta.json"), DateTime.UtcNow.AddSeconds(5));
        library.Refresh().Wait();
        t.Check($"library, kept: a mod that changed is read again ({library.Opened})", library.Opened == 2 && library.Tiles is [{ Clips: [{ Seconds: 5f }, _] }]);

        Mod(mods, "new", "Bench Hug [Sit 1 2]", ("s_pose01", Left), ("s_pose02", Right));
        library.Refresh().Wait();
        t.Check("library, kept: and one that came is found", library is { Tiles.Count: 2, Opened: 4 });
        Directory.Delete(Path.Combine(mods, "hug"), true);
        library.Refresh().Wait();
        t.Check("library, kept: and one that went is gone", library.Tiles.Count == 1);

        // Somebody emptied the folder of previews: they are made again out of the mod.
        Directory.Delete(Path.Combine(kept, "previews"), true);
        t.Check("library, kept: a preview that is lost is made once more", Figures(library, library.Tiles[0]) is { Count: 2 });
    });

    /// <summary> Files that come after their list, as when a mod is unpacked or copied by hand; and a folder in the way that leads nowhere. </summary>
    private static void Late(T t) => InFolder((mods, kept) =>
    {
        Mod(mods, "hug", "Long Hug [Gsit 1 2]", ("j_pose01", Left), ("j_pose02", Right));
        Mod(mods, "late", "Bench Hug [Sit 1 2]", ("s_pose01", null), ("s_pose02", null));
        using var library = Open(mods, kept);
        var list = library.Tiles;
        library.Refresh(onlyMods: true).Wait();
        library.Refresh().Wait();
        t.Check($"library, late: a mod whose files are not there yet is left out, and looked for no more than that ({Tell(library)})", list.Count == 1 && ReferenceEquals(list, library.Tiles));
        File.WriteAllBytes(Path.Combine(mods, "late", "s_pose01.pap"), Left);
        File.WriteAllBytes(Path.Combine(mods, "late", "s_pose02.pap"), Right[..(Right.Length / 2)]);
        library.Refresh(onlyMods: true).Wait();
        var half = library.Tiles.Count;
        File.WriteAllBytes(Path.Combine(mods, "late", "s_pose02.pap"), Right);
        library.Refresh(onlyMods: true).Wait();
        t.Check($"library, late: once they are there whole an open tab finds them ({Tell(library)})", half == 1 && library.Tiles.Count == 1 && library.Tiles[0].Anim.AlsoIn.Count == 1);

        using (new FileStream(Path.Combine(mods, "late", "meta.json"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Mod(mods, "new", "Sofa Hug [Sit 1 2]", ("s_pose01", Pap(new Vector3(-0.16f, 0f, 0f), 0f, 3f)), ("s_pose02", Pap(new Vector3(0.16f, 0f, 0f), 0f, 3f)));
            library.Refresh(onlyMods: true).Wait();
            t.Check($"library, late: a mod whose list is open elsewhere is missing, and the log is told ({Tell(library)})", library.Tiles.Count == 2 && library.Tiles.All(a => a.Anim.AlsoIn.Count == 0) && library.Notes.Count == 1);
        }

        library.Refresh(onlyMods: true).Wait();
        t.Check("library, late: and is there again as soon as it is let go of", library.Tiles.Any(a => a.Anim.AlsoIn.Count == 1) && library.Notes.Count == 0);

        // Open to everybody, but it cannot be read: a bad spot on the disk, or a file that a cloud drive has only elsewhere. That can stay so for good, and is no reason to look at every mod again and again.
        foreach (var name in new[] { "meta.json", "s_pose02.pap" })
        {
            using var sick = new FileStream(Path.Combine(mods, "late", name), FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
            var length = sick.Length;
            sick.Lock(0, length);
            using var other = Open(mods, Path.Combine(kept, "sick " + name));
            var had = other.Tiles;
            other.Refresh(onlyMods: true).Wait();
            other.Refresh().Wait();
            var still = ReferenceEquals(had, other.Tiles) && had.All(a => a.Anim.AlsoIn.Count == 0);
            sick.Unlock(0, length);
            other.Refresh(onlyMods: true).Wait();
            t.Check($"library, late: {name} that opens and cannot be read has nothing looked at again until it can ({Tell(other)})", still && other.Tiles.Any(a => a.Anim.AlsoIn.Count == 1));
        }

        // A mod that was put on another drive with a link, and that drive is away.
        var link = Path.Combine(mods, "moved");
        var target = Directory.CreateDirectory(Path.Combine(kept, "drive")).FullName;
        Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"") { UseShellExecute = false, RedirectStandardOutput = true })!.WaitForExit();
        Directory.Delete(target);
        library.Refresh(onlyMods: true).Wait();
        Mod(mods, "zzz", "Couch Hug [Sit 1 2]", ("s_pose01", Pap(new Vector3(-0.17f, 0f, 0f), 0f, 5f)), ("s_pose02", Pap(new Vector3(0.17f, 0f, 0f), 0f, 5f)));
        library.Refresh(onlyMods: true).Wait();
        t.Check($"library, late: behind a link that leads nowhere mods are noticed all the same ({Tell(library)})", new DirectoryInfo(link).Exists && library.Tiles.Count == 3);
        Directory.Delete(link);
    });

    /// <summary> A mod that was updated in place since the list was made, and an old tile that is clicked. </summary>
    private static void Swapped(T t) => InFolder((mods, kept) =>
    {
        var body = new AnimBody(Modded, 1f, true);
        (byte[], byte[]) Two(float bent, float turn) => (Pap(new Vector3(0f, 0f, -0.15f), turn, 4f, bent: bent), Pap(new Vector3(0f, 0f, 0.15f), 180f, 4f, bent: 0f));
        void Put(float bent, float turn)
        {
            var (one, two) = Two(bent, turn);
            File.WriteAllBytes(Path.Combine(mods, "hug", "j_pose01.pap"), one);
            File.WriteAllBytes(Path.Combine(mods, "hug", "j_pose02.pap"), two);
        }

        var (first, second) = Two(0f, 0f);
        Mod(mods, "hug", "Long Hug [Gsit 1 2]", ("j_pose01", first), ("j_pose02", second));
        using var library = Open(mods, kept, _ => Modded);
        var tile = library.Tiles[0];
        IReadOnlyList<FittedMotion>? Play(AnimTile what, out string why) => AnimCast.Open(library, what, [body, body], [0, 1], _ => Modded, out why);
        t.Check("library, changed: as it was looked at it is played", Play(tile, out _) != null);
        using (new FileStream(Path.Combine(mods, "hug", "j_pose02.pap"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            t.Check($"library, changed: why one cannot be opened is told without its place, for people pass the log on ({(Play(tile, out var shut) == null ? shut : "it plays")})", shut.Contains("cannot be read", StringComparison.Ordinal) && !shut.Contains(Path.GetFileName(Path.GetDirectoryName(mods))!, StringComparison.OrdinalIgnoreCase));

        // The very same size and date, too: what lies there says it, not what is said of it.
        var date = File.GetLastWriteTimeUtc(Path.Combine(mods, "hug", "j_pose01.pap"));
        Put(60f, 0f);
        File.SetLastWriteTimeUtc(Path.Combine(mods, "hug", "j_pose01.pap"), date);
        var played = Play(tile, out var said);
        library.Refresh(onlyMods: true).Wait();
        t.Check($"library, changed: another file at the same place is not played as what was there before ({said}), and the next look sees what it is", !tile.Adult && played == null && library.Tiles is [{ Adult: true } now] && Play(now, out _) != null);
    });

    /// <summary> Penumbra's folder on a drive that is away for a moment. </summary>
    private static void Away(T t) => InFolder((mods, kept) =>
    {
        Mod(mods, "hug", "Long Hug [Gsit 1 2]", ("j_pose01", Left), ("j_pose02", Right));
        using var library = Open(mods, kept);
        var (list, index) = (library.Tiles, new FileInfo(Path.Combine(kept, "animations.index")));
        var size = index.Length;
        Directory.Move(mods, mods + " away");
        library.Refresh().Wait();
        library.Refresh(onlyMods: true).Wait();
        index.Refresh();
        t.Check($"library, away: without the mods' folder the list and what is kept stay ({Tell(library)})", library is { Away: true, Ready: true, Failed: null } && ReferenceEquals(list, library.Tiles) && index.Length == size);
        using var late = Open(mods, kept);
        t.Check("library, away: at the start that is said, and is no empty list", late is { Away: true, Ready: false, Failed: null, Tiles.Count: 0 });
        Directory.Move(mods + " away", mods);
        library.Refresh(onlyMods: true).Wait();
        late.Refresh(onlyMods: true).Wait();
        t.Check($"library, away: back again, no file is opened once more ({library.Opened}, {late.Opened})", library is { Away: false, Tiles.Count: 1, Opened: 2 } && late is { Away: false, Ready: true, Tiles.Count: 1, Opened: 0 });
    });

    /// <summary> Entwine's own folder cannot be written: a full disk, or no right to. Here a file is in its place. </summary>
    private static void Unwritten(T t) => InFolder((mods, kept) =>
    {
        Mod(mods, "hug", "Long Hug [Gsit 1 2]", ("j_pose01", Left), ("j_pose02", Right));
        Mod(mods, "twice", "Sitting pretty [Sit 1 2]", ("s_pose01", Left), ("s_pose02", Left));
        File.WriteAllText(kept, "x");
        using (var library = Open(mods, kept))
            t.Check($"library, not kept: the list is the same, its figures come, and the log is told ({Tell(library)}, {library.NotKept})", library is { Failed: null, Tiles: [{ Name: "Long Hug" } hug], NotKept: not null } && Figures(library, hug) is { Count: 2 });
        File.Delete(kept);
        using var fine = Open(mods, kept);
        t.Check("library, not kept: nor is it where it can be written", fine is { Tiles.Count: 1, NotKept: null });
    });

    private static void Damaged(T t) => InFolder((mods, kept) =>
    {
        Mod(mods, "hug", "Long Hug [Gsit 1 2]", ("j_pose01", Left), ("j_pose02", Right));
        using (Open(mods, kept))
        {
        }

        var index = Path.Combine(kept, "animations.index");
        var good = File.ReadAllBytes(index);
        var random = new Random(9);
        var (bad, fine) = (0, 0);
        for (var i = 0; i < 120; i++)
        {
            var bytes = i % 4 == 0 ? good[..random.Next(good.Length)] : good.ToArray();
            for (var k = 0; i % 4 != 0 && k < 1 + i % 5; k++)
                bytes[random.Next(bytes.Length)] ^= (byte)(1 << random.Next(8));

            // With the right sum as well, so that the numbers behind it are read.
            if (i % 2 == 0 && bytes.Length > 16)
            {
                var sum = 14695981039346656037ul;
                foreach (var b in bytes.AsSpan(16))
                    sum = (sum ^ b) * 1099511628211ul;
                BitConverter.TryWriteBytes(bytes.AsSpan(8), sum);
            }

            File.WriteAllBytes(index, bytes);
            try
            {
                using var library = Open(mods, kept);
                fine += library is { Failed: null, Ready: true } ? 1 : 0;
            }
            catch (Exception)
            {
                bad++;
            }
        }

        t.Check($"library, damaged: a broken index throws nothing and stops nothing ({fine} of 120)", bad == 0 && fine == 120);

        // As an older Entwine wrote it: the mark in front is another one.
        File.WriteAllBytes(index, [.. good[..7], (byte)(good[7] - 1), .. good[8..]]);
        using (var older = Open(mods, kept))
            t.Check("library, damaged: one of an older layout is thrown away without a word", older is { Opened: 2, Failed: null, Notes.Count: 0, Tiles.Count: 1 } && File.ReadAllBytes(index).AsSpan(0, 8).SequenceEqual(good.AsSpan(0, 8)));

        using var none = Open(Directory.CreateDirectory(Path.Combine(mods, "empty")).FullName, kept);
        t.Check("library: a mods folder without a mod is an empty list", none is { Ready: true, Failed: null, Tiles.Count: 0 });
        var over = new AnimLibrary(mods, kept, _ => Body);
        over.Dispose();
        t.Check("library: once closed it does nothing any more", over.Refresh().IsCompleted && !over.Ready);
        using var odd = Open(mods, Path.Combine(kept, "x\0y"));
        t.Check($"library: a folder that cannot be written only costs time ({odd.Failed?.GetType().Name})", odd.Tiles.Count == 1 || odd.Failed != null);
    });
}
