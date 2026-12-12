using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary>
/// "Entwine.Tests.exe bench [words] [game] [sklb=FILE] [skin] [outer=off] [frames=N] [runs=N] [stages] [bytes] [parts]": what the
/// engine costs a frame, scene by scene, driven as the plugin drives it (begin the bone editors, one step, end
/// them) on made-up bodies. Words pick the scenes with one of them in their name.
///
/// "game": bodies with as many bones as in the game (455 in the main skeleton, 567 in all) instead of the checks'
/// own size (97 and 129); "sklb=FILE": those bones hanging as in that skeleton file of the game. "skin": every body
/// has its skin measured, as in the game once the plugin has looked at a character's models ("game skin" is what
/// the game is like). "outer=off": hands and arms do not go by a chest's measured outer skin, for its cost.
/// "stages": where a frame's time goes, part by part; with "bytes" as well, where its
/// allocations come from. "parts": what single bone reads, writes and arm solves cost.
///
/// It prints, for every scene: the median, the 95th percentile and the worst frame by the clock; "cpu", the median
/// frame in processor time; the bytes a frame allocates; and "poses", a sum over every bone of every body for the
/// scene's first 600 frames. A change to the engine that is meant to change no pose leaves that sum as it was.
///
/// "bench poses": the sums of every scene on three kinds of bodies (small, game, game with skin) against those
/// kept in bench-poses.txt beside this file, which the checks hold the engine to as well (see
/// <see cref="BenchChecks"/>). "bench poses record" writes the file anew, for after a change that was meant to
/// move bones.
///
/// "bench compare=OTHER.exe [rounds=N] ...": this build and another build of the tests (an older one, kept in
/// another folder) run the same scenes in turn, round after round, so other work on the computer hits both alike;
/// then both side by side, and how many times faster this one is. Timings move by a fifth and more from run to
/// run on a busy computer: compare builds this way, with five rounds or more, not from two separate runs.
/// </summary>
internal static unsafe class Bench
{
    private const float Dt = 1f / 60f;
    private const int Right = 0, Left = 1;

    /// <summary> With "skin": every body has its skin measured, as bodies in the game have once the plugin has looked at their models. </summary>
    private static bool Measured;

    /// <summary> With "outer=off": hands and arms do not go by a chest's measured outer skin (LinkEngine.KeepToOuterSkin), for its cost. </summary>
    private static bool OuterOff;

    private sealed class Scene : IDisposable
    {
        public readonly World World = new() { HandsEnabled = true, Reactions = true };
        public readonly List<FakeCharacter> Bodies = new();

        /// <summary> What the game and the players do before each frame: bodies sway, walk, thrust; hands are asked for. Not timed. </summary>
        public Action<int>? Each;

        /// <summary> Characters that are in the scene but not drawn: no skeleton, no editor, as the plugin has them. </summary>
        public readonly HashSet<Member> Away = new();

        private readonly List<SceneKit.IdleSway> sways = new();

        public Scene()
        {
            World.Engine.AllowActs = true;
            World.Engine.KeepToOuterSkin = !OuterOff;
            World.Engine.Note = _ => Notes++;
        }

        public int Notes;

        public Member Add(FakeCharacter body, string label, bool local = false)
        {
            Bodies.Add(body);
            sways.Add(new SceneKit.IdleSway(body));

            // What a character gets the first time: the usual parts and every ready-made place, switched on.
            var setup = CharacterSetup.CreateOpen(label);
            setup.Sanitize();
            var member = World.Add(body, label, setup);
            member.IsLocal = local;
            member.Kin = local ? Kin.Other : Kin.Pair;
            if (Measured)
                member.Surface = SurfaceFor(setup);
            return member;
        }

        /// <summary>
        /// A body's skin as the plugin measures it from the models a character shows, about once per change of clothes: the
        /// places that are measured in the game (13 of a body's 30), a little off where the guess has them, and the bones that open and bulge.
        /// </summary>
        private static BodySurface SurfaceFor(CharacterSetup setup)
        {
            var surface = new BodySurface();
            foreach (var spot in setup.Spots!)
            {
                var rule = SurfaceRules.For(spot.Template);
                if (rule.Kind == SurfaceRules.Kind.None)
                    continue;

                var round = rule.Kind == SurfaceRules.Kind.Round ? 0.09f : 0f;
                surface.Set(spot, new PlaceMeasure(spot.Depth + 0.012f, new Vector3(0.004f, 0.003f, 0f), round, round * 0.6f, round > 0f ? spot.Bone : string.Empty, 0.05f, 400, 0));
            }

            foreach (var bone in SurfaceRules.Followed)
                surface.SetCarry(bone, 0.3f, 0.2f);
            return surface;
        }

        /// <summary> An idle animation: every body sways a few millimetres, each at its own moment. </summary>
        public void Sway(int frame)
        {
            for (var i = 0; i < sways.Count; i++)
            {
                var t = frame * Dt * MathF.Tau * 0.35f + i * 1.7f;
                sways[i].Set(new Vector3(0.004f * MathF.Sin(t), 0.002f * MathF.Sin(2f * t), 0.003f * MathF.Cos(t)));
            }
        }

        public void Dispose()
        {
            foreach (var body in Bodies)
                body.Dispose();
        }
    }

    // ---- the scenes ----

    private static FakeCharacter Body(Vector3 at, float yaw) => BenchBody.Make(at, yaw);

    /// <summary> A usual setup of the user's own character: hugs on, hands reach out to rest on places, the right hand takes hold from further off. </summary>
    private static void AsUser(Member member, bool hugs = true, bool touch = true)
    {
        member.Setup.Hugs = hugs;
        member.Setup.Hands![Right].GrabDistance = 0.6f;
        foreach (var hand in member.Setup.Hands)
        {
            hand.Touch = touch;
            hand.TouchDistance = 0.2f;
        }
    }

    private static readonly (string Name, string What, Func<Scene> Make)[] Scenes =
    [
        ("off", "Entwine switched off, 2 characters in the scene", () =>
        {
            var s = new Scene();
            AsUser(s.Add(Body(Vector3.Zero, 0f), "User", local: true));
            s.Add(Body(new Vector3(-0.60f, 0, 0), 0f), "Friend").Setup.Hugs = true;
            s.World.Enabled = false;
            s.Each = s.Sway;
            return s;
        }),
        ("empty", "on, nobody in the scene", () => new Scene()),
        ("alone", "on, 1 character alone", () =>
        {
            var s = new Scene();
            AsUser(s.Add(Body(Vector3.Zero, 0f), "User", local: true));
            s.Each = s.Sway;
            return s;
        }),
        ("still", "on, 1 character alone that does not move at all (no animation)", () =>
        {
            var s = new Scene();
            AsUser(s.Add(Body(Vector3.Zero, 0f), "User", local: true));
            return s;
        }),
        ("away", "on, 1 character and 7 remembered ones that are not here", () =>
        {
            var s = new Scene();
            AsUser(s.Add(Body(Vector3.Zero, 0f), "User", local: true));
            for (var i = 1; i < 8; i++)
                s.Away.Add(s.Add(Body(new Vector3(i, 0, 0), 0f), $"Friend {i}"));
            s.Each = s.Sway;
            return s;
        }),
        ("far2", "on, 2 characters 30 m apart", () =>
        {
            var s = new Scene();
            AsUser(s.Add(Body(Vector3.Zero, 0f), "User", local: true));
            s.Add(Body(new Vector3(30f, 0, 0), 0f), "Friend").Setup.Hugs = true;
            s.Each = s.Sway;
            return s;
        }),
        ("far8", "on, 8 characters each 30 m from the next", () =>
        {
            var s = new Scene();
            AsUser(s.Add(Body(Vector3.Zero, 0f), "User", local: true));
            for (var i = 1; i < 8; i++)
                s.Add(Body(new Vector3(30f * i, 0, 0), 0f), $"Friend {i}").Setup.Hugs = true;
            s.Each = s.Sway;
            return s;
        }),
        ("hands", "2 side by side holding hands", () =>
        {
            var s = new Scene();
            AsUser(s.Add(Body(Vector3.Zero, 0f), "User", local: true), touch: false);
            s.Add(Body(new Vector3(-0.60f, 0, 0), 0f), "Friend").Setup.Hugs = true;
            s.Each = s.Sway;
            return s;
        }),
        ("touch", "2, one hand resting on the other's shoulder", () =>
        {
            var s = new Scene();
            var user = s.Add(Body(Vector3.Zero, 0f), "User", local: true);
            AsUser(user, hugs: false);
            user.Setup.Holding = false;
            user.Setup.Hands![Right].TouchDistance = 0.8f;
            user.Setup.Hands[Left].Touch = false;
            s.Add(Body(new Vector3(-0.50f, 0, 0.05f), 0f), "Friend").Setup.Holding = false;
            s.Each = s.Sway;
            return s;
        }),
        ("hug", "2 in a hug, one of the four hands put on the other's waist", () =>
        {
            var s = new Scene();
            var user = s.Add(Body(Vector3.Zero, 0f), "User", local: true);
            AsUser(user);
            var friend = s.Add(Body(new Vector3(0f, 0f, 0.40f), 180f), "Friend");
            friend.Setup.Hugs = true;
            (user.Setup.Hands![Left].PinTo, user.Setup.Hands[Left].PinSpot) = ("Friend", "Right side of the waist");
            s.Each = s.Sway;
            return s;
        }),
        ("plug", "2, plug in socket, going in and out, the body reacting", () =>
        {
            var s = new Scene();
            var user = s.Add(Body(Vector3.Zero, 0f), "User", local: true);
            var friendBody = Body(PlugAt(0.30f), 180f);
            var friend = s.Add(friendBody, "Friend");

            // Only the one plug and what it does: no hugs, no holding hands, and the friend's own plug off.
            user.Setup.Holding = friend.Setup.Holding = false;
            friend.Setup.Plugs![0].Enabled = false;
            s.Each = frame =>
            {
                s.Sway(frame);
                var d = 0.055f + 0.035f * MathF.Cos(MathF.Tau * frame * Dt / 1.6f);
                friendBody.Place(PlugAt(frame < 90 ? 0.30f + (d - 0.30f) * DeformMath.SmoothStep(0f, 1f, frame / 90f) : d), 180f, 1f);
            };
            return s;
        }),
        ("ring3", "3 in a ring, each holding the next one's hand", () =>
        {
            var s = new Scene();
            for (var i = 0; i < 3; i++)
            {
                // Each on a circle, facing its middle.
                var angle = MathF.Tau * i / 3f;
                var at = new Vector3(MathF.Sin(angle), 0f, MathF.Cos(angle)) * 0.33f;
                var member = s.Add(Body(at, angle * 180f / MathF.PI + 180f), i == 0 ? "User" : $"Friend {i}", local: i == 0);
                member.Setup.Hugs = false;

                // Arms hang by the sides in these bodies; in a ring the hands are a little further apart than hands take hold from by themselves.
                foreach (var hand in member.Setup.Hands!)
                    hand.GrabDistance = 0.45f;
            }

            s.Each = s.Sway;
            return s;
        }),
        ("crowd8", "8 standing about a metre apart, two of them holding hands", () =>
        {
            var s = new Scene();
            AsUser(s.Add(Body(Vector3.Zero, 0f), "User", local: true));
            s.Add(Body(new Vector3(-0.60f, 0, 0), 0f), "Friend 1").Setup.Hugs = true;
            for (var i = 2; i < 8; i++)
                s.Add(Body(new Vector3(1.1f * (i % 4) - 1.6f, 0, 1.2f + 1.1f * (i / 4)), 40f * i), $"Friend {i}").Setup.Hugs = true;
            s.Each = s.Sway;
            return s;
        }),
        ("companion", "the user and a companion beside them: it looks at them and holds their hand", () =>
        {
            var s = new Scene();
            AsUser(s.Add(Body(Vector3.Zero, 0f), "User", local: true), touch: false);
            var companion = s.Add(Body(new Vector3(-0.62f, 0, 0), 0f), "Companion");
            companion.GazeAtLocal = true;
            companion.LeansIntoPets = true;
            companion.HandInHand = true;
            s.Each = s.Sway;
            return s;
        }),
        ("act-hold", "2 face to face, the user's hand holding the other's waist and moving about on it", () =>
        {
            var s = new Scene();
            var user = s.Add(Body(Vector3.Zero, 0f), "User", local: true);
            var friend = s.Add(Body(new Vector3(0f, 0f, 0.45f), 180f), "Friend");
            user.Setup.Holding = friend.Setup.Holding = false;
            ActAsk? ask = null;
            s.Each = frame =>
            {
                s.Sway(frame);
                if (frame < 30 || user.Hands.Count == 0 || friend.Spots.Count == 0)
                    return;

                // As the mouse does: the hold is said again every frame, a little further along the skin.
                var hand = user.Hands[Right];
                ask ??= new ActAsk { Serial = 1000, Kind = ActKind.Hold, Target = friend, Spot = friend.Spots.First(spot => spot.Setup.Name == "Left side of the waist"), Strength = 0.6f };
                var t = frame * Dt;
                ask.On = new Vector2(0.03f * MathF.Sin(t * 1.3f), 0.03f * MathF.Cos(t * 0.9f));
                ask.Pull = new Vector3(0.01f * MathF.Sin(t * 2f), 0f, 0f);
                ask.Quiet = 0f;
                hand.Asked = ask;
            };
            return s;
        }),
        ("act-chest", "2 face to face with large measured chests, the user's right hand holding the other's chest and moving about on it, the left on the user's own cheek", () =>
        {
            var s = new Scene();
            s.World.Engine.AllowSelfActs = true;
            var (userBody, friendBody) = (FakeCharacter.MadeBusty(Body(Vector3.Zero, 0f)), FakeCharacter.MadeBusty(Body(new Vector3(0f, 0f, 0.55f), 180f)));
            var user = s.Add(userBody, "User", local: true);
            var friend = s.Add(friendBody, "Friend");
            user.Setup.Holding = friend.Setup.Holding = false;
            user.Setup.Hugs = friend.Setup.Hugs = false;
            BustKit.Dress(user, userBody, BustKit.Truth.Outfit);
            BustKit.Dress(friend, friendBody, BustKit.Truth.Outfit);
            ActAsk? hold = null, cheek = null;
            s.Each = frame =>
            {
                s.Sway(frame);
                if (frame < 30 || user.Hands.Count < 2 || friend.Spots.Count == 0)
                    return;

                // As the mouse does: the hold said again every frame, a little further along the skin.
                var t = frame * Dt;
                hold ??= new ActAsk { Serial = 3000, Kind = ActKind.Hold, Target = friend, Spot = friend.Spots.First(spot => spot.Setup.Name == "Left side of the chest"), Strength = 0.6f };
                hold.On = new Vector2(0.03f * MathF.Sin(t * 1.3f), 0.03f * MathF.Cos(t * 0.9f));
                hold.Quiet = 0f;
                user.Hands[Right].Asked = hold;
                cheek ??= new ActAsk { Serial = 3001, Kind = ActKind.Hold, Target = user, Spot = user.Spots.First(spot => spot.Setup.Name == "Left cheek"), Strength = 0.6f };
                cheek.Quiet = 0f;
                user.Hands[Left].Asked = cheek;
            };
            return s;
        }),
        ("act-pet", "2 face to face, the user petting the other's head, again and again", () =>
        {
            var s = new Scene();
            var user = s.Add(Body(Vector3.Zero, 0f), "User", local: true);
            var friend = s.Add(Body(new Vector3(0f, 0f, 0.45f), 180f), "Friend");
            user.Setup.Holding = friend.Setup.Holding = false;
            friend.LeansIntoPets = true;
            var serial = 2000;
            s.Each = frame =>
            {
                s.Sway(frame);
                if (frame < 30 || user.Hands.Count == 0 || friend.Spots.Count == 0)
                    return;

                var hand = user.Hands[Right];
                if (hand.Act == null && hand.Asked == null)
                    hand.Asked = new ActAsk { Serial = ++serial, Kind = ActKind.Tap, Target = friend, Spot = friend.Spots.First(spot => spot.Setup.Name == "Head"), Strength = 0.6f };
            };
            return s;
        }),
    ];

    /// <summary> Where to put the other body so its socket is this far in front of the plug's base, facing back. </summary>
    private static Vector3 PlugAt(float distance) => new(0f, 0.05f, 0.05f + distance + 0.03f);

    // ---- a frame, as the plugin runs it ----

    /// <summary>
    /// One frame. The game first (not timed): the animation writes every pose anew. Then what the plugin does in its
    /// render hook: the editors of the characters drawn take this frame's pose, the engine takes its step, the
    /// editors let go. Switched off with nothing left to fade, the plugin does none of that.
    /// </summary>
    /// <param name="ticks"> With these, the step is the timed one, and each part's time is added. </param>
    /// <returns> How long the plugin's part took, in Stopwatch ticks. </returns>
    /// <param name="stepped"> Called after the engine's step, while the editors still have the frame: for checks that look at what the step left. </param>
    private static long Frame(Scene s, int frame, long[]? ticks = null, long[]? bytes = null, Action? stepped = null)
    {
        var world = s.World;
        s.Each?.Invoke(frame);
        for (var i = 0; i < world.Characters.Count; i++)
            world.Characters[i].ResetPose();

        var had = bytes != null ? GC.GetAllocatedBytesForCurrentThread() : 0L;
        var cyclesBefore = countCycles ? Cycles() : 0UL;
        var start = Stopwatch.GetTimestamp();
        var engine = world.Engine;
        var on = world.Enabled || engine.HasWeight;
        for (var i = 0; i < world.Characters.Count; i++)
        {
            var member = world.Members[i];
            var editor = world.Editors[i];
            if (s.Away.Contains(member))
            {
                member.Editor = null;
                continue;
            }

            // Off: an editor that still has last frame's writes puts them back once more, and that is all.
            if (!on && !editor.HasLedger)
            {
                member.Editor = null;
                continue;
            }

            editor.Begin(world.Characters[i].Skel);
            member.Editor = on ? editor : null;
        }

        var begun = Stopwatch.GetTimestamp();
        if (bytes != null)
            bytes[LinkEngine.Stage.Begin] += GC.GetAllocatedBytesForCurrentThread() - had;
        if (on)
        {
            if (ticks != null)
                engine.StepTimed(world.Members, world.Enabled, world.BlendTime, world.Test, Dt, world.HandsEnabled, ticks, bytes);
            else
                engine.Step(world.Members, world.Enabled, world.BlendTime, world.Test, Dt, world.HandsEnabled);
        }

        stepped?.Invoke();
        var afterStep = Stopwatch.GetTimestamp();
        for (var i = 0; i < world.Editors.Count; i++)
        {
            world.Editors[i].End();
            world.Members[i].Editor = null;
        }

        var end = Stopwatch.GetTimestamp();
        if (countCycles)
            lastCycles = Cycles() - cyclesBefore;
        if (ticks != null)
        {
            ticks[LinkEngine.Stage.Begin] += begun - start;
            ticks[LinkEngine.Stage.End] += end - afterStep;
        }

        return end - start;
    }

    // ---- processor time ----
    // The clock on the wall also counts the moments in which the computer took this thread off the processor to do
    // something else. Windows also counts, for every thread, the processor's own ticks while that thread was on it:
    // "cpu" is that, in microseconds of an undisturbed processor. It leaves those moments out, but a busy computer
    // still makes it larger (its processor runs slower, and shares its memory with the other work), so for a fair
    // comparison two builds still have to run in turn ("compare").

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern bool QueryThreadCycleTime(nint thread, out ulong cycles);

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern nint GetCurrentThread();

    private static bool countCycles;
    private static ulong lastCycles;

    /// <summary> How many of the processor's ticks make a microsecond, and how many asking twice costs by itself; 0 where they cannot be counted. </summary>
    private static double cyclesPerMicro, cyclesForAsking;

    private static ulong Cycles()
    {
        try
        {
            return OperatingSystem.IsWindows() && QueryThreadCycleTime(GetCurrentThread(), out var cycles) ? cycles : 0UL;
        }
        catch (Exception)
        {
            return 0UL;
        }
    }

    /// <summary> Finds out how fast the processor's ticks go and what asking for them costs: the fastest of a few short tries, as any disturbance only makes a try slower. </summary>
    private static void MeasureCycles()
    {
        cyclesPerMicro = 0;
        if (Cycles() == 0)
            return;

        var sink = 0.0;
        for (var trial = 0; trial < 20; trial++)
        {
            var from = Cycles();
            var start = Stopwatch.GetTimestamp();
            while (Micro(Stopwatch.GetTimestamp() - start) < 3000)
                sink += Math.Sqrt(sink + 1.0);
            var took = Micro(Stopwatch.GetTimestamp() - start);
            cyclesPerMicro = Math.Max(cyclesPerMicro, (Cycles() - from) / took);
        }

        // An empty frame: asked, the clock read twice as in Frame, asked again.
        var empty = new List<double>();
        for (var k = 0; k < 2000; k++)
        {
            var from = Cycles();
            sink += Stopwatch.GetTimestamp();
            sink += Stopwatch.GetTimestamp();
            empty.Add(Cycles() - from);
        }

        cyclesForAsking = Median(empty);
        GC.KeepAlive(sink);
    }

    /// <summary> What goes on in a scene right now, in a few words: so every number is known to be about what its scene says. </summary>
    private static string State(Scene s)
    {
        int holding = 0, hugging = 0, resting = 0, acting = 0, plugged = 0, reacting = 0, looking = 0, hugs = 0, present = 0;
        foreach (var member in s.World.Members)
        {
            if (!s.Away.Contains(member))
                present++;
            foreach (var hand in member.Hands)
            {
                if (hand.Weight <= 0.5f)
                    continue;

                if (hand.Act != null) acting++;
                else if (hand.Hugging) hugging++;
                else if (hand.Partner != null) holding++;
                else if (hand.Spot != null) resting++;
            }

            foreach (var plug in member.Plugs)
            {
                if (plug.Target != null && plug.Weight > 0.5f)
                    plugged++;
            }

            if (member.React.Level > 0.05f) reacting++;
            if (member.Gaze.Weight > 0.5f) looking++;
            if (member.HugWeight > 0.5f) hugs++;
        }

        var said = new List<string> { $"{present} drawn" };
        void Say(int count, string what)
        {
            if (count > 0)
                said.Add($"{count} {what}");
        }

        Say(holding, "hands holding");
        Say(hugs, "bodies hugging");
        Say(hugging, "arms round");
        Say(resting, "hands resting");
        Say(acting, "hands in an act");
        Say(plugged, "plugs in");
        Say(reacting, "bodies reacting");
        Say(looking, "looking");
        return string.Join(", ", said);
    }

    private static double Micro(long ticks) => ticks * 1_000_000.0 / Stopwatch.Frequency;

    private static double Percentile(long[] sorted, double share) => Micro(sorted[Math.Clamp((int)Math.Ceiling(share * sorted.Length) - 1, 0, sorted.Length - 1)]);

    private static double Median(List<double> values)
    {
        var sorted = values.OrderBy(v => v).ToList();
        return sorted[sorted.Count / 2];
    }

    private const int WarmUp = 600, AllocFrames = 600;

    /// <summary> How many frames of a scene go into its sum of bones (see <see cref="PoseSum"/>). </summary>
    public const int SumFrames = 600;

    public static int Run(string[] args)
    {
        // Numbers with a point, whatever the computer's own way of writing them: they are read by people and by "compare".
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

        var frames = 3000;
        var runs = 3;
        var rounds = 4;
        var words = new List<string>();
        string? other = null;
        var stages = args.Contains("stages");
        var parts = args.Contains("parts");
        var byBytes = args.Contains("bytes");
        var plain = args.Contains("plain");
        BenchBody.Game = args.Contains("game");
        Measured = args.Contains("skin");
        OuterOff = args.Contains("outer=off");
        foreach (var arg in args.Skip(Array.IndexOf(args, "bench") + 1))
        {
            if (arg.StartsWith("frames=", StringComparison.Ordinal))
                frames = Math.Max(100, int.Parse(arg[7..], CultureInfo.InvariantCulture));
            else if (arg.StartsWith("runs=", StringComparison.Ordinal))
                runs = Math.Max(1, int.Parse(arg[5..], CultureInfo.InvariantCulture));
            else if (arg.StartsWith("rounds=", StringComparison.Ordinal))
                rounds = Math.Max(1, int.Parse(arg[7..], CultureInfo.InvariantCulture));
            else if (arg.StartsWith("compare=", StringComparison.Ordinal))
                other = arg[8..];
            else if (arg.StartsWith("sklb=", StringComparison.Ordinal))
            {
                BenchBody.Real = BenchBody.Read(arg[5..]);
                BenchBody.Game = true;
                if (BenchBody.Real == null)
                {
                    Console.WriteLine($"could not read the bones out of {arg[5..]}");
                    return 1;
                }
            }
            else if (arg is not ("game" or "stages" or "parts" or "all" or "debug" or "bytes" or "skin" or "plain" or "poses" or "record" or "outer=off"))
                words.Add(arg);
        }

        if (args.Contains("poses"))
            return Poses(args.Contains("record"));

        if (other != null)
            return Compare(other, rounds, args);

        try
        {
            using var process = Process.GetCurrentProcess();
            process.PriorityClass = ProcessPriorityClass.High;
        }
        catch (Exception)
        {
            // Not allowed to: the numbers are a little noisier.
        }

        MeasureCycles();
        var (main, all, depth) = BenchBody.Size();
        Console.WriteLine($"bodies: {main} bones in the main skeleton ({depth:F1} deep on average), {all} in all"
                          + (BenchBody.Real != null ? $", hanging as in {BenchBody.Real.From}" : BenchBody.Game ? ", as many as in the game" : ", the checks' own size")
                          + (Measured ? "; every body's skin measured" : string.Empty));
        var budget = Gen0Budget();

        if (parts)
        {
            Parts();
            return 0;
        }

        var picked = Scenes.Where(scene => words.Count == 0 || words.Exists(word => scene.Name.Contains(word, StringComparison.OrdinalIgnoreCase))).ToList();

        // First of all: what every scene leaves in the bones, frame by frame.
        var hashes = new Dictionary<string, ulong>();
        foreach (var (name, _, make) in picked)
            hashes[name] = PoseSum(make).Sum;

        // Then every scene a few times over, with a rest between: the runtime makes code that ran often faster in
        // the background, as it has long since done in a game that has been running for a minute.
        for (var pass = 0; pass < 3; pass++)
        {
            foreach (var (_, _, make) in picked)
            {
                using var scene = make();
                var scratch = new long[LinkEngine.Stage.Count];
                for (var k = 0; k < 500; k++)
                    Frame(scene, k, pass == 1 && k >= 300 ? scratch : null);
            }

            System.Threading.Thread.Sleep(500);
        }

        Console.WriteLine($"{frames} frames a run after {WarmUp} to settle, {runs} runs; microseconds a frame for what the plugin does in a frame (bone editors begin, the engine's step, editors end)");
        Console.WriteLine("median, p95, worst: by the clock, so with whatever else the computer did meanwhile; cpu: the median frame in processor time, which leaves out the moments the computer took for other work"
                          + (cyclesPerMicro > 0 ? string.Empty : " (cannot be counted here)"));
        Console.WriteLine($"bytes: allocated a frame; gen0/min: gen0 collections a minute that makes at 60 frames a second (one comes every {budget / 1048576.0:F0} MB here)");
        Console.WriteLine();
        Console.WriteLine($"{"scene",-10} {"median",8} {"p95",8} {"worst",8} {"cpu",8} {"bytes",7} {"gen0/min",9}  {"poses",-8}  what goes on");
        var breakdown = new List<(string Name, double[] Micro, double[] Bytes, double Whole, bool Same)>();
        foreach (var (name, what, make) in picked)
        {
            var medians = new List<double>();
            var cpus = new List<double>();
            var p95s = new List<double>();
            var worst = 0.0;
            var bytes = 0.0;
            var collections = 0;
            var state = string.Empty;
            var notes = 0;
            for (var run = 0; run < runs; run++)
            {
                using var scene = make();
                for (var k = 0; k < WarmUp; k++)
                    Frame(scene, k);

                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                var times = new long[frames];
                var cycles = new List<double>(frames);
                var before = GC.CollectionCount(0);
                var noted = scene.Notes;
                countCycles = cyclesPerMicro > 0;
                for (var k = 0; k < frames; k++)
                {
                    times[k] = Frame(scene, WarmUp + k);
                    cycles.Add(lastCycles);
                }

                countCycles = false;
                collections += GC.CollectionCount(0) - before;
                if (cyclesPerMicro > 0)
                    cpus.Add(Math.Max(0.0, Median(cycles) - cyclesForAsking) / cyclesPerMicro);

                // What a frame allocates: the plugin's part only, so each frame is measured from after the game's part.
                var allocated = 0L;
                for (var k = 0; k < AllocFrames; k++)
                    allocated += FrameBytes(scene, WarmUp + frames + k);
                notes += scene.Notes - noted;

                Array.Sort(times);
                medians.Add(Percentile(times, 0.5));
                p95s.Add(Percentile(times, 0.95));
                worst = Math.Max(worst, Micro(times[^1]));
                bytes = Math.Max(bytes, allocated / (double)AllocFrames);
                state = State(scene);
            }

            if (args.Contains("debug"))
            {
                using var scene = make();
                for (var k = 0; k < WarmUp; k++)
                    Frame(scene, k);
                foreach (var member in scene.World.Members)
                {
                    foreach (var hand in member.Hands)
                        Console.WriteLine($"   {member.Label} {hand.Setup.Name}: found {hand.Found} at {hand.GripWorld:F2} partner {hand.Partner?.Owner.Label} wanted {hand.Wanted?.Owner.Label} weight {hand.Weight:F2} spot {hand.Spot?.Setup.Name} use {hand.Use} reach {hand.ReachWorld:F2}");
                    foreach (var plug in member.Plugs)
                        Console.WriteLine($"   {member.Label} {plug.Setup.Name}: found {plug.Found} target {plug.Target?.Owner.Label} weight {plug.Weight:F2} free shown {plug.FreeShown} touching {plug.Touching}");
                }
            }

            var perMinute = bytes * 3600.0 / budget;
            var cpu = cpus.Count > 0 ? Median(cpus) : 0.0;
            Console.WriteLine($"{name,-10} {Median(medians),8:F1} {Median(p95s),8:F1} {worst,8:F1} {(cpus.Count > 0 ? cpu.ToString("F1") : "-"),8} {bytes,7:F0} {perMinute,9:F2}  {Short(hashes[name])}  {what}: {state}"
                              + (notes > 0 ? $"; {notes} lines to the log in {runs * (frames + AllocFrames)} frames" : string.Empty)
                              + (collections > 0 ? $"; {collections} gen0 collections while timing" : string.Empty));

            // For "compare", which reads these lines back: one scene a line, tabs between.
            if (plain)
                Console.WriteLine(string.Join('\t', "#", name, Median(medians).ToString("F2"), Median(p95s).ToString("F2"), bytes.ToString("F0"), Short(hashes[name]), cpu.ToString("F2")));

            if (stages)
                breakdown.Add(Stages(name, make, frames, byBytes));
        }

        if (!stages)
            return 0;

        Console.WriteLine();
        Console.WriteLine("where a frame goes, microseconds on average over the same frames (the timed step; \"same\": it leaves the bones exactly as the engine's own step does)");
        Console.Write($"{"scene",-10}");
        foreach (var (group, _) in LinkEngine.Stage.Groups)
            Console.Write($" {group,10}");
        Console.WriteLine($" {"whole",8}  same");
        foreach (var (name, micro, _, whole, same) in breakdown)
        {
            Console.Write($"{name,-10}");
            foreach (var (_, of) in LinkEngine.Stage.Groups)
                Console.Write($" {of.Sum(stage => micro[stage]),10:F1}");
            Console.WriteLine($" {whole,8:F1}  {(same ? "yes" : "NO: the timed step has fallen behind LinkEngine.Step")}");
        }

        Table("the same, part by part", breakdown.Select(row => (row.Name, row.Micro)), "F1");
        if (byBytes)
            Table("bytes allocated a frame, part by part", breakdown.Select(row => (row.Name, row.Bytes)), "F0");

        return 0;
    }

    // ---- what every scene leaves in the bones ----

    private static string Short(ulong sum) => ((uint)(sum ^ (sum >> 32))).ToString("x8", CultureInfo.InvariantCulture);

    /// <summary>
    /// One scene made anew and played for <see cref="SumFrames"/> frames: a sum over every bone of every body after
    /// each of them (FNV-1a over the bones' bits, so the smallest change anywhere gives another sum), and how many
    /// bytes a frame the plugin's part allocated over the <paramref name="byteFrames"/> frames after that.
    /// The same whatever ran before in this process.
    /// </summary>
    internal static (ulong Sum, double Bytes) PoseSum(Func<object> make, int byteFrames = 0)
    {
        SameHandNumbers();
        using var scene = (Scene)make();
        var hash = 14695981039346656037UL;
        for (var k = 0; k < SumFrames; k++)
        {
            Frame(scene, k);
            hash = Hash(scene, hash);
        }

        var allocated = 0L;
        for (var k = 0; k < byteFrames; k++)
            allocated += FrameBytes(scene, SumFrames + k);
        return (hash, byteFrames > 0 ? allocated / (double)byteFrames : 0.0);
    }

    /// <summary>
    /// Which frame a held hand's fingers are worked out on goes by odd or even of a number that counts every hand
    /// ever made in this process (LinkEngine.ClaspFingers), so a scene's bones depend on how many hands were made
    /// before it. Hands are made here until the next one gets an odd number, as the first one of a process does.
    /// </summary>
    private static void SameHandNumbers()
    {
        var nobody = new Member(CharacterSetup.CreateDefault("nobody"), "nobody");
        var setup = new HandSetup();
        while ((new HandState(nobody, setup).Id & 1) != 0)
        {
        }
    }

    /// <summary>
    /// For the checks: the socket nearest to each plug, as the engine names it for the window after every step,
    /// against the same worked out the long way for every socket (LinkEngine.BenchNearest). Over the bench's scenes
    /// and one more, in which seven bodies walk up to the user's from 12 m off to right in front and past, so that
    /// sockets come from far out of reach into reach. How many were compared, how many of those were named for a
    /// socket more than twice the plug's reach away, and how many differ.
    /// </summary>
    internal static (int Compared, int Far, int Differ) NearestSockets()
    {
        var (wasGame, wasReal, wasMeasured) = (BenchBody.Game, BenchBody.Real, Measured);
        (BenchBody.Game, BenchBody.Real, Measured) = (false, null, false);
        try
        {
            var makes = new List<Func<Scene>>();
            foreach (var (_, _, make) in Scenes)
                makes.Add(make);
            makes.Add(() =>
            {
                var s = new Scene();
                AsUser(s.Add(Body(Vector3.Zero, 0f), "User", local: true));
                var bodies = new List<FakeCharacter>();
                for (var i = 1; i < 8; i++)
                {
                    bodies.Add(Body(new Vector3(0f, 0f, 12f), 180f));
                    s.Add(bodies[^1], $"Friend {i}").Setup.Holding = false;
                }

                s.Each = frame =>
                {
                    s.Sway(frame);
                    for (var i = 0; i < bodies.Count; i++)
                    {
                        // Each along its own line past the user, a little to one side, at its own pace.
                        var along = 12f - (0.02f + 0.004f * i) * frame;
                        bodies[i].Place(new Vector3(0.15f * (i - 3), 0.02f * i, along), 180f + 25f * (i - 3), 1f);
                    }
                };
                return s;
            });

            int compared = 0, far = 0, differ = 0;
            for (var m = 0; m < makes.Count; m++)
            {
                var make = makes[m];
                using var scene = make();
                var world = scene.World;
                void Compare()
                {
                    foreach (var member in world.Members)
                    {
                        foreach (var plug in member.Plugs)
                        {
                            if (!world.Enabled || !member.Ready || member.NoAdult || !plug.Found || !plug.Setup.Enabled || plug.Unseen)
                                continue;

                            var (socket, distance, angle, reach) = world.Engine.BenchNearest(plug, world.Members);
                            compared++;
                            if (socket != null && distance > 2f * reach)
                                far++;

                            // The angle to the socket a plug has, or just had, goes by how far in it was a moment
                            // ago, which the step has since moved on: for that one only which socket and how far.
                            var own = ReferenceEquals(socket, plug.Target) || ReferenceEquals(socket, plug.LastTarget);
                            if (!ReferenceEquals(socket, plug.Nearest) || (socket != null && (distance != plug.NearestDistance || reach != plug.ReachWorld || (!own && angle != plug.NearestAngle))))
                                differ++;
                        }
                    }
                }

                // The bench's own scenes until everything in them has been taken; the walk past until the last body has gone by.
                for (var k = 0; k < (m == makes.Count - 1 ? 700 : 200); k++)
                    Frame(scene, k, stepped: Compare);
            }

            return (compared, far, differ);
        }
        finally
        {
            (BenchBody.Game, BenchBody.Real, Measured) = (wasGame, wasReal, wasMeasured);
        }
    }

    /// <summary> Every scene's name, and how to make it: for the checks. </summary>
    internal static IEnumerable<(string Name, Func<object> Make)> AllScenes()
    {
        foreach (var (name, _, make) in Scenes)
            yield return (name, make);
    }

    /// <summary> The file the sums are kept in, beside this source file; null when this build is run somewhere the sources are not. </summary>
    internal static string? RecordedPath([System.Runtime.CompilerServices.CallerFilePath] string here = "")
    {
        var folder = System.IO.Path.GetDirectoryName(here);
        return folder != null && System.IO.Directory.Exists(folder) ? System.IO.Path.Combine(folder, "bench-poses.txt") : null;
    }

    /// <summary>
    /// The bodies the sums are taken on: the checks' own, bodies with as many bones as in the game, and those with
    /// their skin measured as well, as bodies in the game have once the plugin has looked at their models.
    /// </summary>
    internal static readonly (string Name, string What, bool Game, bool Skin)[] Sizes =
    [
        ("small", "the checks' own bodies", false, false),
        ("game", "bodies as in the game", true, false),
        ("skin", "bodies as in the game, their skin measured", true, true),
    ];

    /// <summary> The sums as recorded, by kind of body (see <see cref="Sizes"/>) and scene; empty when there is no file. </summary>
    internal static Dictionary<(string Size, string Scene), ulong> Recorded()
    {
        var sums = new Dictionary<(string, string), ulong>();
        var path = RecordedPath();
        if (path == null || !System.IO.File.Exists(path))
            return sums;

        foreach (var line in System.IO.File.ReadAllLines(path))
        {
            var words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 3 && !line.StartsWith('#') && ulong.TryParse(words[2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var sum))
                sums[(words[0], words[1])] = sum;
        }

        return sums;
    }

    /// <summary> Every scene's sum on bodies of one kind, with the kind of body put back after. </summary>
    internal static List<(string Scene, ulong Sum, double Bytes)> Sums(bool game, bool skin, int byteFrames = 0)
    {
        var (wasGame, wasReal, wasMeasured) = (BenchBody.Game, BenchBody.Real, Measured);
        (BenchBody.Game, BenchBody.Real, Measured) = (game, null, skin);
        try
        {
            var sums = new List<(string, ulong, double)>();
            foreach (var (name, _, make) in Scenes)
            {
                var (sum, bytes) = PoseSum(make, byteFrames);
                sums.Add((name, sum, bytes));
            }

            return sums;
        }
        finally
        {
            (BenchBody.Game, BenchBody.Real, Measured) = (wasGame, wasReal, wasMeasured);
        }
    }

    /// <summary> "bench poses": every scene's sum on bodies of both sizes against the file; with <paramref name="record"/>, the file written anew. </summary>
    private static int Poses(bool record)
    {
        var path = RecordedPath();
        var recorded = Recorded();
        var lines = new List<string>
        {
            "# What every bench scene leaves in the bones: a sum over every bone of every body for its first 600 frames,",
            "# on the checks' own bodies (small), on bodies with as many bones as in the game (game), and on those with",
            "# their skin measured as well (skin).",
            "# The checks compare against these (BenchChecks). After a change that was meant to move bones:",
            "#   Entwine.Tests.exe bench poses record",
        };
        var changed = 0;
        Console.WriteLine($"{"bodies",-6} {"scene",-10} {"sum",-16}  against {path ?? "(no file: the sources are not here)"}");
        foreach (var (size, _, game, skin) in Sizes)
        {
            foreach (var (scene, sum, _) in Sums(game, skin))
            {
                var text = sum.ToString("x16", CultureInfo.InvariantCulture);
                lines.Add($"{size} {scene} {text}");
                var same = recorded.TryGetValue((size, scene), out var was) && was == sum;
                if (!same)
                    changed++;
                Console.WriteLine($"{size,-6} {scene,-10} {text}  {(same ? "as recorded" : recorded.ContainsKey((size, scene)) ? $"CHANGED (recorded: {was:x16})" : "not recorded")}");
            }
        }

        if (record)
        {
            if (path == null)
            {
                Console.WriteLine("nowhere to write the file: the sources are not here");
                return 1;
            }

            System.IO.File.WriteAllLines(path, lines);
            Console.WriteLine($"recorded: {path}");
            return 0;
        }

        Console.WriteLine(changed == 0 ? "every scene as recorded" : $"{changed} sums differ from the file");
        return changed == 0 ? 0 : 1;
    }

    /// <summary>
    /// "bench compare=OTHER.exe": this build and another one in turn, <paramref name="rounds"/> times over, each
    /// running every scene once; then the median over the rounds of each scene's median, for both.
    /// </summary>
    private static int Compare(string other, int rounds, string[] args)
    {
        var mine = Environment.ProcessPath;
        if (mine == null || !System.IO.File.Exists(other))
        {
            Console.WriteLine($"no such build: {other}");
            return 1;
        }

        var pass = args.Where(arg => !arg.StartsWith("compare=", StringComparison.Ordinal) && !arg.StartsWith("rounds=", StringComparison.Ordinal) && arg != "plain").ToList();
        if (!pass.Exists(arg => arg.StartsWith("frames=", StringComparison.Ordinal)))
            pass.Add("frames=1500");
        if (!pass.Exists(arg => arg.StartsWith("runs=", StringComparison.Ordinal)))
            pass.Add("runs=1");
        pass.Add("plain");

        var order = new List<string>();
        var rows = new Dictionary<(string Scene, bool Mine), (List<double> Median, List<double> P95, string Bytes, string Sum)>();
        var cpus = new Dictionary<(string Scene, bool Mine), List<double>>();
        for (var round = 0; round < rounds; round++)
        {
            foreach (var own in new[] { false, true })
            {
                using var process = Process.Start(new ProcessStartInfo(own ? mine : other) { RedirectStandardOutput = true, UseShellExecute = false, Arguments = string.Join(' ', pass.Select(arg => arg.Contains(' ') ? $"\"{arg}\"" : arg)) })!;
                foreach (var line in process.StandardOutput.ReadToEnd().Split('\n'))
                {
                    var cells = line.Trim().Split('\t');
                    if (cells.Length < 6 || cells[0] != "#")
                        continue;

                    // Processor time, from builds that print it.
                    if (cells.Length > 6 && double.TryParse(cells[6], NumberStyles.Float, CultureInfo.InvariantCulture, out var cpu) && cpu > 0)
                    {
                        if (!cpus.TryGetValue((cells[1], own), out var list))
                            cpus[(cells[1], own)] = list = new List<double>();
                        list.Add(cpu);
                    }

                    if (!rows.TryGetValue((cells[1], own), out var row))
                    {
                        row = (new List<double>(), new List<double>(), cells[4], cells[5]);
                        if (!order.Contains(cells[1]))
                            order.Add(cells[1]);
                    }

                    row.Median.Add(double.Parse(cells[2], CultureInfo.InvariantCulture));
                    row.P95.Add(double.Parse(cells[3], CultureInfo.InvariantCulture));
                    rows[(cells[1], own)] = (row.Median, row.P95, cells[4], cells[5]);
                }

                process.WaitForExit();
            }

            Console.Error.WriteLine($"round {round + 1} of {rounds} done");
        }

        // By the clock, the median over the rounds says what it is like on this computer as it is now, and the best
        // round what the code costs with the least of other work in the way. Of processor time, which leaves out the
        // moments the computer took for other work, the median over the rounds. All are medians over a run's frames.
        Console.WriteLine($"{rounds} rounds, microseconds a frame ({string.Join(' ', pass.Where(arg => arg is not ("bench" or "plain")))}); before: {other}");
        Console.WriteLine($"{"",-10} {"processor time",28} {"clock, median of rounds",28} {"clock, best round",28} {"bytes a frame",16}");
        Console.WriteLine($"{"scene",-10} {"before",9} {"now",9} {"times",8} {"before",9} {"now",9} {"times",8} {"before",9} {"now",9} {"times",8} {"before",8} {"now",7}  poses");
        foreach (var scene in order)
        {
            if (!rows.TryGetValue((scene, false), out var before) || !rows.TryGetValue((scene, true), out var now))
                continue;

            var (a, b) = (Median(before.Median), Median(now.Median));
            var (bestA, bestB) = (before.Median.Min(), now.Median.Min());
            var cpuA = cpus.TryGetValue((scene, false), out var listA) ? Median(listA) : 0.0;
            var cpuB = cpus.TryGetValue((scene, true), out var listB) ? Median(listB) : 0.0;
            var cpuText = cpuA > 0 && cpuB > 0 ? $"{cpuA,9:F1} {cpuB,9:F1} {cpuA / cpuB,7:F2}x" : $"{"-",9} {"-",9} {"-",8}";
            Console.WriteLine($"{scene,-10} {cpuText} {a,9:F1} {b,9:F1} {(b > 0 ? a / b : 0),7:F2}x {bestA,9:F1} {bestB,9:F1} {(bestB > 0 ? bestA / bestB : 0),7:F2}x {before.Bytes,8} {now.Bytes,7}  {(before.Sum == now.Sum ? "same" : $"{before.Sum} -> {now.Sum}")}");
        }

        return 0;
    }

    private static void Table(string title, IEnumerable<(string Name, double[] Values)> rows, string format)
    {
        Console.WriteLine();
        Console.WriteLine(title);
        Console.Write($"{"scene",-10}");
        foreach (var stage in LinkEngine.Stage.Names)
            Console.Write($" {stage,10}");
        Console.WriteLine();
        foreach (var (name, values) in rows)
        {
            Console.Write($"{name,-10}");
            foreach (var value in values)
                Console.Write($" {value.ToString(format, CultureInfo.CurrentCulture),10}");
            Console.WriteLine();
        }
    }

    /// <summary> Every bone of every body as it is now, added to a running sum (FNV-1a). </summary>
    private static ulong Hash(Scene s, ulong hash)
    {
        foreach (var body in s.Bodies)
        {
            var skeleton = body.Skel;
            for (var p = 0; p < skeleton->PartialSkeletonCount; p++)
            {
                var pose = skeleton->PartialSkeletons[p].GetHavokPose(0);
                var data = new ReadOnlySpan<uint>(pose->ModelPose.Data, pose->ModelPose.Length * sizeof(FFXIVClientStructs.Havok.Common.Base.Math.QsTransform.hkQsTransformf) / sizeof(uint));
                foreach (var word in data)
                    hash = (hash ^ word) * 1099511628211UL;
            }
        }

        return hash;
    }

    /// <summary> One frame, and how many bytes the plugin's part of it allocated. </summary>
    private static long FrameBytes(Scene s, int frame)
    {
        // The game's part first, by itself, so its own allocations are not counted: Frame does it again, to no effect.
        s.Each?.Invoke(frame);
        var each = s.Each;
        s.Each = null;
        var before = GC.GetAllocatedBytesForCurrentThread();
        Frame(s, frame);
        var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        s.Each = each;
        return bytes;
    }

    /// <summary> Where a frame's time (and with <paramref name="byBytes"/> its allocations) goes in one scene, part by part, and whether the timed step leaves the same bones as the engine's own. </summary>
    private static (string Name, double[] Micro, double[] Bytes, double Whole, bool Same) Stages(string name, Func<Scene> make, int frames, bool byBytes)
    {
        // The same scene twice, one stepped by the engine's own step and one by the timed one: frame for frame the same bones.
        var same = true;
        using (var plain = make())
        using (var timed = make())
        {
            var scratch = new long[LinkEngine.Stage.Count];
            for (var k = 0; k < 600 && same; k++)
            {
                Frame(plain, k);
                Frame(timed, k, scratch);
                same = SameBones(plain, timed);
            }
        }

        using var scene = make();
        var ticks = new long[LinkEngine.Stage.Count];
        for (var k = 0; k < WarmUp; k++)
            Frame(scene, k, ticks);
        Array.Clear(ticks);
        var whole = 0L;
        for (var k = 0; k < frames; k++)
            whole += Frame(scene, WarmUp + k, ticks);

        var micro = new double[ticks.Length];
        for (var i = 0; i < ticks.Length; i++)
            micro[i] = Micro(ticks[i]) / frames;

        // Allocations in a pass of their own: asking how much was allocated takes time too.
        var bytes = new double[ticks.Length];
        if (byBytes)
        {
            var counted = new long[LinkEngine.Stage.Count];
            for (var k = 0; k < AllocFrames; k++)
                Frame(scene, WarmUp + frames + k, ticks, counted);
            for (var i = 0; i < counted.Length; i++)
                bytes[i] = counted[i] / (double)AllocFrames;
        }

        return (name, micro, bytes, Micro(whole) / frames, same);
    }

    private static bool SameBones(Scene a, Scene b)
    {
        for (var c = 0; c < a.Bodies.Count; c++)
        {
            var one = a.Bodies[c].Skel;
            var two = b.Bodies[c].Skel;
            for (var p = 0; p < one->PartialSkeletonCount; p++)
            {
                var poseA = one->PartialSkeletons[p].GetHavokPose(0);
                var poseB = two->PartialSkeletons[p].GetHavokPose(0);
                var bytes = poseA->ModelPose.Length * sizeof(FFXIVClientStructs.Havok.Common.Base.Math.QsTransform.hkQsTransformf);
                if (!new ReadOnlySpan<byte>(poseA->ModelPose.Data, bytes).SequenceEqual(new ReadOnlySpan<byte>(poseB->ModelPose.Data, bytes)))
                    return false;
            }
        }

        return true;
    }

    /// <summary> How many bytes can be allocated here between two gen0 collections: measured, by allocating until a few have happened. </summary>
    private static long Gen0Budget()
    {
        GC.Collect();
        var start = GC.CollectionCount(0);
        var before = GC.GetAllocatedBytesForCurrentThread();
        var first = 0L;
        var keep = new object?[64];
        var k = 0;
        while (GC.CollectionCount(0) < start + 5)
        {
            keep[k++ & 63] = new byte[256];
            if (first == 0 && GC.CollectionCount(0) > start)
                first = GC.GetAllocatedBytesForCurrentThread();
        }

        GC.KeepAlive(keep);
        return Math.Max(1, (GC.GetAllocatedBytesForCurrentThread() - first) / 4);
    }

    // ---- single parts ----

    /// <summary> What single bone reads, writes and moves, a character's parts read, and an arm worked out cost, each by itself. </summary>
    private static void Parts()
    {
        Console.WriteLine();
        static void Time(string what, int times, Action<int> work, Action? between = null, int every = 0)
        {
            // The best of a few passes: the first ones warm up.
            var best = double.MaxValue;
            for (var pass = 0; pass < 6; pass++)
            {
                var spent = 0L;
                var start = Stopwatch.GetTimestamp();
                for (var k = 0; k < times; k++)
                {
                    work(k);
                    if (every > 0 && k % every == every - 1)
                    {
                        spent += Stopwatch.GetTimestamp() - start;
                        between?.Invoke();
                        start = Stopwatch.GetTimestamp();
                    }
                }

                spent += Stopwatch.GetTimestamp() - start;
                best = Math.Min(best, spent * 1e9 / Stopwatch.Frequency / times);
            }

            Console.WriteLine($"{what,-78} {(best >= 1000 ? $"{best / 1000,8:F2} us" : $"{best,8:F1} ns")}");
        }

        using var body = Body(Vector3.Zero, 0f);
        var editor = new PoseEditor(0, 1);
        editor.Begin(body.Skel);
        var hand = editor.Find("j_te_r");
        var names = new[] { "j_te_r", "j_ude_a_l", "j_kosi", "j_sebo_b", "j_kao", "iv_ochinko_c", "j_naka_b_r", "j_asi_e_l", "n_hara", "j_f_eye_l", "j_kami_a", "no_such_bone" };
        var sink = 0f;
        Time("finding a bone by its name (found before)", 2_000_000, k => sink += editor.Find(names[k % names.Length]).Index);
        Time("reading one bone", 2_000_000, _ =>
        {
            editor.TryGet(hand, out var at);
            sink += at.Pos.X;
        });
        Time("reading and writing one bone (written before this frame)", 2_000_000, _ =>
        {
            editor.TryGet(hand, out var at);
            editor.Set(hand, at);
        });
        var upper = editor.Find("j_ude_a_r");
        Time("asking whether one bone hangs below another (hand, upper arm)", 2_000_000, _ => sink += editor.IsDescendant(hand.Partial, hand.Index, upper.Index) ? 1 : 0);

        void Fresh()
        {
            body.ResetPose();
            editor.End();
            editor.Begin(body.Skel);
        }

        foreach (var name in new[] { "j_naka_b_r", "j_naka_a_r", "iv_ochinko_c", "n_hte_r", "j_te_r", "j_ude_b_r", "j_ude_a_r", "j_asi_e_l", "j_kao", "j_kubi", "j_sebo_c", "j_sebo_a", "j_kosi", "j_f_eye_l" })
        {
            var bone = editor.Find(name);
            if (!bone.Valid || !editor.TryGet(bone, out var at))
                continue;

            // What moves: the bones below it, and with them the face, hair and gear that hang on one of those.
            Fresh();
            editor.MoveSubtree(bone, at.Pos, at.Pos + Vector3.UnitY, Quaternion.Identity, includeSelf: false, exclude: BoneRef.None);
            var moved = Changed(body);
            Fresh();
            Time($"moving all that hangs on {name} ({moved} bones move)", 20_000,
                _ => editor.MoveSubtree(bone, at.Pos, at.Pos, Quaternion.Identity, includeSelf: false, exclude: BoneRef.None), Fresh, 1);
        }

        Fresh();
        Time("an editor beginning and ending a frame, nothing written", 500_000, _ =>
        {
            editor.End();
            editor.Begin(body.Skel);
        });

        // A frame in which the whole upper body was written, then the next frame's beginning: every bone written is looked at once more.
        var spine = editor.Find("j_sebo_a");
        editor.TryGet(spine, out var spineAt);
        Fresh();
        editor.MoveSubtree(spine, spineAt.Pos, spineAt.Pos + Vector3.UnitY, Quaternion.Identity, includeSelf: true, exclude: BoneRef.None);
        var upperBody = Changed(body);
        void UpperBodyWritten()
        {
            editor.End();
            body.ResetPose();
            editor.Begin(body.Skel);
            editor.MoveSubtree(spine, spineAt.Pos, spineAt.Pos, Quaternion.Identity, includeSelf: true, exclude: BoneRef.None);
            editor.End();
            body.ResetPose();
        }

        UpperBodyWritten();
        Time($"an editor beginning a frame after {upperBody} bones were written in the last", 20_000, _ => editor.Begin(body.Skel), UpperBodyWritten, 1);
        editor.End();

        // A character's parts read, as at the start of every step; and an arm worked out, as for every hand that holds.
        Console.WriteLine();
        using var scene = Scenes.First(candidate => candidate.Name == "hands").Make();
        for (var k = 0; k < WarmUp; k++)
            Frame(scene, k);
        var world = scene.World;
        for (var i = 0; i < world.Characters.Count; i++)
        {
            world.Characters[i].ResetPose();
            world.Editors[i].Begin(world.Characters[i].Skel);
            world.Members[i].Editor = world.Editors[i];
        }

        var user = world.Members[0];
        var friend = world.Members[1];
        var engine = world.Engine;
        Time($"one character's parts read ({user.Plugs.Count} plug, {user.Sockets.Count} sockets, {user.Hands.Count} hands, {user.Spots.Count} places)", 200_000, _ => engine.BenchRead(user));
        Time("  of which its hands", 500_000, _ => LinkEngine.BenchReadHands(user));
        Time("  of which its places", 200_000, _ => LinkEngine.BenchReadSpots(user));
        Time("  of which its sockets", 500_000, _ => LinkEngine.BenchReadSockets(user));
        Time("  of which its plugs", 500_000, _ => LinkEngine.BenchReadPlugs(user));
        engine.BenchRead(user);
        engine.BenchRead(friend);

        var held = user.Hands[Right];
        var grip = held.GripModel + new Vector3(0.02f, 0.05f, 0.03f);
        var step = engine.BenchStepCount;
        Time("an arm worked out for a point, the hand not turned (LinkEngine.SolveArm)", 500_000, _ => sink += LinkEngine.BenchSolveArm(held, grip, Vector3.Zero, Vector3.Zero, false, step, Dt));
        Time("an arm worked out, the palm and fingers turned to the other hand's", 500_000, _ => sink += LinkEngine.BenchSolveArm(held, grip, Vector3.UnitX, Vector3.UnitZ, true, step, Dt));
        Time("where two hands meet (LinkEngine.MeetingPoint)", 1_000_000, _ => sink += LinkEngine.MeetingPoint(held, friend.Hands[Left], out var _).X);
        if (user.Plugs.Count > 0 && friend.Sockets.Count > 0 && user.Plugs[0].Found && friend.Sockets[0].Found)
        {
            Time("a plug looking closely at one socket of another body (PlugSolver.Assess)", 1_000_000, _ => sink += engine.BenchAssess(user.Plugs[0], friend.Sockets[0]) ? 1 : 0);
            Time("a plug passing over one socket far out of its reach", 1_000_000, _ => sink += engine.BenchPassOver(user.Plugs[0], friend.Sockets[0]));
        }

        GC.KeepAlive(sink);
    }

    /// <summary> How many bones of a body are not where the animation has them. </summary>
    private static int Changed(FakeCharacter body)
    {
        var count = 0;
        for (var p = 0; p < body.Partials.Length; p++)
        {
            foreach (var bone in body.Partials[p].Bones)
            {
                if (body.Now(bone.Name, p).Pos != bone.Pos)
                    count++;
            }
        }

        return count;
    }
}
