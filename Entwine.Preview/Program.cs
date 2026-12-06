using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

namespace Entwine.Preview;

internal static class Program
{
    public static int Main(string[] args)
    {
        var xivLauncher = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "XIVLauncher");
        var dalamud = Path.Combine(xivLauncher, "addon", "Hooks", "dev");
        if (!Directory.Exists(dalamud))
        {
            Console.Error.WriteLine($"Dalamud was not found at {dalamud}. The preview draws with Dalamud's own libraries.");
            return 2;
        }

        // Dalamud's libraries stay where Dalamud keeps them. This has to be in place before any of them is
        // touched, which is why the real work sits in another method.
        AssemblyLoadContext.Default.Resolving += (context, name) =>
        {
            var file = Path.Combine(dalamud, name.Name + ".dll");
            return File.Exists(file) ? context.LoadFromAssemblyPath(file) : null;
        };

        // "acts" alone: only the checks of what hands do between two whole plugins, without the pictures.
        if (args.Length > 0 && args[0] == "acts")
            return RunActs();

        // "mouse <folder>": only the checks of the mouse on a body, with their pictures.
        if (args.Length > 0 && args[0] == "mouse")
        {
            var folder = args.Length > 1 ? args[1] : Path.Combine(AppContext.BaseDirectory, "shots");
            Directory.CreateDirectory(folder);
            return RunMouse(folder, Path.Combine(xivLauncher, "dalamudAssets", "dev", "UIRes"));
        }

        // "actprobe [write ms] [read ms] [poll]": how much of an evening of clicking gets from one plugin to the other, by kind.
        if (args.Length > 0 && args[0] == "actprobe")
            return RunProbe(args);

        var output = args.Length > 0 ? args[0] : Path.Combine(AppContext.BaseDirectory, "shots");
        Directory.CreateDirectory(output);
        return Run(output, dalamud, Path.Combine(xivLauncher, "dalamudAssets", "dev", "UIRes"));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RunActs() => PairingChecks.RunActs() > 0 ? 1 : 0;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RunMouse(string output, string fonts) => PairingChecks.RunMouse(output, fonts) > 0 ? 1 : 0;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RunProbe(string[] args)
    {
        PairingChecks.ProbeActs(args.Length > 1 ? int.Parse(args[1]) : 0, args.Length > 2 ? int.Parse(args[2]) : 0, args.Length <= 3 || args[3] != "poll");
        return 0;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int Run(string output, string dalamud, string fonts)
    {
        // The preview is not the plugin and has no version of its own: it stands for the newest one in "What's new".
        if (Entwine.Changelog.Versions.Count > 0)
            Entwine.Changelog.Running = Entwine.Changelog.Versions[0].Number;

        // First the checks that need the whole plugin put together, then the pictures.
        var failed = PairingChecks.Run();
        failed += PairingChecks.RunMouse(output, fonts);
        var shots = Shots.Run(output, dalamud, fonts);
        return failed > 0 ? 1 : shots;
    }
}
