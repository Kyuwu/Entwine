using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Plugin.Services;
using Entwine.Companions;
using Entwine.Cum;
using Entwine.Deform;
using Entwine.Pairs;
using Entwine.Intimate;
using Entwine.Tests;
using Entwine.Windows;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;
using Character = FFXIVClientStructs.FFXIV.Client.Game.Character.Character;
using ObjectType = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.ObjectType;

namespace Entwine.Preview;

/// <summary> The whole plugin with the floating friend out, as the game runs it: the user's body lies in made-up memory as the game's own does, the render hook's own code runs over it
/// (the deformer's whole frame to its end, then the friend), and the friend is made, drawn and taken away on a made-up game. What shows of it is read from there. </summary>
internal sealed unsafe class FriendGame : IDisposable
{
    private const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
    public const float Dt = 1f / 60f;

    public readonly FakeGame Game = new();
    public readonly Body Me;
    public readonly OrbiterService Service;
    public readonly FakeStandInWorld Drawn;

    /// <summary> All three of them, each with a made-up game of its own to be drawn in. </summary>
    public readonly OrbiterGroup Group;
    public readonly FakeStandInWorld[] Worlds = new FakeStandInWorld[OrbiterGroup.Most];
    private readonly OrbiterBody[] bodies = new OrbiterBody[OrbiterGroup.Most];
    private readonly ManualResetEventSlim over = new();
    private readonly List<nint> blocks = new();
    private readonly Human* human;
    private readonly GameObject* actor;
    private readonly MethodInfo hook = typeof(Plugin).GetMethod("OnAfterPoseEdits", Any)!;
    private long micros = 2_000_000;

    public FriendGame(FakeCharacter who)
    {
        AnimWorld.NewTable();

        // Nobody looks: no camera.
        Control.Addresses.Instance.Value = Block(sizeof(Control));
        Me = Game.Add("Aria Vale", who, SetupSource.Mine);
        Game.LogIn("Aria Vale");
        (Game.Config.Enabled, Game.Config.AdultContent, Game.Config.IntimateMode, Game.Config.CumEnabled) = (true, true, true, true);
        Me.Member.Runtime.Setup.Sockets = [PartTemplates.NewSocket(PartTemplates.Vagina), PartTemplates.NewSocket(PartTemplates.Anus), PartTemplates.NewSocket(PartTemplates.Mouth)];
        (Me.Member.Runtime.Setup.Hugs, Me.Member.Runtime.Setup.Kiss, Me.Member.Runtime.Setup.Holding) = (false, false, false);
        Game.Seat(Me, 0, 1);
        Game.Plugin.Intimate.Clock = () => micros;

        // The user's character as the game has it: an object with a drawn body of a person's, whose bones are the made-up character's.
        actor = (GameObject*)AnimWorld.NewCharacter(0, 0x1000_0001);
        human = (Human*)Block(sizeof(Human));
        var calls = (nint*)Block(sizeof(nint) * 200);
        for (var k = 0; k < 200; k++)
            calls[k] = (nint)(delegate* unmanaged<nint, nint>)&Nothing;
        calls[2] = (nint)(delegate* unmanaged<nint, ObjectType>)&DrawnAs;
        calls[50] = (nint)(delegate* unmanaged<nint, CharacterBase.ModelType>)&ModelOf;
        *(nint**)human = calls;
        var own = (nint*)Block(sizeof(nint) * 200);
        for (var k = 0; k < 200; k++)
            own[k] = (nint)(delegate* unmanaged<nint, nint>)&Nothing;
        own[1] = (nint)(delegate* unmanaged<nint, GameObjectId>)&IdOf;
        *(nint**)actor = own;
        ((CharacterBase*)human)->Skeleton = who.Skel;
        human->RaceSexId = 801;
        actor->DrawObject = (DrawObject*)human;
        Give("ObjectTable", Stand.Make<IObjectTable>((method, _) => method.Name == "get_LocalPlayer" ? Player() : null));

        // The friend's own side of the game, made up: its place in the object table, Penumbra, and files that are there at once.
        this.Service = Game.Orbiter;
        this.Group = Game.Orbiters;
        for (var i = 0; i < OrbiterGroup.Most; i++)
        {
            var world = Worlds[i] = new FakeStandInWorld { FirstIndex = 230 + 100 * i };
            var body = bodies[i] = new OrbiterBody(world, new FakePenumbra { World = world }, new OrbiterFiles(Path.GetTempPath(), _ =>
            {
                over.Wait();
                return null;
            }), new StandInTurns(), Game.Deformer.Gate, _ => { }, which: i);
            Set(Group[i], "body", body);
            world.OurModel = () => OrbiterFiles.ModelName(Get<OrbiterModel>(body, "model"));
        }

        Drawn = Worlds[0];
    }

    /// <summary> Somebody else comes: an object of the game with a drawn body of a person's, in the scene as a pair with a setup of their own is. </summary>
    public Body Comes(string name, FakeCharacter who, ushort index, CharacterSetup setup)
    {
        var id = 0x1000_0000u + index;
        var other = (GameObject*)AnimWorld.NewCharacter(index, id);
        var calls = (nint*)Block(sizeof(nint) * 200);
        for (var k = 0; k < 200; k++)
            calls[k] = (nint)(delegate* unmanaged<nint, nint>)&Nothing;
        calls[1] = (nint)(delegate* unmanaged<nint, GameObjectId>)&IdOfOther;
        *(nint**)other = calls;
        var drawn = (Human*)Block(sizeof(Human));
        *(nint*)drawn = *(nint*)human;
        ((CharacterBase*)drawn)->Skeleton = who.Skel;
        drawn->RaceSexId = 101;
        other->DrawObject = (DrawObject*)drawn;
        setup.Adult = true;
        var body = Game.Add(name, who, SetupSource.Pair, setup);
        Game.Seat(body, index, id);
        return body;
    }

    /// <summary> They leave the game again. </summary>
    public void Goes(Body body, ushort index)
    {
        AnimWorld.Table->Objects.IndexSorted[index] = (GameObject*)null;
        Game.Bodies.Remove(body);
        Game.Deformer.Remove(body.Member);
    }

    [UnmanagedCallersOnly]
    private static GameObjectId IdOfOther(nint other) => new() { Id = ((GameObject*)other)->EntityId };

    private static void Give(string name, object value) => typeof(Plugin).GetProperty(name, BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, value);

    private IPlayerCharacter Player() => Stand.Make<IPlayerCharacter>((method, _) => method.Name switch
    {
        "get_Name" => (SeString)Game.LocalName,
        "get_ObjectIndex" => (ushort)0,
        "get_GameObjectId" => 1UL,
        "get_Address" => (nint)actor,
        _ => null,
    });

    private nint Block(int size)
    {
        var block = (nint)NativeMemory.AllocZeroed((nuint)size);
        blocks.Add(block);
        return block;
    }

    [UnmanagedCallersOnly]
    private static nint Nothing(nint _) => 0;

    [UnmanagedCallersOnly]
    private static ObjectType DrawnAs(nint _) => ObjectType.CharacterBase;

    [UnmanagedCallersOnly]
    private static CharacterBase.ModelType ModelOf(nint _) => CharacterBase.ModelType.Human;

    [UnmanagedCallersOnly]
    private static GameObjectId IdOf(nint _) => new() { Id = 1 };

    public static T Get<T>(object of, string field) => (T)of.GetType().GetField(field, Any)!.GetValue(of)!;
    public static void Set(object of, string field, object? value) => of.GetType().GetField(field, Any)!.SetValue(of, value);

    /// <summary> The game draws the user's body as a Lalafell from now on, or as a grown one again; or not at all. </summary>
    public bool Small { set => human->RaceSexId = (ushort)(value ? 1201 : 801); }

    public bool Undrawn { set => actor->DrawObject = value ? null : (DrawObject*)human; }

    /// <summary> The model that shows this frame, by its id; empty while none does. </summary>
    public string Shows => Drawn.Things.Values.FirstOrDefault(thing => thing.Visible) is { ModelFile: { } file } ? file[(file.IndexOf("_entwine_", StringComparison.Ordinal) + 9)..^4] : string.Empty;

    /// <summary> Where each of the three shows this frame; null for one that does not. </summary>
    public Vector3? PlaceOf(int which) => Worlds[which].Things.Values.FirstOrDefault(thing => thing.Visible)?.LastPose is { } pose ? pose.Bones[0].At : null;

    public CumStandInPose? Pose => Drawn.Things.Values.FirstOrDefault(thing => thing.Visible)?.LastPose;

    public Flight Flight => Get<Flight>(Service, "flight");

    /// <summary> What the game does between its update and its drawing: a body may change in there. </summary>
    public Action? Between;

    /// <summary> How long a frame takes, in seconds. </summary>
    public float Step = Dt;

    /// <summary> One frame of the game: its update on the main thread, its pose anew, and the render hook. </summary>
    public void Frame()
    {
        // A model of the user's own is read on a worker: it gets its time.
        micros += (long)(Step * 1_000_000);
        for (var i = 0; i < OrbiterGroup.Most; i++)
        {
            if (Get<Task?>(Group[i], "ownReading") is { IsCompleted: false } reading)
                reading.Wait(1000);
            Worlds[i].Clock += (long)(Step * 1000f) + 1;
            if (Get<Task<CumFiles.Prepared>?>(bodies[i], "writing") is null or { IsCompleted: false })
                Set(bodies[i], "writing", Task.FromResult(Ready()));
            Set(Group[i], "readyAt", 0L);
        }

        Group.Tick();
        Game.Plugin.Intimate.Tick();
        Game.Plugin.Shots.Tick();
        Between?.Invoke();
        foreach (var body in Game.Bodies)
            body.Character.ResetPose();
        Set(Game.Deformer, "lastTicks", System.Diagnostics.Stopwatch.GetTimestamp() - (long)(System.Diagnostics.Stopwatch.Frequency * Step));
        for (var i = 0; i < OrbiterGroup.Most; i++)
            Set(Group[i], "lastFrame", Get<System.Diagnostics.Stopwatch>(Group[i], "clock").ElapsedMilliseconds - (long)(Step * 1000f) - 1);
        hook.Invoke(Game.Plugin, null);
        Game.Plugin.Intimate.Draw();
    }

    private static CumFiles.Prepared Ready()
    {
        var made = new CumFiles.Prepared();
        made.Files["made up"] = "made up";
        return made;
    }

    public bool Until(Func<bool> done, float seconds)
    {
        for (var s = 0f; s < seconds; s += Dt)
        {
            Frame();
            if (done())
                return true;
        }

        return false;
    }

    public void Run(float seconds) => Until(() => false, seconds);

    public void Dispose()
    {
        over.Set();
        foreach (var body in Game.Bodies)
            body.Character.Dispose();
        AnimWorld.FreeAll();
        Control.Addresses.Instance.Value = 0;
        foreach (var block in blocks)
            NativeMemory.Free((void*)block);
    }
}

/// <summary> The floating friend in the whole plugin. Run: preview friend. </summary>
internal static class FriendChecks
{
    private static int passed, failed;

    private static void Check(string what, bool ok)
    {
        (passed, failed) = ok ? (passed + 1, failed) : (passed, failed + 1);
        if (!ok)
            Console.WriteLine($"FAIL  {what}");
        else if (Told)
            Console.WriteLine($"ok    {what}");
    }

    public static bool Told;

    /// <summary> All of them, or with "aimed" only the way to an aimed place, which takes the longest. </summary>
    public static int Run(bool aimed = false)
    {
        (passed, failed) = (0, 0);
        var folder = Path.Combine(Path.GetTempPath(), $"entwine-friend-checks-{Environment.ProcessId}");
        Directory.CreateDirectory(folder);
        try
        {
            if (!aimed)
            {
                NoPart();
                TurnedSmall();
                OwnOnes(folder);
                SaysAnother(folder);
                LeftBehind(folder);
                ToldNothing(folder);
                ThreeAtOnce();
                InHands();
                WithSomebody();
                ThreeByLot();
                StaysFromTheStart();
            }

            FliesToAim(folder);
        }
        finally
        {
            Directory.Delete(folder, true);
        }

        Console.WriteLine($"friend, whole plugin: {passed} passed, {failed} failed");
        return failed;
    }

    internal static FriendGame Made(string model, OrbiterPlace goes = OrbiterPlace.Round, string own = "", FakeCharacter? who = null)
    {
        var g = new FriendGame(who ?? FakeCharacter.WithSockets(Vector3.Zero, 0f));
        g.Game.Config.Orbiter = new OrbiterConfig { Model = model, OwnModel = own, Goes = goes == OrbiterPlace.Hand ? goes : OrbiterPlace.Round, Into = OrbiterGroup.IsOpening(goes) ? goes : OrbiterPlace.Round };
        return g;
    }

    /// <summary> In how many of the frames of so many seconds each model showed; the ones that never did are not in it. </summary>
    private static Dictionary<string, int> Seen(FriendGame g, float seconds)
    {
        var seen = new Dictionary<string, int>();
        g.Until(() =>
        {
            if (g.Shows is { Length: > 0 } shows)
                seen[shows] = seen.GetValueOrDefault(shows) + 1;
            return false;
        }, seconds);
        return seen;
    }

    /// <summary> How far the first and the middle finger of the hand that is most closed are off how the game has them, in degrees. </summary>
    private static float Closed(FriendGame g)
    {
        var most = 0f;
        foreach (var bone in new[] { "j_hito_a_r", "j_hito_b_r", "j_naka_a_r", "j_naka_b_r", "j_hito_a_l", "j_hito_b_l", "j_naka_a_l", "j_naka_b_l" })
        {
            var (hand, who) = ($"j_te_{bone[^1]}", g.Me.Character);
            var (now, usual) = (Quaternion.Conjugate(who.Now(hand).Rot) * who.Now(bone).Rot, Quaternion.Conjugate(who.Rest(hand).Rot) * who.Rest(bone).Rot);
            most = MathF.Max(most, 2f * MathF.Acos(Math.Clamp(MathF.Abs(Quaternion.Dot(Quaternion.Normalize(now), Quaternion.Normalize(usual))), 0f, 1f)) * 57.3f);
        }

        return most;
    }

    private static string Words(Dictionary<string, int> seen) => seen.Count == 0 ? "nothing" : string.Join(", ", seen.Select(s => $"{s.Key} in {s.Value} frames"));

    /// <summary> Picked on another character, and summoned on one whose body takes no part in anything for adults: only the everyday model comes, wherever it is to be. </summary>
    private static void NoPart()
    {
        foreach (var goes in new[] { OrbiterPlace.Round, OrbiterPlace.Hand, OrbiterPlace.Vagina })
        {
            foreach (var on in new[] { true, false })
            {
                using var g = Made("dildo", goes);
                (g.Small, g.Game.Config.Enabled) = (true, on);
                g.Service.Summon();
                var seen = Seen(g, 8f);
                var closed = Closed(g);
                Check($"no part: with the dildo picked for {goes}{(on ? string.Empty : ", Entwine off")}, such a body has the heart alone ({Words(seen)}; a finger bent {closed:F0} degrees)",
                    seen.Keys.SequenceEqual(["heart"]) && closed < 1f && g.Game.Config.Orbiter!.Model == "dildo");
            }
        }
    }

    /// <summary> Out already when the user's body is drawn as one that takes no part, wherever it is: nothing of it from that very frame on. And again there once the body takes part. </summary>
    private static void TurnedSmall()
    {
        foreach (var (goes, anew) in new[] { (OrbiterPlace.Round, true), (OrbiterPlace.Round, false), (OrbiterPlace.Hand, true), (OrbiterPlace.Hand, false), (OrbiterPlace.Vagina, true), (OrbiterPlace.Vagina, false), (OrbiterPlace.Mouth, false) })
        {
            using var g = Made("dildo", goes);
            var me = g.Me.Member.Runtime;
            g.Service.Summon();
            g.Run(1f);
            if (goes >= OrbiterPlace.Vagina)
                g.Game.Command("intimate");
            var there = g.Until(() => goes switch { OrbiterPlace.Round => g.Shows == "dildo", OrbiterPlace.Hand => g.Flight.Held, _ => me.Friend.InDepth > 0.08f }, 20f);
            var (before, held) = (g.Shows, Closed(g));

            // Most often it is taken from the screen and drawn anew: while no body is there it stays the one it was, then it goes. Or it is another from one frame to the next,
            // and only once the game's update is over: the friend was looked after by then.
            g.Undrawn = anew;
            var gone = anew ? Seen(g, 0.2f) : [];
            g.Undrawn = false;
            if (anew)
                g.Small = true;
            else
                g.Between = () => g.Small = true;
            g.Frame();
            g.Between = null;
            var closed = Closed(g);
            var at = g.Shows;
            var asIs = g.Me.Character.PoseIsUntouched(out var moved);
            var seen = Seen(g, 4f);
            Check($"turned small, it was at {goes} ({there}, {before}{(anew ? $"; undrawn: {Words(gone)}" : string.Empty)}): not one frame more of it (in the first: \"{at}\", then {Words(seen)}), and the everyday one comes",
                there && before == "dildo" && at != "dildo" && seen.Keys.SequenceEqual(["heart"]) && !gone.ContainsKey("heart"));
            Check($"turned small, it was at {goes}: from that very frame on the body is as the game has it ({(asIs ? "it is" : moved)})", asIs);
            if (goes == OrbiterPlace.Hand)
                Check($"turned small, it was held: from that frame on the fingers are as the game has them (a finger bent {held:F0} degrees, then {closed:F0})", held > 10f && closed < 1f);
            g.Small = false;
            seen = Seen(g, 4f);
            Check($"turned back: the one that was picked comes again ({Words(seen)})", g.Shows == "dildo");
        }
    }

    /// <summary> Models of the user's own: an everyday one is for every body, one whose .json makes it one for adults is not. </summary>
    private static void OwnOnes(string folder)
    {
        foreach (var (what, json, adult) in new[]
                 {
                     ("with no .json", null, false), ("with a name alone", """{ "name": "Candle" }""", false), ("that cums", """{ "cums": true }""", true), ("with balls", """{ "balls": true }""", true),
                     ("that says how it goes in", """{ "tip": [0, 0.18, 0], "stop": [0, 0.03, 0], "shaft radius": 0.02 }""", true),
                 })
        {
            var obj = Path.Combine(folder, $"own{what.Length}.obj");
            File.WriteAllText(obj, Cylinder(0.02f, 0.18f));
            if (json != null)
                File.WriteAllText(Path.ChangeExtension(obj, ".json"), json);
            foreach (var small in new[] { true, false })
            {
                using var g = Made(OwnModels.Id, own: obj);
                g.Small = small;
                g.Service.Summon();
                var seen = Seen(g, 6f);
                var own = seen.Keys.Any(k => k.StartsWith("own", StringComparison.Ordinal));
                var (_, names, picked, listed) = new MainWindow(g.Game.Plugin).OrbiterChoices(g.Game.Config.Orbiter!, g.Service.OffersAdult);
                Check($"own model {what}: {(small ? "for a body that takes no part" : "for any other")} the Model list has {string.Join(", ", names)}, with {names[picked]} picked",
                    listed == !(small && adult) && picked == (listed ? names.Length - 1 : 0) && names.Contains("Dildo") == !small && (listed || names[^1] == MainWindow.OrbiterOwn));
                Check($"own model {what}: {(small ? "a body that takes no part" : "any other")} has {(small && adult ? "the heart" : "it")} ({Words(seen)})", seen.Count == 1 && own == !(small && adult));
            }
        }
    }

    /// <summary> A .json that comes beside a model, or is another by now, counts in the Model list too, though the file picked is the same; one far too long to be one is not read. </summary>
    private static void SaysAnother(string folder)
    {
        // Its shape goes into the temporary folder as a model the game can draw (OrbiterFiles): so the row may say that it is never sent, and no more than that.
        Check($"own model: the Model row says that it is never sent, and not that it goes nowhere else (\"{MainWindow.OrbiterModelHelp}\")",
            MainWindow.OrbiterModelHelp.Contains("never sent", StringComparison.Ordinal) && !MainWindow.OrbiterModelHelp.Contains("nowhere", StringComparison.Ordinal));

        var obj = Path.Combine(folder, "later.obj");
        var side = Path.ChangeExtension(obj, ".json");
        File.WriteAllText(obj, Cylinder(0.02f, 0.18f));
        using var g = Made(OwnModels.Id, own: obj);
        g.Small = true;
        g.Frame();
        var window = new MainWindow(g.Game.Plugin);
        string Last() => window.OrbiterChoices(g.Game.Config.Orbiter!, g.Service.OffersAdult).Names[^1];
        var before = Last();
        File.WriteAllText(side, """{ "name": "Another", "cums": true }""");
        FriendGame.Set(window, "orbiterOwnReadAt", Environment.TickCount64 - 2000);
        var small = Last();
        g.Small = false;
        g.Frame();
        var grown = Last();
        File.WriteAllText(side, "{ }" + new string(' ', 1 << 20));
        Check($"own model, its .json written later: the Model list has \"{before}\", then \"{small}\" for a body that takes no part and \"{grown}\" for any other; one of 1 MB counts as one for adults",
            before == "later" && small == MainWindow.OrbiterOwn && grown == "Another" && OrbiterModels.OwnIsAdult(obj));
    }

    internal static string Cumming(string folder)
    {
        var obj = Path.Combine(folder, "cums.obj");
        File.WriteAllText(obj, Cylinder(0.02f, 0.18f));
        File.WriteAllText(Path.ChangeExtension(obj, ".json"), """{ "cums": true }""");
        return obj;
    }

    /// <summary> Gone from an opening at once, as GPose begins or it is sent away, and out again to float round the user: at a climax of the user's own nothing is shot from where it was. </summary>
    private static void LeftBehind(string folder)
    {
        var obj = Cumming(folder);
        using var g = Made(OwnModels.Id, OrbiterPlace.Vagina, obj);
        g.Service.Summon();
        g.Run(1f);
        g.Game.Command("intimate");
        var me = g.Me.Member.Runtime;
        var into = g.Until(() => me.Friend.InDepth > 0.08f, 20f);
        var shot = g.Service.Shoots(out _, out _, out _, out _);

        // The game takes it, as a change of GPose does, right after it was switched back to its round in the menu.
        g.Game.Config.Orbiter!.Into = OrbiterPlace.Round;
        g.Frame();
        g.Drawn.GPose = true;
        g.Run(4f);
        var stale = g.Service.Shoots(out var tip, out _, out _, out _);
        Check($"left behind: back on its round it shoots nothing ({into}, in it shoots: {shot}; after: {stale}, from {tip}; shows \"{g.Shows}\")", into && shot && !stale && g.Shows.Length > 0);
    }

    /// <summary> Pulled out to a place of the menu it really flies there, through the plugin's own order of a frame: the engine's step, what lets go of the bodies after it, and only then the friend.
    /// It cums onto that place, goes no faster than it flies, turns over nowhere, and goes back in after. Picked anew in the middle, it goes back first. </summary>
    private static void FliesToAim(string folder)
    {
        var obj = Cumming(folder);
        foreach (var goes in new[] { OrbiterPlace.Vagina, OrbiterPlace.Anus, OrbiterPlace.Mouth })
        foreach (var (aim, bone, front) in new[] { (FinishAim.Face, "j_kao", 1f), (FinishAim.Chest, "j_sebo_c", 1f), (FinishAim.Belly, "j_sebo_a", 1f), (FinishAim.Back, "j_sebo_b", -1f) })
        {
            // One made-up body has the openings below, the other a chest.
            if (goes != OrbiterPlace.Mouth && aim == FinishAim.Chest)
                continue;
            using var g = Made(OwnModels.Id, goes, obj, goes == OrbiterPlace.Mouth ? FakeCharacter.Soft(Vector3.Zero, 0f) : null);
            (g.Game.Config.Orbiter!.PullOut, g.Game.Config.Orbiter.Aim) = (true, (int)aim);
            var intimate = g.Game.Plugin.Intimate;
            var (aimed, far, fastest, turns, off) = (0, 0f, 0f, 0f, 0);
            (Vector3 Tip, Vector3 Way)? last = null;
            void Look()
            {
                var flight = FriendGame.Get<AimFlight>(g.Service, "aimed");
                if (!g.Service.Shoots(out var tip, out var way, out var inside, out var onto) || !flight.Off)
                {
                    last = null;
                    return;
                }

                off++;
                if (last is { } was)
                    (fastest, turns) = (MathF.Max(fastest, Vector3.Distance(tip, was.Tip) / g.Step), MathF.Max(turns, MathF.Acos(Math.Clamp(Vector3.Dot(way, was.Way), -1f, 1f)) / g.Step));
                last = (tip, way);
                if (onto is not { } place || inside != null)
                    return;
                aimed++;
                var from = g.Me.Character.WorldNow(bone);
                far = MathF.Max(far, Vector3.Distance(place, from));
                if (!(MathF.Abs(Vector3.Distance(tip, place) - AimFlight.Away) < 0.01f) || !(Vector3.Dot(way, Vector3.Normalize(place - tip)) > 0.99f) || !((tip - from).Z * front > 0.1f))
                    far = float.MaxValue;
            }

            bool Goes(Func<bool> done, float seconds) => g.Until(() =>
            {
                Look();
                return done();
            }, seconds);

            g.Service.Summon();
            g.Run(1f);
            g.Game.Command("intimate");
            var ready = g.Until(() => intimate.State.Touch.Does == SoloHand.Friend, 20f);
            intimate.View.Climax?.Invoke();
            var came = Goes(() => intimate.State.Now.Phase == IntimatePhase.Climax, 20f);
            Goes(() => intimate.State.Now.Phase != IntimatePhase.Climax, 20f);
            var back = Goes(() => intimate.State.Touch.Does == SoloHand.Friend, 20f);
            Check($"aimed: out of {goes} to {aim} it is there for {aimed} frames of the climax ({off} away from the opening), {(far < 1f ? $"{far * 100f:F0} cm from the bone there" : "not at it")}, at {fastest:F1} m/s and {turns:F0} rad/s at the most; back in after: {back}",
                ready && came && aimed > 60 && far < 0.25f && fastest < 6f && turns < 16f && back);
        }

        using var other = Made(OwnModels.Id, OrbiterPlace.Vagina, obj);
        (other.Game.Config.Orbiter!.PullOut, other.Game.Config.Orbiter.Aim) = (true, (int)FinishAim.Face);
        other.Service.Summon();
        other.Run(1f);
        other.Game.Command("intimate");
        other.Until(() => other.Game.Plugin.Intimate.State.Touch.Does == SoloHand.Friend, 20f);
        other.Game.Plugin.Intimate.View.Climax?.Invoke();
        bool There() => other.Service.Shoots(out _, out _, out _, out var onto) && onto != null;
        var first = other.Until(There, 20f);
        var way = FriendGame.Get<AimFlight>(other.Service, "aimed");
        other.Game.Config.Orbiter.Aim = (int)FinishAim.Back;
        var least = 1f;
        var second = other.Until(() =>
        {
            least = MathF.Min(least, way.Share);
            return way.For == FinishAim.Back && There();
        }, 6f);
        Check($"aimed: another place picked while it is at one, it goes back to the opening first ({least:F2} of the way left), then there", first && least == 0f && (second || other.Game.Plugin.Intimate.State.Now.Phase != IntimatePhase.Climax));
    }

    /// <summary> A climax it brings on is told to no pair, however it ends: in, or pulled out before the first pulse, or taken out by the user on the way there. The user's own is told. </summary>
    private static void ToldNothing(string folder)
    {
        var obj = Cumming(folder);
        foreach (var (what, goes, pullOut, aim, outAgain) in new[]
                 {
                     ("staying in", OrbiterPlace.Vagina, false, FinishAim.Auto, false), ("pulling out", OrbiterPlace.Vagina, true, FinishAim.Auto, false),
                     ("pulling out, aimed", OrbiterPlace.Vagina, true, FinishAim.Belly, false), ("taken out on the way", OrbiterPlace.Vagina, false, FinishAim.Auto, true),
                     ("floating round the user", OrbiterPlace.Round, false, FinishAim.Auto, false),
                 })
        {
            using var g = Made(OwnModels.Id, goes, obj);
            (g.Game.Config.Orbiter!.PullOut, g.Game.Config.Orbiter.Aim, g.Game.Config.PairingEnabled, g.Game.Config.CumFrom) = (pullOut, (int)aim, true, 1);
            var (intimate, cum, seen) = (g.Game.Plugin.Intimate, g.Game.Plugin.Cum, 0);
            g.Service.Summon();
            g.Run(1f);
            g.Game.Command("intimate");
            var ready = goes == OrbiterPlace.Round ? g.Until(() => intimate.State.Solo, 2f) : g.Until(() => intimate.State.Touch.Does == SoloHand.Friend, 20f);
            cum.NewsFor(ref seen, out _);
            intimate.View.Climax?.Invoke();
            g.Run(0.5f);
            if (outAgain)
                g.Game.Config.Orbiter.Into = OrbiterPlace.Round;
            var came = g.Until(() => intimate.State.Now.Phase == IntimatePhase.Climax, 20f);
            g.Run(1.5f);
            var (told, own) = (cum.NewsFor(ref seen, out var news), goes == OrbiterPlace.Round);
            Check($"told: with it {what}, pairs hear {(own ? "of the climax" : "nothing of the climax")} ({ready}, came {came}, told {told}{(told ? $" of a {news.What}" : string.Empty)}), and the menu says it is {(own ? "seen" : "on this screen alone")}",
                ready && came && told == own && intimate.View.OnlyHere == !own);
        }
    }

    /// <summary> Three out at once, the menu's buttons send one to each opening and take it out again; one for each, and round the user they keep apart. </summary>
    private static void ThreeAtOnce()
    {
        using var g = Made("dildo");
        var (me, view) = (g.Me.Member.Runtime, g.Game.Plugin.Intimate.View);
        for (var i = 0; i < OrbiterGroup.Most; i++)
        {
            g.Group.ConfigOf(i).Model = "dildo";
            g.Group[i].Summon();
        }

        var out3 = g.Until(() => Enumerable.Range(0, 3).All(i => g.PlaceOf(i) != null), 6f);
        g.Run(6f);
        var least = float.MaxValue;
        g.Until(() =>
        {
            for (var i = 0; i < 3; i++)
                least = MathF.Min(least, g.PlaceOf(i) is { } a && g.PlaceOf((i + 1) % 3) is { } b ? Vector3.Distance(a, b) : 0f);
            return false;
        }, 8f);
        Check($"three: all three float round the user ({out3}), never nearer to each other than {least * 100f:F0} cm", out3 && least > 0.5f);

        g.Game.Command("intimate");
        g.Run(0.5f);
        Check($"three: the menu has the row, for {view.FriendsOut}", view.ShowFriend && view.FriendsOut == 3 && !view.FriendIn.Contains(true) && !view.FriendTaken.Contains(true));
        bool In(int opening) => Enumerable.Range(0, 3).Any(i => g.Game.Deformer.FriendIn(me, i, out var at, out var deep, out _) && ReferenceEquals(at, me.Sockets[opening]) && deep > 0.05f);
        view.PickFriend?.Invoke(0);
        view.PickFriend?.Invoke(1);
        view.PickFriend?.Invoke(2);
        var all = g.Until(() => In(0) && In(1) && In(2), 25f);
        var places = Enumerable.Range(0, 3).Select(i => g.Group.ConfigOf(i).Into).ToArray();
        Check($"three: pressed one after the other, each opening has one ({string.Join(", ", places)}: {In(0)}, {In(1)}, {In(2)})", all && places.Distinct().Count() == 3 && view.FriendIn.All(on => on));

        // They go on as they were: each in and out, and all three at the pace.
        var (low, high) = (new[] { 9f, 9f, 9f }, new float[3]);
        g.Until(() =>
        {
            for (var i = 0; i < 3; i++)
                (low[i], high[i]) = (MathF.Min(low[i], me.Friends[i].InDepth), MathF.Max(high[i], me.Friends[i].InDepth));
            return false;
        }, 6f);
        Check($"three: each goes in and out ({string.Join(", ", low.Zip(high, (a, b) => $"{a * 100f:F0} to {b * 100f:F0} cm"))})", low.Zip(high, (a, b) => b - a).All(far => far > 0.02f));

        view.PickFriend?.Invoke(1);
        var gone = g.Until(() => !In(1), 6f);
        g.Run(1f);
        Check($"three: pressed again, that one is out and the others stay ({gone}; {In(0)}, {In(1)}, {In(2)})", gone && In(0) && !In(1) && In(2) && !view.FriendIn[1]);

        // Two sent to one opening by the settings alone: the first has it.
        foreach (var i in new[] { 0, 1, 2 })
            g.Group.ConfigOf(i).Into = OrbiterPlace.Vagina;
        g.Run(8f);
        var at = Enumerable.Range(0, 3).Count(i => g.Game.Deformer.FriendIn(me, i, out _, out _, out _));
        Check($"three: all sent to one opening, one is in ({at})", at == 1 && g.Game.Deformer.FriendIn(me, 0, out _, out _, out _));

        // Two that change places come out first.
        (g.Group.ConfigOf(0).Into, g.Group.ConfigOf(1).Into, g.Group.ConfigOf(2).Into) = (OrbiterPlace.Vagina, OrbiterPlace.Anus, OrbiterPlace.Round);
        g.Until(() => In(0) && In(1), 20f);
        (g.Group.ConfigOf(0).Into, g.Group.ConfigOf(1).Into) = (OrbiterPlace.Anus, OrbiterPlace.Vagina);
        var swapped = g.Until(() => g.Game.Deformer.FriendIn(me, 0, out var a, out _, out _) && ReferenceEquals(a, me.Sockets[1]) && g.Game.Deformer.FriendIn(me, 1, out var b, out _, out _) && ReferenceEquals(b, me.Sockets[0]), 25f);
        Check("three: two change places", swapped);

        // Sent away while they are in: out of there, gone from the menu, and round the user when they come again.
        for (var i = 0; i < 3; i++)
            g.Group[i].Dismiss();
        var left = g.Until(() => !g.Game.Deformer.FriendIn(me, out _, out _, out _), 6f);
        g.Run(0.5f);
        Check($"three: sent away while in, they are out ({left}) and the menu has none of them any more ({string.Join(", ", view.FriendIn)}; {string.Join(", ", view.FriendTaken)})", left && !view.ShowFriend && !view.FriendIn.Contains(true) && !view.FriendTaken.Contains(true));
        for (var i = 0; i < 3; i++)
            g.Group[i].Summon();
        g.Run(8f);
        Check("three: summoned again they float round the user, and wait to be sent in", view.ShowFriend && !view.FriendIn.Contains(true) && Enumerable.Range(0, 3).All(i => g.Group[i].RoundAt != null) && !g.Game.Deformer.FriendIn(me, out _, out _, out _));

        g.Game.Command("intimate off");
        var home = g.Until(() => !g.Game.Deformer.FriendIn(me, out _, out _, out _), 6f);
        g.Run(3f);
        Check("three: the round over, all are out and round the user", home && Enumerable.Range(0, 3).All(i => g.Group[i].RoundAt != null));

        // Switched off with the main switch they go, and do not come back by themselves.
        int Out() => Enumerable.Range(0, 3).Count(i => g.Group[i].View().Out);
        var before = Out();
        g.Game.Plugin.SetEnabled(false, announce: false);
        g.Run(4f);
        var (off, shown) = (Out(), Enumerable.Range(0, 3).Count(i => g.Group[i].RoundAt != null));
        g.Game.Plugin.SetEnabled(true, announce: false);
        g.Run(1f);
        Check($"three: Entwine switched off, they are sent away ({before} out, then {off}, {shown} still round the user), and switched on again they stay away ({Out()})", before == 3 && off == 0 && shown == 0 && Out() == 0);
    }

    /// <summary> Two in the user's hands, one to each; the third stays round them. </summary>
    private static void InHands()
    {
        using var g = Made("dildo", OrbiterPlace.Hand);
        for (var i = 0; i < OrbiterGroup.Most; i++)
        {
            (g.Group.ConfigOf(i).Model, g.Group.ConfigOf(i).Goes) = ("dildo", OrbiterPlace.Hand);
            g.Group[i].Summon();
        }

        g.Run(12f);
        var hands = Enumerable.Range(0, 3).Select(i => g.Group[i].InHand).Where(hand => hand != null).ToArray();
        Check($"hands: two of the three are in a hand, each in its own ({hands.Length}), and a third cannot be sent (\"{g.Group.WhyNot(2, OrbiterPlace.Hand)}\")",
            hands.Length == 2 && !ReferenceEquals(hands[0], hands[1]) && g.Group.WhyNot(2, OrbiterPlace.Hand).Length > 0);
    }

    /// <summary> A round with somebody: the friends go in there too, but not where that body is; the one that was there comes out, waits, and goes back once it is free. </summary>
    private static void WithSomebody()
    {
        using var g = Made("dildo");
        var (me, intimate) = (g.Me.Member.Runtime, g.Game.Plugin.Intimate);
        for (var i = 0; i < OrbiterGroup.Most; i++)
        {
            (g.Group.ConfigOf(i).Model, g.Group.ConfigOf(i).Into) = ("dildo", OrbiterPlace.Vagina + i);
            g.Group[i].Summon();
        }

        g.Run(1f);
        g.Game.Command("intimate");
        bool In(int which) => g.Game.Deformer.FriendIn(me, which, out _, out _, out _);
        var alone = g.Until(() => In(0) && In(1) && In(2), 25f);

        var mira = g.Comes("Mira Sol", FakeCharacter.WithPlug(new Vector3(0f, 0f, 0.17f), 180f), 5, CharacterSetup.CreateDefault("Mira Sol"));
        var with = g.Until(() => intimate.State is { Active: true, Solo: false }, 20f);
        g.Run(2f);
        var took = Enumerable.Range(0, 3).Where(i => me.Sockets[i].Taken).ToArray();
        var where = took.Length == 1 ? took[0] : -1;
        if (!with)
            Console.WriteLine($"      she: present {mira.Member.Present}, ready {mira.Member.Runtime.Ready}, plugs {string.Join("; ", mira.Member.Runtime.Plugs.Select(p => $"{p.Setup.Name} on {p.Setup.Enabled} found {p.Found} to {p.Target?.Setup.Name} solved {p.Solved} {p.Weight:F2} out {p.OutOf?.Setup.Name}"))}; the user's link {LinkEngine.IntimateLinkOf(me)}");
        Check($"with somebody: all in alone ({alone}), then a round with Mira ({with}), who has {(where >= 0 ? IntimateView.FriendNames[where] : $"{took.Length} openings")}", alone && with && where >= 0);
        if (where < 0)
            return;

        g.Until(() => !In(where), 4f);
        g.Run(1f);
        var others = Enumerable.Range(0, 3).Where(i => i != where).All(In);
        Check($"with somebody: the friend there is out, the other two go on ({In(0)}, {In(1)}, {In(2)})", !In(where) && others);
        Check($"with somebody: it is still a round with her, given by her plug", intimate.State is { Active: true, Solo: false } && LinkEngine.IntimateLinkOf(me) is { In: true, Partner: { } by } && ReferenceEquals(by, mira.Member.Runtime));
        var view = intimate.View;
        Check($"with somebody: the menu has the friends' row and her opening is off in it ({string.Join(", ", view.FriendTaken)})", view.ShowFriend && view.FriendTaken[where] && view.FriendTaken.Count(on => on) == 1);
        g.Group.Send(where, OrbiterPlace.Round);
        view.PickFriend?.Invoke(where);
        Check($"with somebody: pressed there, none goes (\"{g.Group.WhyNot(where, OrbiterPlace.Vagina + where)}\")", g.Group.HolderOf(OrbiterPlace.Vagina + where) < 0 && g.Group.WhyNot(where, OrbiterPlace.Vagina + where).Length > 0);

        // The pace is theirs too.
        view.Faster?.Invoke();
        view.Faster?.Invoke();
        g.Run(2f);
        Check($"with somebody: the friends go by the pace (x{me.RoundPace:F2}), and the user's own hand does not (x{me.Tempo:F2})", me.RoundPace > 1.3f && me.Tempo == 1f);

        // She leaves: the opening is free again, and the friend that is sent there goes in.
        g.Group.Send(where, OrbiterPlace.Vagina + where);
        g.Goes(mira, 5);
        g.Run(0.5f);
        g.Until(() => !intimate.State.Active, 20f);
        g.Game.Command("intimate");
        var again = g.Until(() => In(where), 25f);
        Check($"with somebody: once she is gone and a round is on again, it goes back in ({again})", again);
        mira.Character.Dispose();
    }

    /// <summary> What holds the character, without the game. </summary>
    private sealed class PretendStay : IStayPut, ISteers
    {
        public bool Steers { get; set; }
        public ShotKeys Steered => default;
        public bool MaySteer { get; set; } = true;
        public string? Failure { get; set; }
        public bool Holding { get; private set; }
        public StayEnd Ended { get; set; }

        public void Hold() => Holding = Ended == StayEnd.None && Failure == null;

        public void LetGo(string why) => (Holding, Ended) = (false, StayEnd.None);
    }

    /// <summary> A round begins with Stay in place on: whoever keeps trying to walk is free for that round, and only the lock itself is remembered for the next. </summary>
    private static void StaysFromTheStart()
    {
        using var g = Made("heart");
        var (config, intimate, stay) = (g.Game.Config, g.Game.Plugin.Intimate, new PretendStay());
        intimate.StayPut = stay;
        var view = intimate.View;
        bool Begins()
        {
            g.Game.Command("intimate");
            g.Run(0.5f);
            return intimate.State.Active;
        }

        void Over()
        {
            g.Game.Command("intimate off");
            g.Until(() => !intimate.State.Active, 5f);
            g.Run(0.5f);
        }

        var fresh = new Configuration().IntimateStay && !view.Stay;
        g.Run(1f);
        var on = Begins() && view.Stay && stay.Holding;
        Over();
        var over = !view.Stay && !stay.Holding;
        Check($"stay: a round begins with it, and it is off with the round ({fresh}, {on}, {over})", fresh && on && over);

        Begins();
        stay.Ended = StayEnd.KeptMoving;
        g.Run(2f);
        var free = !view.Stay && !stay.Holding && intimate.State.Active && config.IntimateStay;
        Over();
        var again = Begins() && view.Stay;
        Check($"stay: who keeps trying to walk is free for the rest of that round, and the next one begins with it again ({free}, {again})", free && again);

        // As the lock on the menu does it.
        void Press()
        {
            view.Stay = !view.Stay;
            view.SetStay?.Invoke(view.Stay);
            view.KeepStay?.Invoke(view.Stay);
        }

        Press();
        g.Run(1f);
        var off = !view.Stay && !stay.Holding && !config.IntimateStay;
        Over();
        var stays = Begins() && !view.Stay;
        Press();
        g.Run(0.5f);
        Check($"stay: switched off on the menu it stays off in the next round, until it is pressed again ({off}, {stays}, {stay.Holding})", off && stays && view.Stay && stay.Holding && config.IntimateStay);
        Over();

        // The shot: the keys are for it as long as it is on, whatever the lock says, and it is over with the round.
        var shot = g.Game.Shot;
        void PressShot()
        {
            view.Shot = !view.Shot;
            view.SetShot?.Invoke(view.Shot);
        }

        PressShot();
        g.Run(0.2f);
        Check("shot: with nothing going on it does not come on", !shot.On && !view.Shot && !stay.Steers);

        Begins();
        if (view.Stay)
            Press();
        stay.Ended = StayEnd.KeptMoving;
        g.Run(0.5f);
        var loose = !view.Stay && !stay.Holding && !stay.Steers;
        PressShot();
        g.Run(3f);
        var steers = shot.On && view.Shot && stay.Holding && stay.Steers;
        PressShot();
        stay.LetGo("the test");
        g.Run(0.5f);
        var given = !shot.On && !stay.Holding && !stay.Steers;
        PressShot();
        g.Run(0.5f);
        Over();
        stay.LetGo("the test");
        g.Run(0.2f);
        Check($"shot: the keys are for it while it is on, and the user's again after ({loose}, {steers}, {given})", loose && steers && given);
        Check("shot: it is over with the round", !shot.On && !view.Shot && !stay.Holding && !stay.Steers);
        Begins();
        PressShot();
        g.Run(0.3f);
        shot.Lost = true;
        g.Run(0.3f);
        Check("shot: and where there is nobody to show", !shot.On && !view.Shot && intimate.State.Active);
        shot.Lost = false;

        // In group pose the game has its own camera go by the keys: they are not held back there, and are again after it.
        PressShot();
        g.Run(0.3f);
        var held = stay.Holding;
        (stay.MaySteer, stay.Ended) = (false, StayEnd.GameNeedsIt);
        stay.LetGo("group pose");
        stay.Ended = StayEnd.GameNeedsIt;
        g.Run(1f);
        var posing = shot.On && !stay.Holding;
        stay.MaySteer = true;
        g.Run(0.3f);
        Check($"shot: the keys are left to group pose, and the shot has them again after it ({held}, {posing}, {stay.Holding})", held && posing && shot.On && stay.Holding && stay.Ended == StayEnd.None);
        // In a round a click on an animation that never begins, or a short emote, is no end of it; only the round is.
        g.Me.Member.EmoteTimeline = 0;
        g.Run(3f);
        Check("shot: a round with no animation in it keeps it", shot.On && intimate.State.Active);
        g.Game.Config.Enabled = false;
        g.Run(0.2f);
        Check("shot: with Entwine off it is off", !shot.On);
        g.Game.Config.Enabled = true;
        g.Run(0.5f);
        if (!intimate.State.Active)
            Begins();
        Press();
        Over();

        stay.Failure = "the game is not known";
        var cannot = Begins() && !view.Stay;
        Over();
        Check("stay: where the character cannot be kept in place a round begins without it", cannot);
    }

    /// <summary> All three at once with everything done to them by lot, and somebody who comes and goes: never two in one opening, never one counted where somebody else is, none for adults
    /// where that may not be, and nothing breaks. </summary>
    private static void ThreeByLot()
    {
        var (bad, frames, words, kinds) = (0, 0, new List<string>(), new Dictionary<string, int>());
        for (var seed = 0; seed < 6; seed++)
        {
            var random = new Random(seed);
            using var g = Made("dildo");
            var me = g.Me.Member.Runtime;
            var (small, mira, last) = (false, (Body?)null, "");
            for (var i = 0; i < 3; i++)
            {
                (g.Group.ConfigOf(i).Model, g.Group.ConfigOf(i).Into) = ("dildo", OrbiterPlace.Vagina + i);
                g.Group[i].Summon();
            }

            g.Run(1f);
            g.Game.Command("intimate");
            for (var f = 0; f < 1500; f++)
            {
                g.Step = random.Next(8) switch { 0 => 0.005f, 1 => 0.1f, _ => 1f / 60f };
                if (random.Next(40) == 0)
                {
                    var (i, c) = (random.Next(3), g.Game.Config);
                    switch (!c.AdultContent ? 3 : small ? 4 : random.Next(11))
                    {
                        case 0: g.Group.Send(i, (OrbiterPlace)random.Next(5)); last = $"{i} to {g.Group.ConfigOf(i).Goes}, {g.Group.ConfigOf(i).Into}"; break;
                        case 1: g.Game.Plugin.Intimate.View.PickFriend?.Invoke(random.Next(3)); last = "a press in the menu"; break;
                        case 2: if (g.Group[i].View().Out && random.Next(3) == 0) g.Group[i].Dismiss(); else g.Group[i].Summon(); last = $"{i} summoned or sent away"; break;
                        case 3: c.AdultContent = !c.AdultContent; last = $"adult {c.AdultContent}"; break;
                        case 4: g.Small = small = !small; last = $"small {small}"; break;
                        case 5: g.Group.ConfigOf(i).Model = random.Next(3) == 0 ? "heart" : "dildo"; last = $"{i} is {g.Group.ConfigOf(i).Model}"; break;
                        case 6: g.Game.Plugin.Intimate.View.Climax?.Invoke(); last = "climax"; break;
                        case 7 or 8: g.Game.Command("intimate"); last = "intimate"; break;
                        default:
                            if (mira == null)
                                mira = g.Comes("Mira Sol", FakeCharacter.WithPlug(new Vector3(0f, 0f, 0.17f), 180f), 5, CharacterSetup.CreateDefault("Mira Sol"));
                            else
                            {
                                g.Goes(mira, 5);
                                mira.Character.Dispose();
                                mira = null;
                            }

                            last = $"she is {(mira == null ? "gone" : "here")}";
                            break;
                    }
                }

                g.Frame();
                frames++;
                var at = Enumerable.Range(0, 3).Where(i => g.Game.Deformer.FriendIn(me, i, out _, out _, out _)).Select(i => me.Friends[i].At).ToArray();
                var state = g.Game.Plugin.Intimate.State;
                foreach (var (what, yes) in new[] { ($"{at.Length} in", true), ("with her", state is { Active: true, Solo: false }), ("in with her", at.Length > 0 && state is { Active: true, Solo: false }), ("climax", state.Now.Phase == IntimatePhase.Climax) })
                    kinds[what] = kinds.GetValueOrDefault(what) + (yes ? 1 : 0);
                var adult = g.Worlds.Any(w => w.Things.Values.Any(thing => thing.Visible && thing.ModelFile?.Contains("dildo", StringComparison.Ordinal) == true));
                var why = at.Distinct().Count() != at.Length ? "two in one opening"
                    : me.Sockets.Exists(s => s.Taken && s.Enter.Plug is { Friend: true }) ? "one counts where somebody is"
                    : adult && (small || !g.Game.Config.AdultContent) ? "one for adults shows"
                    : Enumerable.Range(0, 3).Any(i => FriendGame.Get<string>(g.Group[i], "broken").Length > 0) ? "broken"
                    : g.Game.Deformer.Fault != null ? "the engine failed"
                    : g.Worlds.SelectMany(w => w.Things.Values).Any(thing => thing is { Visible: true, LastPose: { } pose } && pose.Bones.Take(pose.Used).Any(b => !float.IsFinite(b.At.X + b.At.Y + b.At.Z + b.Turn.W + b.Size.X))) ? "nowhere" : "";
                if (why.Length > 0 && ++bad < 10)
                    words.Add($"seed {seed} frame {f}: {why}, after {last}");
            }

            // Once all is let go of, all three are round the user again.
            if (small || !g.Game.Config.AdultContent)
                (g.Small, g.Game.Config.AdultContent) = (false, true);
            g.Step = FriendGame.Dt;
            g.Game.Command("intimate off");
            for (var i = 0; i < 3; i++)
            {
                g.Group.Send(i, OrbiterPlace.Round);
                g.Group[i].Summon();
            }

            if (!g.Until(() => Enumerable.Range(0, 3).All(i => g.Group[i].RoundAt != null) && !me.Sockets.Exists(s => s.Enter.Plug is { Friend: true }), 12f) && ++bad > 0)
                words.Add($"seed {seed}: at the end not all are round the user");
            mira?.Character.Dispose();
            if (mira != null)
                g.Game.Bodies.Remove(mira);
        }

        foreach (var word in words)
            Console.WriteLine("   " + word);
        Check($"three by lot: {bad} bad of {frames} frames ({Words(kinds)})", bad == 0);
    }

    private static void Fuzz(string folder)
    {
        var obj = Cumming(folder);
        var (bad, frames, words) = (0, 0, new List<string>());
        var kinds = new Dictionary<string, int>();
        for (var seed = 0; seed < 40; seed++)
        {
            var random = new Random(seed);
            using var g = Made("dildo");
            var (small, undrawn, last, wasIn) = (false, false, "", 0L);
            var trail = new List<string>();
            g.Service.Summon();
            if (seed % 2 == 0)
            {
                (g.Game.Config.Orbiter!.Into, g.Game.Config.Orbiter.Model, g.Game.Config.Orbiter.OwnModel) = ((OrbiterPlace)(2 + seed / 2 % 3), seed % 4 == 0 ? "own" : "dildo", obj);
                g.Run(1f);
                g.Game.Command("intimate");
                g.Until(() => g.Me.Member.Runtime.Friend.InDepth > 0.05f, 10f);
            }

            void Do(int what)
            {
                var c = g.Game.Config;
                var o = c.Orbiter!;
                switch (what)
                {
                    case 0: g.Small = small = !small; last = $"small {small}"; break;
                    case 1: g.Undrawn = undrawn = !undrawn; last = $"undrawn {undrawn}"; break;
                    case 2: g.Group.Send(0, (OrbiterPlace)random.Next(5)); last = $"goes {o.Goes}, {o.Into}"; break;
                    case 3: (o.Model, o.OwnModel) = random.Next(3) switch { 0 => ("heart", o.OwnModel), 1 => ("dildo", o.OwnModel), _ => ("own", obj) }; last = $"model {o.Model}"; break;
                    case 4: c.AdultContent = !c.AdultContent; last = $"adult {c.AdultContent}"; break;
                    case 5: c.Enabled = !c.Enabled; last = $"on {c.Enabled}"; break;
                    case 6: g.Drawn.GPose = !g.Drawn.GPose; last = $"gpose {g.Drawn.GPose}"; break;
                    case 7: if (g.Service.View().Out) g.Service.Dismiss(); else g.Service.Summon(); last = "summon/dismiss"; break;
                    case 8: g.Game.Command("intimate"); last = "intimate"; break;
                    case 9: g.Game.Plugin.Intimate.View.Climax?.Invoke(); last = "climax"; break;
                    case 10: o.PullOut = !o.PullOut; o.Aim = random.Next(5); last = "pull out"; break;
                    case 11: c.IntimateMode = !c.IntimateMode; last = "intimate mode"; break;
                    case 12: o.Size = 0.5f + 2f * random.NextSingle(); last = "size"; break;
                }

                trail.Add($"{frames}:{last}");
            }

            // On average on: what is off comes back.
            for (var f = 0; f < 900; f++)
            {
                g.Step = random.Next(6) switch { 0 => 0.005f, 1 => 0.4f, 2 => 0.1f, _ => 1f / 60f };
                g.Between = null;
                if (random.Next(25) == 0)
                {
                    var what = random.Next(13);
                    if (what is 4 or 5 or 11 && g.Game.Config is { AdultContent: true, Enabled: true, IntimateMode: true } && random.Next(3) != 0)
                        what = random.Next(4);
                    if (!g.Game.Config.AdultContent)
                        what = 4;
                    else if (!g.Game.Config.Enabled)
                        what = 5;
                    if (undrawn)
                        what = 1;
                    if (random.Next(2) == 0)
                        Do(what);
                    else
                        g.Between = () => Do(what);
                }

                g.Frame();
                frames++;
                var shows = g.Shows;
                var adult = shows == "dildo" || shows.StartsWith("own", StringComparison.Ordinal);
                kinds[shows] = kinds.GetValueOrDefault(shows) + 1;
                if (g.Game.Deformer.FriendIn(g.Me.Member.Runtime, out _, out _, out _))
                    kinds["in"] = kinds.GetValueOrDefault("in") + 1;
                if (g.Game.Plugin.Intimate.State.Now.Phase == IntimatePhase.Climax)
                    kinds["climax"] = kinds.GetValueOrDefault("climax") + 1;
                if (g.Flight.Held)
                    kinds["held"] = kinds.GetValueOrDefault("held") + 1;
                if (small && !undrawn && g.Game.Deformer.FriendIn(g.Me.Member.Runtime, out _, out _, out _) && g.Me.Member.Runtime.Friend.InStep > wasIn)
                    words.Add($"in a small body at seed {seed} frame {f}");
                wasIn = g.Me.Member.Runtime.Friend.InStep;
                var why = adult && small && !undrawn ? "adult on a small body" : adult && !g.Game.Config.AdultContent ? "adult with it off"
                    : FriendGame.Get<string>(g.Service, "broken") is { Length: > 0 } ? "broken" : small && !undrawn && Closed(g) > 5f && shows != "heart" ? $"fingers {Closed(g):F0}"
                    : g.Service.Shoots(out _, out _, out _, out _) && !shows.StartsWith("own", StringComparison.Ordinal) ? $"shoots with \"{shows}\"" : "";
                if (g.Pose is { } pose && pose.Bones.Take(pose.Used).Any(b => !float.IsFinite(b.At.X + b.At.Y + b.At.Z + b.Turn.W + b.Size.X)))
                    why = "nowhere";
                if (why.Length > 0 && ++bad < 25)
                    words.Add($"seed {seed} frame {f}: {why}, step {g.Step:F3}, after {string.Join(", ", trail.TakeLast(4))}");
            }
        }

        foreach (var word in words)
            Console.WriteLine("   " + word);
        Check($"fuzz: {bad} bad of {frames} ({Words(kinds)})", bad == 0);
    }

    /// <summary> An .obj file of a plain cylinder standing on its base, in metres. </summary>
    internal static string Cylinder(float radius, float height, int sides = 16, int rings = 24)
    {
        var text = new System.Text.StringBuilder();
        for (var r = 0; r <= rings; r++)
        {
            for (var k = 0; k < sides; k++)
            {
                var (sin, cos) = MathF.SinCos(MathF.Tau * k / sides);
                text.Append(FormattableString.Invariant($"v {radius * cos} {height * r / rings} {radius * sin}\n"));
            }
        }

        int At(int ring, int side) => ring * sides + side % sides + 1;
        for (var r = 0; r < rings; r++)
        {
            for (var k = 0; k < sides; k++)
                text.Append($"f {At(r, k)} {At(r + 1, k)} {At(r + 1, k + 1)} {At(r, k + 1)}\n");
        }

        return text.ToString();
    }
}
