using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Entwine.Deform;

namespace Entwine;

/// <summary> Work the plugin would otherwise do in its first frames on the game's own thread, where the game stands still for it (180 to 260 ms were seen): done beside the game instead, as the plugin loads. </summary>
internal static class Warmup
{
    /// <summary> What was done and how long it took, for the log and the offline checks. </summary>
    internal readonly record struct Done(double CodesMs, double CompileMs, int Compiled, int NotCompiled, double TotalMs, int Threads);

    private static volatile bool stopped;

    /// <summary> The plugin is going away: the work stops at the next piece. </summary>
    public static void Stop() => stopped = true;

    /// <summary> How many threads compile side by side: a quarter of the computer's, at least 1 and at most 3. </summary>
    internal static int Threads => Math.Clamp(Environment.ProcessorCount / 4, 1, 3);

    /// <summary> Starts the work on threads of the pool and returns at once. </summary>
    public static Task Start() => Start(typeof(Warmup).Assembly);

    /// <summary> The same for the code of the given assembly; the offline checks give it one that fails. </summary>
    internal static Task Start(Assembly plugin)
        => Task.Run(() =>
        {
            try
            {
                var done = Run(plugin);
                FileLog.Write($"warm-up: done beside the game in {done.TotalMs:F0} ms on {done.Threads} threads (setup codes {done.CodesMs:F0}, {done.Compiled} pieces of code made ready {done.CompileMs:F0})");
            }
            catch (Exception e)
            {
                FileLog.Write($"warm-up: stopped early ({e.GetType().Name}: {e.Message}); the plugin does this work when it first needs it");
            }
        });

    /// <summary> The work itself: on the calling thread, and while it lasts on as many more as <paramref name="threads"/> asks. </summary>
    internal static Done Run(Assembly plugin, int threads = 0)
    {
        var began = Stopwatch.GetTimestamp();
        threads = threads > 0 ? threads : Threads;

        var pieces = new Pieces(Methods(plugin));
        var helpers = new Task[threads - 1];
        for (var i = 0; i < helpers.Length; i++)
            helpers[i] = Task.Run(pieces.Work);

        double codesMs;
        try
        {
            var at = Stopwatch.GetTimestamp();
            var setup = CharacterSetup.CreateOpen("warm-up");
            setup.Sanitize();
            var code = ShareCode.EncodeForPairs(setup, adult: true);
            ShareCode.TryDecode(code, out _, out _);
            TouchSkin.WarmUp();
            codesMs = Stopwatch.GetElapsedTime(at).TotalMilliseconds;
        }
        catch (Exception)
        {
            pieces.Halt();
            Task.WaitAll(helpers);
            throw;
        }

        pieces.Work();
        Task.WaitAll(helpers);
        return new Done(codesMs, pieces.Milliseconds, pieces.Compiled, pieces.NotCompiled, Stopwatch.GetElapsedTime(began).TotalMilliseconds, threads);
    }

    /// <summary> The pieces of code to compile, in order, taken one at a time by whichever thread is free. </summary>
    private sealed class Pieces(List<MethodBase> all)
    {
        private int next = -1;
        private int compiled, not;
        private long first, last;
        private volatile bool halted;

        public int Compiled => Volatile.Read(ref compiled);

        public int NotCompiled => Volatile.Read(ref not);

        /// <summary> From the first piece taken to the last one done. </summary>
        public double Milliseconds
        {
            get
            {
                var (from, to) = (Interlocked.Read(ref first), Interlocked.Read(ref last));
                return from == 0 || to < from ? 0 : Stopwatch.GetElapsedTime(from, to).TotalMilliseconds;
            }
        }

        public void Halt() => halted = true;

        public void Work()
        {
            Interlocked.CompareExchange(ref first, Stopwatch.GetTimestamp(), 0);
            while (!stopped && !halted)
            {
                var i = Interlocked.Increment(ref next);
                if (i >= all.Count)
                    break;

                var did = Compile(all[i]);
                if (did == true)
                    Interlocked.Increment(ref compiled);
                else if (did == false)
                    Interlocked.Increment(ref not);
            }

            var now = Stopwatch.GetTimestamp();
            long seen;
            while ((seen = Interlocked.Read(ref last)) < now && Interlocked.CompareExchange(ref last, now, seen) != seen)
            {
            }
        }
    }

    /// <summary> Every method and constructor of the types <see cref="Types"/> gives, in that order. </summary>
    private static List<MethodBase> Methods(Assembly plugin)
    {
        var all = new List<MethodBase>(5000);
        foreach (var type in Types(plugin))
        {
            all.AddRange(type.GetMethods(BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic));
            all.AddRange(type.GetConstructors(BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic));
        }

        return all;
    }

    /// <summary> The plugin's types whose code runs on the game's thread or in its render hook, in the order the first frames need them. </summary>
    private static IEnumerable<Type> Types(Assembly plugin)
    {
        Type[] all;
        try
        {
            all = plugin.GetTypes();
        }
        catch (ReflectionTypeLoadException e)
        {
            all = Array.FindAll(e.Types, type => type != null)!;
        }

        for (var turn = 0; turn < 4; turn++)
        {
            foreach (var type in all)
            {
                var outer = type;
                while (outer.DeclaringType != null)
                    outer = outer.DeclaringType;

                if (Turn(outer) == turn)
                    yield return type;
            }
        }
    }

    /// <summary> When a type's code is made ready: 0 first, 3 last, -1 never. </summary>
    private static int Turn(Type outer)
    {
        if (outer == typeof(Deformer) || outer == typeof(SkinReader) || outer == typeof(Configuration) || outer == typeof(Changelog) || outer == typeof(ShareCode))
            return 0;

        // Of the animations only what lays them on a body: the rest works beside the game.
        if (outer == typeof(Anims.AnimPlay) || outer == typeof(Anims.AnimPose) || outer == typeof(Anims.FittedMotion) || outer == typeof(Anims.BoneMotion) || outer == typeof(Anims.CurveFit) || outer == typeof(Anims.ArmHelpers))
            return 3;

        return outer.Namespace switch
        {
            "Entwine.Pairing" or "Entwine.Pairs" => 0,
            "Entwine.Deform" or "Entwine.Bones" => 1,
            "Entwine.Windows" => 2,
            "Entwine.Companions" or "Entwine.Toys" => 3,
            "Entwine" => outer == typeof(Overlay) ? 2 : -1,
            _ => -1,
        };
    }

    /// <summary> True: compiled. </summary>
    private static bool? Compile(MethodBase method)
    {
        if (method.IsAbstract || method.ContainsGenericParameters || method.DeclaringType is { ContainsGenericParameters: true }
            || (method.MethodImplementationFlags & MethodImplAttributes.CodeTypeMask) != MethodImplAttributes.IL
            || (method.Attributes & MethodAttributes.PinvokeImpl) != 0)
            return null;

        try
        {
            RuntimeHelpers.PrepareMethod(method.MethodHandle);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
