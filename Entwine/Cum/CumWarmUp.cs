using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;

namespace Entwine.Cum;

/// <summary> Compiles the cum code ahead of its first use, on a quiet thread: else the first shot compiles it in the middle of a frame. </summary>
internal static class CumWarmUp
{
    private static int started;

    public static void Start()
    {
        if (Interlocked.Exchange(ref started, 1) == 0)
            new Thread(Run) { IsBackground = true, Priority = ThreadPriority.Lowest, Name = "Entwine cum warm-up" }.Start();
    }

    /// <summary> Nothing may get out of a thread of its own: it would end the game. </summary>
    private static void Run()
    {
        try
        {
            Compile();
        }
        catch (Exception)
        {
            // What is left is compiled when it is first used, as it always was.
        }
    }

    /// <summary> Returns how many methods were compiled. One that cannot be is left for its first use. </summary>
    internal static int Compile()
    {
        const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        var done = 0;
        foreach (var type in typeof(CumSim).Assembly.GetTypes())
        {
            if (type.Namespace != typeof(CumSim).Namespace || type.ContainsGenericParameters)
                continue;

            foreach (var method in type.GetMethods(all))
            {
                if (method.IsAbstract || method.ContainsGenericParameters)
                    continue;

                try
                {
                    RuntimeHelpers.PrepareMethod(method.MethodHandle);
                    done++;
                }
                catch (Exception)
                {
                    // Compiled when it is first used, as it always was.
                }
            }
        }

        return done;
    }
}
