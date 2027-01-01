using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Entwine.Anims;
using Entwine.Deform;
using Entwine.Pairing;

namespace Entwine.Tests;

/// <summary> The rules round laying an animation that is played with a pair, which need neither the game nor the mailbox. The whole of it on two bodies is played by the preview's "animpair". </summary>
internal static class AnimsTogetherTests
{
    public static void Run(T t)
    {
        ComesTogether(t);
        Rounds(t);
        Titles(t);
        Judges(t);
        StaysWhole(t);
        OfTheModsHere(t);
        FitsBoth(t);
        TheyMove(t);
        Paces(t);
        DrawnThere(t);
    }

    /// <summary> After how long everybody begins again together says what two screens may be apart without anybody seeing it. </summary>
    private static void Rounds(T t)
    {
        double Of(params float[] seconds)
        {
            var body = AnimsClipFiles.Person();
            var play = new AnimPlay();
            play.Start(FittedMotion.For([.. seconds.Select(s => new AnimRole(AnimsPairTests.Dances(s).First, body, body))])!);
            return play.Round;
        }

        t.Check("with a pair: two as long as each other begin again together, and so does one that goes into the other", Math.Abs(Of(4f, 4f) - 4.0) < 0.01 && Math.Abs(Of(4f, 2f) - 4.0) < 0.01);
        t.Check("with a pair: two loops that do not go into each other never do", Of(4f, 3f) == 0.0);
        t.Check("with a pair: a whole round apart is together, but not for those", new AnimBeat(0, 8.0, 1f).Catch(4.0, 0, Of(4f, 2f)) == 0f && new AnimBeat(0, 8.0, 1f).Catch(4.0, 0, Of(4f, 3f)) > 0f);
    }

    /// <summary> Of one that a pair sends only its title is known. </summary>
    private static void Titles(T t)
    {
        string[] everyday = ["Long Hug", "Bench Cuddle", "Spoon Cuddles", "Holding Hands", "Lap Pillow", "Qwert's Cuddle Sit", "Qwert Cuddles"], not = ["Blowjob", "Missionary", "69", "Something", "x", "", "Standing Carry", "Cuddle Fuck", "R18 Hug", "an animation"];
        t.Check($"with a pair: plainly everyday titles are ({string.Join(", ", everyday.Where(n => !Finder.IsEveryday(n)))})", everyday.All(Finder.IsEveryday));
        t.Check($"with a pair: any other is for adults ({string.Join(", ", not.Where(Finder.IsEveryday))})", !not.Any(Finder.IsEveryday));
    }

    /// <summary> Somebody whose hips go as said, turned so, over so many seconds. </summary>
    private static BoneMotion Moved(Func<float, Vector3> hips, float turn = 0f, float seconds = 8f)
    {
        var body = AnimsClipFiles.Person();
        var bone = body.IndexOf("n_hara");
        var recipe = AnimsClipFiles.Interleaved(Enumerable.Range(0, body.Names.Length).ToArray(), seconds, (b, time) => b != bone ? body.Rest[b]
            : AnimsClipFiles.At(hips(time) + Vector3.UnitY, Quaternion.CreateFromAxisAngle(Vector3.UnitY, turn * MathF.PI / 180f)));
        var file = ClipFile.Read(AnimsClipFiles.Pap(AnimsClipFiles.Havok(5, recipe).Write(), 801, 0, ("cbem_x_2lp", 0, 0)));
        var clip = file.Of(file.Pap.Entries[0]);
        return BoneMotion.Make(clip, ClipTracks.Open(clip, body)!, body)!;
    }

    private static AnimLooked Look(BoneMotion one, BoneMotion two, string title = "Long Hug", bool says = false, string opening = "", ClipBody? wearer = null, LineUpOffset apart = default, float? opposite = null)
    {
        var me = new AnimBody(wearer ?? AnimsClipFiles.Person(), 1f, true);
        return AnimTogether.Look(AnimParcel.Make(title, says, opening, true, opposite, 0, one, two)!, me, me, model => AnimsClipFiles.Person(0, model), apart);
    }

    private static void Judges(T t)
    {
        // Two who rock in each other's arms: slowly to and fro, and together.
        Vector3 Rocks(float time, float at) => new(0f, 0f, at + 0.06f * MathF.Sin(MathF.Tau * time / 2f));
        var (one, two) = (Moved(s => Rocks(s, -0.15f)), Moved(s => Rocks(s, 0.15f), 180f));
        bool Adult(string title, bool says = false, string opening = "") => Look(one, two, title, says, opening).Adult;
        t.Check("with a pair: an everyday one that says so is one", !Adult("Long Hug"));
        t.Check("with a pair: for adults when the sender says so, by an opening, or by the title", Adult("Long Hug", says: true) && Adult("Long Hug", opening: PartTemplates.Mouth) && Adult("Missionary") && Adult("Something"));

        // The sender chooses all of those. How the two move they cannot leave out.
        bool Shows(Func<float, Vector3> hips, Func<float, Vector3>? others = null, float turn = 180f, float seconds = 8f) => Look(Moved(hips, 0f, seconds), Moved(others ?? (_ => new Vector3(0f, 0f, 0.15f)), turn, seconds)).Adult;
        Vector3 Goes(float time, float far, float every) => new(0f, 0f, -0.15f - far * 0.5f * (1f - MathF.Cos(MathF.Tau * time / every)));
        t.Check("with a pair: and by how the two move, whatever it is called: hips that go to and fro against the other's, also only for a while at the end of a long one",
            Shows(s => Goes(s, 0.05f, 1f)) && Shows(s => Goes(s, 0.03f, 0.5f), seconds: 1f) && Shows(s => s < 48f ? Goes(0f, 0f, 1f) : Goes(s, 0.05f, 1f), seconds: 60f));
        t.Check("with a pair: also against the other's head", Shows(s => new Vector3(0f, 0.46f + 0.025f * MathF.Sin(MathF.Tau * s), 0.02f), _ => new Vector3(0f, -0.1f, 0f)));
        t.Check("with a pair: not two who breathe, who turn to each other once, or who dance a step apart or with steps",
            !Shows(s => Goes(s, 0.012f, 4f)) && !Shows(s => Goes(s, 0.2f, 8f)) && !Shows(s => Goes(s, 0.1f, 1f) - new Vector3(0f, 0f, 0.8f)) && !Shows(s => Goes(s, 0.5f, 2f)));

        // The same a step apart, and set closer by hand; on one spot, and opposite each other, where the second turns on its own.
        var (sways, stands) = (Moved(s => Goes(s, 0.05f, 1f) - new Vector3(0f, 0f, 0.4f)), Moved(_ => new Vector3(0f, 0f, 0.45f), 180f));
        var (across, still) = (Moved(s => Goes(s, 0.05f, 1f)), Moved(_ => default));
        bool Set(LineUpOffset apart, float? opposite = null) => Look(opposite == null ? sways : across, opposite == null ? stands : still, apart: apart, opposite: opposite).Adult;

        // Side to side against each other, which is nothing to and fro until the other one stands beside them.
        var (rocks, holds) = (Moved(s => new Vector3(0.03f * MathF.Sin(MathF.Tau * s), 0f, -0.15f)), Moved(_ => new Vector3(0f, 0f, 0.15f), 180f));
        bool Little(LineUpOffset apart) => !Look(rocks, holds, apart: apart).Adult;
        t.Check("with a pair: and by how the two are set apart: a step from each other they dance, and set closer they do not, whichever way that is done; two who hardly rock may be moved a little",
            !Set(default) && Little(default) && Little(new LineUpOffset(0.1f, 0.1f, 0f, 15f)) && !Little(new LineUpOffset(0.1f, 0.3f, 0f, 15f)) && Set(new LineUpOffset(-0.7f, 0f, 0f, 0f)) && !Set(new LineUpOffset(0.5f, 0f, 0f, 0f)) && Set(new LineUpOffset(-0.4f, 0f, 0f, 90f)) && !Set(default, 0.9f) && Set(new LineUpOffset(-0.6f, 0f, 0f, 180f), 0.9f));
    }

    /// <summary> No number of a movement says how far off a body ends up: many small shifts add up along an arm, and a body that is said to be tiny has them all made larger. </summary>
    private static void StaysWhole(T t)
    {
        var (one, two) = AnimsPairTests.Dances();
        bool Whole(Func<string, Vector3> by, float? height = null, bool second = false, ClipBody? wearer = null)
            => Look(second ? one : AnimsClipFiles.Bent(one, by, height), second ? AnimsClipFiles.Bent(two, by, height) : two, wearer: wearer).Holds;

        var large = AnimsClipFiles.Person(0, 101);
        for (var i = 0; i < large.Rest.Length; i++)
            large.Rest[i] = large.Rest[i] with { Translation = large.Rest[i].Translation * 1.2f };
        t.Check("with a pair: a movement as they are made keeps both whole, on larger bodies too, and one that begins a few steps off or has a back that is shifted as in one of the mods here",
            Look(one, two).Holds && Look(one, two, wearer: large).Holds && Whole(bone => bone == "n_hara" ? new Vector3(3.4f, 0f, 0f) : default) && Whole(bone => bone is "j_sebo_a" or "j_kosi" ? new Vector3(0f, 0.9f, 0f) : default));

        bool Hips(string bone) => bone is "n_hara" or "j_kosi";
        var far = new[]
        {
            Whole(bone => Hips(bone) ? new Vector3(0f, 0f, 3.5f) : default), Whole(bone => Hips(bone) ? new Vector3(0f, 0f, 3.5f) : default, second: true),
            Whole(bone => Hips(bone) ? default : new Vector3(0.3f, 0f, 0f)), Whole(bone => Hips(bone) ? default : new Vector3(0.3f, 0f, 0f), second: true),
            Whole(bone => bone == "j_te_l" ? new Vector3(1.5f, 0f, 0f) : default), Whole(bone => bone == "j_kosi" ? new Vector3(0f, 0f, 2f) : default), Whole(bone => default, height: 0.3f), Whole(bone => default, height: 2.5f), Whole(bone => bone == "n_hara" ? new Vector3(0f, 5.5f, 0f) : default),
        };
        t.Check($"with a pair: one that puts the hips far off, takes an arm apart bone by bone, or says its body is tiny or huge is played on nobody, in either part ({string.Join(" ", far)})", far.All(whole => !whole));
    }

    /// <summary> With ENTWINE_ANIM_JUDGED set to a folder to keep in what was seen of them: what is made of every animation for two in the mods on this computer when all their names, and the bones only such
    /// bodies have, are left out. Reads the mods and writes nothing to them. A minute. </summary>
    private static void OfTheModsHere(T t)
    {
        if (Environment.GetEnvironmentVariable("ENTWINE_ANIM_JUDGED") is not { Length: > 0 } folder || !Directory.Exists(AnimsFind.Mods))
            return;

        using var library = AnimsPlay.Library(folder);
        var (reader, small, large) = (new ClipReader(), new AnimBody(AnimsClipWord.Dressed(801)!, 1f, true), new AnimBody(AnimsClipWord.Dressed(901)!, 1.05f, true));
        var (adults, found, everyday, wrong, apart, clock) = (0, 0, 0, new List<string>(), 0, System.Diagnostics.Stopwatch.StartNew());
        foreach (var tile in library.Tiles.Where(tile => tile.People == 2))
        {
            var files = new[] { new[] { 101, 801 }, [801, 801], [101, 101], [801, 101] }.Select(races => library.FilesFor(tile, races).Files).FirstOrDefault(two => two is [not null, not null]);
            if (files == null || clock.Elapsed.TotalSeconds > 70)
                continue;

            var made = files.Select(path =>
            {
                var file = ClipFile.Read(reader.Load(path!).ToArray());
                var clip = file.Of(file.Pap.Entries.First(entry => entry.Face == 0));
                var body = AnimsClipWord.Dressed(file.Pap.ModelId)!;
                return BoneMotion.Make(clip, ClipTracks.Open(clip, body)!, body, 0.0045f, adult: false, hanging: false);
            }).ToArray();
            if (made is not [{ } one, { } two] || AnimParcel.Make("Long Hug", false, string.Empty, true, null, 0, one, two) is not { } parcel)
                continue;

            var looked = AnimTogether.Look(parcel, small, large, AnimsClipWord.Dressed);
            apart += looked.Holds ? 0 : 1;
            (adults, everyday, found) = (adults + (tile.Adult ? 1 : 0), everyday + (tile.Adult ? 0 : 1), found + (tile.Adult && looked.Adult ? 1 : 0));
            if (!tile.Adult && looked.Adult)
                wrong.Add(tile.Name);
        }

        t.Check($"with a pair, the mods here: by how the two move alone {found} of {adults} for adults are known, and {wrong.Count} of {everyday} everyday ones are taken for one ({string.Join(", ", wrong)}); {apart} would take a body apart",
            adults > 100 && found > 0.7 * adults && wrong.Count == 0 && apart == 0);
    }

    /// <summary> Whoever it is played at stays where the movement has them, and so both screens have the two the same way. </summary>
    private static void FitsBoth(T t)
    {
        var (one, two) = AnimsPairTests.Dances();
        var parcel = AnimParcel.Make("Long Hug", false, "", true, 0.6f, 0, one, two)!;
        var large = AnimsClipFiles.Person(0, 101);
        for (var i = 0; i < large.Rest.Length; i++)
            large.Rest[i] = large.Rest[i] with { Translation = large.Rest[i].Translation * 1.2f };
        var (asks, told) = (new AnimBody(AnimsClipFiles.Person(), 1f, true), new AnimBody(large, 1.05f, true));
        Func<int, ClipBody?> bones = model => AnimsClipFiles.Person(0, model);

        // On the screen of who asks, and on the other one: each has itself first.
        var here = AnimTogether.Fit(parcel, 0, true, asks, told, bones)!;
        var there = AnimTogether.Fit(parcel, 1, false, told, asks, bones)!;
        bool Same(FittedMotion a, FittedMotion b)
            => new[] { 0f, 0.7f, 1.9f, 3.3f }.All(s => Vector3.Distance(a.Put(s, Vector3.UnitY, Quaternion.Identity).At, b.Put(s, Vector3.UnitY, Quaternion.Identity).At) < 1e-5f) && a.Aside == b.Aside && a.Grown == b.Grown;
        t.Check("with a pair: both screens have the two the same way, each with itself first", Same(here[0], there[1]) && Same(here[1], there[0]) && !Same(here[0], here[1]));
        t.Check("with a pair: whoever it is played at stays on their spot, and the other one stands opposite", here[0].Put(0f, Vector3.UnitY, Quaternion.Identity).At.Z == 0f && here[1].Put(0f, Vector3.UnitY, Quaternion.Identity).At.Z > 0.5f);
        var swapped = AnimTogether.Fit(parcel, 1, true, asks, told, bones)!;
        t.Check("with a pair: with the parts swapped the user has the other movement", ReferenceEquals(swapped[0].Motion, parcel.Second) && ReferenceEquals(here[0].Motion, parcel.First));
        t.Check("with a pair: none for a body that takes no part, either of them", AnimTogether.Fit(parcel, 0, true, asks with { TakesPart = false }, told, bones) == null && AnimTogether.Fit(parcel, 0, true, asks, told with { TakesPart = false }, bones) == null
            && AnimTogether.Fit(parcel, 0, true, asks, new AnimBody(AnimsClipFiles.Person(0, 1101), 1f, true), bones) == null);
    }

    private static void TheyMove(T t)
    {
        const float dt = 1f / 60f;
        var here = new AnimSees { Place = new Vector3(1f, 0f, 1f), OtherPlace = new Vector3(3f, 0f, 1f) };
        string After(Func<int, AnimSees> sees)
        {
            var ends = new AnimEnds();
            ends.Choose();
            ends.Begin(sees(0));
            var why = string.Empty;
            for (var k = 1; k < 240 && why.Length == 0; k++)
                why = ends.Why(sees(k), dt, true, false);
            return why;
        }

        var off = new Vector3(0.35f, 0f, 0f);
        t.Check("with a pair: seen to be moved it is over, and not for the little that two screens are off", After(k => here with { OtherPlace = here.OtherPlace + (k > 60 ? off : default) }) == AnimEnds.TheyMoved && After(k => here with { OtherPlace = here.OtherPlace + off * 0.6f * (k % 2) }).Length == 0);
        t.Check("with a pair: not drawn for a moment they are nowhere, and then where they were", After(k => here with { OtherPlace = k is > 60 and < 100 ? new Vector3(float.NaN) : here.OtherPlace }).Length == 0);
        t.Check("with a pair: first seen only after it began counts from there", After(k => here with { OtherPlace = k < 30 ? new Vector3(float.NaN) : here.OtherPlace }).Length == 0);
        t.Check("with a pair: a companion's place says nothing", After(k => here with { OtherPlace = new Vector3(float.NaN) }).Length == 0);
    }

    /// <summary> The pace of both goes before this screen's own, which is still told: at once as what it is going to. </summary>
    private static void Paces(T t)
    {
        const float dt = 1f / 60f;
        var body = AnimsClipFiles.Person();
        var (one, two) = AnimsPairTests.Dances();
        var layer = new AnimLayer { Rest = 0.8f };
        layer.Begin(FittedMotion.For([new AnimRole(one, body, body), new AnimRole(two, body, body)])!, ["Aria", "Mira"], new AnimBody[2], at: 2.5);
        t.Check(FormattableString.Invariant($"with a pair: it begins as far on as the other screen has it ({layer.Clock:F2} s)"), layer.Clock == 2.5 && layer.Plays);
        layer.Pace(true, 0.9f, dt, 0.55f);
        t.Check("with a pair: what is told of the pace is where it goes, not how far it is on the way", layer.Wish == 0.55f && layer.Speed > 0.75f);
        layer.Shared = 1.3f;
        var (most, last) = (0f, layer.Speed);
        for (var k = 0; k < 120; k++)
        {
            layer.Pace(false, 1f, dt);
            layer.Frame([], dt);
            (most, last) = (MathF.Max(most, MathF.Abs(layer.Speed - last)), layer.Speed);
        }

        t.Check(FormattableString.Invariant($"with a pair: it goes over to the pace of both softly ({most:F3} a frame) and stays at it ({layer.Speed:F2}), and the user's own is told again"), MathF.Abs(layer.Speed - 1.3f) < 0.001f && most < 0.08f && layer.Wish == 0.8f);
        layer.Stop();
        layer.Pace(false, 1f, dt);
        t.Check("with a pair: once it is over this screen has its own pace", layer is { Shared: null, Speed: 0.8f });

        t.Check("with a pair: somebody else has to be out of a place first", new AnimLayer().FreeFor(["Aria", "Mira"], "Mira"));
    }

    /// <summary> One of the two is drawn where the other stands and goes back again, and only the drawing moves. </summary>
    private static void DrawnThere(T t)
    {
        const float dt = 1f / 60f;
        using var host = FakeCharacter.WithSockets(new Vector3(2f, 1f, 3f), 30f);
        using var guest = FakeCharacter.WithSockets(new Vector3(4f, 1.2f, 2f), 200f);
        var (one, two) = (Of(host, 0), Of(guest, 1));
        static Member Of(FakeCharacter body, int place) => new(new CharacterSetup { Name = $"{place}" }, $"{place}") { Editor = new PoseEditor(place, (ulong)place + 1) };
        var drawn = new AnimGuest();
        var home = guest.WorldNow("n_root");
        var spot = host.WorldNow("n_root");
        var (most, last, back) = (0f, home, 0f);

        unsafe Vector3 Frame(bool onFeet = true, bool there = true)
        {
            guest.ResetPose();
            host.ResetPose();
            one.Editor!.Begin(host.Skel);
            two.Editor!.Begin(guest.Skel);
            drawn.Place(there ? one : null, two, onFeet, dt);
            drawn.Bake();
            two.Editor.End();
            one.Editor.End();
            var now = guest.WorldNow("n_root");
            (most, last) = (MathF.Max(most, Vector3.Distance(now, last)), now);
            return now;
        }

        t.Check("drawn there: nobody is, before anything plays", Frame() == home && !drawn.Shows);
        drawn.Begin("0", "1", onFeet: true);
        for (var k = 0; k < 30; k++)
            Frame();
        t.Check(FormattableString.Invariant($"drawn there: after half a second on the other's spot ({Vector3.Distance(last, spot) * 1000f:F2} mm off, facing the same way), {most * 1000f:F0} mm in a frame at the most"),
            Vector3.Distance(last, spot) < 1e-3f && Vector3.Distance(guest.WorldNow("iv_omanko"), host.WorldNow("iv_omanko")) < 2e-3f && most < 0.25f && drawn.Name == "1");
        t.Check("drawn there: and stays while the other one is drawn anew", Vector3.Distance(Frame(there: false), spot) < 1e-3f);

        // In high shoes the one is drawn above the ground, and so is the other, but not on their own feet.
        one.Lift = 0.08f;
        for (var k = 0; k < 40; k++)
            Frame();
        var stands = last.Y;
        for (var k = 0; k < 40; k++)
            Frame(onFeet: false);
        t.Check(FormattableString.Invariant($"drawn there: on their own feet they are on the ground ({(stands - spot.Y) * 100f:F1} cm), and held as high as the other one ({(last.Y - spot.Y) * 100f:F1} cm)"), MathF.Abs(stands - spot.Y + 0.08f) < 1e-3f && MathF.Abs(last.Y - spot.Y) < 1e-3f);
        one.Lift = 0f;

        t.Check("drawn there: nobody else meanwhile, or they would snap", !drawn.FreeFor("2") && drawn.FreeFor("1"));
        most = 0f;
        drawn.Stop();
        for (var k = 0; k < 30; k++)
            back = Vector3.Distance(Frame(), home);
        t.Check(FormattableString.Invariant($"drawn there: and goes back softly ({most * 1000f:F0} mm in a frame) to the very place"), back == 0f && most < 0.3f && !drawn.Shows && drawn.Name.Length == 0 && drawn.FreeFor("2"));

        // Stopped half way, and begun again on the way back: from where they are.
        most = 0f;
        drawn.Begin("0", "1", onFeet: true);
        for (var k = 0; k < 12; k++)
            Frame();
        drawn.Stop();
        for (var k = 0; k < 6; k++)
            Frame();
        drawn.Begin("0", "1", onFeet: true);
        for (var k = 0; k < 30; k++)
            Frame();
        t.Check(FormattableString.Invariant($"drawn there: turned round on the way nobody snaps ({most * 1000f:F0} mm in a frame)"), most < 0.25f && Vector3.Distance(last, spot) < 1e-3f);
        drawn.Drop();
        t.Check("drawn there: let go of at once they are where the game has them", Frame() == home);

        // Too far off to be drawn there: they are at home already, and stay there when it ends.
        using var distant = FakeCharacter.WithSockets(new Vector3(10f, 1f, 3f), 200f);
        var three = Of(distant, 2);
        var theirs = distant.WorldNow("n_root");
        unsafe float Off()
        {
            distant.ResetPose();
            host.ResetPose();
            one.Editor!.Begin(host.Skel);
            three.Editor!.Begin(distant.Skel);
            drawn.Place(one, three, true, dt);
            drawn.Bake();
            three.Editor.End();
            one.Editor.End();
            return Vector3.Distance(distant.WorldNow("n_root"), theirs);
        }

        drawn.Begin("0", "2", onFeet: true);
        for (var k = 0; k < 150; k++)
            Off();
        var tooFar = drawn.TooFar;
        drawn.Stop();
        var leap = 0f;
        for (var k = 0; k < 30; k++)
            leap = MathF.Max(leap, Off());
        t.Check(FormattableString.Invariant($"drawn there: too far off it ends without a leap ({leap * 1000f:F0} mm)"), tooFar && leap == 0f && !drawn.Shows);
    }

    /// <summary> A screen that is half a second behind the other one gets there without anybody seeing it. </summary>
    private static void ComesTogether(T t)
    {
        var (one, two) = AnimsPairTests.Dances();
        var body = AnimsClipFiles.Person();
        var play = new AnimPlay();
        play.Start(FittedMotion.For([new AnimRole(one, body, body), new AnimRole(two, body, body)])!, 2.0);
        var beat = new AnimBeat(0, 2.5, 1.2f);
        var (least, most) = (double.MaxValue, 0.0);
        for (var frame = 1; frame <= 300; frame++)
        {
            // As the layer asks it: by where the clock is in the frame that comes (AnimLayer.Soon).
            var (now, before) = (frame * 1000L / 60, play.Clock);
            play.Step(1f / 60f, beat.Speed + beat.Catch(before + beat.Speed / 60.0, now));
            var speed = (play.Clock - before) * 60.0;
            (least, most) = (Math.Min(least, speed), Math.Max(most, speed));
        }

        var off = beat.Where(5_000) - play.Clock;
        t.Check($"with a pair: half a second behind is {off * 1000:F0} ms after five seconds, and it never ran faster than {most:F2} times or slower than {least:F2}", Math.Abs(off) < 0.06 && most < 1.2 + AnimBeat.CatchUp + 1e-3 && least > 1.19);
    }
}
