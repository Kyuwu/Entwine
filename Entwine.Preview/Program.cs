using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text;
using System.Threading.Tasks;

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

        AssemblyLoadContext.Default.Resolving += (context, name) =>
        {
            var file = Path.Combine(dalamud, name.Name + ".dll");
            return File.Exists(file) ? context.LoadFromAssemblyPath(file) : null;
        };

        if (args.Length > 0 && args[0] == "acts")
            return RunActs();

        if (args.Length > 0 && args[0] == "mouse")
        {
            var folder = args.Length > 1 ? args[1] : Path.Combine(AppContext.BaseDirectory, "shots");
            Directory.CreateDirectory(folder);
            return RunMouse(folder, Path.Combine(xivLauncher, "dalamudAssets", "dev", "UIRes"));
        }

        if (args.Length > 0 && args[0] == "mouse-onto")
            return RunOnto(Path.Combine(xivLauncher, "dalamudAssets", "dev", "UIRes"));

        if (args.Length > 0 && args[0] == "look")
        {
            var folder = args.Length > 1 ? args[1] : Path.Combine(AppContext.BaseDirectory, "shots");
            Directory.CreateDirectory(folder);
            return RunLook(folder, Path.Combine(xivLauncher, "dalamudAssets", "dev", "UIRes"));
        }

        if (args.Length > 0 && args[0] == "scene")
        {
            var folder = args.Length > 1 ? args[1] : Path.Combine(AppContext.BaseDirectory, "shots");
            Directory.CreateDirectory(folder);
            return RunScene(folder, Path.Combine(xivLauncher, "dalamudAssets", "dev", "UIRes"));
        }

        if (args.Length > 0 && args[0] == "animtab")
        {
            var folder = args.Length > 1 ? args[1] : Path.Combine(AppContext.BaseDirectory, "shots");
            Directory.CreateDirectory(folder);
            return RunAnimTab(folder, Path.Combine(xivLauncher, "dalamudAssets", "dev", "UIRes"), args.Contains("made-up"), args.Contains("alone"));
        }

        if (args.Length > 0 && args[0] == "choices")
        {
            Directory.CreateDirectory(args[1]);
            return RunChoices(args[1], Path.Combine(xivLauncher, "dalamudAssets", "dev", "UIRes"));
        }

        if (args.Length > 0 && args[0] == "held")
            return RunHeld();

        if (args.Length > 0 && args[0] == "friend")
            return RunFriend(args.Contains("all"), args.Contains("aimed"));

        if (args.Length > 0 && args[0] == "wiring")
            return RunWiring(Path.Combine(xivLauncher, "dalamudAssets", "dev", "UIRes"));

        if (args.Length > 0 && args[0] == "mix")
            return RunMix(args);

        if (args.Length > 0 && args[0] == "animplay")
            return RunAnimPlay(Path.Combine(xivLauncher, "dalamudAssets", "dev", "UIRes"), args.Contains("mods"), args.Contains("alone"));

        if (args.Length > 2 && args[0] == "animtrace")
            return RunAnimTrace(Path.Combine(xivLauncher, "dalamudAssets", "dev", "UIRes"), args[1], args[2].Split(';'));

        if (args.Length > 0 && args[0] == "animpair")
            return RunAnimPair(Path.Combine(xivLauncher, "dalamudAssets", "dev", "UIRes"));

        if (args.Length > 0 && args[0] == "animtwice")
            return RunAnimTwice(Path.Combine(xivLauncher, "dalamudAssets", "dev", "UIRes"));

        if (args.Length > 0 && args[0] == "speed")
            return RunSpeed();

        if (args.Length > 0 && args[0] == "sync")
            return RunSync();

        if (args.Length > 0 && args[0] == "cumrules")
            return RunCumRules(args.Length > 1 ? args[1] : null, Path.Combine(xivLauncher, "dalamudAssets", "dev", "UIRes"));

        if (args.Length > 0 && args[0] == "lineup")
            return RunLineUpChecks();

        if (args.Length > 0 && args[0] == "together")
            return RunTogetherChecks();

        if (args.Length > 0 && args[0] == "traffic")
            return PairingChecks.RunTrafficProbe(args);

        if (args.Length > 0 && args[0] == "actprobe")
            return RunProbe(args);

        if (args.Length > 0 && args[0] == "opprobe")
            return RunOpProbe(args, Path.Combine(xivLauncher, "dalamudAssets", "dev", "UIRes"));

        if (args.Length > 2 && args[0] == "part")
        {
            Directory.CreateDirectory(args[2]);
            return RunParts(args[1].Split(','), args[2], dalamud, Path.Combine(xivLauncher, "dalamudAssets", "dev", "UIRes"));
        }

        if (args.Length > 0 && args[0] == "cum-assets")
            return CumAssets.Run(args.Length > 1 ? args[1] : Path.Combine(AppContext.BaseDirectory, "cum"), args.Length > 2 ? args[2] : null);

        if (args.Length > 0 && args[0] == "cum-sim")
            return CumSimPictures.Run(args.Length > 1 ? args[1] : Path.Combine(AppContext.BaseDirectory, "cum-sim"));

        if (args.Length > 0 && args[0] == "around")
            return RunAround();

        if (args.Length > 0 && args[0] == "cum-skeleton")
        {
            if (args.Length > 1)
                return CumSkeletonChecks.Run(args[1]);

            Console.Error.WriteLine("Usage: Entwine.Preview cum-skeleton <folder>: builds the cum stand-in's skeleton from the game's own and writes it there.");
            return 2;
        }

        var output = args.Length > 0 ? args[0] : Path.Combine(AppContext.BaseDirectory, "shots");
        Directory.CreateDirectory(output);
        return args.Contains("serial")
            ? Run(output, dalamud, Path.Combine(xivLauncher, "dalamudAssets", "dev", "UIRes"))
            : RunSideBySide(output, args.Contains("times"));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RunChoices(string folder, string fonts) => Shots.RunChoicePictures(folder, fonts);

    /// <summary> How far a pair's cum may go, with two whole plugins; with pictures of the two menus where a folder is given. </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RunCumRules(string? output, string fonts)
    {
        if (output != null)
            Directory.CreateDirectory(output);
        return PairingChecks.RunCumRules(output, fonts) > 0 ? 1 : 0;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RunAround()
    {
        var failed = PairingChecks.Run(["around"]);
        Console.WriteLine($"around the engine, whole plugin: {PairingChecks.Passed} passed, {PairingChecks.Failed} failed");
        return failed > 0 ? 1 : 0;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RunOnto(string fonts)
    {
        PairingChecks.OntoMouse(fonts);
        Console.WriteLine($"a limb dragged onto somebody and off them: {PairingChecks.Passed} passed, {PairingChecks.Failed} failed");
        return PairingChecks.Failed > 0 ? 1 : 0;
    }

    private const string CheckTally = "\u0001checks ";
    private const string MouseTally = "\u0001mouse ";
    private const string ShotsTally = "\u0001shots ";
    private const string ExtraTally = "\u0001extra ";

    /// <summary> Parts of the whole run that say only how many of their checks failed, in the order of the whole run. </summary>
    private static readonly string[] Extras = ["intimate", "idle", "speed", "sync", "lineup", "together", "wiring", "solo", "friend", "mix", "animplay", "animtab", "animpair", "animtwice", "record"];

    /// <summary> Some parts of the whole run, in the order of the whole run: checks, the mouse, the pictures. </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RunParts(string[] parts, string output, string dalamud, string fonts)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        if (Entwine.Changelog.Versions.Count > 0)
            Entwine.Changelog.Running = Entwine.Changelog.Versions[0].Number;

        var checks = parts.Where(part => Array.IndexOf(PairingChecks.Parts, part) >= 0).ToArray();
        if (checks.Length > 0)
        {
            PairingChecks.Run(checks);
            Console.WriteLine($"{CheckTally}{PairingChecks.Passed} {PairingChecks.Failed}");
        }

        if (parts.Contains("mouse"))
        {
            Console.WriteLine(PairingChecks.PartBegins + "mouse");
            Console.WriteLine($"{MouseTally}{PairingChecks.RunMouse(output, fonts)}");
        }

        if (parts.Contains("intimate"))
        {
            Console.WriteLine(PairingChecks.PartBegins + "intimate");
            Console.WriteLine($"{ExtraTally}intimate {PairingChecks.RunIntimate(output, fonts)}");
        }

        if (parts.Contains("idle"))
        {
            Console.WriteLine(PairingChecks.PartBegins + "idle");
            Console.WriteLine($"{ExtraTally}idle {PairingChecks.RunIntimateIdle()}");
        }

        if (parts.Contains("speed"))
        {
            Console.WriteLine(PairingChecks.PartBegins + "speed");
            Console.WriteLine($"{ExtraTally}speed {AnimSpeedChecks.Run() + CharaMuteChecks.Run()}");
        }

        if (parts.Contains("sync"))
        {
            Console.WriteLine(PairingChecks.PartBegins + "sync");
            Console.WriteLine($"{ExtraTally}sync {LoopClocksChecks.Run() + SyncChecks.Run() + ToolsFrameChecks.Run() + PairingChecks.RunSyncPair()}");
        }

        if (parts.Contains("lineup"))
        {
            Console.WriteLine(PairingChecks.PartBegins + "lineup");
            Console.WriteLine($"{ExtraTally}lineup {PairingChecks.RunLineUp()}");
        }

        if (parts.Contains("together"))
        {
            Console.WriteLine(PairingChecks.PartBegins + "together");
            Console.WriteLine($"{ExtraTally}together {PairingChecks.RunTogether() + PairingChecks.RunPairsGet()}");
        }

        if (parts.Contains("wiring"))
        {
            Console.WriteLine(PairingChecks.PartBegins + "wiring");
            Console.WriteLine($"{ExtraTally}wiring {Shots.RunOrder(fonts)}");
        }

        if (parts.Contains("solo"))
        {
            Console.WriteLine(PairingChecks.PartBegins + "solo");
            Console.WriteLine($"{ExtraTally}solo {PairingChecks.RunSolo()}");
        }

        if (parts.Contains("friend"))
        {
            Console.WriteLine(PairingChecks.PartBegins + "friend");
            Console.WriteLine($"{ExtraTally}friend {FriendChecks.Run()}");
        }

        if (parts.Contains("mix"))
        {
            Console.WriteLine(PairingChecks.PartBegins + "mix");
            Console.WriteLine($"{ExtraTally}mix {MixChecks.Run([])}");
        }

        if (parts.Contains("animplay"))
        {
            Console.WriteLine(PairingChecks.PartBegins + "animplay");
            Console.WriteLine($"{ExtraTally}animplay {Shots.RunAnimPlay(fonts, mods: false)}");
        }

        if (parts.Contains("animtab"))
        {
            Console.WriteLine(PairingChecks.PartBegins + "animtab");
            Console.WriteLine($"{ExtraTally}animtab {Shots.RunAnimTab(output, fonts)}");
        }

        if (parts.Contains("animpair"))
        {
            Console.WriteLine(PairingChecks.PartBegins + "animpair");
            Console.WriteLine($"{ExtraTally}animpair {Shots.RunAnimPairs(fonts)}");
        }

        if (parts.Contains("animtwice"))
        {
            Console.WriteLine(PairingChecks.PartBegins + "animtwice");
            Console.WriteLine($"{ExtraTally}animtwice {Shots.RunAnimTwice(fonts)}");
        }

        if (parts.Contains("record"))
        {
            Console.WriteLine(PairingChecks.PartBegins + "record");
            Console.WriteLine($"{ExtraTally}record {Shots.RunRecord(output, fonts)}");
        }

        if (parts.Contains("shots"))
        {
            Console.WriteLine(PairingChecks.PartBegins + "shots");
            Console.WriteLine($"{ShotsTally}{Shots.Run(output, dalamud, fonts)}");
        }

        return 0;
    }

    private static readonly string[][] Together =
    [
        ["spoof", "rules"],
        ["shots"],
        ["auto", "everyone", "acts", "wine", "lineup", "together", "wiring", "solo"],
        ["pairs", "online", "stroke", "paircompanions", "settings", "around", "mouse", "intimate", "idle", "speed", "sync"],
        ["friend", "mix", "animplay", "animtab", "animpair", "animtwice", "record"],
    ];

    /// <summary> The whole run with its parts side by side. </summary>
    private static int RunSideBySide(string output, bool times)
    {
        var program = Environment.ProcessPath!;
        var began = Stopwatch.GetTimestamp();
        var order = PairingChecks.Parts.Concat(["mouse"]).Concat(Extras).Concat(["shots"]).ToArray();
        var lines = order.ToDictionary(part => part, _ => new List<string>(), StringComparer.Ordinal);
        var loose = new List<string>();
        var errors = new string[Together.Length];
        var seconds = new double[Together.Length];
        var codes = new int[Together.Length];
        var (passed, failed, mouseFailed, shots, extraFailed) = (0, 0, 0, 0, 0);
        var told = new HashSet<string>(StringComparer.Ordinal);
        var gate = new object();

        var running = new Task[Together.Length];
        for (var i = 0; i < Together.Length; i++)
        {
            var process = i;
            running[process] = Task.Run(async () =>
            {
                var info = new ProcessStartInfo(program)
                {
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = new UTF8Encoding(false),
                    CreateNoWindow = true,
                };
                info.ArgumentList.Add("part");
                info.ArgumentList.Add(string.Join(',', Together[process]));
                info.ArgumentList.Add(output);

                using var child = Process.Start(info)!;
                var said = child.StandardError.ReadToEndAsync();
                List<string>? current = null;
                while (await child.StandardOutput.ReadLineAsync().ConfigureAwait(false) is { } line)
                {
                    lock (gate)
                    {
                        if (line.StartsWith(PairingChecks.PartBegins, StringComparison.Ordinal))
                        {
                            lines.TryGetValue(line[PairingChecks.PartBegins.Length..], out current);
                        }
                        else if (line.StartsWith(CheckTally, StringComparison.Ordinal))
                        {
                            var counts = line[CheckTally.Length..].Split(' ');
                            passed += int.Parse(counts[0]);
                            failed += int.Parse(counts[1]);
                            told.Add($"checks {process}");
                            current = null;
                        }
                        else if (line.StartsWith(MouseTally, StringComparison.Ordinal))
                        {
                            mouseFailed += int.Parse(line[MouseTally.Length..]);
                            told.Add("mouse");
                            current = null;
                        }
                        else if (line.StartsWith(ExtraTally, StringComparison.Ordinal))
                        {
                            var extra = line[ExtraTally.Length..].Split(' ');
                            extraFailed += int.Parse(extra[1]);
                            told.Add(extra[0]);
                            current = null;
                        }
                        else if (line.StartsWith(ShotsTally, StringComparison.Ordinal))
                        {
                            shots += int.Parse(line[ShotsTally.Length..]);
                            told.Add("shots");
                            current = null;
                        }
                        else
                        {
                            (current ?? loose).Add(line);
                        }
                    }
                }

                errors[process] = await said.ConfigureAwait(false);
                await child.WaitForExitAsync().ConfigureAwait(false);
                codes[process] = child.ExitCode;
                seconds[process] = Stopwatch.GetElapsedTime(began).TotalSeconds;
            });
        }

        Task.WaitAll(running);

        for (var i = 0; i < Together.Length; i++)
        {
            var parts = Together[i];
            var whole = (!parts.Any(part => Array.IndexOf(PairingChecks.Parts, part) >= 0) || told.Contains($"checks {i}"))
                        && (!parts.Contains("mouse") || told.Contains("mouse")) && (!parts.Contains("shots") || told.Contains("shots"))
                        && Extras.All(extra => !parts.Contains(extra) || told.Contains(extra));
            if (whole && codes[i] == 0)
                continue;

            failed++;
            lines[parts[^1]].Add($"FAIL  the process for {string.Join(", ", parts)} ended before it was through (exit code {codes[i]})");
        }

        foreach (var part in PairingChecks.Parts)
        {
            foreach (var line in lines[part])
                Console.WriteLine(line);
        }

        Console.WriteLine($"pairing, whole plugin twice: {passed} passed, {failed} failed");
        foreach (var part in new[] { "mouse" }.Concat(Extras).Concat(["shots"]))
        {
            foreach (var line in lines[part])
                Console.WriteLine(line);
        }

        foreach (var line in loose)
            Console.WriteLine(line);
        foreach (var error in errors)
        {
            if (!string.IsNullOrWhiteSpace(error))
                Console.Error.WriteLine(error.TrimEnd());
        }

        if (times)
        {
            for (var i = 0; i < Together.Length; i++)
                Console.WriteLine($"process {i} ({string.Join(", ", Together[i])}): {seconds[i]:F1} s");
            Console.WriteLine($"all of it: {Stopwatch.GetElapsedTime(began).TotalSeconds:F1} s");
        }

        return failed + mouseFailed + extraFailed > 0 ? 1 : shots;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RunAnimTab(string folder, string fonts, bool madeUp, bool alone) => alone ? Shots.RunAnimAlone(folder, fonts) : Shots.RunAnimTab(folder, fonts, madeUp);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RunHeld() => Shots.RunHeld();

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RunFriend(bool all, bool aimed)
    {
        FriendChecks.Told = all;
        return FriendChecks.Run(aimed) > 0 ? 1 : 0;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RunWiring(string fonts) => Shots.RunOrder(fonts) > 0 ? 1 : 0;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RunMix(string[] args) => MixChecks.Run(args) > 0 ? 1 : 0;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RunAnimPlay(string fonts, bool mods, bool alone) => Shots.RunAnimPlay(fonts, mods, alone);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RunAnimTrace(string fonts, string target, string[] names) => Shots.RunAnimTrace(fonts, target, names);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RunAnimPair(string fonts) => Shots.RunAnimPairs(fonts);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RunAnimTwice(string fonts)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        return Shots.RunAnimTwice(fonts) > 0 ? 1 : 0;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RunOpProbe(string[] args, string fonts) => OpProbe.Run(args, fonts);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RunActs() => PairingChecks.RunActs() > 0 ? 1 : 0;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RunMouse(string output, string fonts) => PairingChecks.RunMouse(output, fonts) > 0 ? 1 : 0;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RunLook(string output, string fonts)
        => AnimSpeedChecks.Run() + Shots.RunLook(output, fonts) + Shots.RunIntimateScene(output, fonts) + PairingChecks.RunIntimate(output, fonts) + PairingChecks.RunIntimateIdle() > 0 ? 1 : 0;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RunScene(string output, string fonts) => Shots.RunIntimateScene(output, fonts) > 0 ? 1 : 0;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RunLineUpChecks()
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        return PairingChecks.RunLineUp() > 0 ? 1 : 0;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RunTogetherChecks()
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        return PairingChecks.RunTogether() + PairingChecks.RunPairsGet() + PairingChecks.RunSolo() > 0 ? 1 : 0;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RunSpeed() => AnimSpeedChecks.Run() + CharaMuteChecks.Run() > 0 ? 1 : 0;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RunSync() => LoopClocksChecks.Run() + SyncChecks.Run() + ToolsFrameChecks.Run() + PairingChecks.RunSyncPair() > 0 ? 1 : 0;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RunProbe(string[] args)
    {
        PairingChecks.ProbeActs(args.Length > 1 ? int.Parse(args[1]) : 0, args.Length > 2 ? int.Parse(args[2]) : 0, args.Length <= 3 || args[3] != "poll");
        return 0;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int Run(string output, string dalamud, string fonts)
    {
        if (Entwine.Changelog.Versions.Count > 0)
            Entwine.Changelog.Running = Entwine.Changelog.Versions[0].Number;

        var failed = PairingChecks.Run();
        failed += PairingChecks.RunMouse(output, fonts);
        failed += PairingChecks.RunIntimate(output, fonts);
        failed += PairingChecks.RunIntimateIdle();
        failed += AnimSpeedChecks.Run() + CharaMuteChecks.Run();
        failed += LoopClocksChecks.Run() + SyncChecks.Run() + ToolsFrameChecks.Run() + PairingChecks.RunSyncPair();
        failed += PairingChecks.RunLineUp() + PairingChecks.RunTogether() + PairingChecks.RunSolo();
        failed += Shots.RunOrder(fonts) + FriendChecks.Run() + MixChecks.Run([]) + Shots.RunAnimPlay(fonts, mods: false) + Shots.RunAnimTab(output, fonts) + Shots.RunAnimPairs(fonts) + Shots.RunAnimTwice(fonts) + Shots.RunRecord(output, fonts);
        var shots = Shots.Run(output, dalamud, fonts);
        return failed > 0 ? 1 : shots;
    }
}
