using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Entwine.Deform;

namespace Entwine;

/// <summary>
/// Work the plugin would otherwise do in its first frames on the game's own thread, where the game stands still
/// for it (seen in the game: 180 to 260 ms in the first frame after a load, 100 to 125 ms at the first window).
/// It is done ahead instead, on a thread of the pool, as the plugin loads: the table of emotes is read, a setup is
/// made into a code and read back once, and the plugin's code is compiled before it is first needed.
/// </summary>
/// <remarks>
/// Nothing here touches the game's memory, a window or the network, and nothing of the user's is read or changed:
/// the setup made into a code is a made-up default one. Whatever goes wrong is noted in the log and otherwise
/// ignored; the plugin then simply does the same work when it first needs it, as it did before this existed.
/// </remarks>
internal static class Warmup
{
    /// <summary> What was done and how long it took, for the log and the offline checks. </summary>
    internal readonly record struct Done(double EmotesMs, double CodesMs, double CompileMs, int Compiled, int NotCompiled);

    // Set as the plugin unloads: whatever is left to compile is left.
    private static volatile bool stopped;

    /// <summary> The plugin is going away: the work stops at the next piece. </summary>
    public static void Stop() => stopped = true;

    /// <summary> Starts the work on a thread of the pool and returns at once. </summary>
    /// <param name="emotes"> Reads the table of emotes; null to leave it out. </param>
    public static Task Start(Action? emotes)
        => Task.Run(() =>
        {
            try
            {
                var done = Run(emotes, typeof(Warmup).Assembly);
                FileLog.Write($"warm-up: done beside the game in {done.EmotesMs + done.CodesMs + done.CompileMs:F0} ms (emotes {done.EmotesMs:F0}, setup codes {done.CodesMs:F0}, {done.Compiled} pieces of code made ready {done.CompileMs:F0})");
            }
            catch (Exception e)
            {
                FileLog.Write($"warm-up: stopped early ({e.GetType().Name}: {e.Message}); the plugin does this work when it first needs it");
            }
        });

    /// <summary> The work itself, on the calling thread. </summary>
    internal static Done Run(Action? emotes, Assembly plugin)
    {
        var began = Stopwatch.GetTimestamp();

        // First what the first frame needs soonest: which animations are emotes.
        emotes?.Invoke();
        var emotesMs = Stopwatch.GetElapsedTime(began).TotalMilliseconds;

        // A setup made into a code and read back: the first time takes 60 to 80 ms, mostly for getting to know the
        // setup's fields. The code itself is thrown away.
        began = Stopwatch.GetTimestamp();
        var setup = CharacterSetup.CreateOpen("warm-up");
        setup.Sanitize();
        var code = ShareCode.EncodeForPairs(setup, adult: true);
        ShareCode.TryDecode(code, out _, out _);
        var codesMs = Stopwatch.GetElapsedTime(began).TotalMilliseconds;

        // The plugin's code is compiled the first time each piece of it runs, which is the first frame it is needed
        // in: the first upkeep, the first frame a character is in the scene, the first time a window shows.
        // Compiling it here runs none of it.
        began = Stopwatch.GetTimestamp();
        var (compiled, not) = (0, 0);
        foreach (var type in Types(plugin))
        {
            if (stopped)
                break;

            foreach (var method in type.GetMethods(BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
                Count(Compile(method), ref compiled, ref not);
            foreach (var constructor in type.GetConstructors(BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                Count(Compile(constructor), ref compiled, ref not);
        }

        return new Done(emotesMs, codesMs, Stopwatch.GetElapsedTime(began).TotalMilliseconds, compiled, not);
    }

    private static void Count(bool? did, ref int compiled, ref int not)
    {
        if (did == true)
            compiled++;
        else if (did == false)
            not++;
    }

    /// <summary>
    /// The plugin's types whose code runs on the game's thread or in its render hook, in the order the first frames
    /// need them: the upkeep and pairing, the engine that moves the bones, the windows and what draws on the game
    /// picture, then companions and toys. The hook itself is left out.
    /// </summary>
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
                // A type inside another (the compiler makes those for small functions) goes by the one it is in.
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

    /// <summary> True: compiled. False: it could not be. Null: nothing to compile (no body, or it needs types named first). </summary>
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
            // It is compiled when it first runs, as it always was.
            return false;
        }
    }
}
