using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Text;
using System.Threading;
using Dalamud.Game.ClientState.Conditions;
using Entwine.Anims;
using Entwine.Companions;
using Entwine.Cum;
using Entwine.Deform;
using Entwine.Intimate;
using Entwine.Pairs;
using Entwine.Tests;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> Animations in the whole plugin: made-up mods on the disk, the real service that finds and opens them, a click in the real tab, and two made-up bodies that play. </summary>
internal static partial class Shots
{
    private static int animPassed, animFailed;

    private static void AnimCheck(string name, bool ok)
    {
        if (ok)
        {
            animPassed++;
            if (Environment.GetEnvironmentVariable("ENTWINE_ALL") == "1")
                Console.WriteLine($"ok    animations: {name}");
            return;
        }

        animFailed++;
        Console.WriteLine($"FAIL  animations: {name}");
    }

    /// <summary> "animplay [alone] [mods]": the checks, with "alone" only those for one person; with "mods" also the everyday animations of the mods on this computer, on the skeletons in them. </summary>
    public static int RunAnimPlay(string fontFolder, bool mods, bool alone = false)
    {
        (fonts, animPassed, animFailed) = (fontFolder, 0, 0);
        Theme.Snap(Palette.Entwine);
        Theme.Snap(true);
        var root = Path.Combine(Path.GetTempPath(), $"entwine-animplay-{Environment.ProcessId}");
        try
        {
            MadeUpMods(Path.Combine(root, "mods"));
            if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "effects")
            {
                AnimEffectsShow(Path.Combine(root, "effects"));
                AnimSteps(Path.Combine(root, "steps"));
                return Said();
            }

            if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "outside")
            {
                AnimStandsOutside(root);
                return Said();
            }

            if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "without")
            {
                AnimWithout(root);
                return Said();
            }

            if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "actors")
            {
                AnimActors(root);
                return Said();
            }

            if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "pictures")
            {
                AnimPictures(root);
                return Said();
            }

            if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "choices")
            {
                AnimChoices(Path.Combine(root, "choices"));
                return Said();
            }

            AnimAlone(root);
            if (alone)
                return Said();
            AnimPlaysAndStops(root);
            AnimEndings(root);
            AnimAgain(root);
            AnimGoesOn(root);
            AnimPaced(root);
            AnimStandsOutside(root);
            AnimCarries(root);
            AnimPictures(root);
            AnimPeople(root);
            AnimWithout(root);
            AnimActors(root);
            AnimParting(root);
            AnimNotNow(root);
            AnimPosing(root);
            AnimShot(root);
            AnimSetApart(root);
            AnimHeels(root);
            AnimNoPart(root);
            AnimMishaps(root);
            AnimFirstClick(root);
            AnimLastPlayed(root);
            AnimEffectsShow(Path.Combine(root, "effects"));
            AnimSteps(Path.Combine(root, "steps"));
            AnimChoices(Path.Combine(root, "choices"));
            AnimInFolders(Path.Combine(root, "many"));
            if (mods)
                AnimRealMods(root);
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, true);
        }

        return Said();

        static int Said()
        {
            Console.WriteLine($"animations, whole plugin: {animPassed} passed, {animFailed} failed");
            return animFailed > 0 ? 1 : 0;
        }
    }

    // ---- made-up people and mods ----

    /// <summary> The bones a made-up body has besides the game's, against the hips: a penis, or what takes one, or both. </summary>
    private static ClipBody AnimBones(int model, bool gives, bool both = false)
    {
        var body = AnimsClipFiles.Person(0, model);
        var (names, parents, rest) = (body.Names.ToList(), body.Parents.ToList(), body.Rest.ToList());
        var hips = body.IndexOf("j_kosi");
        void Add(string name, string on, float y, float z)
        {
            parents.Add(on.Length == 0 ? hips : names.IndexOf(on));
            names.Add(name);
            rest.Add(AnimsClipFiles.At(new Vector3(0f, y, z), Quaternion.Identity));
        }

        if (gives)
        {
            Add("iv_ochinko_a", "", -0.05f, 0.05f);
            foreach (var (link, on) in new[] { ("b", "a"), ("c", "b"), ("d", "c"), ("e", "d"), ("f", "e") })
                Add($"iv_ochinko_{link}", $"iv_ochinko_{on}", 0f, 0.025f);
        }

        if (!gives || both)
        {
            Add("iv_omanko", "", -0.10f, 0.03f);
            Add("iv_kuritto", "iv_omanko", 0f, 0.02f);
            Add("iv_koumon", "", -0.08f, -0.05f);
        }

        return new ClipBody { Model = model, Names = [.. names], Parents = [.. parents], Rest = [.. rest] };
    }

    /// <summary> A body in the made-up game with these bones, as it stands at rest. </summary>
    private static FakeCharacter AnimFake(ClipBody body, Vector3 at, float yaw, float size = 1f)
    {
        var main = new FakePartial();
        var places = new (Vector3 At, Quaternion Turn)[body.Names.Length];
        for (var i = 0; i < places.Length; i++)
        {
            var on = body.Parents[i] < 0 ? (At: Vector3.Zero, Turn: Quaternion.Identity) : places[body.Parents[i]];
            var rest = body.Rest[i];
            places[i] = (on.At + Vector3.Transform(new Vector3(rest.Translation.X, rest.Translation.Y, rest.Translation.Z), on.Turn), Quaternion.Normalize(on.Turn * rest.Rotation));
            main.Bones.Add(new FakeBone { Name = body.Names[i], Parent = body.Parents[i], Pos = places[i].At, Rot = places[i].Turn });
        }

        return new FakeCharacter(at, yaw, size, main);
    }

    /// <summary> Somebody whose hips are at a place against the spot, turned so many degrees, and go to and fro. </summary>
    private static byte[] AnimPap(Vector3 at, float turn, float seconds, float sway, ClipBody? body = null)
    {
        body ??= AnimsClipFiles.Person(0, 101);
        var bones = Enumerable.Range(0, body.Names.Length).ToArray();
        var hips = body.IndexOf("n_hara");
        var recipe = AnimsClipFiles.Interleaved(bones, seconds, (bone, time) => bone != hips ? body.Rest[bone]
            : AnimsClipFiles.At(at + new Vector3(0f, 1f, sway * MathF.Sin(MathF.Tau * time / seconds)), Quaternion.CreateFromAxisAngle(Vector3.UnitY, turn * MathF.PI / 180f)));
        return AnimsClipFiles.Pap(AnimsClipFiles.Havok(5, recipe).Write(), 101, 0, ("cbem_x_2lp", 0, 0));
    }

    private const string AnimHug = "Long Hug", AnimBench = "Bench Cuddle", AnimApart = "Garden Hug", AnimJoined = "Standing Vaginal";

    private static void MadeUpMod(string root, string name, string emotes, params (string Emote, byte[] Pap)[] files)
    {
        var place = Directory.CreateDirectory(Path.Combine(root, name)).FullName;
        foreach (var (emote, pap) in files)
            File.WriteAllBytes(Path.Combine(place, $"{emote}.pap"), pap);
        var list = string.Join(", ", files.Select(f => $"\"chara/human/c0101/animation/a0001/bt_common/emote/{f.Emote}_loop.pap\": \"{f.Emote}.pap\""));
        File.WriteAllText(Path.Combine(place, "meta.json"), $$"""{ "FileVersion": 4, "Name": "{{name}} [{{emotes}}]", "Author": "Somebody", "DefaultData": { "Files": { {{list}} } }, "Groups": [] }""", new UTF8Encoding(false));
    }

    /// <summary> Four mods, as Penumbra has them on the disk: three everyday ones, and one for adults in which the first stands in the second. </summary>
    private static void MadeUpMods(string root)
    {
        void Mod(string name, string emotes, params (string Emote, byte[] Pap)[] files) => MadeUpMod(root, name, emotes, files);
        Mod(AnimHug, "Gsit 1 2", ("j_pose01", AnimPap(new Vector3(0f, 0f, -0.15f), 0f, 2f, 0.03f)), ("j_pose02", AnimPap(new Vector3(0f, 0f, 0.15f), 180f, 2f, 0.03f)));
        Mod(AnimBench, "Sit 1 2", ("s_pose01", AnimPap(new Vector3(-0.16f, -0.02f, 0f), 0f, 3f, 0.02f)), ("s_pose02", AnimPap(new Vector3(0.16f, -0.02f, 0f), 0f, 3f, 0.02f)));
        Mod(AnimApart, "Gsit 1 2", ("j_pose01", AnimPap(new Vector3(-0.1f, 0f, -0.25f), 20f, 4f, 0.05f)), ("j_pose02", AnimPap(new Vector3(0.1f, 0f, 0.25f), 200f, 4f, 0.05f)));
        Mod(AnimJoined, "Gsit 3 4", ("j_pose03", AnimPap(new Vector3(0f, 0f, -0.10f), 0f, 1f, 0.012f)), ("j_pose04", AnimPap(new Vector3(0f, 0.05f, 0.02f), 180f, 1f, 0.001f)));
    }

    /// <summary> Aria, whom the user plays, with Lina out beside her and Tali at home, the tab open on the real service, and the game running frame by frame. </summary>
    private sealed unsafe class AnimScene : IDisposable
    {
        public const float Dt = 1f / 60f;

        public readonly FakeGame Game = new();

        /// <summary> For how many frames names and the target circle were hidden, and in how many they were not as the shot was. </summary>
        public int ClearFrames, ClearWrong;
        public readonly AnimService Service;
        public readonly MainWindow Main;
        public readonly Hand Hand;
        public readonly Body Aria, Lina;
        public readonly List<string> Log = new();
        public Action? Each;
        public bool Open = true;

        /// <summary> What the service's own part of a frame took on the game's main thread, all frames together. </summary>
        public double TickMs;
        public long TickBytes;

        /// <summary> What the engine does to the two by itself, in its own words. </summary>
        public string Left => $"{(Aria.Character.PoseIsUntouched(out var a) ? "" : $"Aria {a}")} {(Lina.Character.PoseIsUntouched(out var b) ? "" : $"Lina {b}")} {string.Join("; ", Game.Notes.TakeLast(3))}";

        /// <summary> Where the user stands and faces; the companions stand by them on their spots. </summary>
        public Vector3 At = new(3f, 0.2f, -2f);
        public float Yaw = 40f;

        /// <summary> How far above their places the user and the companions are drawn, as by their shoes. </summary>
        public float Heels, TheirHeels;

        private sealed record Walker(Body Body, Steering Steer, WithYou With);

        private readonly List<Walker> walkers = new();
        private double ms = 1_000_000;
        private long micros = 2_000_000;

        public AnimScene(string root, bool adult = true, string kept = "kept")
        {
            FileLog.Heard += Hear;
            Game.LogIn("Aria Vale");
            (Game.Config.Enabled, Game.Config.AdultContent, Game.Config.IntimateMode) = (true, adult, true);

            // What these checks look at begins to play at once: standing still outside has a check of its own (AnimStandsOutside), which switches it on.
            Game.Config.AnimPauses = false;

            // Everything an animation can bring, and a fight that ends it by itself: not because all of Entwine waits for it to be over.
            (Game.Config.AnimSounds, Game.Config.AnimEffects, Game.Config.OffInDuty) = (true, true, false);
            Game.Config.Companions = [new CompanionConfig { Name = "Lina Faye" }, new CompanionConfig { Name = "Tali Moon" }];
            Game.Companions.Pretend = new Dictionary<string, CompanionView> { ["Lina Faye"] = Following };
            Aria = Game.Add("Aria Vale", AnimFake(AnimBones(101, true), At, Yaw), SetupSource.Mine);
            Game.Seat(Aria, 0, 1);
            Aria.Member.Runtime.Race = 101;
            Aria.Member.Address = 0x10000;
            Lina = Comes("Lina Faye", 5, At + new Vector3(-1.2f, 0f, 0.5f));
            foreach (var name in new[] { "Aria Vale", "Lina Faye", "Tali Moon" })
                Game.Config.SetupFor(name).Hugs = false;
            Game.Plugin.Intimate.Clock = () => micros;
            Service = new AnimService(Game.Plugin, Path.Combine(root, kept)) { ModsFolder = () => Path.Combine(root, "mods"), PretendBody = model => AnimsClipFiles.Person(0, model), Time = () => (long)ms };
            Game.Animations = Service;
            Game.Plugin.Shots.Time = () => (long)ms;
            Main = new MainWindow(Game.Plugin);
            Main.Show(MainWindow.Tab.Animations);
            Hand = new Hand(Main, AnimSize);
            Until(() => Service.Ready && Hand.Seen.Tiles.Count > 0, 1200, draws: true);
        }

        private void Hear(string line)
        {
            if (line.Contains("animations:", StringComparison.Ordinal))
                Log.Add(line);
        }

        /// <summary> A companion that is out: in the scene, standing there. </summary>
        public Body Comes(string name, int index, Vector3 at, int race = 801, float size = 1f, ClipBody? bones = null)
        {
            var body = Game.Add(name, AnimFake(bones ?? AnimBones(race, false), at, 90f, size), SetupSource.Debug);
            body.Member.FromCompanion = true;
            Game.Seat(body, index, (ulong)(1000 + index));
            (body.Member.Runtime.Race, body.Member.Address) = (race, 0x10000 + index * 0x1000);
            var steer = new Steering();
            steer.Place(at, MathF.PI / 2f);
            walkers.Add(new Walker(body, steer, new WithYou()));
            return body;
        }

        /// <summary> A companion stands somewhere else from now on. </summary>
        public void Moves(Body body, Vector3 to) => walkers.First(w => ReferenceEquals(w.Body, body)).Steer.Place(to, MathF.PI / 2f);

        /// <summary> A companion is dismissed: out of the scene and gone at once. </summary>
        public void Leaves(Body body)
        {
            Game.Companions.Pretend![body.Name] = default;
            body.Member.Present = false;
            ((List<SceneMember>)Game.Deformer.Scene).Remove(body.Member);
        }

        /// <summary> And summoned again. </summary>
        public void Returns(Body body)
        {
            Game.Companions.Pretend![body.Name] = Following;
            body.Member.Present = true;
            ((List<SceneMember>)Game.Deformer.Scene).Add(body.Member);
        }

        /// <summary> One frame of the game, of the companion service's part in it, of the render hook and of the service. </summary>
        public void Frame()
        {
            ms += Dt * 1000.0;
            micros += (long)(Dt * 1_000_000);
            Each?.Invoke();
            Aria.Character.Place(At + Vector3.UnitY * Heels, Yaw, 1f);
            foreach (var (body, steer, with) in walkers)
            {
                var asked = Game.Companions.WithYouNow == body.Name;
                with.Step(asked, steer, asked ? At with { Y = with.Height(At.Y, At.Y + Heels, TheirHeels, Layer.OnFeet(body.Name), Dt) } : At, Yaw * MathF.PI / 180f, Dt);
                Vector3 scale = ((FFXIVClientStructs.FFXIV.Client.Graphics.Render.Skeleton*)body.Character.Skel)->Transform.Scale;
                body.Character.Place(steer.Position + Vector3.UnitY * TheirHeels, steer.Facing * 180f / MathF.PI, scale.Y);
                body.Member.Steered(false);
            }

            Game.Frame(Dt);
            var (bytes, began) = (GC.GetAllocatedBytesForCurrentThread(), System.Diagnostics.Stopwatch.GetTimestamp());
            Service.Tick();
            TickMs += System.Diagnostics.Stopwatch.GetElapsedTime(began).TotalMilliseconds;
            TickBytes += GC.GetAllocatedBytesForCurrentThread() - bytes;
            Game.Plugin.Shots.Tick();
            ClearWrong += Game.ShotClear.Hidden != Game.Shot.On ? 1 : 0;
            ClearFrames += Game.ShotClear.Hidden ? 1 : 0;

            // While the tab is open it reads the list in every frame.
            if (Open)
                _ = Service.Tiles;
        }

        public void Run(float seconds)
        {
            for (var k = 0; k < (int)MathF.Round(seconds / Dt); k++)
                Frame();
        }

        /// <summary> Goes on until something is so; the frames it took, or -1. What is opened on a worker gets its time. </summary>
        public int Until(Func<bool> so, int most = 600, bool draws = false)
        {
            for (var k = 0; k < most; k++)
            {
                if (so())
                    return k;
                if (draws)
                    Hand.Frames(1);
                Frame();
                Thread.Sleep(1);
            }

            return so() ? most : -1;
        }

        /// <summary> Clicks a tile in the tab and waits until the two play it. </summary>
        public bool Click(string name)
        {
            Hand.Frames(2);
            Hand.To(seen => TileIn(seen, name));
            Hand.Click(Hand.On(name));
            return Until(() => Layer.Plays && Playing == name && !Opening, 900) >= 0;
        }

        /// <summary> The one the bodies have now, by the log: chosen and begun. </summary>
        public string Playing => Service is { State: AnimState.Playing, Now: { } now } ? now.Name : string.Empty;
        private bool Opening => typeof(AnimService).GetField("round", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(Service) is { } round && !(bool)round.GetType().GetField("Plays")!.GetValue(round)!;

        public AnimLayer Layer => Game.Deformer.Anims;
        public Vector3 Hips(Body body) => body.Character.WorldNow("j_kosi");

        /// <summary> What is watched for snaps: the hips, and the ends of what hangs on them. </summary>
        public Vector3[] Goes(params Body[] bodies)
            => [.. bodies.SelectMany(b => new[] { "j_kosi", "n_sippo_e", "j_sk_f_c_l", "j_sk_f_c_r", "j_sk_s_c_l", "j_sk_s_c_r", "j_sk_b_c_l", "j_sk_b_c_r" }.Select(bone => b.Character.WorldNow(bone)))];

        /// <summary> Where somebody's hips are against the user's spot, in the user's own frame. </summary>
        public Vector3 OffSpot(Body body) => Vector3.Transform(Hips(body) - At, Quaternion.CreateFromAxisAngle(Vector3.UnitY, -Yaw * MathF.PI / 180f));

        /// <summary> Which way somebody's hips face against the user, in degrees. </summary>
        public float Faces(Body body)
        {
            var turn = body.Character.Now("j_kosi").Rot;
            var world = (Quaternion)((FFXIVClientStructs.FFXIV.Client.Graphics.Render.Skeleton*)body.Character.Skel)->Transform.Rotation * turn;
            return LineUpOffset.Wrap(LineUpMath.Yaw(world) * 180f / MathF.PI - Yaw);
        }

        public bool Untouched => Aria.Character.PoseIsUntouched(out _) && Lina.Character.PoseIsUntouched(out _);
        public WithYou WithOf(Body body) => walkers.First(w => w.Body == body).With;

        public void Dispose()
        {
            FileLog.Heard -= Hear;
            Service.Dispose();
            foreach (var body in Game.Bodies)
                body.Character.Dispose();
        }
    }

    // ---- a click, and Stop ----

    private static void AnimPlaysAndStops(string root)
    {
        using var scene = new AnimScene(root);
        var names = scene.Hand.Seen.Tiles.Select(t => t.Name).Order().ToArray();
        AnimCheck($"the tab shows what is in the mods ({string.Join(", ", names)}), and says with whom ({scene.Service.With.Name})", names.SequenceEqual([AnimBench, AnimApart, AnimHug, AnimJoined]) && scene.Service.With == new AnimPerson("Lina Faye", AnimJoins.AtOnce));
        IReadOnlyList<PreviewClip>? preview = null;
        scene.Until(() => (preview = scene.Service.Preview(scene.Service.Tiles.First(t => t.Name == AnimHug))) != null, 600, draws: true);
        AnimCheck("its previews come from the real files", preview is { Count: 2 } && preview[0].Duration is > 1.9f and < 2.1f);

        var (user, lina) = (scene.At, scene.Lina.Character.WorldNow("n_root"));
        scene.Run(0.3f);
        var still = scene.Untouched;
        var most = 0f;
        Vector3[] last = [];
        void Watch()
        {
            var now = scene.Goes(scene.Aria, scene.Lina);
            for (var i = 0; i < last.Length; i++)
                most = MathF.Max(most, Vector3.Distance(now[i], last[i]));
            last = now;
        }

        scene.Each = Watch;
        var plays = scene.Click(AnimHug);
        scene.Run(1f);
        var (a, b) = (scene.OffSpot(scene.Aria), scene.OffSpot(scene.Lina));
        AnimCheck(FormattableString.Invariant($"one click on \"{AnimHug}\" in the tab: both play it, on the user's spot (hips at {a.Z:F3} and {b.Z:F3} m, facing {scene.Faces(scene.Aria):F0} and {scene.Faces(scene.Lina):F0} degrees)"),
            still && plays && MathF.Abs(a.Z + 0.15f) < 0.04f && MathF.Abs(b.Z - 0.15f) < 0.04f && MathF.Abs(a.X) < 0.01f && MathF.Abs(b.X) < 0.01f && MathF.Abs(scene.Faces(scene.Aria)) < 1f && MathF.Abs(MathF.Abs(scene.Faces(scene.Lina)) - 180f) < 1f);
        AnimCheck($"the header says so (\"{scene.Service.Words}\")", scene.Service.Words == $"{AnimHug} with Lina Faye");
        AnimCheck(FormattableString.Invariant($"the user's own place was never written, and the companion stands on it ({Vector3.Distance(scene.Lina.Character.WorldNow("n_root"), scene.At) * 1000f:F1} mm off)"),
            Vector3.Distance(scene.Aria.Character.WorldNow("n_root"), user) < 1e-5f && Vector3.Distance(scene.Lina.Character.WorldNow("n_root"), scene.At) < 1e-4f);

        // Two seconds a round: half a round later the hips are on the other side, and both by the one clock.
        scene.Until(() => scene.Layer.Clock % 2.0 is > 0.45 and < 0.55);
        var (clock, from) = (scene.Layer.Clock, scene.OffSpot(scene.Aria).Z);
        scene.Run(1f);
        AnimCheck(FormattableString.Invariant($"it moves by its own clock (a second is {scene.Layer.Clock - clock:F3} s of it; the hips go from {from:F3} to {scene.OffSpot(scene.Aria).Z:F3} m)"),
            Math.Abs(scene.Layer.Clock - clock - 1.0) < 0.02 && from > -0.13f && MathF.Abs(scene.OffSpot(scene.Aria).Z + 0.15f + (from + 0.15f)) < 0.004f);
        // Whatever the game plays under it, a wave of her own say: nothing of that is seen.
        scene.Lina.Member.Runtime.Emoting = true;
        scene.Frame();
        AnimCheck("to everything else the two loop, do not move and play no emote", scene.Aria.Member is { Loops: true, Moving: false, Runtime.Emoting: false } && scene.Lina.Member is { Loops: true, Moving: false, Runtime.Emoting: false });
        AnimCheck("the engine leaves the hands of both to it, and begins nothing for adults by itself in an everyday one", scene.Aria.Member.Runtime is { Laid: true, Everyday: true } && scene.Lina.Member.Runtime is { Laid: true, Everyday: true });
        AnimCheck(FormattableString.Invariant($"nobody snaps on the way there: hips, tails and skirts go {most * 1000f:F0} mm in a frame at the most"), most < 0.13f);

        // All that is slow was done before; what is done in every frame makes nothing new.
        scene.Each = null;
        (scene.Game.LayBytes, scene.Game.LayMs) = (0, 0);
        scene.Run(5f);
        AnimCheck(FormattableString.Invariant($"in the render hook nothing new is made ({scene.Game.LayBytes} bytes in 300 frames, {scene.Game.LayMs / 300 * 1000:F0} us a frame)"), scene.Game.LayBytes == 0);

        (most, last, scene.Each) = (0f, [], Watch);
        scene.Hand.Frames(2);
        scene.Hand.ClickEnd();
        var over = scene.Service is { State: AnimState.Nothing, Now: null, Words: "" };
        // What was pushed aside by the other's body takes a while to come all the way back.
        scene.Run(3f);
        AnimCheck(FormattableString.Invariant($"Stop: both are as the game has them again, the companion is back where it stood ({Vector3.Distance(scene.Lina.Character.WorldNow("n_root"), lina) * 1000f:F1} mm off), and nobody snaps ({most * 1000f:F0} mm in a frame)"),
            over && scene.Untouched && !scene.Layer.Shows && Vector3.Distance(scene.Lina.Character.WorldNow("n_root"), lina) < 1e-4f && most < 0.16f && !scene.WithOf(scene.Lina).Away);
        AnimCheck("and the engine has their hands back", scene.Aria.Member.Runtime is { Laid: false, Everyday: false } && scene.Lina.Member.Runtime is { Laid: false, Everyday: false });
        AnimCheck($"the log says why (\"{scene.Log[^1]}\")", scene.Log[^1].EndsWith("is over: stopped by hand", StringComparison.Ordinal));
    }

    // ---- drawn above the ground ----

    /// <summary> The user in high shoes, she in lower ones: the two meet as the animation has them, but where she stands on her own feet in it she stays on the ground. </summary>
    private static void AnimHeels(string root)
    {
        // The second of the hug is held up in it, the first stands.
        root = Path.Combine(root, "heels");
        MadeUpMods(Path.Combine(root, "mods"));
        File.WriteAllBytes(Path.Combine(root, "mods", AnimHug, "j_pose02.pap"), AnimPap(new Vector3(0f, 0.3f, 0.15f), 180f, 2f, 0.03f));
        (float Held, float Stands, float Rises, bool Swapped) Heights(float heels, float theirs)
        {
            using var scene = new AnimScene(root) { Heels = heels, TheirHeels = theirs };
            float Apart() => scene.Hips(scene.Lina).Y - scene.Hips(scene.Aria).Y;
            float Ground() => scene.Lina.Character.WorldNow("n_root").Y - theirs - scene.At.Y;
            scene.Click(AnimHug);
            scene.Run(1.5f);
            var held = Apart();
            var (last, rises) = (Ground(), 0f);
            scene.Each = () => (rises, last) = (MathF.Max(rises, MathF.Abs(Ground() - last)), Ground());
            scene.Service.Swap();
            var swapped = scene.Until(() => !scene.Layer.OnFeet("Lina Faye"), 60) >= 0 && scene.Until(() => scene.Layer.OnFeet("Lina Faye"), 600) >= 0;
            scene.Run(1.5f);
            return (held, Ground(), rises, swapped);
        }

        var (bare, raised) = (Heights(0f, 0f), Heights(0.08f, 0.03f));
        AnimCheck(FormattableString.Invariant($"the user is drawn 8 cm above the ground and she 3: held up in it, she is as high against the user as without shoes ({(raised.Held - bare.Held) * 1000f:F1} mm otherwise)"), MathF.Abs(raised.Held - bare.Held) < 0.001f);
        AnimCheck(FormattableString.Invariant($"the parts swapped, she stands on her own feet and her place is on the ground ({raised.Stands * 1000f:F1} mm above it), where she goes softly ({raised.Rises * 1000f:F1} mm in a frame)"),
            bare.Swapped && raised.Swapped && MathF.Abs(raised.Stands) < 0.0005f && raised.Rises is > 0.0005f and < 0.004f);
    }

    // ---- every way it ends by itself ----

    /// <summary> Why it ended, as Overview says it. </summary>
    private static readonly Dictionary<string, string> EndedWords = new(StringComparer.Ordinal)
    {
        ["you moved"] = "you moved", ["you jump"] = "you jumped", ["you are on a mount"] = "you are on a mount", ["you are in a fight"] = "you are in a fight", ["you are in PvP"] = "you are in PvP",
        ["you are knocked out"] = "you are knocked out", ["a cutscene"] = "a cutscene began", ["you began an emote (Dance)"] = "you began an emote", ["you began an emote"] = "you began an emote",
        ["a change of zone"] = "you changed zones", ["the other one was sent away"] = "Lina was sent home", ["the other one is not drawn"] = "Lina is gone", ["your character is not drawn"] = "you were not drawn",
        ["Entwine is off"] = "Entwine was off", ["another plugin plays an animation on one of the two"] = "another plugin plays an animation", ["a body that takes no part in animations"] = "",
    };

    /// <summary> Play again on Overview, through the plugin's own service: what ended by a step plays once more with whom it was, and is forgotten once somebody else is picked. </summary>
    private static void AnimAgain(string root)
    {
        using var scene = new AnimScene(root);
        var plays = scene.Click(AnimHug);
        scene.Run(0.8f);
        var none = scene.Service.Last;
        scene.At += new Vector3(0f, 0f, 0.5f);
        var over = scene.Until(() => scene.Service.State == AnimState.Nothing, 330) >= 0;
        scene.Run(1f);
        var last = scene.Service.Last;
        AnimCheck($"again: nothing while the first one plays, then what ended, with whom and why ({last}), {scene.Service.LastAgo:F1} s ago", plays && over && none == null
            && last is { Picture.Title: AnimHug, With.Name: "Lina Faye", Why: "you moved" } && scene.Service.LastAgo is > 0.5f and < 4f && scene.Service.Shown == null && scene.Service.Refused.Length == 0);

        // As from Overview, with the tab closed.
        scene.Main.Show(MainWindow.Tab.Overview);
        scene.Run(3f);
        var not = scene.Service.WhyNotAgain;
        scene.Service.Again();
        var again = scene.Until(() => scene.Layer.Plays, 600) >= 0;
        scene.Run(1f);
        AnimCheck($"again: it plays once more with her, with the tab closed (\"{not}\", \"{scene.Service.Words}\")", not.Length == 0 && again && scene.Service is { State: AnimState.Playing, Now.Name: AnimHug, With.Name: "Lina Faye", Shown.Title: AnimHug });

        scene.Service.Stop();
        scene.Run(1f);
        AnimCheck($"again: ended by hand there is no reason to give ({scene.Service.Last?.Why.Length})", scene.Service.Last is { Why: "", Picture.Title: AnimHug });
        scene.Service.Pick(AnimPerson.Nobody);
        AnimCheck("again: with somebody else picked it is forgotten", scene.Service.Last == null);
    }

    private static void AnimEndings(string root)
    {
        var held = new HeldActor(5, 0x15000);
        foreach (var (what, does, says, name) in new (string, Action<AnimScene>, string, string)[]
        {
            ("the user walks", s => s.At += new Vector3(0f, 0f, 2.4f * AnimScene.Dt), "you moved", AnimHug),
            ("the user is moved slowly, as by a push", s => s.At += new Vector3(0.6f * AnimScene.Dt, 0f, 0f), "you moved", AnimHug),
            ("the user jumps", s => s.Game.Conditions.Add(ConditionFlag.Jumping), "you jump", AnimHug),
            ("the user mounts", s => s.Game.Conditions.Add(ConditionFlag.Mounted), "you are on a mount", AnimHug),
            ("a fight", s => s.Game.Conditions.Add(ConditionFlag.InCombat), "you are in a fight", AnimHug),
            ("PvP", s => s.Game.InPvp = true, "you are in PvP", AnimHug),
            ("the user falls", s => s.Game.Conditions.Add(ConditionFlag.Unconscious), "you are knocked out", AnimHug),
            ("a cutscene", s => s.Game.Conditions.Add(ConditionFlag.WatchingCutscene), "a cutscene", AnimHug),
            ("a looping emote of the user's own", s => s.Aria.Member.LoopName = "Dance", "you began an emote (Dance)", AnimHug),
            ("an emote of the user's own that is over by itself", s => s.Aria.Member.EmoteTimeline = 706, "you began an emote", AnimHug),
            ("a change of zone", s => Tell(s, "OnZone", 5u), "a change of zone", AnimHug),
            ("a logout", s => Tell(s, "OnLogout", 0, 0), "you logged out", AnimHug),
            ("the companion is dismissed", s => s.Game.Companions.Pretend!["Lina Faye"] = default, "the other one was sent away", AnimHug),
            ("the companion is not drawn for long", s => s.Lina.Member.Present = false, "the other one is not drawn", AnimHug),
            ("the user is not drawn for long", s => s.Aria.Member.Present = false, "your character is not drawn", AnimHug),
            ("Entwine goes off", s => s.Game.Config.Enabled = false, "Entwine is off", AnimHug),
            ("adult content goes off, with one for adults", s => s.Game.Config.AdultContent = false, "adult content is off", AnimJoined),
            ("another plugin takes the companion", s => s.Game.Plugin.Tools.HoldAnimation([held], true), "another plugin plays an animation on one of the two", AnimHug),
            ("the companion becomes a body that takes no part", s => s.Lina.Member.Runtime.NoAdult = true, "a body that takes no part in animations", AnimHug),
            ("the user does", s => s.Aria.Member.Runtime.NoAdult = true, "a body that takes no part in animations", AnimHug),
        })
        {
            using var scene = new AnimScene(root);
            var plays = scene.Click(name);
            scene.Run(0.8f);
            var goesOn = scene.Playing == name;
            scene.Each = () => does(scene);
            var frames = scene.Until(() => scene.Service.State == AnimState.Nothing, 330);
            scene.Each = null;
            scene.Run(3f);
            var last = scene.Service.Last;
            AnimCheck($"it ends: {what}, and Overview says why (\"{last?.Why}\")", EndedWords.TryGetValue(says, out var words) ? last?.Why == words && last.With.Name == "Lina Faye" : last == null);
            AnimCheck($"it ends: {what}, after {frames} frames (\"{scene.Log.LastOrDefault(l => l.Contains("is over", StringComparison.Ordinal))}\") {scene.Left}",
                plays && goesOn && frames is >= 0 and < 320 && scene.Log.Any(l => l.EndsWith($"is over: {says}", StringComparison.Ordinal)) && !scene.Layer.Shows
                && (!scene.Aria.Member.Present || scene.Aria.Character.PoseIsUntouched(out _)) && (!scene.Lina.Member.Present || scene.Lina.Character.PoseIsUntouched(out _)) && scene.Game.Companions.WithYouNow.Length == 0);
        }

        static void Tell(AnimScene scene, string what, params object[] with)
            => typeof(AnimService).GetMethod(what, BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(scene.Service, with);
    }

    // ---- what it does not end by ----

    private static void AnimGoesOn(string root)
    {
        using (var scene = new AnimScene(root))
        {
            scene.Click(AnimHug);
            scene.Run(1f);
            var clock = scene.Layer.Clock;
            scene.Lina.Member.Present = false;
            scene.Run(1.5f);
            var alone = scene.Playing == AnimHug && !scene.Aria.Character.PoseIsUntouched(out _);
            scene.Lina.Member.Present = true;
            scene.Frame();
            scene.Frame();
            var there = scene.OffSpot(scene.Lina).Z;
            AnimCheck(FormattableString.Invariant($"a redraw of a second and a half: it goes on, and she is back in the middle of it at once (hips at {there:F3} m, {scene.Layer.Clock - clock:F2} s later)"),
                alone && scene.Playing == AnimHug && MathF.Abs(there - 0.15f) < 0.04f && scene.Layer.Clock - clock > 1.4);

            scene.Aria.Member.Present = false;
            scene.Run(1f);
            scene.Aria.Member.Present = true;
            scene.Run(0.2f);
            AnimCheck("the same with the user's own body", scene.Playing == AnimHug && MathF.Abs(scene.OffSpot(scene.Aria).Z + 0.15f) < 0.04f);

            scene.Aria.Member.LoopName = "emote #91";
            scene.Game.Config.AdultContent = false;
            scene.Yaw += 30f;
            scene.Run(1f);
            AnimCheck($"a standing pose the game takes up by itself, adult content off and a turn on the spot end nothing everyday; she turns with the user ({MathF.Abs(scene.Faces(scene.Lina)):F0} degrees)",
                scene.Playing == AnimHug && MathF.Abs(MathF.Abs(scene.Faces(scene.Lina)) - 180f) < 1f);
        }

        using (var scene = new AnimScene(root))
        {
            // An emote that goes on from before the click is no wish for anything else, neither is its end.
            scene.Aria.Member.LoopName = "Sit";
            scene.Click(AnimHug);
            scene.Run(1f);
            scene.Aria.Member.LoopName = string.Empty;
            scene.Run(1f);
            var on = scene.Playing == AnimHug;
            scene.Aria.Member.LoopName = "Sit";
            scene.Run(0.1f);
            AnimCheck("an emote from before the click goes on under it and may end; begun again it ends the animation", on && scene.Service.State == AnimState.Nothing);
        }

        using (var scene = new AnimScene(root))
        {
            // Setting off ends it, and until it has let go nothing takes the two for walkers: the pace would let go of them for that.
            scene.Click(AnimHug);
            scene.Run(1f);
            var (walked, moving) = (false, false);
            scene.Each = () =>
            {
                scene.At += new Vector3(0f, 0f, 1.2f * AnimScene.Dt);
                walked |= scene.Aria.Member is { Walks: true, Runtime.Animated: true };
                moving |= scene.Aria.Member is { Moving: true, Runtime.Animated: true };
            };
            scene.Run(0.5f);
            AnimCheck("walking off is seen, and only by what ends it", walked && !moving && scene.Service.State == AnimState.Nothing && scene.Aria.Member.Moving);
            scene.Each = null;
        }

        using (var scene = new AnimScene(root))
        {
            scene.Click(AnimHug);
            scene.Run(1f);
            // Another body after a redraw: larger, so the same movement is made to measure again.
            var taller = AnimBones(801, false);
            for (var i = 0; i < taller.Rest.Length; i++)
                taller.Rest[i] = taller.Rest[i] with { Translation = taller.Rest[i].Translation * 1.15f };
            var before = scene.Log.Count;
            scene.Lina.Character.Dispose();
            typeof(Body).GetProperty(nameof(Body.Character));
            typeof(Body).GetField(nameof(Body.Character))!.SetValue(scene.Lina, AnimFake(taller, scene.At, scene.Yaw, 1.1f));
            var refits = scene.Until(() => scene.Log.Skip(before).Any(l => l.Contains("made to measure anew", StringComparison.Ordinal)), 200);
            scene.Run(0.5f);
            Thread.Sleep(50);
            scene.Run(1f);
            AnimCheck($"she is redrawn as a larger body: made to measure anew after {refits} frames, once, and it goes on", refits > 0 && scene.Playing == AnimHug && !scene.Layer.Another && scene.Log.Skip(before).Count(l => l.Contains("made to measure anew", StringComparison.Ordinal)) == 1);
        }

        using (var scene = new AnimScene(root))
        {
            scene.Click(AnimHug);
            scene.Run(1f);
            var broke = false;
            scene.Each = () =>
            {
                if (!broke)
                    scene.Layer.Fail("made to fail");
                broke = true;
            };
            scene.Run(3f);
            scene.Each = null;
            AnimCheck($"an error in it ends it, and only it (\"{scene.Service.WhyNot(scene.Service.Tiles[0])}\")", scene.Service.State == AnimState.Nothing && scene.Untouched && scene.Service.WhyNot(scene.Service.Tiles[0]).Length > 0 && scene.Game.Deformer.Fault == null);
        }
    }

    // ---- the pace, and what leaves the two alone ----

    private static void AnimPaced(string root)
    {
        using var scene = new AnimScene(root);
        var (intimate, tools, pace) = (scene.Game.Plugin.Intimate, scene.Game.Plugin.Tools, new NotedPace());
        intimate.Pace = pace;
        var plays = scene.Click(AnimJoined);
        scene.Frame();
        var (aria, lina) = (scene.Aria.Member.Runtime, scene.Lina.Member.Runtime);
        AnimCheck($"one made for an opening: whoever goes in is told which, as another plugin's animation would (\"{aria.AskAt}\")", plays && ReferenceEquals(aria.AskIn, lina) && aria.AskAt == PartTemplates.Vagina && lina.AskIn == null);
        var began = scene.Until(() => intimate.State.Active, 400);
        AnimCheck($"the two meet, and intimate mode begins by itself after {began} frames, as with an animation mod", began >= 0 && LinkEngine.IntimateLinkOf(aria).In);
        intimate.Draw();
        double Rate()
        {
            var clock = scene.Layer.Clock;
            scene.Run(1f);
            return scene.Layer.Clock - clock;
        }

        scene.Run(0.5f);
        var usual = Rate();
        intimate.View.Slower?.Invoke();
        intimate.View.Slower?.Invoke();
        scene.Run(1.5f);
        var slow = Rate();
        intimate.Draw();
        var last = pace.Written[^1];
        AnimCheck(FormattableString.Invariant($"Slower twice: this animation's own clock goes at x{slow:F2} instead of x{usual:F2}, the same for both; the speed of the game's animations is left alone, and the menu has nothing to complain of (\"{intimate.View.Note}\")"),
            Math.Abs(usual - 1.0) < 0.02 && Math.Abs(slow - IntimatePace.Speeds[1]) < 0.03 && !last.Own.Paced && !last.Partner.Paced && intimate.View.Note.Length == 0);

        var view = tools.ViewOf(tools.Who("Lina Faye"));
        view.LineUp.Toggle?.Invoke();
        view.Sync?.Invoke();
        scene.Run(0.2f);
        view = tools.ViewOf(tools.Who("Lina Faye"));
        AnimCheck($"Sync and Line up leave the two alone and say why (\"{view.SyncTip}\", \"{view.LineUp.LineUpTip()}\"); Adjust goes on top of it", !view.MaySync && view.LineUp is { May: true, On: true, InAnimation: true } && view.LineUp.LineUpTip() == AnimLayer.Words);
        view.LineUp.Toggle?.Invoke();

        scene.Service.Stop();
        intimate.Leave();
        scene.Run(1.5f);
        AnimCheck("over: nobody is told of an opening any more, the pace lets go, and Line up may be pressed again", aria.AskIn == null && MathF.Abs(scene.Layer.Speed - 1f) < 0.01f && tools.ViewOf(tools.Who("Lina Faye")).LineUp.May);

        // The speed the user set for their own animations counts here as well, for both.
        scene.Game.Config.SetupFor("Aria Vale").AnimSpeed = 0.5f;
        scene.Click(AnimHug);
        scene.Run(1f);
        AnimCheck(FormattableString.Invariant($"the speed set on Body goes for it too (x{Rate():F2}), and the game's own animation under it is left as it is"), Math.Abs(Rate() - 0.5) < 0.02 && !tools.SpeedAsked);
        scene.Game.Config.SetupFor("Aria Vale").AnimSpeed = 1f;

        // A hand of the user's on a thing in the world: told to pairs, but not while an animation is laid on them, as pairs see none of it.
        scene.Service.Stop();
        scene.Run(1f);
        var (told, serial) = (0, 40);
        scene.Game.Deformer.HeldThing = (_, _, _, _, _, _) => told++;
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, scene.Yaw * MathF.PI / 180f);
        Vector3 Own(float x, float y, float z) => Vector3.Transform(new Vector3(x, y, z), turn);
        int Asks(float seconds)
        {
            var had = told;
            for (var k = 0; k < seconds * 60f; k++)
            {
                lock (scene.Game.Deformer.Gate)
                    scene.Game.Deformer.AskThing(scene.Aria.Member, true, false, serial, new WorldPlace(scene.At + Own(-0.25f, 1.2f, 0.42f), Own(0f, 0f, -1f), Vector3.UnitY));
                scene.Frame();
            }

            return told - had;
        }

        var before = Asks(2f);
        scene.Click(AnimHug);
        scene.Run(0.5f);
        serial++;
        var during = Asks(1.5f);
        AnimCheck($"a hand on a thing is told to pairs ({before} times), and not while an animation is laid on the user ({during})", before > 30 && during == 0);
        scene.Game.Deformer.HeldThing = null;

        // Lined up before: the click ends that, and she goes on from where she was.
        scene.Service.Stop();
        scene.Run(1f);
        tools.ViewOf(tools.Who("Lina Faye")).LineUp.Toggle?.Invoke();
        scene.Run(0.5f);
        var lined = tools.LineUpWith("Lina Faye") is { On: true };
        scene.Click(AnimHug);
        scene.Run(0.5f);
        AnimCheck("lined up before the click: that ends, as the animation places her", lined && tools.LineUpWith("Lina Faye") is { On: false } && scene.Playing == AnimHug && !tools.LineUpShowing);
    }

    // ---- with whom ----

    private static void AnimPeople(string root)
    {
        using (var scene = new AnimScene(root))
        {
            var asked = (Queue<Action>)typeof(CompanionService).GetField("asked", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(scene.Game.Companions)!;
            AnimCheck($"who there is: those out first, then those at home, then nobody, and no other player ({string.Join(", ", scene.Service.People.Select(p => $"{p.Name} {p.Joins}"))})",
                scene.Service.People.SequenceEqual([new AnimPerson("Lina Faye", AnimJoins.AtOnce), new AnimPerson("Tali Moon", AnimJoins.Summoned), AnimPerson.Nobody]));

            // Tali is at home: picked in the tab's own menu, then the click has her summoned.
            scene.Hand.Click(scene.Hand.Seen.Who);
            scene.Hand.Frames(2);
            scene.Hand.Click(Hand.RowUnder(scene.Hand.Seen.Who, 1));
            scene.Frame();
            asked.Clear();
            scene.Hand.Frames(2);
            scene.Hand.Click(scene.Hand.On(AnimHug));
            scene.Frame();
            var waits = scene.Service is { State: AnimState.Waiting, Words: "Waiting for Tali" } && asked.Count == 1;
            scene.Game.Companions.Pretend!["Tali Moon"] = new(true, false, false, CompanionMode.Following, false, string.Empty);
            scene.Run(3f);
            var stillWaits = scene.Service.State == AnimState.Waiting && scene.Untouched;
            var tali = scene.Comes("Tali Moon", 6, scene.At + new Vector3(1f, 0f, 0f), 1401);
            scene.Game.Config.SetupFor("Tali Moon").Hugs = false;
            scene.Game.Companions.Pretend["Tali Moon"] = Following with { Unseen = true };
            scene.Run(0.5f);
            var unseen = scene.Service.State == AnimState.Waiting;
            scene.Game.Companions.Pretend["Tali Moon"] = Following;
            var plays = scene.Until(() => scene.Layer.Plays, 900) >= 0;
            scene.Run(1f);
            AnimCheck($"a companion at home is summoned first and waited for, until it shows; then the two play (hips at {scene.OffSpot(tali).Z:F3} m), and Lina is left alone",
                waits && stillWaits && unseen && plays && scene.Service.Words == $"{AnimHug} with Tali Moon" && MathF.Abs(scene.OffSpot(tali).Z - 0.15f) < 0.04f && scene.Lina.Character.PoseIsUntouched(out _));

            // Somebody else picked while it plays: it ends, and with the other one it begins from where each stands.
            var most = 0f;
            Vector3[] last = [];
            scene.Each = () =>
            {
                var now = scene.Goes(scene.Aria, scene.Lina, tali);
                for (var i = 0; i < last.Length; i++)
                    most = MathF.Max(most, Vector3.Distance(now[i], last[i]));
                last = now;
            };
            scene.Service.Pick(scene.Service.People[0]);
            var stopped = scene.Service.State == AnimState.Nothing;
            scene.Service.Play(scene.Service.Tiles.First(t => t.Name == AnimHug));
            scene.Until(() => scene.Layer.Playing("Lina Faye") != null, 900);
            scene.Run(1f);
            AnimCheck(FormattableString.Invariant($"another one picked at once after that: Tali goes back, Lina comes, and nobody snaps ({most * 1000f:F0} mm in a frame at the most)"),
                stopped && scene.Playing == AnimHug && tali.Character.PoseIsUntouched(out _) && MathF.Abs(scene.OffSpot(scene.Lina).Z - 0.15f) < 0.04f && most < 0.13f && scene.Game.Config.AnimWith == "Lina Faye");
        }

        using (var scene = new AnimScene(root))
        {
            // She is dismissed in the middle of it. Her place in it is free again for Tali.
            scene.Click(AnimHug);
            scene.Run(1f);
            scene.Leaves(scene.Lina);
            scene.Run(0.5f);
            var over = scene.Service.State == AnimState.Nothing;
            scene.Run(0.5f);
            var tali = scene.Comes("Tali Moon", 6, scene.At + new Vector3(1f, 0f, 0f));
            scene.Game.Config.SetupFor("Tali Moon").Hugs = false;
            scene.Game.Companions.Pretend!["Tali Moon"] = Following;
            scene.Run(0.1f);
            var with = scene.Service.With.Name;
            var plays = scene.Click(AnimHug);
            scene.Run(1f);
            AnimCheck($"dismissed in the middle of it: over at once, the next one out is offered ({with}), and plays", over && with == "Tali Moon" && plays && scene.Layer.Playing("Tali Moon") != null && MathF.Abs(scene.OffSpot(tali).Z - 0.15f) < 0.04f);
        }

        using (var scene = new AnimScene(root))
        {
            scene.Service.Pick(AnimPerson.Nobody);
            var plays = scene.Click(AnimHug);
            scene.Run(1f);
            AnimCheck($"with nobody only the user's part plays (\"{scene.Service.Words}\")", plays && scene.Service.Words == AnimHug && MathF.Abs(scene.OffSpot(scene.Aria).Z + 0.15f) < 0.04f && scene.Lina.Character.PoseIsUntouched(out _) && scene.Game.Companions.WithYouNow.Length == 0);
            scene.Service.Pick(scene.Service.People[0]);
            scene.Click(AnimHug);
            scene.Run(0.5f);
            AnimCheck("and then with her after all", scene.Playing == AnimHug && scene.Layer.Playing("Lina Faye") != null);
        }

        using (var scene = new AnimScene(root))
        {
            scene.Lina.Member.Runtime.NoAdult = true;
            scene.Run(0.1f);
            scene.Hand.Frames(2);
            AnimCheck($"a companion whose body takes no part is not offered ({string.Join(", ", scene.Service.People.Select(p => p.Name))})", scene.Service.People.All(p => p.Name != "Lina Faye") && scene.Service.With.Name != "Lina Faye");
            scene.Aria.Member.Runtime.NoAdult = true;
            scene.Run(0.1f);
            scene.Hand.Frames(2);
            AnimCheck($"a user whose body takes no part gets nothing at all (\"{scene.Hand.Seen.Quiet}\")", scene.Service.Tiles.Count == 0 && scene.Hand.Seen.Tiles.Count == 0 && scene.Hand.Seen.Quiet.Length > 0);
        }

    }

    // ---- the parts, another animation, hearts ----

    private static void AnimParting(string root)
    {
        using var scene = new AnimScene(root, kept: "kept-too");
        scene.Click(AnimHug);
        scene.Run(1f);
        var mine = scene.Service.Mine(scene.Service.Now!);
        var (most, last) = (0f, Array.Empty<Vector3>());
        scene.Each = () =>
        {
            var now = scene.Goes(scene.Aria, scene.Lina);
            for (var i = 0; i < last.Length; i++)
                most = MathF.Max(most, Vector3.Distance(now[i], last[i]));
            last = now;
        };
        var clock = scene.Layer.Clock;
        var others = scene.Service.Tiles.Where(t => t.Name != AnimHug).Select(scene.Service.Mine).ToArray();
        scene.Hand.Frames(30);
        scene.Hand.Click(scene.Hand.Seen.Swap);
        var said = scene.Service.Mine(scene.Service.Now!);
        scene.Until(() => scene.OffSpot(scene.Aria).Z > 0.1f, 400);
        scene.Run(0.6f);
        AnimCheck(FormattableString.Invariant($"the swap sign: the two change parts (hips at {scene.OffSpot(scene.Aria).Z:F3} and {scene.OffSpot(scene.Lina).Z:F3} m), nobody snaps ({most * 1000f:F0} mm in a frame) and the clock goes on"),
            mine == 0 && said == 1 && MathF.Abs(scene.OffSpot(scene.Aria).Z - 0.15f) < 0.04f && MathF.Abs(scene.OffSpot(scene.Lina).Z + 0.15f) < 0.04f && most < 0.09f && scene.Layer.Clock > clock + 0.5);
        AnimCheck("that is kept for this animation, and no other one turns round with it",
            scene.Game.Config.AnimParts is { Count: 1 } kept && kept[scene.Service.Now!.Id] == 1 && scene.Service.Tiles.Where(t => t.Name != AnimHug).Select(scene.Service.Mine).SequenceEqual(others));

        // Another one in place of it, while it plays: no way back between them, and she never leaves the spot.
        (most, last) = (0f, []);
        var (left, stood) = (false, scene.At);
        var each = scene.Each;
        scene.Each = () =>
        {
            each();
            left |= Vector3.Distance(scene.Lina.Character.WorldNow("n_root"), stood) > 1e-4f || scene.Aria.Character.PoseIsUntouched(out _);
        };
        var plays = scene.Click(AnimBench);
        scene.Run(1f);
        AnimCheck(FormattableString.Invariant($"another one clicked while it plays takes its place (hips {scene.OffSpot(scene.Aria).X:F2} and {scene.OffSpot(scene.Lina).X:F2} m to the side), with no way home between and no snap ({most * 1000f:F0} mm in a frame)"),
            plays && MathF.Abs(MathF.Abs(scene.OffSpot(scene.Aria).X) - 0.16f) < 0.03f && scene.OffSpot(scene.Aria).X * scene.OffSpot(scene.Lina).X < 0f && !left && most < 0.07f && scene.Layer.Clock < 2.0);
        scene.Each = null;

        // Two clicks right after each other: the second is on the one that still plays, so nothing changes.
        clock = scene.Layer.Clock;
        scene.Service.Play(scene.Service.Tiles.First(t => t.Name == AnimHug));
        scene.Service.Play(scene.Service.Tiles.First(t => t.Name == AnimBench));
        scene.Run(0.3f);
        Thread.Sleep(100);
        scene.Run(0.3f);
        AnimCheck("another one clicked, and at once the one that plays again: that goes on where it is", scene.Playing == AnimBench && scene.Layer.Clock > clock + 0.5 && MathF.Abs(MathF.Abs(scene.OffSpot(scene.Aria).X) - 0.16f) < 0.03f);
        scene.Click(AnimHug);
        scene.Run(0.6f);
        AnimCheck("the first one again: the parts are as they were swapped", scene.OffSpot(scene.Aria).Z > 0.1f);

        // By what the two are, where nobody swapped: a role that was picked wins over what the body has.
        var joined = scene.Service.Tiles.First(t => t.Name == AnimJoined);
        scene.Game.Config.AnimParts = null;
        var body = scene.Service.Mine(joined);
        var (his, hers) = (scene.Game.Config.SetupFor("Aria Vale"), scene.Game.Config.SetupFor("Lina Faye"));
        (his.Role, his.RoleGuessed, hers.Role, hers.RoleGuessed) = (PlayRole.Receive, false, PlayRole.Give, false);
        scene.Run(2.5f);
        AnimCheck($"who takes which part: by the bodies ({body}), and a role that was picked wins ({scene.Service.Mine(joined)})", body == 0 && scene.Service.Mine(joined) == 1);
        var hug = scene.Service.Tiles.First(t => t.Name == AnimHug);
        AnimCheck("the colours go by the same: who picked Receiver has the receiver's in the line on top, in the everyday one that plays and in one for adults",
            !scene.Service.Gives(null) && !scene.Service.Gives(hug) && !scene.Service.Gives(joined));

        // Hearts, in the tab, kept, and first in the list.
        scene.Service.Stop();
        scene.Hand.Frames(2);
        scene.Hand.Click(scene.Hand.Heart(AnimHug));
        AnimCheck("a heart puts it first, and is kept", scene.Service.Tiles[0].Name == AnimHug && scene.Game.Config.AnimHearts is [var heart] && heart == scene.Service.Tiles[0].Id);
        scene.Game.Config.AdultContent = false;
        AnimCheck($"with adult content off none for adults is there ({string.Join(", ", scene.Service.Tiles.Select(t => t.Name))})", scene.Service.Tiles.Count == 3 && scene.Service.Tiles.All(t => !t.Adult));
        var list = scene.Service.Tiles;
        scene.Run(1f);
        AnimCheck("the list is the very same until something changes", ReferenceEquals(list, scene.Service.Tiles));

        using var again = new AnimScene(root, kept: "kept-too");
        AnimCheck("the next time the mods are known already", again.Service.Tiles.Count == 4);
    }

    // ---- when nothing can be played ----

    private static void AnimNotNow(string root)
    {
        using var scene = new AnimScene(root);
        var tile = scene.Service.Tiles.First(t => t.Name == AnimHug);
        string Why(Action change, Action back)
        {
            change();
            scene.Run(0.1f);
            var why = scene.Service.WhyNot(tile);
            scene.Service.Play(tile);
            why += scene.Service.State == AnimState.Nothing ? string.Empty : " but it plays";
            back();
            scene.Run(0.1f);
            return why;
        }

        var said = new[]
        {
            Why(() => scene.Game.Conditions.Add(ConditionFlag.InCombat), scene.Game.Conditions.Clear), Why(() => scene.Game.Conditions.Add(ConditionFlag.Mounted), scene.Game.Conditions.Clear),
            Why(() => scene.Game.InPvp = true, () => scene.Game.InPvp = false), Why(() => scene.Game.Config.Enabled = false, () => scene.Game.Config.Enabled = true),
            Why(() => scene.Aria.Member.Present = false, () => scene.Aria.Member.Present = true),
            Why(() => scene.Game.Plugin.Tools.HoldAnimation([new HeldActor(0, 0x10000)], true), () => scene.Game.Plugin.Tools.HoldAnimation([], false)),
        };
        AnimCheck($"a tile says why it cannot be played now, and a click does nothing ({string.Join(" ", said)})",
            said.SequenceEqual(["Not in a fight.", "Not on a mount.", "Not in PvP.", "Entwine is off.", "Not while your character is not there.", AnimHold.Words]) && scene.Service.WhyNot(tile).Length == 0);

        // A click while walking: it begins once the user stands.
        var walks = true;
        scene.Each = () => scene.At += walks ? new Vector3(0f, 0f, 2.4f * AnimScene.Dt) : Vector3.Zero;
        scene.Run(0.5f);
        scene.Service.Play(tile);
        Thread.Sleep(100);
        scene.Run(1f);
        var waited = scene.Service.Now == tile && !scene.Layer.Plays;
        walks = false;
        var begins = scene.Until(() => scene.Layer.Plays, 200) >= 0;
        scene.Run(1f);
        AnimCheck("clicked while walking it begins once the user stands, there", waited && begins && scene.Playing == AnimHug && MathF.Abs(scene.OffSpot(scene.Lina).Z - 0.15f) < 0.04f);

        // A file that went away since the list was made.
        scene.Service.Stop();
        scene.Run(1f);
        var bench = scene.Service.Tiles.First(t => t.Name == AnimBench);
        var file = Path.Combine(root, "mods", AnimBench, "s_pose02.pap");
        File.Move(file, file + ".gone");
        scene.Service.Play(bench);
        scene.Until(() => scene.Service.State == AnimState.Nothing, 300);
        File.Move(file + ".gone", file);
        AnimCheck($"a file that is gone meanwhile: nothing plays, the tile says so (\"{scene.Service.WhyNot(bench)}\"), and the others still play", scene.Service.State == AnimState.Nothing && scene.Service.WhyNot(bench).Length > 0 && scene.Service.WhyNot(tile).Length == 0);

        // The whole folder went away, as with a drive, and is there again: the list is the very same one, and so what was clicked meanwhile can be clicked again.
        var folder = Path.Combine(root, "mods");
        var before = scene.Service.Tiles;
        Directory.Move(folder, folder + " away");
        scene.Run(6f);
        Thread.Sleep(200);
        scene.Service.Play(tile);
        scene.Until(() => scene.Service.State == AnimState.Nothing, 300);
        var away = scene.Service.WhyNot(tile);
        Directory.Move(folder + " away", folder);
        scene.Run(6f);
        Thread.Sleep(200);
        AnimCheck($"clicked while the mods' folder was away (\"{away}\"): once it is back it can be played", away.Length > 0 && ReferenceEquals(before, scene.Service.Tiles) && scene.Service.WhyNot(tile).Length == 0 && scene.Service.WhyNot(bench).Length == 0);

        using var none = new AnimScene(Path.Combine(root, "nowhere"));
        AnimCheck($"with the mods' folder away that is said, and not that there are none (\"{none.Service.Problem}\")", none.Service.Problem.Contains("folder", StringComparison.Ordinal) && none.Service.Tiles.Count == 0 && !none.Service.Ready);
        var game = new FakeGame();
        game.LogIn("Aria Vale");
        using var without = new AnimService(game.Plugin, Path.Combine(root, "none")) { ModsFolder = () => null };
        _ = without.Tiles;
        without.Tick();
        AnimCheck($"without Penumbra there is one line and nothing breaks (\"{without.Problem}\")", without.Problem.Contains("Penumbra", StringComparison.Ordinal) && without.Tiles.Count == 0 && !without.Ready);
    }

    // ---- the good shot ----

    /// <summary> The shot by its button on the tab: of the two in the animation with no round at all, for as long as one plays, and through group pose. </summary>
    private static void AnimShot(string root)
    {
        using var scene = new AnimScene(root);
        var (shot, shots, look) = (scene.Game.Shot, scene.Game.Plugin.Shots, new ShotLook());
        (scene.Game.Config.AdultContent, scene.Game.Config.IntimateMode) = (true, false);
        scene.Hand.Frames(2);
        AnimCheck("shot: while nothing plays there is no button for it, and it does not come on", scene.Hand.Seen.Shot == default && shots.Set(true, "a check").Length > 0 && !shot.On);

        AnimCheck("shot: one plays", scene.Click(AnimHug));
        scene.Hand.Frames(2);
        var (at, end, tools) = (scene.Hand.Seen.Shot, scene.Hand.Seen.End, scene.Hand.Seen.Tools);
        scene.Hand.Click(at);
        scene.Hand.Frames(2);
        AnimCheck($"shot: its button is beside Stop and switches it on ({at.X:F0} of {end.X:F0})", shot.On && at.X < end.X - 20f && tools.Y < at.Y - 20f);
        AnimCheck("shot: nothing else moved for that", scene.Hand.Seen.Shot == at && scene.Hand.Seen.End == end && scene.Hand.Seen.Tools == tools);

        // Both are in it, as they are drawn, with no round to say who the other is.
        scene.Run(1.5f);
        void Films(float seconds)
        {
            for (var k = 0; k < (int)(seconds * 60f); k++)
            {
                scene.Run(1f / 60f);
                if (scene.Game.Deformer.Shown is { } now)
                    look.Follow(now, 1f / 60f);
                look.View();
            }
        }

        bool Shows(Body body)
        {
            var there = Vector3.Transform(scene.Hips(body), look.View());
            return there.Z < -0.5f && MathF.Abs(there.X / there.Z) < 0.7f && MathF.Abs(there.Y / there.Z) < 0.4f;
        }

        Films(1f);
        var sight = scene.Game.Deformer.Shown;
        AnimCheck($"shot: of the two of them, whole, as it is one for everybody ({sight?.Two != null}, {sight?.Whole})", sight is { Two: not null, Whole: true, Going: false } && Shows(scene.Aria) && Shows(scene.Lina));
        AnimCheck("shot: the bodies are where they are drawn", Vector3.Distance(sight!.Value.One.At[ShotBody.Hips], scene.Hips(scene.Aria)) < 0.02f && Vector3.Distance(sight.Value.Two!.At[ShotBody.Hips], scene.Hips(scene.Lina)) < 0.02f);

        // On to another one: the same shot, and it knows that it is another.
        var turn = sight.Value.Turn;
        var other = scene.Service.Tiles.First(t => t.Name != AnimHug && t.People == 2 && scene.Service.WhyNot(t).Length == 0).Name;
        var on = true;
        scene.Each = () => on &= shot.On;
        AnimCheck($"shot: another one plays ({other})", scene.Click(other));
        Films(2f);
        scene.Each = null;
        AnimCheck($"shot: it goes on from the one to the other, and has another number for it ({turn}, {scene.Game.Deformer.Shown?.Turn})", on && shot.On && scene.Game.Deformer.Shown is { } then && then.Turn != turn);

        // Into group pose with it and out again: the companion is made anew, the user is not there for a while, and the game says cutscene.
        on = true;
        scene.Each = () => on &= shot.On;
        scene.Game.Conditions.Add(ConditionFlag.WatchingCutscene);
        scene.Run(0.1f);
        scene.Game.GPosing = true;
        scene.Game.Companions.Pretend!["Lina Faye"] = new(false, true, false, CompanionMode.Following, false, string.Empty);
        scene.Lina.Member.Present = scene.Aria.Member.Present = false;
        scene.Run(0.7f);
        var away = scene.Game.Deformer.Shown == null;
        scene.Aria.Member.Present = true;
        Films(2f);
        var alone = scene.Game.Deformer.Shown is { Two: null } && Shows(scene.Aria);
        scene.Game.Companions.Pretend["Lina Faye"] = Following;
        scene.Lina.Member.Present = true;
        Films(2f);
        var both = scene.Game.Deformer.Shown is { Two: not null } && Shows(scene.Aria) && Shows(scene.Lina);
        scene.Game.GPosing = false;
        scene.Lina.Member.Present = scene.Aria.Member.Present = false;
        scene.Run(0.5f);
        scene.Lina.Member.Present = scene.Aria.Member.Present = true;
        scene.Game.Conditions.Clear();
        Films(2f);
        scene.Each = null;
        AnimCheck($"shot: it goes on through group pose, first of the user, then of both, and after it ({on}, {away}, {alone}, {both})", on && shot.On && away && alone && both && scene.Game.Deformer.Shown is { Two: not null });

        // Switched on in group pose itself, for one that begins there.
        scene.Game.GPosing = true;
        scene.Hand.Frames(1);
        scene.Hand.Click(scene.Hand.Seen.Shot);
        var off = !shot.On;
        AnimCheck("shot: one begins in group pose", scene.Click(AnimHug));
        scene.Hand.Frames(2);
        scene.Hand.Click(scene.Hand.Seen.Shot);
        Films(1.5f);
        AnimCheck("shot: and its button works there too", off && shot.On && scene.Game.Deformer.Shown is { Two: not null });
        scene.Game.GPosing = false;
        scene.Run(1f);

        // It ends with the animation, a moment after.
        AnimCheck("shot: still on", shot.On);
        scene.Hand.Frames(2);
        scene.Hand.ClickEnd();
        scene.Run(0.5f);
        var still = shot.On;
        scene.Run(1.5f);
        scene.Hand.Frames(2);
        AnimCheck($"shot: it is off a moment after the animation, and its button gone ({still}, {shot.On})", still && !shot.On && scene.Hand.Seen.Shot == default);

        // After its end, until it goes off: whoever was in it stays in it, and it stays as wide.
        scene.Click(AnimHug);
        shots.Set(true, "a check");
        scene.Run(1f);
        var wide = scene.Game.Deformer.Shown is { Whole: true, Two: not null };
        scene.Service.Stop();
        var (kept, frames) = (true, 0);
        while (shot.On && frames++ < 200)
        {
            scene.Run(1f / 60f);
            kept &= !shot.On || scene.Game.Deformer.Shown is { Whole: true, Two: not null };
        }

        AnimCheck($"shot: as it ends it shows them as before, for {frames / 60f:F1} s", wide && kept && frames is > 60 and < 100);
        scene.Run(0.1f);
        AnimCheck("shot: and after that nothing", scene.Game.Deformer.Shown == null && scene.Game.Deformer.ShotOf == default);

        // The same with a round open that the user began alone, as from the menu: it goes on, and the shot is over with the animation as it is without one.
        scene.Game.Config.IntimateMode = true;
        scene.Click(AnimHug);
        var round = scene.Game.Plugin.Intimate.State;
        var begun = round.Watch.Begin();
        shots.Set(true, "a check");
        scene.Run(1f);
        wide = begun && round is { Active: true, Partner: null } && scene.Game.Deformer.Shown is { Whole: true, Two: not null } && scene.Game.Deformer.ShotOf == (scene.Aria.Member.Address, scene.Lina.Member.Address);
        scene.Service.Stop();
        (kept, frames) = (true, 0);
        while (shot.On && frames++ < 200)
        {
            scene.Run(1f / 60f);
            kept &= !shot.On || scene.Game.Deformer.Shown is { Whole: true, Two: not null };
        }

        AnimCheck($"shot: with a round of the user's own open as well, for {frames / 60f:F1} s ({wide}, {kept}, the round {round.Active})", wide && kept && round.Active && frames is > 60 and < 100);

        // And of the round alone, with nothing playing: of the user, near, and until that ends.
        AnimCheck("shot: a round alone has one too", shots.Set(true, "a check").Length == 0 && shot.On);
        scene.Run(3f);
        var stays = shot.On && scene.Game.Deformer.Shown is { Whole: false, Two: null };
        round.Watch.EndFor("a check");
        scene.Run(0.1f);
        AnimCheck($"shot: which is over with it ({stays}, {shot.On})", stays && !shot.On);

        // The cross on the menu ends all of it, in a round alone and in one with her: the round and the shot at once, and the animation.
        CrossEnds(scene, "alone", null);
        CrossEnds(scene, "with her", scene.Lina.Member.Runtime);
        scene.Game.Config.IntimateMode = false;
        scene.Run(0.5f);

        // Where it cannot be, it says why and does not come on: in the game's first person and in a fight; and a fight ends it, but not in group pose.
        scene.Click(AnimHug);
        shot.Inside = true;
        var inside = shots.Set(true, "a check");
        shot.Inside = false;
        scene.Game.Conditions.Add(ConditionFlag.InCombat);
        var fight = shots.Set(true, "a check");
        scene.Game.Conditions.Clear();
        AnimCheck($"shot: not from inside the head and not in a fight, in words (\"{inside}\", \"{fight}\")", inside == ShotControl.InsideWords && fight == ShotControl.FightWords && !shot.On);
        shots.Set(true, "a check");
        scene.Run(0.2f);
        var clear = scene.Game.ShotClear;
        var usual = (clear.Windows, clear.Chat);
        scene.Game.Config.ShotKeepsChat = false;
        scene.Run(0.1f);
        var noChat = (clear.Windows, clear.Chat);
        scene.Game.Config.ShotHidesWindows = false;
        scene.Run(0.1f);
        var none = (clear.Windows, clear.Chat, clear.Hidden);
        (scene.Game.Config.ShotHidesWindows, scene.Game.Config.ShotKeepsChat) = (true, true);
        scene.Run(0.1f);
        var back = (clear.Windows, clear.Chat);
        scene.Game.GPosing = true;
        scene.Run(0.1f);
        AnimCheck($"shot: the game's windows are hidden but the chat {usual}, the chat too {noChat}, or only the names {none}, as it is set, also while it is on {back}; and in group pose they are left alone ({clear.Windows})",
            usual == (true, false) && noChat == (true, true) && none == (false, false, true) && back == (true, false) && !clear.Windows && clear.Hidden);
        scene.Game.Conditions.Add(ConditionFlag.InCombat);
        scene.Run(0.1f);
        var posed = shot.On;
        scene.Game.GPosing = false;
        scene.Run(0.1f);
        AnimCheck($"shot: a fight ends it ({posed}, {shot.On})", posed && !shot.On);
        scene.Game.Conditions.Clear();
        scene.Run(1f);

        // A round still open with somebody else: the shot is of who is in the animation.
        scene.Game.Config.IntimateMode = true;
        var tali = scene.Comes("Tali Moon", 6, scene.At + new Vector3(1.3f, 0f, 0.4f));
        scene.Game.Companions.Pretend["Tali Moon"] = Following;
        scene.Run(0.3f);
        AnimCheck("shot: one plays with Lina", scene.Playing == AnimHug || scene.Click(AnimHug));
        shots.Set(true, "a check");
        scene.Run(0.5f);
        var state = scene.Game.Plugin.Intimate.State;
        var (goes, partner) = (state.Watch.GetType().GetProperty("Active")!, state.Watch.GetType().GetProperty("Partner")!);
        scene.Each = () =>
        {
            goes.SetValue(state.Watch, true);
            partner.SetValue(state.Watch, tali.Member.Runtime);
        };
        scene.Run(0.5f);
        var hers = scene.Game.Deformer.Shown?.Two;
        AnimCheck($"shot: with a round still open with somebody else it is of who is in the animation ({state.Active}, {(state.Partner as Entwine.Deform.Member)?.Label})", state.Active && ReferenceEquals(state.Partner, tali.Member.Runtime) && hers != null && Vector3.Distance(hers.At[ShotBody.Hips], scene.Hips(scene.Lina)) < 0.05f);
        scene.Each = null;
        shots.Set(false, "a check");
        scene.Leaves(tali);
        scene.Game.Config.IntimateMode = false;
        scene.Run(0.5f);

        // A real cutscene ends it, and so does having nobody to show.
        scene.Click(AnimHug);
        shots.Set(true, "a check");
        scene.Game.Conditions.Add(ConditionFlag.WatchingCutscene);
        scene.Run(1.3f);
        var cut = !shot.On;
        scene.Game.Conditions.Clear();
        scene.Run(0.2f);
        scene.Click(AnimHug);
        var again = shots.Set(true, "a check").Length == 0 && shot.On;
        shot.Lost = true;
        scene.Run(0.1f);
        AnimCheck($"shot: a cutscene ends it, and having nobody to show ({cut}, {again}, {shot.On})", cut && again && !shot.On);
        // Off by itself, as where the camera fails between two frames: the names and the circle are back a frame later.
        scene.Click(AnimHug);
        shots.Set(true, "a check");
        var hides = scene.Game.ShotClear.Hidden;
        shot.Lost = false;
        shot.Set(false);
        scene.Run(1f / 60f);
        AnimCheck($"shot: names and the target circle are hidden for as long as it is on, in every frame of all of this ({scene.ClearFrames} frames, {scene.ClearWrong} wrong), and back once it is off by itself ({hides}, {scene.Game.ShotClear.Hidden})",
            scene.ClearFrames > 300 && scene.ClearWrong == 0 && hides && !scene.Game.ShotClear.Hidden && !scene.Game.ShotClear.Windows);
        (shot.Lost, shot.Failure) = (false, "the game was patched");
        AnimCheck("shot: where it cannot be that is said", shots.Set(true, "a check").Contains("the game was patched", StringComparison.Ordinal) && !shot.On);
    }

    /// <summary> The cross of the menu, pressed while an animation plays in a round and the shot is on. </summary>
    private static void CrossEnds(AnimScene scene, string word, Entwine.Deform.Member? with)
    {
        var (service, shots) = (scene.Game.Plugin.Intimate, scene.Game.Plugin.Shots);
        var watch = service.State.Watch;
        scene.Run(4f);
        var plays = scene.Click(AnimHug);
        var begun = watch.Begin();
        if (with != null)
        {
            // As once something of hers is in: the watch would else see for itself that nothing is.
            var partner = watch.GetType().GetProperty("Partner")!;
            scene.Each = () => partner.SetValue(watch, service.State.Active ? with : null);
        }

        scene.Run(0.5f);
        var refused = shots.Set(true, "a check");
        scene.Run(0.5f);
        var was = plays && begun && refused.Length == 0 && shots.On && scene.Playing == AnimHug && service.State.Active && service.State.Solo == (with == null);
        service.View.Leave?.Invoke();
        var atOnce = !shots.On && !service.View.Shot && !service.State.Active && scene.Service.State == AnimState.Nothing;
        scene.Each = null;
        var said = scene.Game.Plugin.Toasts.All.Any(toast => toast.Message == Entwine.Intimate.IntimateService.RoundAndAnimationWords);
        scene.Run(1.5f);
        AnimCheck($"the cross, {word}: the round, the animation and the shot are over with it, and a toast says so only with somebody ({was}, {atOnce}, {said})",
            was && atOnce && said == (with != null) && !shots.On && !service.State.Active && scene.Playing.Length == 0);
    }

    // ---- group pose ----

    private static void AnimPosing(string root)
    {
        using var scene = new AnimScene(root);
        scene.Click(AnimHug);
        scene.Run(1f);
        var clock = scene.Layer.Clock;

        // The game makes a copy of the user, and takes the companion away until it is made again in group pose.
        scene.Game.Conditions.Add(ConditionFlag.WatchingCutscene);
        scene.Run(0.1f);
        scene.Game.GPosing = true;
        scene.Game.Companions.Pretend!["Lina Faye"] = new(false, true, false, CompanionMode.Following, false, string.Empty);
        scene.Lina.Member.Present = false;
        scene.Aria.Member.Present = false;
        scene.Run(0.2f);
        scene.Aria.Member.Present = true;
        scene.Run(6f);
        var waits = scene.Playing == AnimHug && MathF.Abs(scene.OffSpot(scene.Aria).Z + 0.15f) < 0.04f;
        scene.Game.Companions.Pretend["Lina Faye"] = Following;
        scene.Lina.Member.Present = true;
        scene.Run(0.5f);
        AnimCheck(FormattableString.Invariant($"group pose: it goes on for the user's copy, and for hers once she is made again ({scene.Layer.Clock - clock:F1} s later, hips at {scene.OffSpot(scene.Lina).Z:F3} m)"), waits && scene.Playing == AnimHug && MathF.Abs(scene.OffSpot(scene.Lina).Z - 0.15f) < 0.04f);

        scene.Aria.Member.GameTime = 0f;
        scene.Run(0.1f);
        (clock, var pose) = (scene.Layer.Clock, scene.OffSpot(scene.Aria));
        scene.Run(1f);
        var frozen = scene.Layer.Clock == clock && Vector3.Distance(pose, scene.OffSpot(scene.Aria)) < 1e-5f;
        scene.Aria.Member.GameTime = 1f;
        scene.Run(0.5f);
        AnimCheck("held still in group pose, it is held still as well, and goes on with the rest", frozen && scene.Layer.Clock > clock + 0.4);

        scene.At += new Vector3(2f, 0f, 0f);
        scene.Run(0.5f);
        AnimCheck("a posing tool may put the copy somewhere else", scene.Playing == AnimHug);
        scene.At -= new Vector3(2f, 0f, 0f);
        scene.Game.GPosing = false;
        scene.Run(0.1f);
        scene.Game.Conditions.Clear();
        scene.Run(1f);
        AnimCheck("and after group pose it still plays", scene.Playing == AnimHug);
    }

    // ---- the mods on this computer ----

    /// <summary> The everyday animations in the mods on this computer, one after another through the service, on two bodies with the skeletons in those mods. </summary>
    private static void AnimRealMods(string root)
    {
        const string mods = "E:/DAWNTRAILMODS";
        if (!Directory.Exists(mods) || AnimsBodies.Dressed(1401) is not { } mine || AnimsBodies.Dressed(801) is not { } hers)
            return;

        using var scene = new AnimScene(root);
        var lina = scene.Lina;
        (scene.Service.ModsFolder, scene.Service.PretendBody) = (() => mods, AnimsBodies.Dressed);
        foreach (var (body, bones, race) in new[] { (scene.Aria, mine, 1401), (lina, hers, 801) })
        {
            typeof(Body).GetField(nameof(Body.Character))!.SetValue(body, AnimFake(bones, body.Character.WorldNow("n_root"), 0f, race == 801 ? 0.97f : 1.04f));
            body.Member.Runtime.Race = race;
        }

        scene.Open = false;
        scene.Run(1f);
        scene.Open = true;
        scene.Until(() => scene.Service.Tiles.Count > 10, 20000, draws: false);
        scene.Service.WhyNot(scene.Service.Tiles[0]);
        var tiles = scene.Service.Tiles.Where(t => t is { Adult: false, Solo: false }).ToArray();
        var all = scene.Service.Tiles.Count(t => !t.Solo);
        var cannot = scene.Service.Tiles.Count(t => !t.Solo && scene.Service.WhyNot(t).Length > 0);
        Console.WriteLine($"  {all} animations for two in the mods here, {tiles.Length} everyday; {cannot} not for these two bodies");
        var (played, most, waited, at) = (0, 0f, new List<double>(), string.Empty);
        var off = new List<float>();
        Vector3[] last = [];
        scene.Each = () =>
        {
            Vector3[] now = [scene.Hips(scene.Aria), scene.Hips(lina)];
            for (var i = 0; i < last.Length; i++)
                if (Vector3.Distance(now[i], last[i]) is var went && went > most)
                    (most, at) = (went, scene.Service.Now?.Name ?? "stopping");
            last = now;
        };
        foreach (var tile in tiles)
        {
            var clock = System.Diagnostics.Stopwatch.GetTimestamp();
            scene.Service.Play(tile);
            var begins = scene.Until(() => (bool)PlaysOf(scene.Service), 5000) >= 0;
            waited.Add(System.Diagnostics.Stopwatch.GetElapsedTime(clock).TotalMilliseconds);
            scene.Run(2f);

            // How far the hips of the two are from each other, against the picture on the tile at the same moment.
            IReadOnlyList<PreviewClip>? clips = null;
            scene.Until(() => (clips = scene.Service.Preview(tile)) != null, 600);
            var (picture, one, two) = (new PairView(clips!, tile.OwnSpots, tile.Anim.Place), new Vector3[PreviewClip.Joints], new Vector3[PreviewClip.Joints]);
            picture.At(0, (float)scene.Layer.Clock, one);
            picture.At(1, (float)scene.Layer.Clock, two);
            var (near, meant) = (Vector3.Distance(scene.Hips(scene.Aria), scene.Hips(lina)), Vector3.Distance(one[0], two[0]));
            // Of a long one the picture shows only a part, so there is nothing to hold it against at the beginning.
            var whole = clips![0].Shown >= clips[0].Duration - 0.01f;
            if (whole)
                off.Add(MathF.Abs(near - meant));
            if (begins && scene.Playing == tile.Name && !scene.Aria.Character.PoseIsUntouched(out _) && !lina.Character.PoseIsUntouched(out _) && (!whole || off[^1] < 0.25f))
                played++;
            else
                Console.WriteLine($"  {tile.Name}: begins {begins}, plays \"{scene.Playing}\", {near:F2} m apart and {meant:F2} in the picture; {scene.Log[^1]}");
        }

        (scene.Game.LayBytes, scene.Game.LayMs, scene.TickMs, scene.TickBytes) = (0, 0, 0, 0);
        scene.Run(5f);
        AnimCheck(FormattableString.Invariant($"the everyday ones of the mods here, one after another: {played} of {tiles.Length} play on both, the hips of the {off.Count} whose picture shows all of it as far apart as there but for {off.Order().ElementAt(off.Count / 2) * 100f:F1} cm in the middle and {off.Max() * 100f:F1} at the most; begun after {waited.Order().ElementAt(waited.Count / 2):F0} ms in the middle and {waited.Max():F0} at the most; hips at most {most * 1000f:F0} mm in a frame ({at}); then {scene.Game.LayMs / 300 * 1000:F0} us and {scene.Game.LayBytes / 300} bytes a frame in the render hook, and {scene.TickMs / 300 * 1000:F0} us and {scene.TickBytes / 300} bytes in the game's update"),
            played == tiles.Length && tiles.Length > 5 && scene.Game.LayBytes == 0);
        scene.Service.Stop();
        scene.Run(1.5f);
        AnimCheck("after the last one both are the game's own again", scene.Aria.Character.PoseIsUntouched(out _) && lina.Character.PoseIsUntouched(out _));

        // The tab as it is then, with adult content off: a picture of it is for everybody.
        scene.Game.Config.AdultContent = false;
        scene.Run(0.1f);
        scene.Service.Play(scene.Service.Tiles.First(t => t.Name == "Bench Hug"));
        scene.Until(() => (bool)PlaysOf(scene.Service), 5000);
        output = Path.Combine(AppContext.BaseDirectory, "shots");
        Directory.CreateDirectory(output);
        Shoot("animplay-tab", Settle(scene.Main, AnimSize), AnimSize);

        static object PlaysOf(AnimService service)
            => typeof(AnimService).GetField("round", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(service) is { } round ? round.GetType().GetField("Plays")!.GetValue(round)! : false;
    }
}
