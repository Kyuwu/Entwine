using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Threading;
using Dalamud.Game.ClientState.Conditions;
using Entwine.Anims;
using Entwine.Companions;
using Entwine.Deform;
using Entwine.Intimate;
using Entwine.Pairing;
using Entwine.Tests;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> An animation with a pair in the whole plugin, with a made-up seam (IAnimPairs) in place of the mailbox: the tab, the toast, both bodies, and every way it ends. </summary>
internal static partial class Shots
{
    /// <summary> "animpair": the checks; with ENTWINE_ALONE=1 only those of what the user plays alone meanwhile. </summary>
    public static int RunAnimPairs(string fontFolder)
    {
        (fonts, animPassed, animFailed) = (fontFolder, 0, 0);
        Theme.Snap(Palette.Entwine);
        Theme.Snap(true);
        var root = Path.Combine(Path.GetTempPath(), $"entwine-animpair-{Environment.ProcessId}");
        try
        {
            MadeUpMods(Path.Combine(root, "mods"));
            if (Environment.GetEnvironmentVariable("ENTWINE_ALONE") == "1")
            {
                PairAlone(root);
                return animFailed;
            }

            if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "whole")
            {
                PairWhole(Path.Combine(root, "whole"));
                Console.WriteLine($"animations with a pair, all that belongs to one: {animPassed} passed, {animFailed} failed");
                return animFailed;
            }

            if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "long")
            {
                PairTooLong(Path.Combine(root, "long"));
                Console.WriteLine($"animations with a pair, too long: {animPassed} passed, {animFailed} failed");
                return animFailed;
            }

            if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "loads")
            {
                PairOffered(root);
                PairLoads(root);
                PairPictures();
                Console.WriteLine($"animations with a pair, who with and the bar: {animPassed} passed, {animFailed} failed");
                return animFailed;
            }

            if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "starts")
            {
                PairStarts(root);
                Console.WriteLine($"animations with a pair, those that begin by themselves: {animPassed} passed, {animFailed} failed");
                return animFailed;
            }

            PairOffered(root);
            PairLoads(root);
            PairAsked(root);
            PairNotNow(root);
            PairEndsAsking(root);
            PairTooLong(Path.Combine(root, "long"));
            PairInTheWay(root);
            PairStandsStill(root);
            PairGoesOn(root);
            PairAsks(root);
            PairJudged(root);
            PairStarts(root);
            PairEnds(root);
            PairAdjusted(root);
            PairSetApart(root);
            PairTwoScreens(root);
            PairWhole(Path.Combine(root, "whole"));
            PairAlone(root);
            PairPictures();
            if (Environment.GetEnvironmentVariable("ENTWINE_MODS") == "1")
                PairRealMods();
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, true);
        }

        Console.WriteLine($"animations with a pair, whole plugin: {animPassed} passed, {animFailed} failed");
        return animFailed > 0 ? 1 : 0;
    }

    private const string MiraIs = "mira", MiraNamed = "Mira Sol";

    /// <summary> The scene of "animplay" with a pair of Aria's in sight: Mira stands a little way off and faces somewhere else, and that never changes unless a check moves her. </summary>
    private sealed class PairScene : IDisposable
    {
        public readonly AnimScene On;
        public readonly MadeUpPairs Pairs;
        public readonly Body Mira;
        public Vector3 MiraAt;

        /// <summary> Where her body is for the moment it is drawn anew, though she herself stands where she stood. </summary>
        public Vector3? MiraDrawn;
        public float MiraYaw = 250f;
        public Action? Each;

        public AnimService Service => On.Service;
        public Body Aria => On.Aria;
        public AnimLayer Layer => On.Layer;
        public ToastWindow Toasts => On.Game.Plugin.Toasts;

        /// <param name="told"> The user is the second of the two bodies, a woman's, and the pair the first. </param>
        public PairScene(string root, bool adult = true, bool told = false)
        {
            On = new AnimScene(root, adult);
            Pairs = new MadeUpPairs(() => On.Service.Time());
            Service.Pairs = Pairs;
            MiraAt = On.At + new Vector3(1.6f, 0.1f, 1.1f);
            if (told)
                (On.At, On.Yaw, MiraAt, MiraYaw) = (MiraAt, MiraYaw, On.At, On.Yaw);
            Mira = On.Game.Add(MiraNamed, AnimFake(AnimBones(told ? 101 : 801, told), MiraAt, MiraYaw), Entwine.Pairs.SetupSource.Pair);
            if (told)
                Wears(Aria, AnimBones(801, false), 801, On.At, On.Yaw);
            On.Game.Seat(Mira, 7, 1007);
            (Mira.Member.Runtime.Race, Mira.Member.Address) = (told ? 101 : 801, 0x17000);
            Mira.Member.Runtime.Setup.Hugs = false;
            Pairs.Seen.Add(new AnimPal(MiraIs, MiraNamed, 7, 1007));
            On.Each = Before;
            On.Run(0.2f);
        }

        private void Before()
        {
            Pairs.Step();
            Each?.Invoke();
            Mira.Character.Place(MiraDrawn ?? MiraAt, MiraYaw, 1f);
        }

        /// <summary> Another body from now on, as after a redraw. </summary>
        public static void Wears(Body body, ClipBody bones, int race, Vector3 at, float yaw, float size = 1f)
        {
            body.Character.Dispose();
            typeof(Body).GetField(nameof(Body.Character))!.SetValue(body, AnimFake(bones, at, yaw, size));
            body.Member.Runtime.Race = race;
        }

        public AnimPerson Person => Service.People.First(p => p.Pair == MiraIs);
        public AnimTile Tile(string name) => Service.Tiles.First(t => t.Name == name);

        /// <summary> Mira picked, and a tile clicked; true once she was asked. </summary>
        public bool Ask(string name)
        {
            var sent = Pairs.Sent.Count;
            if (Service.With.Pair != MiraIs)
                Service.Pick(Person);
            Service.Play(Tile(name));
            return On.Until(() => Pairs.Sent.Count > sent, 900) >= 0;
        }

        /// <summary> She says yes, and the two play it. </summary>
        public bool Plays(string name)
        {
            if (!Ask(name))
                return false;
            Pairs.SaysYes();
            return Begins();
        }

        public bool Begins() => On.Until(() => Playing && Layer.Playing(MiraNamed) != null, 900) >= 0;
        public bool Playing => Layer.Plays && Service.State == AnimState.Playing && Pairs.Said > 0;

        /// <summary> She asks for something, and the toast is there. </summary>
        public bool Asked(AnimParcel parcel)
        {
            Pairs.Asks(MiraIs, parcel);
            return On.Until(() => Toast != null, 200) >= 0;
        }

        public Toast? Toast => Toasts.All.LastOrDefault(t => t is { Leaving: false, Kind: ToastKind.Request });

        /// <summary> A button of the toast, as a click on it does it. </summary>
        public void Press(string label)
        {
            var toast = Toast!;
            (toast.Answered, toast.Leaving) = (true, true);
            toast.Actions.First(a => a.Label == label).OnClick();
        }

        public void Run(float seconds) => On.Run(seconds);

        /// <summary> Somebody's hips against a spot, in its own frame. </summary>
        public Vector3 Off(Body body, Vector3 at, float yaw) => Vector3.Transform(On.Hips(body) - at, Quaternion.CreateFromAxisAngle(Vector3.UnitY, -yaw * MathF.PI / 180f));

        /// <summary> The two are as the game has them, bone by bone, where the game has them. </summary>
        public bool Home => Aria.Character.PoseIsUntouched(out _) && Mira.Character.PoseIsUntouched(out _) && !Layer.Shows;

        public string Log => On.Log.Count > 0 ? On.Log[^1] : string.Empty;

        /// <summary> The furthest any of what is watched goes in a frame while something is done. </summary>
        public float Snaps(Action does)
        {
            var (most, last) = (0f, Array.Empty<Vector3>());
            var each = Each;
            Each = () =>
            {
                each?.Invoke();
                var now = On.Goes(Aria, Mira);
                for (var i = 0; i < last.Length; i++)
                    most = MathF.Max(most, Vector3.Distance(now[i], last[i]));
                last = now;
            };
            does();
            Each = each;
            return most;
        }

        public void Dispose() => On.Dispose();
    }

    /// <summary> An animation as another computer would send it. </summary>
    internal static AnimParcel PairParcel(string title, bool adult = false, string opening = "", int askerPlays = 0, bool adultBones = false)
    {
        var body = adultBones ? AnimBones(101, true) : AnimsClipFiles.Person(0, 101);
        BoneMotion Made(Vector3 at, float turn)
        {
            var file = ClipFile.Read(AnimPap(at, turn, 2f, 0.03f, body));
            var clip = file.Of(file.Pap.Entries[0]);
            return BoneMotion.Make(clip, ClipTracks.Open(clip, body)!, body, adult: adultBones, hanging: false)!;
        }

        return AnimParcel.Make(title, adult, opening, true, null, askerPlays, Made(new Vector3(0f, 0f, -0.15f), 0f), Made(new Vector3(0f, 0f, 0.15f), 180f))!;
    }

    // ---- who is offered ----

    private static void PairOffered(string root)
    {
        using var scene = new PairScene(root);
        AnimCheck($"a pair in sight is among the people, after who is out and before who is at home ({string.Join(", ", scene.Service.People.Select(p => $"{p.Name} {p.Joins}"))})",
            scene.Service.People.SequenceEqual([new AnimPerson("Lina Faye", AnimJoins.AtOnce), new AnimPerson(MiraNamed, AnimJoins.SaysYes, MiraIs), new AnimPerson("Tali Moon", AnimJoins.Summoned), AnimPerson.Nobody]));

        // Who is with the user goes before a companion, but not somebody on the other side of the room, nor one who cannot be asked.
        var beside = scene.Service.With;
        scene.MiraAt = scene.On.At + new Vector3(4f, 0f, 0f);
        scene.Run(1f);
        var stepsBack = scene.Service.With;
        scene.MiraAt = scene.On.At + new Vector3(6f, 0f, 0f);
        scene.Run(1f);
        var gone = scene.Service.With;
        scene.MiraAt = scene.On.At + new Vector3(4f, 0f, 0f);
        scene.Run(1f);
        var far = scene.Service.With;
        AnimCheck($"who stands beside the user is who it is played with, and stays it for a step back ({beside.Name}, {stepsBack.Name}), then it is the companion ({gone.Name}), also with her 4 m off ({far.Name})",
            beside.Pair == MiraIs && stepsBack.Pair == MiraIs && gone.Name == "Lina Faye" && far.Name == "Lina Faye");

        // A pick from before she came gives way to her, one with her there stays, also while she is off for a moment.
        var near = scene.On.At + new Vector3(1.6f, 0.1f, 1.1f);
        scene.Service.Pick(scene.Service.People.First(p => p.Name == "Tali Moon"));
        scene.Run(1f);
        var alone = scene.Service.With.Name;
        scene.MiraAt = near;
        scene.Run(1f);
        var came = scene.Service.With.Pair;
        scene.Service.Pick(scene.Service.People.First(p => p.Name == "Lina Faye"));
        scene.Run(1f);
        var chosen = scene.Service.With.Name;
        scene.MiraAt = scene.On.At + new Vector3(4f, 0f, 0f);
        scene.Run(1f);
        scene.MiraAt = near;
        scene.Run(1f);
        AnimCheck($"a companion picked alone ({alone}) gives way to her as she comes, and one picked beside her stays ({chosen}, {scene.Service.With.Name})", alone == "Tali Moon" && came == MiraIs && chosen == "Lina Faye" && scene.Service.With.Name == "Lina Faye");

        // In intimate mode with her, whatever was picked.
        void With(object? partner)
        {
            var state = scene.On.Game.Plugin.Intimate.State.Watch;
            state.GetType().GetProperty("Partner")!.SetValue(state, partner);
            state.GetType().GetProperty("Active")!.SetValue(state, partner != null);
        }

        With(scene.Mira.Member.Runtime);
        typeof(AnimService).GetMethod("See", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(scene.Service, null);
        AnimCheck($"in intimate mode it is the one the user is in it with ({scene.Service.With.Name})", scene.Service.With.Pair == MiraIs);
        scene.Service.Pick(scene.Service.People.First(p => p.Name == "Tali Moon"));
        AnimCheck($"and whoever the user picks meanwhile is picked ({scene.Service.With.Name})", scene.Service.With.Name == "Tali Moon");
        With(scene.On.Lina.Member.Runtime);
        typeof(AnimService).GetMethod("See", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(scene.Service, null);
        AnimCheck($"and with a companion it is that companion, though she stands there ({scene.Service.With.Name})", scene.Service.With.Name == "Lina Faye");
        With(null);

        // One whose Entwine cannot is never chosen by itself. With no companion at all it is the user themself then.
        scene.MiraAt = scene.On.At + new Vector3(6f, 0f, 0f);
        scene.Run(1f);
        scene.Pairs.Not[MiraIs] = AnimSession.Older;
        scene.MiraAt = near;
        scene.On.Leaves(scene.On.Lina);
        scene.On.Game.Config.Companions = [];
        scene.Run(0.1f);
        AnimCheck($"nobody else there, and she cannot be asked: it is the user alone (\"{scene.Service.With.Name}\")", scene.Service.With == AnimPerson.Nobody && scene.Service.People.Any(p => p.Pair == MiraIs));

        scene.Pairs.Not.Clear();
        scene.Service.Pick(scene.Person);
        scene.Pairs.Seen[0] = scene.Pairs.Seen[0] with { ObjectIndex = 9, GameObjectId = 1009 };
        scene.Run(0.1f);
        var why = scene.Service.WhyNot(scene.Tile(AnimHug));
        AnimCheck($"somebody else who only has her name is not taken for her (\"{why}\")", why == "They are not on your Overview.");
        scene.Pairs.Seen[0] = scene.Pairs.Seen[0] with { ObjectIndex = 7, GameObjectId = 1007 };
        scene.Mira.Member.Runtime.NoAdult = true;
        scene.Run(0.1f);
        AnimCheck("a pair whose body takes no part is not offered", scene.Service.People.All(p => p.Pair != MiraIs) && scene.Service.With.Pair.Length == 0);
    }

    // ---- the user asks, and the two play ----

    private static void PairAsked(string root)
    {
        using var scene = new PairScene(root);
        var pairs = scene.Pairs;
        scene.Service.Pick(scene.Person);
        scene.On.Hand.Frames(2);
        scene.On.Hand.Click(scene.On.Hand.On(AnimHug));
        var asked = scene.On.Until(() => pairs.Sent.Count == 1, 900) >= 0;
        scene.Run(1f);
        AnimCheck($"one click asks her, and says so (\"{scene.Service.Words}\")", asked && scene.Service is { State: AnimState.Waiting, Now.Name: AnimHug } && scene.Service.Words == "Waiting for Mira");
        AnimCheck("nothing is laid on anybody before she said yes", scene.Home);
        var parcel = pairs.Sent[0];
        AnimCheck($"only the title goes with the two movements (\"{parcel.Title}\", {parcel.Bytes.Length} bytes in {parcel.Boxes})", parcel is { Title: AnimHug, Adult: false, Opening: "", Boxes: 1 } && parcel.First.Count > 0 && parcel.Second.Count > 0
            && !System.Text.Encoding.UTF8.GetString(parcel.Bytes).Contains("Somebody", StringComparison.Ordinal) && !System.Text.Encoding.UTF8.GetString(parcel.Bytes).Contains("Gsit", StringComparison.Ordinal));

        var (user, hers) = (scene.On.At, scene.MiraAt);
        var early = true;
        var most = scene.Snaps(() =>
        {
            pairs.SaysYes(where: -0.6);
            for (var i = 0; i < 30; i++)
            {
                scene.On.Frame();
                early &= scene.Home;
                // Time for the worker to have it ready, so that it is the clock they wait for.
                if (i == 5)
                    Thread.Sleep(150);
            }

            scene.Begins();
            scene.Run(1.5f);
        });
        AnimCheck($"her yes says when: until then nobody moves, and then both do (\"{scene.Service.Words}\")", early && scene.Playing && scene.Service.Words == $"{AnimHug} with {MiraNamed}");
        var (a, b) = (scene.On.OffSpot(scene.Aria), scene.On.OffSpot(scene.Mira));
        AnimCheck(FormattableString.Invariant($"both play it on the user's spot (hips at {a.Z:F3} and {b.Z:F3} m, {a.X * 1000f:F1} and {b.X * 1000f:F1} mm aside, she faces {scene.On.Faces(scene.Mira):F0} degrees)"),
            MathF.Abs(a.Z + 0.15f) < 0.04f && MathF.Abs(b.Z - 0.15f) < 0.04f && MathF.Abs(a.X) < 0.01f && MathF.Abs(b.X) < 0.01f);
        AnimCheck(FormattableString.Invariant($"she is only drawn there: where the game has her is as it was, {scene.Layer.Guest.Away:F2} m away, and so is the user's place, where nobody is drawn elsewhere"),
            GamePlace(scene.Mira) == hers && GamePlace(scene.Aria) == user && scene.Aria.Editor.DrawnAtCount == 0 && scene.Layer.Guest.Away > 1.5f && scene.On.Game.Companions.WithYouNow.Length == 0);
        AnimCheck(FormattableString.Invariant($"nobody snaps on the way ({most * 1000f:F0} mm in a frame at the most)"), most < 0.2f);
        AnimCheck(FormattableString.Invariant($"it is as far on as her screen has it ({(pairs.Beat.Where(scene.Service.Time()) - scene.Layer.Clock) * 1000.0:F0} ms off)"), Math.Abs(pairs.Beat.Where(scene.Service.Time()) - scene.Layer.Clock) < 0.05);
        scene.On.Hand.Frames(2);
        AnimCheck("and it is the last played now", scene.Service.Lately.Count > 0 && scene.Service.Lately[0].Name == AnimHug && scene.On.Game.Config.AnimWith != MiraNamed);

        (scene.On.Game.LayBytes, scene.On.Game.LayMs) = (0, 0);
        scene.Run(5f);
        AnimCheck(FormattableString.Invariant($"in the render hook nothing new is made ({scene.On.Game.LayBytes} bytes in 300 frames)"), scene.On.Game.LayBytes == 0);

        scene.On.Hand.Frames(2);
        most = scene.Snaps(() =>
        {
            scene.On.Hand.Click(scene.On.Hand.Seen.End);
            scene.Run(3f);
        });
        AnimCheck(FormattableString.Invariant($"Stop: she is told, both are as the game has them again, and nobody snaps ({most * 1000f:F0} mm in a frame)"), pairs.Did[^1] == "stop" && scene.Service is { State: AnimState.Nothing, Words: "" } && scene.Home && most < 0.25f);

        // How it is asked for adults, and who gives what goes with it.
        AnimCheck("one for adults is asked for as that, with the opening it is made for and who goes in", scene.Ask(AnimJoined) && pairs.Sent[^1] is { Adult: true, Opening: PartTemplates.Vagina, FirstGives: true, AskerPlays: 0 });
        pairs.SaysYes();
        scene.Begins();
        scene.Run(0.5f);
        var (mine, theirs) = (scene.Aria.Member.Runtime, scene.Mira.Member.Runtime);
        AnimCheck($"while it plays whoever goes in is told which opening (\"{mine.AskAt}\")", ReferenceEquals(mine.AskIn, theirs) && mine.AskAt == PartTemplates.Vagina && mine is { Laid: true, Everyday: false });

        // Intimate mode begins between the two as with a companion, and its pace is the pace of both screens.
        var intimate = scene.On.Game.Plugin.Intimate;
        intimate.Pace = new NotedPace();
        var began = scene.On.Until(() => intimate.State.Active, 400);
        intimate.Draw();
        scene.Run(1f);
        var (usual, changes, wish) = (pairs.Beat.Speed, 0, pairs.Wish);
        scene.Each = () => (changes, wish) = (changes + (pairs.Wish != wish ? 1 : 0), pairs.Wish);
        intimate.View.Slower?.Invoke();
        intimate.View.Slower?.Invoke();
        scene.Run(2f);
        var clock = scene.Layer.Clock;
        scene.Run(1f);
        clock = scene.Layer.Clock - clock;
        AnimCheck(FormattableString.Invariant($"intimate mode begins after {began} frames; Slower twice is said to her as the pace it goes to, in {changes} step(s) ({usual:F2} to {pairs.Beat.Speed:F2}), and it runs at that (x{clock:F2})"),
            began >= 0 && usual == 1f && MathF.Abs(pairs.Beat.Speed - IntimatePace.Speeds[1]) < 0.001f && changes is 1 or 2 && Math.Abs(clock - IntimatePace.Speeds[1]) < 0.02);
    }

    private static unsafe Vector3 GamePlace(Body body) => body.Character.Skel->Transform.Position;

    // ---- when she cannot be asked ----

    private static void PairNotNow(string root)
    {
        using var scene = new PairScene(root);
        scene.Service.Pick(scene.Person);
        var home = scene.MiraAt;
        string Why(Action change, Action back)
        {
            change();
            scene.Run(0.2f);
            var (why, with) = (scene.Service.WhyNot(scene.Tile(AnimHug)), scene.Service.WhyNotWith(scene.Person));
            scene.Service.Play(scene.Tile(AnimHug));
            why += scene.Service.State == AnimState.Nothing && scene.Pairs.Sent.Count == 0 ? string.Empty : " but it is asked";
            back();
            scene.Run(0.2f);
            return why.Length > 0 && (with == why || with.Length == 0) ? why : $"{why} / {with}";
        }

        var said = new[]
        {
            Why(() => scene.Pairs.Not[MiraIs] = "Needs a newer Entwine.", scene.Pairs.Not.Clear), Why(() => scene.MiraAt += new Vector3(6f, 0f, 0f), () => scene.MiraAt = home),
            Why(() => scene.Mira.Member.Present = false, () => scene.Mira.Member.Present = true), Why(() => scene.On.Game.Conditions.Add(ConditionFlag.InCombat), scene.On.Game.Conditions.Clear),
            Why(() => scene.On.Game.Plugin.Tools.HoldAnimation([new HeldActor(7, 0x17000)], true), () => scene.On.Game.Plugin.Tools.HoldAnimation([], false)),
        };
        AnimCheck($"when she cannot be asked the tiles say why, and a click does nothing ({string.Join(" ", said)})",
            said.SequenceEqual(["Needs a newer Entwine.", "Too far away. Stand closer.", "Not while they are not drawn.", "Not in a fight.", AnimHold.Words]) && scene.Service.WhyNot(scene.Tile(AnimHug)).Length == 0 && scene.Service.WhyNotWith(scene.Person).Length == 0);

        // One whose name says nothing is for adults to her Entwine, which has only the name: that is said before the click.
        var odd = scene.Tile(AnimHug) with { Anim = scene.Tile(AnimHug).Anim with { Title = "Glomp" } };
        var note = scene.Service.Note(odd);
        scene.Service.Pick(scene.Service.People[0]);
        var alone = scene.Service.Note(odd);
        scene.Service.Pick(scene.Person);
        AnimCheck($"the user reads beforehand what she will be asked for as 18+ (\"{note}\")", note == "Mira is asked for it as 18+." && alone.Length == 0 && scene.Service.Note(scene.Tile(AnimHug)).Length == 0 && scene.Service.Note(scene.Tile(AnimJoined)).Length == 0);

        // The list says it of her too, and it is no way round it that she can still be picked.
        scene.Pairs.Not[MiraIs] = "Needs a newer Entwine.";
        AnimCheck("the companions are not kept from anything by it", scene.Service.WhyNotWith(scene.Service.People[0]).Length == 0);
    }

    // ---- what becomes of a question ----

    private static void PairEndsAsking(string root)
    {
        foreach (var (why, says) in new[] { (AnimEnding.SaidNo, "Mira said no."), (AnimEnding.RanOut, "Mira did not answer."), (AnimEnding.Cannot, "Mira cannot play that right now."), (AnimEnding.Silent, "No answer from Mira."),
            (AnimEnding.Later, "Mira was asked just now. Try again in a while."), (AnimEnding.NotSent, "No answer from the Entwine server. Try again soon.") })
        {
            using var scene = new PairScene(root);
            var asked = scene.Ask(AnimHug);
            scene.Pairs.Ends(why, MiraIs);
            scene.Run(0.1f);
            var words = scene.Service.Words;
            var tile = scene.Service.Now?.Name;
            scene.Run(1f);
            var home = scene.Home && scene.Service.State == AnimState.Nothing;
            scene.Run(9f);
            AnimCheck($"no yes ({why}): the tile says so for a moment (\"{words}\")", asked && home && words == says && tile == AnimHug && scene.Service is { Now: null, Words: "" });
        }

        using (var scene = new PairScene(root))
        {
            scene.Ask(AnimHug);
            scene.On.Hand.Frames(2);
            scene.On.Hand.Click(scene.On.Hand.Seen.End);
            AnimCheck("Cancel takes the question back", scene.Pairs.Did[^1] == "take back" && scene.Service is { State: AnimState.Nothing, Now: null, Words: "" });
            scene.Ask(AnimHug);
            scene.On.Game.Conditions.Add(ConditionFlag.InCombat);
            scene.Run(0.2f);
            AnimCheck($"so does a fight before she answered, and the tile says why (\"{scene.Service.Words}\")", scene.Pairs.Did[^1] == "take back" && scene.Service is { State: AnimState.Nothing, Words: "Not in a fight.", Now.Name: AnimHug });
            scene.On.Game.Conditions.Clear();
            scene.Run(0.2f);
            scene.Ask(AnimHug);
            scene.Service.Pick(scene.Service.People[0]);
            var back = scene.Pairs.Did[^1] == "take back" && scene.Service.State == AnimState.Nothing;
            var plays = scene.On.Click(AnimHug);
            scene.Run(0.5f);
            AnimCheck($"and somebody else picked, who then plays it (\"{scene.Service.Words}\")", back && plays && scene.Layer.Playing("Lina Faye") != null);
        }

        // She has a question already, and the one that is to take its place is not on its way yet: with that one gone nothing is asked of her any more.
        foreach (var (what, ends) in new (string, Action<PairScene>)[]
                 {
                     ("Cancel", scene => scene.Service.Stop()), ("a fight", scene => scene.On.Game.Conditions.Add(ConditionFlag.InCombat)), ("somebody else picked", scene => scene.Service.Pick(scene.Service.People[0])),
                 })
        {
            using var scene = new PairScene(root);
            var asked = scene.Ask(AnimHug);
            scene.Service.Play(scene.Tile(AnimBench));
            var next = scene.Service is { State: AnimState.Waiting, Now.Name: AnimBench } && scene.Pairs is { Asking: true, Sent.Count: 1 };
            ends(scene);
            scene.On.Frame();
            var gone = !scene.Pairs.Asking && scene.Service.State == AnimState.Nothing;
            scene.Run(1f);
            AnimCheck($"another tile, and {what} before she was asked for that one: the first question is gone too ({string.Join(", ", scene.Pairs.Did)})", asked && next && gone && scene.Pairs.Did.SequenceEqual(["ask", "take back"]));
        }
    }

    /// <summary> One that does not go into the boxes however coarse, and one that is being packed while another is clicked. </summary>
    private static void PairTooLong(string root)
    {
        MadeUpMods(Path.Combine(root, "mods"));
        var random = new Random(3);
        byte[] Wild()
        {
            var body = AnimsClipFiles.Person(0, 101);
            var hips = body.IndexOf("n_hara");
            return AnimsClipFiles.Pap(AnimsClipFiles.Havok(5, AnimsClipFiles.Interleaved(Enumerable.Range(0, body.Names.Length).ToArray(), 40f, (bone, _) => bone == hips ? AnimsClipFiles.At(Vector3.UnitY, Quaternion.Identity)
                : body.Rest[bone] with { Rotation = Quaternion.CreateFromYawPitchRoll(random.NextSingle(), random.NextSingle(), random.NextSingle()) })).Write(), 101, 0, ("cbem_x_2lp", 0, 0));
        }

        MadeUpMod(Path.Combine(root, "mods"), "Wild Cuddle", "Gsit 1 2", ("j_pose01", Wild()), ("j_pose02", Wild()));
        using var scene = new PairScene(root);
        scene.Service.Pick(scene.Person);
        scene.Service.Play(scene.Tile("Wild Cuddle"));
        var over = scene.On.Until(() => scene.Service.State == AnimState.Nothing, 20000) >= 0;
        AnimCheck($"one that is too long to send says so, and nobody is asked (\"{scene.Service.Words}\")", over && scene.Service.Words == AnimTogether.TooLong && scene.Pairs.Sent.Count == 0);
        scene.Run(9f);
        AnimCheck("and so does its tile from then on", scene.Service.WhyNot(scene.Tile("Wild Cuddle")) == AnimTogether.TooLong && scene.Service.WhyNot(scene.Tile(AnimHug)).Length == 0);

        var packs = typeof(AnimService).GetField("packs", BindingFlags.NonPublic | BindingFlags.Instance)!;
        CancellationToken? Packs() => ((CancellationTokenSource?)packs.GetValue(scene.Service))?.Token;
        scene.Service.Play(scene.Tile(AnimBench));
        scene.On.Until(() => Packs() != null, 300);
        var first = Packs();
        scene.Service.Play(scene.Tile(AnimHug));
        scene.Run(0.1f);
        var called = first?.IsCancellationRequested == true;
        scene.On.Until(() => Packs() != null, 300);
        var second = Packs();
        scene.Service.Stop();
        scene.Run(0.1f);
        AnimCheck("another click, and Cancel, call off what is being packed", called && second is { IsCancellationRequested: true } && Packs() == null);
    }

    // ---- a hop, a step, a spell ----

    /// <summary> What is over in a moment neither takes a question back nor uses one up. </summary>
    private static void PairInTheWay(string root)
    {
        using (var scene = new PairScene(root))
        {
            var asked = scene.Ask(AnimHug);
            scene.On.Game.Conditions.Add(ConditionFlag.Jumping);
            scene.Run(0.6f);
            var (waits, did) = (scene.Service.Words, scene.Pairs.Did[^1]);
            scene.Pairs.SaysYes(where: -0.2);
            scene.Run(1f);
            var (held, laid) = (scene.Service.Words, !scene.Home);
            scene.On.Game.Conditions.Clear();
            var began = scene.Begins();
            AnimCheck($"a hop while she thinks about it leaves the question (\"{waits}\"), and one as she says yes is waited for (\"{held}\")", asked && did == "ask" && waits == "Waiting for Mira" && held == "Stand still" && !laid && began);
        }

        using (var scene = new PairScene(root, told: true))
        {
            var up = scene.Asked(PairParcel("Soft Hug"));
            scene.Run(2f);
            var since = scene.Toast!.CreatedAt;
            scene.On.Game.Conditions.Add(ConditionFlag.Jumping);
            scene.Press("Accept");
            scene.Run(0.2f);
            var (again, one) = (scene.Toast, scene.Toasts.All.Count(t => t.Kind == ToastKind.Request) == 1);
            scene.On.Game.Conditions.Clear();
            AnimCheck($"Accept in the air: the question stays, and says what is in the way (\"{again?.Message}\"), for as long as it had left", up && one && again?.Message == "Not while you jump. Mira Sol wants to play Soft Hug with you." && again.CreatedAt == since && again.Duration == AnimSession.AskedFor
                && !scene.Pairs.Did.Any(d => d.StartsWith("answer", StringComparison.Ordinal)));
            scene.MiraAt += new Vector3(8f, 0f, 0f);
            scene.Run(0.2f);
            scene.Press("Accept");
            var far = scene.Toast?.Message;
            scene.MiraAt -= new Vector3(8f, 0f, 0f);
            scene.Run(0.5f);
            scene.Press("Accept");
            AnimCheck($"nor is it lost a few steps off (\"{far}\"): the next press plays it", far == "Too far away. Stand closer. Mira Sol wants to play Soft Hug with you." && scene.Pairs.Did[^1] == "answer yes" && scene.Begins());
        }

        using (var scene = new PairScene(root))
        {
            scene.Ask(AnimHug);
            scene.MiraAt = scene.On.At + new Vector3(7f, 0f, 0f);
            scene.Run(1f);
            scene.Pairs.SaysYes(where: 0.0);
            var words = scene.On.Until(() => scene.Service.State == AnimState.Nothing) >= 0 ? scene.Service.Words : string.Empty;
            AnimCheck($"her yes comes when she is too far off: over before it began (\"{words}\"), and nothing of its pace is left for the next one", words == "Too far away. Stand closer." && scene.Layer.Shared == null && !scene.Layer.Plays);
        }

        using (var scene = new PairScene(root, told: true))
        {
            scene.On.Game.Conditions.Add(ConditionFlag.Jumping);
            AnimCheck("and she may ask while the user hops", scene.Asked(PairParcel("Soft Hug")));
        }
    }

    /// <summary> It begins once both stand, as with a companion: else whoever still walks would end it for both in the frame it begins. </summary>
    private static void PairStandsStill(string root)
    {
        foreach (var (who, words, sorry) in new[] { ("the user", "Stand still", "You did not stand still."), ("she", "Waiting for Mira", "Mira did not stand still.") })
        {
            void Walks(PairScene scene)
            {
                var step = new Vector3(2.4f * AnimScene.Dt, 0f, 0f);
                scene.On.At += who == "she" ? default : step;
                scene.MiraAt -= who == "she" ? step : default;
            }

            using var scene = new PairScene(root);
            scene.Ask(AnimHug);
            var left = 96;
            scene.Each = () =>
            {
                if (left-- > 0)
                    Walks(scene);
            };
            scene.Pairs.SaysYes(where: -0.3);
            scene.Run(1f);
            var (said, home, state) = (scene.Service.Words, scene.Home, scene.Service.State);
            var began = scene.Begins();
            scene.Run(1f);
            AnimCheck($"{who} still walk{(who == "she" ? "s" : "s up")} when it should begin: it waits (\"{said}\") and begins then, where he stands by now",
                home && said == words && state == AnimState.Waiting && began && scene.Playing && scene.Pairs.Did.All(d => d == "ask") && MathF.Abs(MathF.Abs(scene.On.OffSpot(scene.Aria).Z) - 0.15f) < 0.05f && scene.Service.Words == $"{AnimHug} with {MiraNamed}");

            // Round and round, for as long as that.
            using var circle = new PairScene(root);
            circle.Ask(AnimHug);
            var (time, at, hers) = (0f, circle.On.At, circle.MiraAt);
            circle.Each = () =>
            {
                time += AnimScene.Dt;
                var round = new Vector3(MathF.Cos(time * 3f) - 1f, 0f, MathF.Sin(time * 3f)) * 0.8f;
                (circle.On.At, circle.MiraAt) = who == "she" ? (at, hers + round) : (at + round, hers);
            };
            circle.Pairs.SaysYes(where: -0.3);
            circle.Run(8f);
            AnimCheck($"{who} never stand{(who == "she" ? "s" : "s still")}: after a while it is off, and says why (\"{circle.Service.Words}\")", circle.Service.State == AnimState.Nothing && circle.Service.Words == sorry && !circle.Layer.Shows && circle.Pairs.Did[^1] == "stop");
        }
    }

    // ---- while the two play ----

    private static void PairGoesOn(string root)
    {
        using var scene = new PairScene(root);
        var pairs = scene.Pairs;
        scene.Plays(AnimHug);
        scene.Run(1f);

        // Swapped here: both screens are told, and this one keeps it for the animation.
        var clock = scene.Layer.Clock;
        scene.On.Hand.Frames(40);
        scene.On.Hand.Click(scene.On.Hand.Swap(AnimHug));
        var said = pairs.Did.Count(d => d == "swap");
        scene.On.Until(() => scene.On.OffSpot(scene.Aria).Z > 0.1f, 400);
        scene.Run(1f);
        AnimCheck(FormattableString.Invariant($"the swap sign: both screens are told, the two change parts (hips at {scene.On.OffSpot(scene.Aria).Z:F3} and {scene.On.OffSpot(scene.Mira).Z:F3} m) and the clock goes on"),
            said == 1 && MathF.Abs(scene.On.OffSpot(scene.Aria).Z - 0.15f) < 0.04f && MathF.Abs(scene.On.OffSpot(scene.Mira).Z + 0.15f) < 0.04f && scene.Layer.Clock > clock + 1.0 && scene.On.Game.Config.AnimParts is { Count: 1 });
        pairs.Swaps();
        scene.On.Until(() => scene.On.OffSpot(scene.Aria).Z < -0.1f, 400);
        scene.Run(1f);
        AnimCheck(FormattableString.Invariant($"swapped by her: the same here (hips at {scene.On.OffSpot(scene.Aria).Z:F3} m), and what is kept here stays the user's own"), MathF.Abs(scene.On.OffSpot(scene.Aria).Z + 0.15f) < 0.04f && scene.Service.Mine(scene.Service.Now!) == 0 && scene.On.Game.Config.AnimParts!.Values.Single() == 1);

        // The pace, by whoever changed it last.
        scene.On.Game.Config.SetupFor("Aria Vale").AnimSpeed = 0.5f;
        scene.Run(1.5f);
        double Rate()
        {
            var from = scene.Layer.Clock;
            scene.Run(1f);
            return scene.Layer.Clock - from;
        }

        var slow = Rate();
        AnimCheck(FormattableString.Invariant($"the user's own speed is the pace of both: it is said ({pairs.Beat.Speed:F2}) and runs here (x{slow:F2})"), Math.Abs(pairs.Beat.Speed - 0.5f) < 0.02f && Math.Abs(slow - 0.5) < 0.02);
        pairs.Leads(scene.Layer.Clock + 0.4, 1.3f);
        var (fastest, before) = (0.0, scene.Layer.Clock);
        for (var i = 0; i < 600; i++)
        {
            scene.On.Frame();
            fastest = Math.Max(fastest, (scene.Layer.Clock - before) * 60.0);
            before = scene.Layer.Clock;
        }

        var off = pairs.Beat.Where(scene.Service.Time()) - scene.Layer.Clock;
        AnimCheck(FormattableString.Invariant($"hers after that is the pace here too (x{Rate():F2}); the 0.4 s she was ahead are taken up softly, {off * 1000.0:F0} ms after ten seconds, never faster than x{fastest:F2}"), Math.Abs(Rate() - 1.3) < 0.03 && Math.Abs(off) < 0.05 && fastest < 1.3 + AnimBeat.CatchUp + 0.02);

        // Group pose holds the user's copy still: this screen says nothing of where it is meanwhile.
        scene.On.Game.GPosing = true;
        scene.Aria.Member.GameTime = 0f;
        scene.Run(0.2f);
        var (count, still) = (pairs.Said, scene.Layer.Clock);
        scene.Run(1f);
        AnimCheck("held still in group pose it stands still here, and nothing is said of it", pairs.Said == count && scene.Layer.Clock == still && scene.Service.State == AnimState.Playing);
        (scene.On.Game.GPosing, scene.Aria.Member.GameTime) = (false, 1f);
        scene.Run(3f);

        // Another one: what plays goes on until both begin the next.
        var asked = scene.Ask(AnimBench);
        scene.Run(0.5f);
        var goesOn = scene.Layer.Plays && scene.Service.State == AnimState.Waiting && MathF.Abs(MathF.Abs(scene.On.OffSpot(scene.Aria).Z) - 0.15f) < 0.05f;
        var leaves = 0f;
        var most = scene.Snaps(() =>
        {
            pairs.SaysYes(where: -0.4);
            for (var i = 0; i < 120; i++)
            {
                scene.On.Frame();
                leaves = MathF.Max(leaves, Vector3.Distance(scene.Mira.Character.WorldNow("n_root"), scene.On.At));
            }
        });
        AnimCheck(FormattableString.Invariant($"the next one clicked while it plays: it goes on until both begin that one, she never leaves the spot ({leaves * 1000f:F1} mm) and nobody snaps ({most * 1000f:F0} mm in a frame)"),
            asked && goesOn && scene.Service.Now?.Name == AnimBench && MathF.Abs(MathF.Abs(scene.On.OffSpot(scene.Aria).X) - 0.16f) < 0.03f && leaves < 0.001f && most < 0.09f);

        // A no to the next one, and one taken back, leave the one that plays.
        scene.Ask(AnimApart);
        pairs.Ends(AnimEnding.SaidNo, MiraIs);
        scene.Run(0.2f);
        var no = scene.Service is { State: AnimState.Playing, Now.Name: AnimBench, Words: "Mira said no." } && scene.Layer.Plays;
        scene.Ask(AnimApart);
        scene.Service.Stop();
        scene.Run(0.2f);
        AnimCheck("no to another one, or Cancel: the one that plays goes on", no && pairs.Did[^1] == "take back" && scene.Service is { State: AnimState.Playing, Now.Name: AnimBench } && scene.Layer.Plays);

        // And what everything else makes of the two meanwhile.
        var tools = scene.On.Game.Plugin.Tools;
        var view = tools.ViewOf(tools.Who(MiraNamed));
        view.LineUp.Toggle?.Invoke();
        view.Sync?.Invoke();
        scene.Run(0.2f);
        view = tools.ViewOf(tools.Who(MiraNamed));
        AnimCheck($"Sync and Line up leave the two alone and say why (\"{view.SyncTip}\", \"{view.LineUp.LineUpTip()}\"); Adjust goes on top of it", !view.MaySync && view.LineUp is { May: true, On: true, InAnimation: true } && view.LineUp.LineUpTip() == AnimLayer.Words);
        AnimCheck("to everything else the two loop and stand", scene.Aria.Member is { Loops: true, Moving: false } && scene.Mira.Member is { Loops: true, Moving: false } && scene.Mira.Member.Runtime.Everyday);
    }

    // ---- a pair asks ----

    private static void PairAsks(string root)
    {
        using (var scene = new PairScene(root, told: true))
        {
            var pairs = scene.Pairs;
            scene.On.Open = false;
            scene.Run(1f);
            var with = scene.Service.With;
            var up = scene.Asked(PairParcel("Soft Hug"));
            var toast = scene.Toast;
            AnimCheck($"a pair asks: one toast, \"{toast?.Message}\"", up && toast is { Title: "Play together", Message: "Mira Sol wants to play Soft Hug with you." } && toast.Actions.Select(a => a.Label).SequenceEqual(["Accept", "Decline"]) && toast.Duration == TimeSpan.FromSeconds(30));
            var asks = scene.Service.Asks;
            var clips = 0;
            for (var k = 0; k < 400 && clips == 0 && asks != null; k++)
            {
                clips = scene.Service.Preview(asks.Picture)?.Count ?? 0;
                scene.On.Frame();
                Thread.Sleep(1);
            }

            AnimCheck($"Overview asks the same ({asks?.Picture.Title}, {asks?.Who.Name}, {scene.Service.AskLeft:F0} s left), with the two moving in it ({clips})",
                asks is { Picture: { Title: "Soft Hug", Tile: null, Adult: false }, Who: { Name: "Mira Sol", Pair: MiraIs }, Not: "" } && scene.Service.AskLeft is > 15f and <= 30f && clips == 2 && ReferenceEquals(scene.Service.Asks, asks));
            scene.Run(2f);
            AnimCheck("until the yes nothing is laid, and there is only the one toast", scene.Home && scene.Toasts.All.Count(t => t.Kind == ToastKind.Request) == 1 && pairs.Did.SequenceEqual(["judge yes"]));

            var (user, hers) = (scene.On.At, scene.MiraAt);
            var most = scene.Snaps(() =>
            {
                scene.Press("Accept");
                scene.Begins();
                scene.Run(1.5f);
            });
            var (a, b) = (scene.Off(scene.Aria, scene.MiraAt, scene.MiraYaw), scene.Off(scene.Mira, scene.MiraAt, scene.MiraYaw));
            AnimCheck(FormattableString.Invariant($"yes: both play it where she stands (hips at {a.Z:F3} and {b.Z:F3} m from her spot); the user has the other part and is only drawn there, {scene.Layer.Guest.Away:F2} m away"),
                pairs.Did[^1] == "answer yes" && MathF.Abs(a.Z - 0.15f) < 0.04f && MathF.Abs(b.Z + 0.15f) < 0.04f && MathF.Abs(a.X) + MathF.Abs(b.X) < 0.02f && GamePlace(scene.Aria) == user && GamePlace(scene.Mira) == hers && scene.Mira.Editor.DrawnAtCount == 0);
            AnimCheck(FormattableString.Invariant($"nobody snaps ({most * 1000f:F0} mm in a frame)"), most < 0.2f);

            var shown = scene.Service.Shown;
            AnimCheck($"Overview shows what she chose, moving, though there is no tile for it here ({shown?.Title})", shown is { Title: "Soft Hug", Tile: null } && scene.Service.Preview(shown) is { Count: 2 } && scene.Service.Asks == null
                && ReferenceEquals(scene.Service.Shown, shown) && scene.Service.PartIn(shown).Mine == 1);

            // The tab of somebody who has no such tile: with whom, and Stop.
            scene.On.Open = true;
            scene.On.Hand.Frames(4);
            AnimCheck($"the tab says with whom and has Stop, though there is no tile for it here (\"{scene.Service.Words}\")", scene.Service is { State: AnimState.Playing, Now: null, With.Pair: MiraIs } && scene.Service.Words == "Soft Hug with Mira Sol" && scene.On.Hand.Seen.End != default);

            // The arrows are on the tile that plays, and there is none: so they are beside Stop. Here the parts are only told, and she says when they change.
            var arrows = scene.On.Hand.Seen.Swap;
            if (arrows != default)
                scene.On.Hand.Click(arrows);
            var swaps = pairs.Did.Count(d => d == "swap");
            scene.On.Until(() => scene.Off(scene.Aria, scene.MiraAt, scene.MiraYaw).Z < -0.1f, 300);
            AnimCheck(FormattableString.Invariant($"whoever said yes swaps with the arrows beside it (hips at {scene.Off(scene.Aria, scene.MiraAt, scene.MiraYaw).Z:F2} m)"), swaps == 1 && scene.Off(scene.Aria, scene.MiraAt, scene.MiraYaw).Z < -0.1f);
            if (arrows != default)
                scene.On.Hand.Click(arrows);
            scene.Run(1f);

            // A click of the user's own plays the next one, still where she stands.
            var next = scene.Ask(AnimBench);
            pairs.SaysYes();
            scene.On.Until(() => scene.Service.Now?.Name == AnimBench && scene.Service.State == AnimState.Playing, 300);
            scene.Run(1.5f);
            a = scene.Off(scene.Aria, scene.MiraAt, scene.MiraYaw);
            AnimCheck(FormattableString.Invariant($"the next one may be the user's click, and is played where she stands too (hips {a.X:F3} m to the side)"), next && MathF.Abs(MathF.Abs(a.X) - 0.16f) < 0.03f && scene.Layer.Guest.Name == "Aria Vale");
            scene.On.Hand.Frames(2);
            scene.On.Hand.Click(scene.On.Hand.Seen.End);
            scene.Run(3f);
            AnimCheck($"Stop here: she is told, both go back, and she stays who it is played with (\"{scene.Service.With.Name}\")", pairs.Did[^1] == "stop" && scene.Home && scene.Service.With.Pair == MiraIs);
        }

        using (var scene = new PairScene(root, told: true))
        {
            // With a companion at it when she asks: only the yes ends that.
            scene.Service.Pick(scene.Service.People.First(p => p.Name == "Lina Faye"));
            scene.On.Click(AnimHug);
            scene.Run(1f);
            var up = scene.Asked(PairParcel("Soft Hug"));
            scene.Run(1f);
            var goesOn = scene.On.Playing == AnimHug;
            var most = scene.Snaps(() =>
            {
                scene.Press("Accept");
                scene.Begins();
                scene.Run(1.5f);
            });
            AnimCheck(FormattableString.Invariant($"asked while one plays with a companion: that goes on until the yes, then she goes home and the two play ({most * 1000f:F0} mm in a frame)"),
                up && goesOn && scene.Playing && scene.On.Lina.Character.PoseIsUntouched(out _) && scene.On.Game.Companions.WithYouNow.Length == 0 && MathF.Abs(scene.Off(scene.Aria, scene.MiraAt, scene.MiraYaw).Z - 0.15f) < 0.04f && most < 0.25f);
        }

        using (var scene = new PairScene(root, told: true))
        {
            // The answer given on Overview: the toast goes with it. And what is over because of her cannot be asked for from here, as it was hers.
            var up = scene.Asked(PairParcel("Soft Hug"));
            scene.Service.Answer(true);
            scene.Run(0.3f);
            var gone = scene.Toast == null;
            var plays = scene.Begins();
            scene.Run(1f);
            scene.Pairs.Ends(AnimEnding.Over, MiraIs);
            scene.Run(1f);
            var last = scene.Service.Last;
            AnimCheck($"Accept on Overview: the toast is gone, it plays, and over because of her it says so (\"{last?.Why}\", \"{scene.Service.WhyNotAgain}\")",
                up && gone && plays && scene.Pairs.Did.Contains("answer yes") && last is { Why: "Mira stopped", Picture: { Title: "Soft Hug", Tile: null }, With.Pair: MiraIs } && scene.Service.WhyNotAgain.Length > 0 && scene.Service.Refused.Length == 0);
            scene.Service.Again();
            scene.Run(0.3f);
            AnimCheck("...and playing it again does nothing", scene.Service.State == AnimState.Nothing && !scene.Pairs.Did.Contains("ask"));
        }

        using (var scene = new PairScene(root))
        {
            // One of the user's own: again asks her again.
            var plays = scene.Plays(AnimHug);
            scene.Run(1f);
            scene.On.At += new Vector3(0f, 0f, 0.5f);
            scene.On.Until(() => scene.Service.State == AnimState.Nothing, 330);
            scene.Run(2f);
            var (last, asked) = (scene.Service.Last, scene.Pairs.Did.Count(d => d == "ask"));
            var not = scene.Service.WhyNotAgain;
            scene.Service.Again();
            scene.On.Until(() => scene.Pairs.Did.Count(d => d == "ask") > asked, 600);
            AnimCheck($"again with a pair: she is asked once more (\"{last?.Why}\", \"{not}\", \"{scene.Service.Words}\")",
                plays && last is { Why: "you moved", With.Pair: MiraIs } && not.Length == 0 && scene.Pairs.Did.Count(d => d == "ask") == asked + 1 && scene.Service is { State: AnimState.Waiting, With.Pair: MiraIs });
        }

        foreach (var (what, does, answers) in new (string, Action<PairScene>, string)[]
        {
            ("Decline", s => s.Press("Decline"), "answer no"),
            ("Decline on Overview", s => s.Service.Answer(false), "answer no"),
            ("the toast runs out", s => { var toast = s.Toast!; toast.Leaving = true; toast.RanOut!(); }, "answer none"),
            ("adult content goes off while one for adults is asked", s => s.On.Game.Config.AdultContent = false, "judge no adult"),
            ("her body takes no part by now", s => s.Mira.Member.Runtime.NoAdult = true, "judge no adult"),
        })
        {
            using var scene = new PairScene(root, told: true);
            var up = scene.Asked(PairParcel("Standing Vaginal", adult: true));
            var said = scene.Toast?.Title;
            does(scene);
            scene.Run(0.3f);
            var gone = scene.Toast == null;
            scene.Run(1.5f);
            AnimCheck($"{what}: \"{scene.Pairs.Did[^1]}\", the toast is gone and nothing plays", up && said == "Play together (18+)" && gone && scene.Pairs.Did[^1] == answers && scene.Home && scene.Service.State == AnimState.Nothing);
        }

        using (var scene = new PairScene(root, told: true))
        {
            var up = scene.Asked(PairParcel("Soft Hug"));
            scene.Pairs.Forgets();
            scene.Run(0.2f);
            AnimCheck("she takes it back: the toast goes with it, unanswered", up && scene.Toast == null && scene.Pairs.Did.Count == 1);
        }
    }

    // ---- the mods on this computer ----

    /// <summary> With ENTWINE_MODS=1: how long it takes on a worker to pack what is sent, and to make it to measure, for animations of the mods here on the skeletons in them; no names. </summary>
    private static void PairRealMods()
    {
        if (!Directory.Exists("E:/DAWNTRAILMODS") || AnimsBodies.Dressed(1401) is not { } mine || AnimsBodies.Dressed(801) is not { } hers)
            return;

        using var library = new AnimLibrary("E:/DAWNTRAILMODS", Path.Combine(AppContext.BaseDirectory, "anims-cache"), AnimsBodies.Dressed);
        library.Refresh().Wait();
        var tiles = library.Tiles.Where(t => t.People == 2 && library.FilesFor(t, [1401, 801]).Files is [not null, not null]).ToArray();
        var (packs, fits, sizes, none, wrong) = (new List<double>(), new List<double>(), new List<int>(), 0, 0);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var tried = 0;
        for (var i = 0; i < tiles.Length && clock.Elapsed.TotalSeconds < 45; i += 3)
        {
            tried++;
            var from = clock.Elapsed.TotalMilliseconds;
            var parcel = AnimCast.Pack(library, tiles[i], [1401, 801], 0, AnimsBodies.Dressed, out var why);
            packs.Add(clock.Elapsed.TotalMilliseconds - from);
            if (parcel == null)
            {
                none += why == AnimTogether.TooLong ? 1 : 0;
                wrong += why == AnimTogether.TooLong ? 0 : 1;
                continue;
            }

            sizes.Add(parcel.Bytes.Length);
            from = clock.Elapsed.TotalMilliseconds;
            var fitted = AnimTogether.Fit(parcel, 0, true, new AnimBody(mine, 1f, true), new AnimBody(hers, 1f, true), AnimsBodies.Dressed);
            fits.Add(clock.Elapsed.TotalMilliseconds - from);
            wrong += fitted == null ? 1 : 0;
        }

        static double At(List<double> all, double share) => all.Order().ElementAt((int)(share * (all.Count - 1)));
        AnimCheck(FormattableString.Invariant($"{tried} of {tiles.Length} here: {none} too long, {wrong} not to be made; {sizes.Order().ElementAt(sizes.Count / 2)} bytes in the middle, {sizes.Max()} at the most; packed in {At(packs, 0.5):F0} ms in the middle, {At(packs, 0.95):F0} at 95 in 100, {packs.Max():F0} at the most; made to measure in {At(fits, 0.5):F0}, {At(fits, 0.95):F0} and {fits.Max():F0}"), wrong == 0);
        Console.WriteLine($"  {tried} tried, {none} too long, {wrong} wrong; pack {At(packs, 0.5):F0}/{At(packs, 0.95):F0}/{packs.Max():F0} ms, fit {At(fits, 0.5):F0}/{At(fits, 0.95):F0}/{fits.Max():F0} ms, {sizes.Order().ElementAt(sizes.Count / 2)}/{sizes.Max()} bytes");
    }

    // ---- what this Entwine plays at all ----

    private static void PairJudged(string root)
    {
        string Judged(AnimParcel parcel, bool adult = true, Action<PairScene>? first = null)
        {
            using var scene = new PairScene(root, adult, told: true);
            first?.Invoke(scene);
            scene.Run(0.1f);
            scene.Pairs.Asks(MiraIs, parcel);
            scene.On.Until(() => scene.Pairs.Did.Count > 0, 300);
            scene.Run(0.5f);
            return $"{scene.Pairs.Did.FirstOrDefault()}{(scene.Toast != null ? ", asked" : string.Empty)}{(scene.Home ? string.Empty : ", laid")}";
        }

        bool Each(bool adult)
        {
            using var scene = new PairScene(root, adult, told: true);
            scene.Run(0.1f);
            scene.Pairs.Asks(MiraIs, PairParcel("Soft Hug"));
            scene.On.Until(() => scene.Pairs.Did.Count > 0, 300);
            return scene.Pairs.Each;
        }

        AnimCheck("adult content off: an everyday one is asked for, one for adults is not", Judged(PairParcel("Soft Hug"), adult: false) == "judge yes, asked" && Judged(PairParcel("Soft Hug", adult: true), adult: false) == "judge no adult");
        AnimCheck("adult content off: they are asked for each one, whatever they said yes to before; on, a yes may cover it", Each(false) && !Each(true));
        var sly = new[] { PairParcel("Blowjob"), PairParcel("Something"), PairParcel("Soft Hug", opening: PartTemplates.Anus), PairParcel("Soft Hug", adultBones: true) };
        AnimCheck($"nor one that only says it is an everyday one: by its title, a title that says nothing, an opening, or the bones it moves ({string.Join(", ", sly.Select(p => Judged(p, adult: false)))})", sly.All(p => !p.Adult && Judged(p, adult: false) == "judge no adult") && sly.All(p => Judged(p) == "judge yes adult, asked"));

        // The same movements with bones shifted by no more than is let through for each; and one that shows what it is, whatever it is called.
        AnimParcel Bent(Func<string, Vector3> by, float? height = null) => PairParcel("Soft Hug") is var whole ? AnimParcel.Make("Soft Hug", false, string.Empty, true, null, 0, AnimsClipFiles.Bent(whole.First, by, height), AnimsClipFiles.Bent(whole.Second, by, height))! : null!;
        var torn = new[] { Bent(bone => bone is "n_hara" or "j_kosi" ? new Vector3(0f, 0f, 3.5f) : default), Bent(bone => bone is "n_hara" or "j_kosi" ? default : new Vector3(0.3f, 0f, 0f)), Bent(_ => default, 0.3f) };
        AnimCheck($"nor one that would take a body apart or put it far off ({string.Join(", ", torn.Select(p => Judged(p)))})", torn.All(p => Judged(p) == "judge no"));
        var shows = Shows();
        AnimCheck($"one for adults that is called a hug and says it is one is still known by how the two move ({Judged(shows)}, {Judged(shows, adult: false)})", !shows.Adult && Judged(shows) == "judge yes adult, asked" && Judged(shows, adult: false) == "judge no adult");
        AnimCheck("nobody is asked in a fight, too far away, on a body that takes no part, hers or the user's, while she is not drawn, or with Entwine off",
            Judged(PairParcel("Soft Hug"), first: s => s.On.Game.Conditions.Add(ConditionFlag.InCombat)) == "judge no" && Judged(PairParcel("Soft Hug"), first: s => s.MiraAt += new Vector3(7f, 0f, 0f)) == "judge no"
            && Judged(PairParcel("Soft Hug"), first: s => s.Mira.Member.Runtime.NoAdult = true) == "judge no" && Judged(PairParcel("Soft Hug"), first: s => s.Aria.Member.Runtime.NoAdult = true) == "judge no"
            && Judged(PairParcel("Soft Hug"), first: s => s.Mira.Member.Runtime.Race = 1101) == "judge no" && Judged(PairParcel("Soft Hug"), first: s => s.Mira.Member.Present = false) == "judge no"
            && Judged(PairParcel("Soft Hug"), first: s => s.On.Game.Config.Enabled = false) == "judge no");
    }

    /// <summary> Hips against hips, to and fro, and nothing else that says so. </summary>
    private static AnimParcel Shows()
    {
        BoneMotion Made(Vector3 at, float turn, float sway)
        {
            var file = ClipFile.Read(AnimPap(at, turn, 1f, sway));
            var clip = file.Of(file.Pap.Entries[0]);
            return BoneMotion.Make(clip, ClipTracks.Open(clip, AnimsClipFiles.Person(0, 101))!, AnimsClipFiles.Person(0, 101), adult: false, hanging: false)!;
        }

        return AnimParcel.Make("Soft Hug", false, string.Empty, true, null, 0, Made(new Vector3(0f, 0f, -0.15f), 0f, 0.03f), Made(new Vector3(0f, 0f, 0.15f), 180f, 0f))!;
    }

    // ---- every way it ends ----

    private static void PairEnds(string root)
    {
        var held = new HeldActor(7, 0x17000);
        foreach (var told in new[] { false, true })
        {
            foreach (var (what, does, words, tells) in new (string, Action<PairScene>, string, bool)[]
            {
                ("the user takes a step", s => s.On.At += new Vector3(0f, 0f, 2.4f * AnimScene.Dt), "", true),
                ("the pair is seen to walk off", s => s.MiraAt += new Vector3(2.4f * AnimScene.Dt, 0f, 0f), "Mira moved.", true),
                ("a fight", s => s.On.Game.Conditions.Add(ConditionFlag.InCombat), "", true),
                ("the user mounts", s => s.On.Game.Conditions.Add(ConditionFlag.Mounted), "", true),
                ("an emote of the user's own", s => s.Aria.Member.LoopName = "Dance", "", true),
                ("a change of zone", s => Tell(s, "OnZone", 5u), "", true),
                ("a logout", s => Tell(s, "OnLogout", 0, 0), "", true),
                ("Entwine goes off", s => s.On.Game.Config.Enabled = false, "", true),
                ("adult content goes off, with one for adults", s => s.On.Game.Config.AdultContent = false, "", true),
                ("another plugin takes her", s => s.On.Game.Plugin.Tools.HoldAnimation([held], true), "", true),
                ("her body takes no part by now", s => s.Mira.Member.Runtime.NoAdult = true, "Not with Mira.", true),
                ("the user's does", s => s.Aria.Member.Runtime.NoAdult = true, "", true),
                ("she is redrawn into another body", s => { if (s.Mira.Character.Now("n_root").Pos.Y < 100f && s.Mira.Member.Runtime.Race != 1401) PairScene.Wears(s.Mira, AnimBones(1401, false), 1401, s.MiraAt, s.MiraYaw, 1.1f); }, "One of you has another body now.", true),
                ("she is not drawn for long", s => s.Mira.Member.Present = false, "", true),
                ("she stops", s => { if (s.Pairs.Duet != null) s.Pairs.Ends(AnimEnding.Over, MiraIs); }, "Mira stopped.", false),
                ("nothing is heard of her", s => { if (s.Pairs.Duet != null) s.Pairs.Ends(AnimEnding.Gone, MiraIs); }, "Mira is gone.", false),
                ("no word that she began", s => { if (s.Pairs.Duet != null) s.Pairs.Ends(AnimEnding.Silent, MiraIs); }, "No answer from Mira.", false),
            })
            {
                using var scene = new PairScene(root, told: told);
                var adult = what.Contains("adults", StringComparison.Ordinal);
                if (told && scene.Asked(PairParcel(adult ? "Standing Vaginal" : "Soft Hug", adult)))
                    scene.Press("Accept");
                var plays = told ? scene.Begins() : scene.Plays(adult ? AnimJoined : AnimHug);
                scene.Run(0.6f);
                var goesOn = scene.Playing;
                var laidOnNoPart = false;
                scene.Each = () =>
                {
                    does(scene);
                    laidOnNoPart |= (scene.Mira.Member.Runtime.NoAdult || scene.Aria.Member.Runtime.NoAdult) && scene.Service.State == AnimState.Nothing && scene.Layer.Shows;
                };
                var frames = 0;
                for (; frames < 330 && scene.Service.State != AnimState.Nothing; frames++)
                    scene.On.Frame();
                var says = scene.Service.Words;
                scene.Each = null;
                for (var k = 0; k < 240 && !Back(); k++)
                    scene.On.Frame();
                AnimCheck($"it ends for {(told ? "who said yes" : "who asked")}: {what}, after {frames} frames{(says.Length > 0 ? $" (\"{says}\")" : string.Empty)}, \"{scene.On.Log.LastOrDefault(l => l.Contains("is over", StringComparison.Ordinal))}\"",
                    plays && goesOn && frames < 320 && says == words && scene.Pairs.Did.Contains("stop") == tells && Back() && !laidOnNoPart);

                bool Back() => !scene.Layer.Shows && (!scene.Aria.Member.Present || scene.Aria.Character.PoseIsUntouched(out _)) && (!scene.Mira.Member.Present || scene.Mira.Character.PoseIsUntouched(out _));
            }
        }

        static void Tell(PairScene scene, string what, params object[] with)
            => typeof(AnimService).GetMethod(what, BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(scene.Service, with);

        foreach (var told in new[] { false, true })
        {
            using var scene = new PairScene(root, told: told);
            // On a body that takes no part not one frame, not even the one in which it is seen: what it is, is read right before the animations.
            if (told && scene.Asked(PairParcel("Soft Hug")))
                scene.Press("Accept");
            var plays = told ? scene.Begins() : scene.Plays(AnimHug);
            scene.Run(1f);
            plays &= scene.Mira.Editor.Laid && scene.Aria.Editor.Laid;
            var (drawn, laid) = (scene.Mira.Editor.DrawnAtCount + scene.Aria.Editor.DrawnAtCount, 0);
            scene.Mira.Member.Runtime.NoAdult = true;
            for (var k = 0; k < 60; k++)
            {
                scene.On.Frame();
                laid += scene.Aria.Editor.Laid || scene.Mira.Editor.Laid ? 1 : 0;
            }

            AnimCheck($"a body that takes no part by now: from that very frame on nothing of it is on anybody ({laid} of 60), and nobody is drawn elsewhere", plays && laid == 0 && scene.Mira.Editor.DrawnAtCount + scene.Aria.Editor.DrawnAtCount == drawn);
        }

        using (var scene = new PairScene(root, told: true))
        {
            scene.Pairs.Forces(MiraIs, PairParcel("Soft Hug"));
            var laid = false;
            for (var k = 0; k < 120; k++)
            {
                scene.On.Frame();
                laid |= scene.Aria.Editor.Laid || scene.Mira.Editor.Laid;
            }

            AnimCheck("one that nobody here looked at is never laid, whatever pairing says", !laid && scene.Pairs.Did.Contains("stop") && scene.Service.State == AnimState.Nothing);
        }

        using (var scene = new PairScene(root))
        {
            // The yes and Stop at the same moment, and a yes to one that was taken back.
            scene.Ask(AnimHug);
            scene.Service.Stop();
            scene.Pairs.SaysYes(where: -0.2);
            scene.Run(1.5f);
            var plays = scene.Playing && scene.Service.Now?.Name == AnimHug;
            scene.Service.Stop();
            scene.Run(1.5f);
            AnimCheck("her yes was faster than Cancel: it plays, and Stop ends it", plays && scene.Home && scene.Pairs.Did[^1] == "stop");
        }
    }

    // ---- Adjust before it ----

    private static void PairAdjusted(string root)
    {
        using var scene = new PairScene(root);
        var tools = scene.On.Game.Plugin.Tools;
        var view = tools.ViewOf(tools.Who(MiraNamed));
        view.LineUp.LineUp?.Invoke();
        scene.Run(1f);
        var (on, drawn) = (tools.LineUpWith(MiraNamed) is { On: true }, scene.Mira.Character.WorldNow("n_root"));
        var away = 0f;
        scene.Ask(AnimHug);
        var most = scene.Snaps(() =>
        {
            scene.Pairs.SaysYes(where: 0.0);
            for (var i = 0; i < 90; i++)
            {
                scene.On.Frame();
                away = MathF.Max(away, Vector3.Distance(scene.Mira.Character.WorldNow("n_root"), scene.On.At));
            }
        });
        AnimCheck(FormattableString.Invariant($"lined up before the click: that lets go, and she hardly leaves the spot for it ({away * 1000f:F1} mm; {most * 1000f:F0} mm in a frame)"),
            on && Vector3.Distance(drawn, scene.On.At) < 0.001f && tools.LineUpWith(MiraNamed) is { On: false } && scene.Playing && away < 0.02f && most < 0.13f);
    }

    // ---- two screens ----

    /// <summary> Both computers, each with its own plugin, and the seams of the two joined with a fifth of a second between them: what is asked on one is played on both, at the same place and moment. </summary>
    private static void PairTwoScreens(string root)
    {
        using var asks = new PairScene(root);
        using var told = new PairScene(root, told: true);
        MadeUpPairs.Join(asks.Pairs, MiraIs, told.Pairs, MiraIs, 200);
        told.Service.Time = asks.Service.Time;
        void Both(float seconds)
        {
            for (var i = 0; i < seconds * 60f; i++)
            {
                asks.On.Frame();
                told.On.Frame();
            }
        }

        bool Until(Func<bool> so, int most = 900)
        {
            for (var i = 0; i < most && !so(); i++)
            {
                asks.On.Frame();
                told.On.Frame();
                Thread.Sleep(1);
            }

            return so();
        }

        // How far the two screens have the hips and the hands of the two apart, at the same moment.
        float Apart()
        {
            var most = 0f;
            foreach (var (here, there) in new[] { (asks.Aria, told.Mira), (asks.Mira, told.Aria) })
                foreach (var bone in new[] { "j_kosi", "j_te_l", "j_te_r", "j_kao", "j_asi_d_l" })
                    most = MathF.Max(most, Vector3.Distance(here.Character.WorldNow(bone), there.Character.WorldNow(bone)));
            return most;
        }

        var asked = asks.Ask(AnimHug) && Until(() => told.Toast != null);
        told.Press("Accept");
        var plays = Until(() => asks.Playing && told.Playing);
        Both(3f);
        var (off, clocks) = (Apart(), asks.Layer.Clock - told.Layer.Clock);
        AnimCheck(FormattableString.Invariant($"both screens show the same: hips, hands, heads and feet {off * 1000f:F1} mm apart at the most, the clocks {clocks * 1000.0:F0} ms"), asked && plays && off < 0.004f && Math.Abs(clocks) < 0.04);

        asks.Service.Swap();
        Until(() => told.Off(told.Aria, told.MiraAt, told.MiraYaw).Z < -0.1f, 400);
        Both(3f);
        AnimCheck(FormattableString.Invariant($"the same with the parts swapped ({Apart() * 1000f:F1} mm)"), Apart() < 0.004f && told.Service.State == AnimState.Playing && told.Off(told.Aria, told.MiraAt, told.MiraYaw).Z < -0.1f);

        // Long enough apart to see it, then taken up.
        told.On.Game.Config.SetupFor("Aria Vale").AnimSpeed = 0.7f;
        Both(10f);
        var rate = asks.Layer.Clock;
        Both(1f);
        rate = asks.Layer.Clock - rate;
        AnimCheck(FormattableString.Invariant($"slower on the one screen is slower on both (x{rate:F2}), and they are still together ({(asks.Layer.Clock - told.Layer.Clock) * 1000.0:F0} ms)"), Math.Abs(rate - 0.7) < 0.02 && Math.Abs(asks.Layer.Clock - told.Layer.Clock) < 0.05);

        // The one who said yes clicks the next: nobody is asked again, and it is played at the same spot.
        var turns = (asks.Layer.Turn, told.Layer.Turn);
        told.Service.Play(told.Tile(AnimBench));
        // Until it is on the bodies of both: what is made ready on a worker takes longer on a busy computer.
        var next = Until(() => told.Service.Now?.Name == AnimBench && told.Service.State == AnimState.Playing && asks.Service.Words.StartsWith(AnimBench, StringComparison.Ordinal) && asks.Layer.Turn > turns.Item1 && told.Layer.Turn > turns.Item2, 3000);
        Both(3f);
        AnimCheck(FormattableString.Invariant($"the next one from the other side plays without a question, on both at the first one's spot ({Apart() * 1000f:F1} mm apart; toasts: {asks.Toasts.All.Count})"),
            next && asks.Toast == null && Apart() < 0.004f && asks.Aria.Editor.DrawnAtCount == 0 && told.Mira.Editor.DrawnAtCount == 0);

        // From everyday to one for adults she is asked again, while the other goes on; and Stop ends it for both.
        told.Service.Play(told.Tile(AnimJoined));
        var again = Until(() => asks.Toast != null) && asks.Playing && asks.Service.Words.StartsWith(AnimBench, StringComparison.Ordinal);
        asks.Press("Decline");
        Both(1f);
        AnimCheck($"the first one for adults is asked for again, and a no leaves what plays (\"{told.Service.Words}\")", again && told.Service.Words == "Mira said no." && told.Layer.Plays && asks.Layer.Plays);
        told.On.At += new Vector3(0f, 0f, 0.4f);
        Both(3f);
        AnimCheck($"a step of either ends it for both, and both are where they really are (\"{asks.Service.Words}\")", asks.Home && told.Home && asks.Service.State == AnimState.Nothing && told.Service.State == AnimState.Nothing);
    }

    /// <summary> The bar while a long one goes to her or comes from her: what it says, and that it is gone or a question afterwards. </summary>
    private static void PairLoads(string root)
    {
        using var scene = new PairScene(root);
        var parcel = PairParcel("Soft Hug");
        const int all = 48276;
        scene.Service.Pick(scene.Person);
        scene.Service.Play(scene.Tile(AnimHug));
        scene.On.Until(() => scene.Pairs.Sent.Count > 0, 900);
        var quick = (scene.Service.Load, scene.Service.Words);
        scene.Pairs.Sending = new AnimWay(all / 2, all);
        var half = (scene.Service.Load, scene.Service.Words);
        scene.Pairs.Sending = default;
        var there = (scene.Service.Load, scene.Service.Words);
        AnimCheck($"sending: a short one shows no bar (\"{quick.Words}\"), a long one says how much of it is there (\"{half.Words}\"), and then it is waited for (\"{there.Words}\")",
            quick.Load == null && half is { Load: > 0.49f and < 0.51f, Words: "Sending 24 of 48 KB" } && there is { Load: null, Words: "Waiting for Mira" });
        scene.Service.Stop();
        scene.Run(0.5f);

        void Comes(ushort number, int done, int of) => scene.Pairs.Receiving = new AnimComes(scene.Pairs.Seen[0], number, new AnimWay(done, of));
        Toast? Up() => scene.Toasts.All.LastOrDefault(t => !t.Leaving);
        Comes(3, 0, 4067);
        scene.Run(1f);
        var small = Up();
        scene.Pairs.Receiving = null;
        scene.Run(0.1f);
        Comes(4, 0, 12 * 4067);
        scene.Run(0.1f);
        Comes(4, 24000, 12 * 4067);
        scene.Run(0.1f);
        var (toast, words, share) = (Up(), Up()?.Message, Up()?.Load);
        AnimCheck($"receiving: a short one says nothing, a long one how much of it is here, with no name and no button (\"{toast?.Title}\", \"{words}\")",
            small == null && toast is { Title: "Animation from Mira", Actions.Count: 0 } && words == "Receiving 24 of 48 KB" && share is > 0.48f and < 0.5f);

        // It is taken back on the way, and the next one goes on to the question.
        scene.Pairs.Receiving = null;
        scene.Run(0.1f);
        var gone = Up() == null;
        scene.Run(6f);
        scene.Pairs.Asks(MiraIs, parcel);
        var number = scene.Pairs.Question!.Number;
        scene.Pairs.Forgets();
        Comes((ushort)(number + 1), 40000, 12 * 4067);
        scene.Run(0.1f);
        var again = Up();
        scene.Pairs.Receiving = null;
        scene.Pairs.Asks(MiraIs, parcel);
        scene.On.Until(() => Up() is { Actions.Count: 2 }, 300);
        AnimCheck($"receiving: gone when it is taken back, and the same message is the question once all of it is here (\"{Up()?.Message}\")",
            gone && again is { Load: not null } or { Actions.Count: 2 } && ReferenceEquals(again, Up()) && Up() is { Actions.Count: 2, Load: null } && scene.Toasts.All.Count(t => !t.Leaving) == 1);
        scene.Press("Decline");

        // With what is for adults or in the way, nothing is said that is not asked in the end; in a fight nobody is told of it at all.
        scene.Run(6f);
        scene.On.Game.Conditions.Add(ConditionFlag.InCombat);
        Comes(99, 0, 12 * 4067);
        scene.Run(0.5f);
        AnimCheck("receiving: in a fight nothing is said of it", Up() == null);
    }

    // ---- pictures ----

    /// <summary> The list with pairs in it, one of whom cannot, the tab while two play, and the toast. </summary>
    private static void PairPictures()
    {
        output = Path.Combine(AppContext.BaseDirectory, "shots");
        Directory.CreateDirectory(output);
        var anims = PretendStage.Everyday("E:/DAWNTRAILMODS");
        if (anims.Length < 8)
            anims = MadeUpAnims.Tiles();
        PretendStage Stage()
        {
            var stage = new PretendStage(anims) { People = [PretendStage.Lina, PretendStage.Mira, new AnimPerson("Juno Westlake", AnimJoins.SaysYes, "juno"), PretendStage.Tali, AnimPerson.Nobody] };
            stage.NotWith["Juno Westlake"] = "Needs a newer Entwine.";
            return stage;
        }

        var main = AnimTab(Stage());
        Settle(main, AnimSize);
        var who = Near(main, AnimSize, seen => seen.Who);
        hoverNext = who + new Vector2(60f, 17f + 9f + 27f * 2.5f + 4f);
        Shoot("animpair-people", main, AnimSize, 1f, who);

        var stage = Stage();
        stage.Pick(PretendStage.Mira);
        stage.Play(stage.Tiles[3]);
        Shoot("animpair-waiting", Settle(AnimTab(stage), AnimSize), AnimSize);
        stage.Loads(-1f, "Getting ready");
        Shoot("animpair-ready", Settle(AnimTab(stage), AnimSize), AnimSize);
        stage.Loads(0.5f, "Sending 24 of 48 KB");
        Shoot("animpair-sending", Settle(AnimTab(stage), AnimSize), AnimSize);
        stage.Comes();
        Shoot("animpair-playing", Settle(AnimTab(stage), AnimSize), AnimSize);

        // One that she chose: the arrows are beside Stop, also in a folder in the narrowest window; and what a tile says beforehand.
        stage = Stage();
        stage.Pick(PretendStage.Mira);
        stage.PlaysTheirs("Bench Hug");
        Shoot("animpair-theirs", Settle(AnimTab(stage), AnimSize), AnimSize);
        stage.Stop();
        stage.Pick(PretendStage.Mira);
        stage.Notes[stage.Tiles[0].Name] = "Mira is asked for it as 18+.";
        main = AnimTab(stage);
        Settle(main, AnimSize);
        hoverNext = Near(main, AnimSize, seen => (seen.Tiles.First(tile => tile.Name == stage.Tiles[0].Name) is var tile ? (tile.Min + tile.Max) * 0.5f : default));
        Shoot("animpair-note", main, AnimSize);

        ToastSheet("animpair-comes", Palette.Entwine, 1f, toasts =>
        {
            var toast = toasts.Show(PairPrompts.Comes("l", MiraNamed));
            (toast.Load, toast.Message) = (0.5f, "Receiving 24 of 48 KB");
            Settled(toast, 0.1f);
        });
        ToastSheet("animpair-toasts", Palette.Entwine, 1f, toasts =>
        {
            Settled(toasts.Show(PairPrompts.ToPlay("c", MiraNamed, "Bench Hug", false, _ => { }, "Too far away. Stand closer.")), 0.2f);
            Settled(toasts.Show(PairPrompts.ToPlay("a", "Aria Vale", "Bench Hug", false, _ => { })), 0.3f);
            Settled(toasts.Show(PairPrompts.ToPlay("b", "Seraphina Featherstonehaugh", "A very long name for one slow cuddle on the bench by the sea", true, _ => { })), 0.1f);
        });
    }
}
