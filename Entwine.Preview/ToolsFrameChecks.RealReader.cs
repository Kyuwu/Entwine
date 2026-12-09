using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using Entwine.Deform;
using Entwine.Interop;
using Entwine.Pairs;
using Entwine.Tests;
using FFXIVClientStructs.FFXIV.Client.Graphics.Render;
using FFXIVClientStructs.Havok.Animation.Animation;
using FFXIVClientStructs.Havok.Animation.Playback;
using FFXIVClientStructs.Havok.Animation.Playback.Control.Default;
using FFXIVClientStructs.Interop;

namespace Entwine.Preview;

/// <summary>
/// The same with the real loop reader (Interop.LoopClocks) as the plugin has it, on made-up characters laid out in
/// memory as the game's: 2, 8 and 16 characters close, each in a looping animation, nobody pressing anything and no
/// window open. Every body is read every frame, its refused animations included, and nothing is allocated.
/// </summary>
internal static unsafe partial class ToolsFrameChecks
{
    private static readonly List<nint> Blocks = new();

    private static TBlock* Block<TBlock>() where TBlock : unmanaged
    {
        var p = (TBlock*)NativeMemory.AlignedAlloc((nuint)sizeof(TBlock), 16);
        NativeMemory.Clear(p, (nuint)sizeof(TBlock));
        Blocks.Add((nint)p);
        return p;
    }

    /// <summary> One animation control: its virtual table inside the "game", an animation of this length, at this time and weight. </summary>
    private static nint Control(nint table, float length, float time, float weight = 1f, int cycles = 0, uint played = 0)
    {
        var control = Block<hkaDefaultAnimationControl>();
        *(nint*)control = table;
        var binding = Block<hkaAnimationBinding>();
        var animation = Block<hkaAnimation>();
        animation->Duration = length;
        binding->Animation.ptr = animation;
        control->hkaAnimationControl.Binding.ptr = binding;
        control->hkaAnimationControl.LocalTime = time;
        control->hkaAnimationControl.Weight = weight;
        control->MasterWeight = weight;
        control->PlaybackSpeed = 1f;
        control->MaxCycles = cycles;
        control->OverflowCount = played;
        return (nint)control;
    }

    private static hkaAnimatedSkeleton* Controls(params nint[] controls)
    {
        var animated = Block<hkaAnimatedSkeleton>();
        var data = (Pointer<hkaDefaultAnimationControl>*)NativeMemory.AlignedAlloc((nuint)(8 * Math.Max(controls.Length, 1)), 16);
        Blocks.Add((nint)data);
        for (var i = 0; i < controls.Length; i++)
            data[i] = (hkaDefaultAnimationControl*)controls[i];
        animated->AnimationControls.Data = data;
        animated->AnimationControls.Length = controls.Length;
        return animated;
    }

    /// <summary>
    /// A skeleton of a body and a face. The body: an idle easing out, then (with <paramref name="loops"/>) the loop,
    /// then a one-off that has played its one time. Without the loop no animation of the body counts as one.
    /// </summary>
    private static nint Skeleton(nint table, bool loops, float time)
    {
        var body = loops
            ? Controls(Control(table, 2f, 1.1f, weight: 0.3f), Control(table, 4.5f, time), Control(table, 1f, 1f, cycles: 1, played: 1))
            : Controls(Control(table, 2f, 1.1f, weight: 0.3f), Control(table, 1f, 1f, cycles: 1, played: 1));
        var skeleton = Block<Skeleton>();
        var partials = (PartialSkeleton*)NativeMemory.AlignedAlloc((nuint)(sizeof(PartialSkeleton) * 2), 16);
        NativeMemory.Clear(partials, (nuint)(sizeof(PartialSkeleton) * 2));
        Blocks.Add((nint)partials);
        partials[0].HavokAnimatedSkeletons[0] = (ulong)body;
        partials[1].HavokAnimatedSkeletons[0] = (ulong)Controls(Control(table, 4.5f, time));
        skeleton->PartialSkeletons = partials;
        skeleton->PartialSkeletonCount = 2;
        return (nint)skeleton;
    }

    private static void RealReader(List<FakeCharacter> made)
    {
        AnimWorld.Services();
        try
        {
            foreach (var loops in new[] { true, false })
            {
                foreach (var count in new[] { 2, 8, 16 })
                {
                    var (bytes, micros, read) = RealReaderFrames(count, loops, made);
                    Check(FormattableString.Invariant($"the real loop reader, {count} characters close {(loops ? "in a loop (an idle easing out and a one-off played out beside it)" : "whose animations are none of them a loop")}, nobody pressing, no window: {bytes} bytes in 600 frames, {micros:F1} us a frame, {read} bodies read"),
                        bytes == 0 && read == count);
                }
            }
        }
        finally
        {
            foreach (var block in Blocks)
                NativeMemory.AlignedFree((void*)block);
            Blocks.Clear();
            AnimWorld.FreeAll();
        }
    }

    private static (long Bytes, double Micros, int Read) RealReaderFrames(int count, bool loops, List<FakeCharacter> made)
    {
        var game = new FakeGame();
        AnimWorld.NewTable();
        var module = Process.GetCurrentProcess().MainModule!;
        var table = module.BaseAddress + 0x1000;
        game.LogIn("Aria Vale");
        game.Config.Enabled = true;
        game.Config.AdultContent = false;
        game.Config.IntimateMode = false;

        var skeletons = new Dictionary<nint, nint>();
        var bodies = new List<Body>();
        for (var i = 0; i < count; i++)
        {
            var body = FakeCharacter.WithSockets(new Vector3(1.1f * (i % 4), 0f, 1.1f * (i / 4)), 0f);
            made.Add(body);
            var b = game.Add(i == 0 ? "Aria Vale" : $"Mira{i} Sol", body, i == 0 ? SetupSource.Mine : SetupSource.None);
            game.Seat(b, i * 2, (ulong)(1000 + i));
            var character = AnimWorld.NewCharacter((ushort)(i * 2), (uint)(0x2000_0000 + i));
            skeletons[(nint)character] = Skeleton(table, loops, 1f + 0.1f * i);
            b.Member.Address = (nint)character;
            b.Member.Looping = true;
            bodies.Add(b);
        }

        var clocks = new LoopClocks(c => skeletons.TryGetValue(c, out var s) ? s : 0, module.BaseAddress, module.BaseAddress + module.ModuleMemorySize);
        var tools = game.Plugin.Tools;
        tools.LoopGame = clocks;
        var scene = (List<SceneMember>)typeof(Deformer).GetField("scene", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(game.Deformer)!;

        long bytes = 0;
        var watch = new Stopwatch();
        const int Warm = 120, Counted = 600;
        for (var f = 0; f < Warm + Counted; f++)
        {
            lock (game.Deformer.Gate)
            {
                foreach (var b in bodies)
                {
                    b.Character.ResetPose();
                    b.Editor.Begin(b.Character.Skel);
                    b.Member.Runtime.Editor = b.Editor;
                }

                var before = GC.GetAllocatedBytesForCurrentThread();
                if (f >= Warm)
                    watch.Start();
                tools.Frame(scene, bodies[0].Member, string.Empty, true, 1f / 60f);
                tools.Bake();
                watch.Stop();
                tools.Tick();
                if (f >= Warm)
                    bytes += GC.GetAllocatedBytesForCurrentThread() - before;

                foreach (var b in bodies)
                {
                    b.Editor.End();
                    b.Member.Runtime.Editor = null;
                }
            }
        }

        // Every body was read as the plugin reads it: those in a loop have one, the others none.
        var read = 0;
        foreach (var b in bodies)
            read += clocks.TryRead(b.Member.Address, out var clock, out _) == loops && clock.Valid == loops ? 1 : 0;
        return (bytes, watch.Elapsed.TotalMilliseconds * 1000.0 / Counted, read);
    }
}
