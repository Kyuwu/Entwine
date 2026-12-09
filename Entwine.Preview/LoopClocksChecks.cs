using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using Entwine.Deform;
using Entwine.Interop;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.Graphics.Render;
using FFXIVClientStructs.Havok.Animation.Animation;
using FFXIVClientStructs.Havok.Animation.Playback;
using FFXIVClientStructs.Havok.Animation.Playback.Control.Default;
using FFXIVClientStructs.Interop;

namespace Entwine.Preview;

/// <summary>
/// Interop.LoopClocks without the game: the real class on made-up characters laid out in memory as FFXIVClientStructs
/// lays the game's out (a body's partial skeletons, their animated skeletons, the animation controls with their bindings
/// and animations). Which control it takes as the loop, what it writes, what it moves with it, and what it refuses.
/// Whether the loop then shows in step, only the game can say. Run with "sync", and as part of "look".
/// </summary>
internal static unsafe class LoopClocksChecks
{
    private static int passed, failed;
    private static readonly List<nint> Made = new();
    private static readonly List<string> Log = new();

    private static void Check(string name, bool ok)
    {
        if (ok)
        {
            passed++;
            return;
        }

        failed++;
        Console.WriteLine($"FAIL  animation sync: {name}");
    }

    private static T* New<T>() where T : unmanaged
    {
        var p = (T*)NativeMemory.AlignedAlloc((nuint)sizeof(T), 16);
        NativeMemory.Clear(p, (nuint)sizeof(T));
        Made.Add((nint)p);
        return p;
    }

    private static nint table;

    /// <summary> One control as the game makes it: its virtual table inside the "game", a binding, an animation of this length. </summary>
    private static hkaDefaultAnimationControl* Control(float duration, float time, float weight = 1f, float speed = 1f, int cycles = 0)
    {
        var control = New<hkaDefaultAnimationControl>();
        *(nint*)control = table;
        var binding = New<hkaAnimationBinding>();
        var animation = New<hkaAnimation>();
        animation->Duration = duration;
        binding->Animation.ptr = animation;
        control->hkaAnimationControl.Binding.ptr = binding;
        control->hkaAnimationControl.LocalTime = time;
        control->hkaAnimationControl.Weight = weight;
        control->MasterWeight = weight;
        control->PlaybackSpeed = speed;
        control->MaxCycles = cycles;
        return control;
    }

    /// <summary> An animated skeleton with these controls, in that order. </summary>
    private static hkaAnimatedSkeleton* Animated(params nint[] controls)
    {
        var animated = New<hkaAnimatedSkeleton>();
        var data = (Pointer<hkaDefaultAnimationControl>*)NativeMemory.AlignedAlloc((nuint)(8 * Math.Max(controls.Length, 1)), 16);
        Made.Add((nint)data);
        for (var i = 0; i < controls.Length; i++)
            data[i] = (hkaDefaultAnimationControl*)controls[i];
        animated->AnimationControls.Data = data;
        animated->AnimationControls.Length = controls.Length;
        return animated;
    }

    /// <summary> A skeleton of two partial skeletons: the body's and the face's, each with its first animated skeleton. </summary>
    private static Skeleton* Body(hkaAnimatedSkeleton* body, hkaAnimatedSkeleton* face)
    {
        var skeleton = New<Skeleton>();
        var partials = (PartialSkeleton*)NativeMemory.AlignedAlloc((nuint)(sizeof(PartialSkeleton) * 2), 16);
        NativeMemory.Clear(partials, (nuint)(sizeof(PartialSkeleton) * 2));
        Made.Add((nint)partials);
        partials[0].HavokAnimatedSkeletons[0] = (ulong)body;
        partials[1].HavokAnimatedSkeletons[0] = (ulong)face;
        skeleton->PartialSkeletons = partials;
        skeleton->PartialSkeletonCount = 2;
        return skeleton;
    }

    /// <summary> Returns how many of the checks failed. </summary>
    public static int Run()
    {
        passed = failed = 0;
        AnimWorld.Services();
        FileLog.Heard += Hear;
        try
        {
            AnimWorld.NewTable();
            var module = Process.GetCurrentProcess().MainModule!;
            var start = module.BaseAddress;
            var end = module.BaseAddress + module.ModuleMemorySize;
            table = start + 0x1000;

            var character = AnimWorld.NewCharacter(5, 0x1000_0005);
            character->Timeline.TimelineSequencer.TimelineIds[0] = 3136;

            // The body: an idle easing out first, then the loop, then a one-off that played its one time.
            var easing = Control(2.0f, 1.1f, weight: 0.3f);
            var loop = Control(4.5f, 2.31f, speed: 0.75f);
            var done = Control(1.0f, 1.0f, cycles: 1);
            done->OverflowCount = 1;
            loop->CropStartAmountLocalTime = 0.5f;

            // The face: one that came with the loop (as long, the same crop, the same time), one that did not.
            var faceLoop = Control(4.5f, 2.31f);
            faceLoop->CropStartAmountLocalTime = 0.5f;
            var faceOther = Control(3.0f, 0.4f);
            var skeleton = Body(Animated((nint)easing, (nint)loop, (nint)done), Animated((nint)faceLoop, (nint)faceOther));
            var clocks = new LoopClocks(_ => (nint)skeleton, start, end);

            var read = clocks.TryRead((nint)character, out var clock, out var why);
            Check($"the loop is the control with the most weight that loops, not the idle easing out nor the one-off that is done ({why})", read && clock.Control == (nint)loop);
            Check("its numbers as the game keeps them: 2.31 s into the animation, the loop from 0.5 to 4.5 s, at x0.75, base slot 3136",
                clock.Time == 2.31f && clock.Start == 0.5f && clock.End == 4.5f && clock.Rate == 0.75f && clock.Timeline == 3136 && clock.Valid);

            Log.Clear();
            var set = clocks.TrySet((nint)character, clock, 0.8f, out var layers);
            Check($"set to 0.8 s: the loop and the face that came with it are written, nothing else ({layers} more)",
                set && layers == 1 && loop->hkaAnimationControl.LocalTime == 0.8f && MathF.Abs(faceLoop->hkaAnimationControl.LocalTime - 0.8f) < 1e-5f
                && faceOther->hkaAnimationControl.LocalTime == 0.4f && easing->hkaAnimationControl.LocalTime == 1.1f && done->hkaAnimationControl.LocalTime == 1.0f);
            Check($"and the log says which animation it set: \"{Log.FirstOrDefault()}\"", Log.Count == 1 && Log[0].StartsWith("animation sync: set animation 2 of 3 on the body", StringComparison.Ordinal));

            Check("a read of an earlier moment is not written over", !clocks.TrySet((nint)character, clock, 1.5f, out _) && loop->hkaAnimationControl.LocalTime == 0.8f);
            Check("a time outside the loop is not written", !clocks.TrySet((nint)character, clock with { Time = 0.8f }, 9f, out _) && loop->hkaAnimationControl.LocalTime == 0.8f);

            // What is refused, each time with nothing written and the class still working.
            loop->PlaybackSpeed = 9f;
            Check("a speed of 9: no loop", !clocks.TryRead((nint)character, out _, out _) && clocks.Works);
            loop->PlaybackSpeed = 0.75f;

            var duration = loop->hkaAnimationControl.Binding.ptr->Animation.ptr;
            duration->Duration = float.NaN;
            Check("a length that is no number: no loop", !clocks.TryRead((nint)character, out _, out _) && clocks.Works);
            duration->Duration = 4.5f;

            *(nint*)loop = end + 0x1000;
            Check("a control whose virtual table is not inside the game: not taken", !clocks.TryRead((nint)character, out _, out _) && clocks.Works);
            *(nint*)loop = table + 0x40;
            Check("a control of another kind than the first one taken: not taken", !clocks.TryRead((nint)character, out _, out _) && clocks.Works);
            *(nint*)loop = table;

            var body = (hkaAnimatedSkeleton*)skeleton->PartialSkeletons[0].HavokAnimatedSkeletons[0];
            body->AnimationControls.Length = 100;
            Check("100 controls on the body: more than can be right, not read", !clocks.TryRead((nint)character, out _, out var tooMany) && tooMany.ToString().Contains("100", StringComparison.Ordinal) && clocks.Works);
            body->AnimationControls.Length = 3;

            skeleton->PartialSkeletons[0].HavokAnimatedSkeletons[0] = (ulong)body + 3;
            Check("an animated skeleton at an odd address: not read", !clocks.TryRead((nint)character, out _, out _) && clocks.Works);
            skeleton->PartialSkeletons[0].HavokAnimatedSkeletons[0] = (ulong)body;

            loop->hkaAnimationControl.Weight = 0.2f;
            Check("the loop all but eased out: no loop, and why says what the first animation was", !clocks.TryRead((nint)character, out _, out var none) && none.ToString().StartsWith("none of the 3 animations on the body is a loop", StringComparison.Ordinal) && clocks.Works);
            loop->hkaAnimationControl.Weight = 1f;

            Check("back as it was: read again", clocks.TryRead((nint)character, out clock, out _) && clock.Control == (nint)loop && clock.Time == 0.8f);

            var thing = AnimWorld.NewThing(9);
            Check("something that is no character: not read, and still working", !clocks.TryRead((nint)thing, out _, out var notOne) && notOne.ToString() == "not a character" && clocks.Works);

            // A character whose timelines do not point back to it: left alone. The user's own like that: the game is
            // not laid out as expected, and everything stops.
            Log.Clear();
            var odd = AnimWorld.NewCharacter(7, 0x1000_0007);
            odd->Timeline.OwnerObject = character;
            Check("another character not laid out as expected: not read, and still working",
                !clocks.TryRead((nint)odd, out _, out var oddWhy) && oddWhy.ToString() == "not laid out as expected" && clocks.Works && clocks.TryRead((nint)character, out _, out _) && Log.Count == 0);
            var own = AnimWorld.NewCharacter(0, 0x1000_0000);
            own->Timeline.OwnerObject = character;
            Check("the user's own character not laid out as expected: off for good, said once, nothing read or written after",
                !clocks.TryRead((nint)own, out _, out _) && !clocks.Works && !clocks.TryRead((nint)character, out _, out _) && !clocks.TrySet((nint)character, clock, 1f, out _)
                && loop->hkaAnimationControl.LocalTime == 0.8f && Log.Count(l => l.StartsWith("animation sync: off", StringComparison.Ordinal)) == 1);
        }
        finally
        {
            FileLog.Heard -= Hear;
            foreach (var block in Made)
                NativeMemory.AlignedFree((void*)block);
            Made.Clear();
            AnimWorld.FreeAll();
        }

        Console.WriteLine($"animation sync, the real reader on made-up memory: {passed} passed, {failed} failed");
        return failed;
    }

    private static void Hear(string line)
    {
        lock (Log)
        {
            if (line.StartsWith("animation sync:", StringComparison.Ordinal))
                Log.Add(line);
        }
    }
}
