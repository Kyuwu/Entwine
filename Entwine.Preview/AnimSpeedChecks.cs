using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using Dalamud.Plugin.Services;
using Entwine.Deform;
using Entwine.Interop;
using Entwine.Intimate;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Object;

namespace Entwine.Preview;

/// <summary>
/// Interop.AnimSpeed without the game: the real class, on made-up characters laid out in memory as FFXIVClientStructs
/// lays the game's out, with a made-up object table and a made-up "game function" where the hook would lead. The one
/// thing that is not real here is the hook itself: the detour is called by hand, after the made-up game function.
/// Whether the speed shows in the game, and holds there, only the game can say.
/// </summary>
internal sealed unsafe class AnimWorld : IDisposable
{
    private static bool Same(float a, float b) => BitConverter.SingleToInt32Bits(a) == BitConverter.SingleToInt32Bits(b);

    /// <summary> The game's thread is the one that asks, unless a check says otherwise. </summary>
    public static bool OnGameThread = true;

    /// <summary> Making a hook throws, as when Dalamud cannot. </summary>
    public static bool InteropThrows;

    private static void Service(string name, object value)
        => typeof(Plugin).GetProperty(name, BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, value);

    /// <summary>
    /// The stand-ins AnimSpeed needs of the game: a thread that is the game's own, a log, where the game lies in
    /// memory, and somebody who makes no hooks. A FakeGame made later puts its own thread and log in again.
    /// </summary>
    public static void Services()
    {
        Service("Framework", Stand.Make<IFramework>((m, _) => m.Name == "get_IsInFrameworkUpdateThread" ? OnGameThread : null));
        Service("Log", Stand.Make<IPluginLog>());
        Service("SigScanner", Stand.Make<ISigScanner>((m, _) => m.Name == "get_Module" ? Process.GetCurrentProcess().MainModule : null));
        Service("Interop", Stand.Make<IGameInteropProvider>((m, _) => InteropThrows ? throw new InvalidOperationException("no hooks here") : null));
    }

    // ---- made-up memory ----

    private static readonly List<nint> Made = new();

    /// <summary> The made-up game's object table; the one FFXIVClientStructs finds from here on. </summary>
    public static GameObjectManager* Table;

    public static void NewTable()
    {
        Table = (GameObjectManager*)NativeMemory.AllocZeroed((nuint)sizeof(GameObjectManager));
        Made.Add((nint)Table);
        GameObjectManager.Addresses.Instance.Value = (nint)Table;
    }

    public static Character* NewCharacter(ushort index, uint entity, float speed = 1f, ObjectKind kind = ObjectKind.Pc, bool inTable = true)
    {
        var character = (Character*)NativeMemory.AllocZeroed((nuint)sizeof(Character));
        Made.Add((nint)character);
        var actor = (GameObject*)character;
        actor->ObjectKind = kind;
        actor->ObjectIndex = index;
        actor->EntityId = entity;
        character->Timeline.OwnerObject = character;
        character->Timeline.OverallSpeed = speed;
        if (inTable)
            Table->Objects.IndexSorted[index] = actor;
        return character;
    }

    /// <summary> Something of the game that is no character: too small to hold what a character holds. </summary>
    public static GameObject* NewThing(ushort index)
    {
        var thing = (GameObject*)NativeMemory.AllocZeroed((nuint)sizeof(GameObject));
        Made.Add((nint)thing);
        thing->ObjectKind = ObjectKind.EventObj;
        thing->ObjectIndex = index;
        Table->Objects.IndexSorted[index] = thing;
        return thing;
    }

    /// <summary> Gives all made-up memory back and takes the made-up table away again. Only once nothing looks at any of it. </summary>
    public static void FreeAll()
    {
        GameObjectManager.Addresses.Instance.Value = 0;
        Table = null;
        foreach (var block in Made)
            NativeMemory.Free((void*)block);
        Made.Clear();
    }

    public static nint ContainerOf(Character* character) => (nint)(&character->Timeline);

    public static float SpeedOf(Character* character) => character->Timeline.OverallSpeed;

    public readonly Character* Own, Partner, Other;
    public readonly Dictionary<nint, float> GameSpeed = new();
    public bool GameLeavesAlone;
    public bool Allowed = true;
    public readonly AnimSpeed Anim;
    public readonly Func<nint, byte> Detour;
    public readonly Action<IFramework> Watch;
    public int Calls, SaidChanged, HookedIn, HookedOut;
    public float OwnShown, PartnerShown;
    public bool OwnLoops = true, PartnerLoops = true, PartnerOneOff;

    /// <summary> The user, the partner and a bystander; the game's own speeds; and the real AnimSpeed with everything but the hook itself. </summary>
    public AnimWorld(float ownSpeed = 1f, float partnerSpeed = 0.9f, Func<bool>? allowed = null)
    {
        NewTable();
        Own = NewCharacter(0, 0x1000_0001, ownSpeed);
        Partner = NewCharacter(5, 0x1000_0005, partnerSpeed);
        Other = NewCharacter(9, 0x1000_0009, 1f);
        GameSpeed[ContainerOf(Own)] = ownSpeed;
        GameSpeed[ContainerOf(Partner)] = partnerSpeed;
        GameSpeed[ContainerOf(Other)] = 1f;

        // The real class, put together without its constructor (which makes the hook): its own model, its own
        // view of the game's memory, and a hook object that is never used for anything but being there.
        var type = typeof(AnimSpeed);
        Anim = (AnimSpeed)RuntimeHelpers.GetUninitializedObject(type);
        Set("allowed", allowed ?? (() => Allowed));
        Set("model", new PaceModel());
        Set("speeds", Activator.CreateInstance(type.GetNestedType("Speeds", BindingFlags.NonPublic)!, true)!);
        Set("sync", new object());
        var call = type.GetNestedType("SpeedDelegate", BindingFlags.NonPublic)!;
        Set("hook", RuntimeHelpers.GetUninitializedObject(HookKind().MakeGenericType(call)));
        Func<nint, byte> game = GameFunction;
        Set("original", Delegate.CreateDelegate(call, game.Target, game.Method));
        Set("watching", true);

        // The hook counts as made; putting it in and taking it out is only counted here.
        Set("made", true);
        Set("turn", (Action<bool>)(on =>
        {
            if (on)
                HookedIn++;
            else
                HookedOut++;
        }));
        Detour = type.GetMethod("Detour", BindingFlags.NonPublic | BindingFlags.Instance)!.CreateDelegate<Func<nint, byte>>(Anim);
        Watch = type.GetMethod("Watch", BindingFlags.NonPublic | BindingFlags.Instance)!.CreateDelegate<Action<IFramework>>(Anim);
    }

    public void Set(string field, object? value)
        => typeof(AnimSpeed).GetField(field, BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(Anim, value);

    public T Get<T>(string field) => (T)typeof(AnimSpeed).GetField(field, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(Anim)!;

    public PaceModel Model => Get<PaceModel>("model");

    /// <summary> Stands in for the game's CalculateAndApplyOverallSpeed: puts the game's own speed in, and says whether that changed anything. </summary>
    private byte GameFunction(nint container)
    {
        Interlocked.Increment(ref Calls);
        var timeline = (TimelineContainer*)container;
        var own = GameSpeed[container];
        var changed = !Same(timeline->OverallSpeed, own);
        if (!GameLeavesAlone)
            timeline->OverallSpeed = own;
        return (byte)(changed && !GameLeavesAlone ? 1 : 0);
    }

    public PaceTarget OwnTarget => new((nint)Own, 0, 0x1000_0001, OwnLoops, false, false);

    public PaceTarget PartnerTarget => new((nint)Partner, 5, 0x1000_0005, PartnerLoops, PartnerOneOff, false);

    /// <summary> The game's part of a frame: its function runs for all three (the detour after it), then its own frame callbacks. </summary>
    public void GameFrame(bool calculate = true)
    {
        if (calculate)
        {
            SaidChanged += Detour(ContainerOf(Own));
            SaidChanged += Detour(ContainerOf(Partner));
            Detour(ContainerOf(Other));
        }

        Watch(null!);
        OwnShown = SpeedOf(Own);
        PartnerShown = SpeedOf(Partner);
    }

    /// <summary> One whole frame: the game's part, then the render hook asks for the pace. </summary>
    public void Frame(float speed, bool calculate = true)
    {
        GameFrame(calculate);
        Anim.Write(OwnTarget, PartnerTarget, speed, 1f / 60f);
    }

    public void Run(int frames, float speed, bool calculate = true)
    {
        for (var k = 0; k < frames; k++)
            Frame(speed, calculate);
    }

/// <summary> A kind of hook Dalamud has, to make an object of that is never used for anything but not being null. </summary>
private static Type HookKind()
{
    var hookBase = typeof(Dalamud.Hooking.Hook<>);
    if (!hookBase.IsAbstract)
        return hookBase;

    Type?[] all;
    try
    {
        all = hookBase.Assembly.GetTypes();
    }
    catch (ReflectionTypeLoadException e)
    {
        all = e.Types;
    }

    return all.First(t => t is { IsGenericTypeDefinition: true, IsAbstract: false, BaseType.IsGenericType: true } && t.BaseType.GetGenericTypeDefinition() == hookBase)!;
}

    /// <summary> Nothing more is asked of it. The memory stays until <see cref="FreeAll"/>. </summary>
    public void Dispose() => Anim.Dispose();
}

/// <summary> The checks of the speed writer itself: what it writes, to whom, when it gives everything back, and every way it switches itself off. </summary>
internal static unsafe class AnimSpeedChecks
{
    private static int passed, failed;
    private static readonly List<string> Log = new();

    private static bool onGameThread
    {
        get => AnimWorld.OnGameThread;
        set => AnimWorld.OnGameThread = value;
    }

    private static bool interopThrows
    {
        get => AnimWorld.InteropThrows;
        set => AnimWorld.InteropThrows = value;
    }

    private static GameObjectManager* table => AnimWorld.Table;

    private static void Check(string name, bool ok)
    {
        if (ok)
        {
            passed++;
            return;
        }

        failed++;
        Console.WriteLine($"FAIL  animation speed: {name}");
    }

    private static bool Same(float a, float b) => BitConverter.SingleToInt32Bits(a) == BitConverter.SingleToInt32Bits(b);

    private static void NewTable() => AnimWorld.NewTable();

    private static Character* NewCharacter(ushort index, uint entity, float speed = 1f) => AnimWorld.NewCharacter(index, entity, speed);

    private static nint ContainerOf(Character* character) => AnimWorld.ContainerOf(character);

    private static float SpeedOf(Character* character) => AnimWorld.SpeedOf(character);

    private static void Hear(string line)
    {
        lock (Log)
            Log.Add(line);
    }

    /// <summary> Returns how many of the checks failed. </summary>
    public static int Run()
    {
        passed = failed = 0;
        AnimWorld.Services();
        FileLog.Heard += Hear;
        var address = TimelineContainer.Addresses.CalculateAndApplyOverallSpeed;
        var was = address.Value;
        try
        {
            Starting();
            Paced();
            NotTheirs();
            Broken();
            Switches();
            Quiet();
            NotHolding();
            NotHoldingAgain();
            OffTheGameThread();
            Unloading();
            HookOnlyWhenBusy();
            TwoThreads();
        }
        finally
        {
            FileLog.Heard -= Hear;
            address.Value = was;
            (onGameThread, interopThrows) = (true, false);
            AnimWorld.FreeAll();
            lock (Log)
                Log.Clear();
        }

        Console.WriteLine($"animation speed, the real writer on made-up memory: {passed} passed, {failed} failed");
        return failed;
    }

    private static int Lines(string part)
    {
        lock (Log)
            return Log.Count(l => l.Contains(part, StringComparison.Ordinal));
    }

    private static string Last(string part)
    {
        lock (Log)
            return Log.LastOrDefault(l => l.Contains(part, StringComparison.Ordinal)) ?? string.Empty;
    }

    // ---- the checks ----

    /// <summary> The real constructor where there is no game: every way the hook can fail to be made ends in "does not work" and nothing else. </summary>
    private static void Starting()
    {
        NewTable();
        var own = (nint)NewCharacter(0, 1, 1f);
        var partner = (nint)NewCharacter(5, 5, 0.9f);

        void Try(string what, string says)
        {
            Exception? thrown = null;
            AnimSpeed? anim = null;
            try
            {
                anim = new AnimSpeed(() => true);
                anim.Write(new PaceTarget(own, 0, 1, true, false, false), new PaceTarget(partner, 5, 5, true, false, false), 0.4f, 1f / 60f);
                anim.GiveBack();
                anim.Forget();
                anim.Dispose();
                anim.Dispose();
            }
            catch (Exception e)
            {
                thrown = e;
            }

            Check($"start, {what}: no hook, it says it does not work and why (\"{anim?.Failure}\"), nothing is written, nothing throws{(thrown != null ? " (THREW " + thrown.GetType().Name + ": " + thrown.Message + ")" : string.Empty)}",
                thrown == null && anim is { Works: false } && (anim.Failure ?? string.Empty).Contains(says, StringComparison.Ordinal) && Same(SpeedOf((Character*)own), 1f) && Same(SpeedOf((Character*)partner), 0.9f)
                && Last("animation speed: off").Contains(says, StringComparison.Ordinal));
        }

        var address = TimelineContainer.Addresses.CalculateAndApplyOverallSpeed;
        var was = address.Value;
        address.Value = 0;
        Try("the function's address is 0", "not found");

        address.Value = 0x10;
        Try("the address lies outside the game", "outside the game");

        // Inside "the game" (here: this program), but the hook cannot be made.
        address.Value = Process.GetCurrentProcess().MainModule!.BaseAddress + 0x1000;
        Try("making the hook gives nothing", "could not be made");
        interopThrows = true;
        Try("making the hook throws", "could not be made");
        interopThrows = false;
        address.Value = was;
    }

    private static void Paced()
    {
        // The game runs its function every frame.
        var world = new AnimWorld();
        var wrong = 0;
        var otherTouched = 0;
        var before = 1f;
        world.Run(60, 1f);
        for (var k = 0; k < 3000; k++)
        {
            var speed = 0.85f + 0.45f * MathF.Sin(k * 0.013f);
            if (k == 1500)
                (world.GameSpeed[ContainerOf(world.Own)], world.GameSpeed[ContainerOf(world.Partner)]) = (1.15f, 0.7f);
            world.Frame(speed);
            var pace = PaceModel.Clamp(before);
            if (!Same(world.OwnShown, world.GameSpeed[ContainerOf(world.Own)] * pace) || !Same(world.PartnerShown, world.GameSpeed[ContainerOf(world.Partner)] * pace))
                wrong++;
            if (!Same(SpeedOf(world.Other), 1f))
                otherTouched++;
            before = speed;
        }

        Check($"in memory, the game sets its speeds every frame: 3000 frames, both always at the game's own speed times the pace ({wrong} off); the bystander's speed never changes ({otherTouched} frames)",
            wrong == 0 && otherTouched == 0 && world.Anim.Works);
        Check($"the detour answers \"the speed changed\" where it wrote ({world.SaidChanged} of {world.Calls} calls of the game's function), and the game's own function ran every time, once",
            world.Calls == 3 * 3060 && world.SaidChanged > 5000);

        var lines = Lines("animation speed: given back");
        world.Anim.GiveBack();
        Check($"given back: both speeds are the game's own to the last bit (x{SpeedOf(world.Own):G9}, x{SpeedOf(world.Partner):G9}), with one line in the log: {Last("animation speed: given back")}",
            Same(SpeedOf(world.Own), 1.15f) && Same(SpeedOf(world.Partner), 0.7f) && Lines("animation speed: given back") == lines + 1 && !world.Model.Tracking);

        // After that the detour passes everything through.
        var calls = world.Calls;
        for (var k = 0; k < 100; k++)
            world.GameFrame();
        Check("after that the detour only passes the game's call on", world.Calls == calls + 300 && Same(SpeedOf(world.Own), 1.15f) && Same(SpeedOf(world.Partner), 0.7f));

        // The game never runs its function: the write once a frame holds it.
        var never = new AnimWorld();
        wrong = 0;
        before = 1f;
        never.Run(60, 1f, calculate: false);
        for (var k = 0; k < 3000; k++)
        {
            var speed = 0.85f + 0.45f * MathF.Sin(k * 0.013f);
            never.Frame(speed, calculate: false);
            if (!Same(never.OwnShown, PaceModel.Clamp(before)) || !Same(never.PartnerShown, 0.9f * PaceModel.Clamp(before)))
                wrong++;
            before = speed;
        }

        never.Anim.GiveBack();
        Check($"in memory, the game never runs its function: 3000 frames at the game's own speed times the pace ({wrong} off), and exact when given back",
            wrong == 0 && Same(SpeedOf(never.Own), 1f) && Same(SpeedOf(never.Partner), 0.9f) && never.Calls == 0);

        // The game runs its function every frame, but the function leaves the speed as it finds it: what it finds
        // is Entwine's own last write, which is never taken for the game's own speed and multiplied again.
        var alone = new AnimWorld { GameLeavesAlone = true };
        wrong = 0;
        before = 1f;
        alone.Run(60, 1f);
        for (var k = 0; k < 3000; k++)
        {
            var speed = 0.85f + 0.45f * MathF.Sin(k * 0.013f);
            alone.Frame(speed);
            if (!Same(alone.OwnShown, PaceModel.Clamp(before)) || !Same(alone.PartnerShown, 0.9f * PaceModel.Clamp(before)))
                wrong++;
            before = speed;
        }

        alone.Anim.GiveBack();
        Check($"in memory, the game's function runs and leaves the speed as it finds it: 3000 frames, never a pace on top of a pace ({wrong} off), and exact when given back",
            wrong == 0 && Same(SpeedOf(alone.Own), 1f) && Same(SpeedOf(alone.Partner), 0.9f) && alone.Calls == 3 * 3060);

        // A one-off emote on the partner: back to the game's own speed and left alone.
        var emote = new AnimWorld();
        emote.Run(60, 0.4f);
        emote.PartnerOneOff = true;
        emote.Run(30, 0.4f);
        var back = Same(emote.PartnerShown, 0.9f) && Same(emote.OwnShown, 0.4f);
        emote.PartnerOneOff = false;
        emote.PartnerLoops = false;
        emote.Run(30, 0.4f);
        var still = Same(emote.PartnerShown, 0.9f);
        emote.PartnerLoops = true;
        emote.Run(30, 0.4f);
        Check("a one-off emote, or no loop: that character plays at the game's own speed, the other at the pace; looping again, it has the pace back",
            back && still && Same(emote.PartnerShown, 0.9f * 0.4f) && Same(emote.OwnShown, 0.4f));
        emote.Anim.GiveBack();
    }

    private static void NotTheirs()
    {
        // Something that is no character (too small to hold what a character holds): never read past, never written.
        var world = new AnimWorld();
        var thing = AnimWorld.NewThing(20);
        for (var k = 0; k < 120; k++)
        {
            world.GameFrame();
            world.Anim.Write(world.OwnTarget, new PaceTarget((nint)thing, 20, 77, true, false, false), 0.4f, 1f / 60f);
        }

        Check("a partner that is no character is treated as not drawn: the user is paced, nothing else is touched, and it still works",
            world.Anim.Works && Same(SpeedOf(world.Own), 0.4f) && Same(SpeedOf(world.Partner), 0.9f) && world.Model.Partner.Place == 0);

        // The partner leaves (its row in the game's table is empty, or somebody else's): giving back does not write there.
        world.Run(60, 0.4f);
        var written = SpeedOf(world.Partner);
        table->Objects.IndexSorted[5] = (GameObject*)world.Other;
        world.Anim.GiveBack();
        Check($"a character that is no longer in the game's table is not written to when the speeds go back (still x{SpeedOf(world.Partner):G4} in the memory it had); the user's is exact",
            Same(written, 0.9f * 0.4f) && Same(SpeedOf(world.Partner), written) && Same(SpeedOf(world.Own), 1f) && Same(SpeedOf(world.Other), 1f));

        // The same place, another character (the id differs): not written either.
        var reuse = new AnimWorld();
        reuse.Run(60, 0.4f);
        ((GameObject*)reuse.Partner)->EntityId = 0x2222_2222;
        reuse.Anim.GiveBack();
        Check("a place that holds another character by now is not written to either", Same(SpeedOf(reuse.Partner), 0.9f * 0.4f) && Same(SpeedOf(reuse.Own), 1f));

        // A change of zone: forgotten, nothing written.
        var zone = new AnimWorld();
        zone.Run(60, 0.4f, calculate: false);
        zone.Anim.Forget();
        zone.GameFrame(calculate: false);
        zone.Anim.GiveBack();
        Check("a change of zone: both forgotten, nothing written (the memory is as it was left), and it still works for the next time",
            Same(SpeedOf(zone.Own), 0.4f) && Same(SpeedOf(zone.Partner), 0.9f * 0.4f) && zone.Anim.Works && !zone.Model.Tracking);
    }

    private static void Broken()
    {
        // The game's own pointer from the timelines back to the character does not lead back: nothing is as expected.
        var world = new AnimWorld();
        world.Run(60, 0.4f);
        world.Partner->Timeline.OwnerObject = world.Other;
        var partnerBefore = SpeedOf(world.Partner);
        world.Frame(0.4f, calculate: false);
        var off = !world.Anim.Works && (world.Anim.Failure ?? string.Empty).Contains("laid out", StringComparison.Ordinal);
        world.Run(60, 0.4f, calculate: false);
        Check($"a character that is not laid out as expected: off for good (\"{world.Anim.Failure}\"), the user's speed given back at once, the odd one not written again",
            off && Same(SpeedOf(world.Own), 1f) && Same(SpeedOf(world.Partner), partnerBefore) && Lines("animation speed: off, a character is not laid out") == 1);
        world.Anim.Forget();
        world.Anim.GiveBack();
        Check("and neither a new zone nor a new round brings it back", !world.Anim.Works);

        // A speed that is none, found by the frame; and by the detour.
        foreach (var where in new[] { "frame", "detour" })
        {
            var bad = new AnimWorld();
            bad.Run(60, 0.4f, calculate: false);
            if (where == "frame")
            {
                bad.Partner->Timeline.OverallSpeed = 12f;
                bad.Frame(0.4f, calculate: false);
            }
            else
            {
                bad.GameSpeed[ContainerOf(bad.Partner)] = float.NaN;
                bad.GameFrame();
            }

            var off2 = !bad.Anim.Works && (bad.Anim.Failure ?? string.Empty).Contains("speed of", StringComparison.Ordinal);
            var own = SpeedOf(bad.Own);
            bad.GameFrame(calculate: false);
            bad.Run(30, 0.4f, calculate: false);
            Check($"a speed that is none, met in the {where}: off for good (\"{bad.Anim.Failure}\"), the user's own speed back (x{SpeedOf(bad.Own):G4}), the bad value left as it is",
                off2 && Same(SpeedOf(bad.Own), 1f) && (where == "frame" ? Same(SpeedOf(bad.Partner), 12f) && Same(own, 1f) : float.IsNaN(SpeedOf(bad.Partner))));
        }

        // The detour before the way to the game's function is known: answered "no change", nothing touched.
        var early = new AnimWorld();
        early.Set("original", null);
        var said = early.Detour(ContainerOf(early.Own));
        Check("a call that reaches the detour while the hook is still being made is answered \"not changed\" without touching anything", said == 0 && early.Calls == 0 && Same(SpeedOf(early.Own), 1f));
    }

    private static void Switches()
    {
        var world = new AnimWorld();
        world.Run(60, 0.4f);
        var paced = Same(world.OwnShown, 0.4f);
        world.Allowed = false;
        world.Frame(0.4f);
        var atOnce = Same(SpeedOf(world.Own), 1f) && Same(SpeedOf(world.Partner), 0.9f);
        var untouched = true;
        for (var k = 0; k < 120; k++)
        {
            world.Frame(0.4f);
            untouched &= Same(world.OwnShown, 1f) && Same(world.PartnerShown, 0.9f) && Same(SpeedOf(world.Own), 1f);
        }

        world.Allowed = true;
        world.Run(60, 0.4f);
        Check("a switch off: both speeds are the game's own within the frame and nothing is written while it is off, though frames are still asked for; on again, the pace is back",
            paced && atOnce && untouched && Same(world.OwnShown, 0.4f) && world.Anim.Works);

        // The same when no frame is asked for any more: the game's own frame notices.
        world.Allowed = false;
        world.GameFrame(calculate: false);
        Check("a switch off with no frame asked for: given back at the game's next frame", Same(SpeedOf(world.Own), 1f) && Same(SpeedOf(world.Partner), 0.9f) && !world.Model.Tracking);
    }

    private static void Quiet()
    {
        // The render hook stops asking (an error elsewhere, or Entwine went off): after a few frames of the game, everything goes back by itself.
        var world = new AnimWorld();
        world.Run(60, 0.4f, calculate: false);
        var frames = 0;
        while (world.Model.Tracking && frames < 100)
        {
            world.GameFrame(calculate: false);
            frames++;
        }

        Check($"nobody asks for a frame any more: after {frames} frames of the game both speeds are given back by themselves", frames is > 1 and <= 6 && Same(SpeedOf(world.Own), 1f) && Same(SpeedOf(world.Partner), 0.9f)
            && Last("animation speed: given back").Contains("no frame asked", StringComparison.Ordinal));

        // And a hitch is not that: two game frames between two frames asked for change nothing.
        var hitch = new AnimWorld();
        hitch.Run(60, 0.4f);
        hitch.GameFrame();
        hitch.GameFrame();
        hitch.Frame(0.4f);
        Check("two frames of the game without one asked for change nothing", hitch.Model.Tracking && Same(hitch.OwnShown, 0.4f));
        hitch.Anim.GiveBack();
    }

    private static void NotHolding()
    {
        // Something sets the user's speed every frame where Entwine's hook does not see it, after Entwine's write.
        var world = new AnimWorld();
        world.Run(60, 0.5f, calculate: false);
        var frames = 0;
        while (world.Anim.Works && frames < 600)
        {
            world.Own->Timeline.OverallSpeed = 1f;
            world.Frame(0.5f, calculate: false);
            frames++;
        }

        var said = Last("animation speed: off for now");
        var partnerBack = Same(SpeedOf(world.Partner), 0.9f);
        world.Own->Timeline.OverallSpeed = 1f;
        world.Run(60, 0.5f, calculate: false);
        var quiet = Same(SpeedOf(world.Own), 1f) && Same(SpeedOf(world.Partner), 0.9f);
        Check($"a speed something else sets again every frame: after {frames / 60f:F2} s it does not work for this round, the partner's speed is given back, nothing more is written, and the log says: {said}",
            !world.Anim.Works && frames >= 90 && frames < 100 && partnerBack && quiet && said.Contains("does not hold", StringComparison.Ordinal));

        // Intimate mode ends (the speeds are given back): the next round is a new try.
        world.Anim.GiveBack();
        var again = world.Anim.Works && world.Anim.Failure == null;
        world.Run(60, 0.5f, calculate: false);
        Check("when intimate mode has ended it works again, and the next round is paced", again && Same(SpeedOf(world.Own), 0.5f) && Same(SpeedOf(world.Partner), 0.45f));
        world.Anim.GiveBack();
    }

    private static void OffTheGameThread()
    {
        // The detour meets a speed that is none on a thread that is not the game's own: nothing is written there;
        // the game's next frame gives the other character's speed back.
        var world = new AnimWorld();
        world.Run(60, 0.4f);
        world.GameSpeed[ContainerOf(world.Partner)] = 9f;
        onGameThread = false;
        world.Detour(ContainerOf(world.Partner));
        var off = !world.Anim.Works;
        var ownStill = Same(SpeedOf(world.Own), 0.4f);
        onGameThread = true;
        world.Watch(null!);
        Check("a failure met off the game's own thread writes nothing there; the game's next frame gives the other speed back",
            off && ownStill && Same(SpeedOf(world.Own), 1f) && Same(SpeedOf(world.Partner), 9f) && !world.Model.Tracking);
    }

    private static void Unloading()
    {
        // As the plugin unloads: on the game's thread, whatever is still written goes back; after it nothing does anything.
        var world = new AnimWorld();
        world.Run(60, 0.4f);
        world.Anim.Dispose();
        var back = Same(SpeedOf(world.Own), 1f) && Same(SpeedOf(world.Partner), 0.9f);
        var calls = world.Calls;
        var said = world.Detour(ContainerOf(world.Own));
        world.Anim.Write(world.OwnTarget, world.PartnerTarget, 0.4f, 1f / 60f);
        world.Anim.GiveBack();
        world.Anim.Forget();
        world.Anim.Dispose();
        Check("unloading: both speeds go back exactly; after it the detour only passes the game's call on, and writing, giving back, forgetting and unloading again do nothing",
            back && !world.Anim.Works && world.Calls == calls + 1 && said == 0 && Same(SpeedOf(world.Own), 1f) && Same(SpeedOf(world.Partner), 0.9f));

        // Unloaded from another thread first (the game's thread was late): nothing is written from there, and the
        // speeds still go back once the game's thread gets to it, in the plugin's order: intimate mode gives back,
        // then the writer is unloaded once more.
        var other = new AnimWorld();
        other.Run(60, 0.4f, calculate: false);
        onGameThread = false;
        other.Anim.Dispose();
        onGameThread = true;
        var nothingThere = Same(SpeedOf(other.Own), 0.4f) && Same(SpeedOf(other.Partner), 0.9f * 0.4f) && !other.Anim.Works;
        other.Anim.GiveBack();
        var givenBack = Same(SpeedOf(other.Own), 1f) && Same(SpeedOf(other.Partner), 0.9f) && !other.Model.Tracking;
        other.Anim.Dispose();
        other.Anim.Write(other.OwnTarget, other.PartnerTarget, 0.4f, 1f / 60f);
        Check($"unloading from a thread that is not the game's own writes nothing there ({nothingThere}); the game's thread then gives both speeds back exactly ({givenBack}: x{SpeedOf(other.Own):G9} and x{SpeedOf(other.Partner):G9}), and nothing is written after",
            nothingThere && givenBack && Same(SpeedOf(other.Own), 1f) && Same(SpeedOf(other.Partner), 0.9f) && Lines("given back as Entwine unloads") >= 1);

        // The same when only the writer's own second unload runs on the game's thread.
        var late = new AnimWorld();
        late.Run(60, 0.4f, calculate: false);
        onGameThread = false;
        late.Anim.Dispose();
        onGameThread = true;
        late.Anim.Dispose();
        Check("unloaded off the game's thread and again on it: both speeds back exactly", Same(SpeedOf(late.Own), 1f) && Same(SpeedOf(late.Partner), 0.9f) && !late.Model.Tracking);
    }

    /// <summary>
    /// Nothing of the writer is in the game before intimate mode sets a speed: the hook is made then, is in while
    /// speeds are set, and comes out as they go back. With a switch off it is never made or put in.
    /// </summary>
    private static void HookOnlyWhenBusy()
    {
        // The real class, where there is a game function to hook: made, and nothing else, says nothing.
        NewTable();
        var own = (nint)NewCharacter(0, 1, 1f);
        var partner = (nint)NewCharacter(5, 5, 0.9f);
        var lines = Lines("animation speed");
        var anim = new AnimSpeed(() => false);
        var made = Lines("animation speed") == lines && anim.Works && anim.Failure == null && !anim.Hooked;
        for (var k = 0; k < 60; k++)
            anim.Write(new PaceTarget(own, 0, 1, true, false, false), new PaceTarget(partner, 5, 5, true, false, false), 0.4f, 1f / 60f);
        anim.GiveBack();
        anim.Dispose();
        Check($"made with a switch off and asked for frames: the hook is never made or put in, nothing is said in the log, nothing is written ({Lines("animation speed") - lines} lines)",
            made && Lines("animation speed") == lines && !anim.Hooked && Same(SpeedOf((Character*)own), 1f) && Same(SpeedOf((Character*)partner), 0.9f));

        // In: only from the first frame a speed is set, and out again as the speeds go back; in once more next round.
        var world = new AnimWorld();
        var before = !world.Anim.Hooked && world.HookedIn == 0;
        world.Run(30, 0.4f);
        var during = world.Anim.Hooked && world.HookedIn == 1 && world.HookedOut == 0;
        world.Anim.GiveBack();
        var after = !world.Anim.Hooked && world.HookedOut == 1;
        world.Run(30, 0.4f);
        var again = world.Anim.Hooked && world.HookedIn == 2;
        world.Anim.Forget();
        Check($"the hook goes in with the first speed set ({during}), comes out as the speeds go back ({after}), in again for the next round ({again}), and out at a change of zone",
            before && during && after && again && !world.Anim.Hooked && world.HookedOut == 2);

        // A switch off from the start: frames asked for, but nothing put in.
        var off = new AnimWorld { Allowed = false };
        off.Run(60, 0.4f);
        Check("with a switch off frames may be asked for: the hook is not put in and nothing is written", off.HookedIn == 0 && !off.Anim.Hooked && Same(SpeedOf(off.Own), 1f) && Same(SpeedOf(off.Partner), 0.9f));
    }

    /// <summary> Another tool puts its value back every frame, round after round in the same place: the first round gives up after 1.5 s, later ones after a quarter of a second; a new place gets a full try. </summary>
    private static void NotHoldingAgain()
    {
        var world = new AnimWorld();
        int Contest()
        {
            world.Run(30, 0.5f, calculate: false);
            var frames = 0;
            while (world.Anim.Works && frames < 600)
            {
                world.Own->Timeline.OverallSpeed = 1f;
                world.Frame(0.5f, calculate: false);
                frames++;
            }

            world.Anim.GiveBack();
            return frames;
        }

        var first = Contest();
        var second = Contest();
        var third = Contest();
        world.Anim.Forget();
        var fresh = Contest();
        Check($"a pace that does not hold, round after round: given up after {first} frames the first time, {second} and {third} the next times, {fresh} again in a new place (60 frames a second)",
            first is >= 90 and < 100 && second is >= 15 and < 20 && third is >= 15 and < 20 && fresh is >= 90 and < 100);
    }

    private static void TwoThreads()
    {
        // The game calls its function on another thread, as fast as it can, while frames are asked for on this one.
        var world = new AnimWorld();
        Exception? thrown = null;
        var stop = false;
        var thread = new Thread(() =>
        {
            try
            {
                while (!Volatile.Read(ref stop))
                {
                    world.Detour(ContainerOf(world.Own));
                    world.Detour(ContainerOf(world.Partner));
                    world.Detour(ContainerOf(world.Other));
                }
            }
            catch (Exception e)
            {
                thrown = e;
            }
        });
        thread.Start();
        var watch = Stopwatch.StartNew();
        var frames = 0;
        var otherTouched = false;
        try
        {
            while (watch.ElapsedMilliseconds < 2000)
            {
                var speed = 0.85f + 0.45f * MathF.Sin(frames * 0.013f);
                world.Watch(null!);
                world.Anim.Write(world.OwnTarget, world.PartnerTarget, speed, 1f / 60f);
                otherTouched |= !Same(SpeedOf(world.Other), 1f);
                frames++;
            }
        }
        catch (Exception e)
        {
            thrown = e;
        }

        Volatile.Write(ref stop, true);
        var joined = thread.Join(5000);
        var works = world.Anim.Works;
        world.Anim.GiveBack();

        // What the other thread's last call left may be the game's own value or Entwine's; after one more call of the game's function with nobody tracked it is the game's own.
        world.GameFrame();
        Check($"the game's function on another thread, {world.Calls} calls against {frames} frames in 2 s: no error, no deadlock, the bystander never touched, and the game's own speeds in the end{(thrown != null ? " (THREW " + thrown + ")" : string.Empty)}",
            thrown == null && joined && !otherTouched && Same(SpeedOf(world.Own), 1f) && Same(SpeedOf(world.Partner), 0.9f) && world.Calls > 1000 && frames > 1000);
        _ = works;
    }
}
