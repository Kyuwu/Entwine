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

        var output = args.Length > 0 ? args[0] : Path.Combine(AppContext.BaseDirectory, "shots");
        Directory.CreateDirectory(output);
        return Run(output, dalamud, Path.Combine(xivLauncher, "dalamudAssets", "dev", "UIRes"));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int Run(string output, string dalamud, string fonts)
    {
        // First the checks that need the whole plugin put together, then the pictures.
        var failed = PairingChecks.Run();
        var shots = Shots.Run(output, dalamud, fonts);
        return failed > 0 ? 1 : shots;
    }
}
