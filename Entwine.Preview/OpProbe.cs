using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using Dalamud.Plugin.Services;
using Entwine.Deform;
using Entwine.Pairing;
using Entwine.Pairs;
using Entwine.Tests;

namespace Entwine.Preview;

/// <summary>
/// Probes, not checks: what the parts of the plugin around the engine cost, measured offline. Nothing here changes
/// the plugin; every number is printed.
///   Entwine.Preview.exe opprobe cold                 first-call costs in a fresh process (start-up, first frame)
///   Entwine.Preview.exe opprobe ticks                what runs every frame or on a timer on the game's main thread
///   Entwine.Preview.exe opprobe save [KB]            saving the settings file at the size it has on this computer
///   Entwine.Preview.exe opprobe log                  what a line in entwine.log costs
///   Entwine.Preview.exe opprobe windows              each window and tab: time and garbage per frame
///   Entwine.Preview.exe opprobe traffic [seconds]    requests to the mailbox per minute, by situation
/// </summary>
internal static class OpProbe
{
    public static int Run(string[] args, string fonts)
    {
        var what = args.Length > 1 ? args[1] : "all";
        switch (what)
        {
            case "cold": Cold(fonts); break;
            case "firstframes": FirstFrames(fonts, args.Contains("warm"), Array.Find(args, arg => arg.StartsWith("race=", StringComparison.Ordinal)) is { } race ? int.Parse(race[5..]) : -1, Array.Find(args, arg => arg.StartsWith("threads=", StringComparison.Ordinal)) is { } threads ? int.Parse(threads[8..]) : 0); break;
            case "paired": Shots.ProbePaired(args.Length > 2 ? int.Parse(args[2]) : 8); break;
            case "coldsave": ColdSave(); break;
            case "ticks": Ticks(); break;
            case "save": Save(args.Length > 2 ? int.Parse(args[2]) : 497); break;
            case "log": Log(); break;
            case "windows": Shots.ProbeWindows(fonts); break;
            case "traffic": PairingChecks.ProbeTraffic(args.Length > 2 ? int.Parse(args[2]) : 60); break;
            default:
                Console.WriteLine("opprobe cold | ticks | save [KB] | log | windows | traffic [seconds]");
                return 2;
        }

        return 0;
    }

    // ---- measuring ----

    public static (double Ms, long Bytes) Once(Action action)
    {
        var bytes = GC.GetAllocatedBytesForCurrentThread();
        var began = Stopwatch.GetTimestamp();
        action();
        return (Stopwatch.GetElapsedTime(began).TotalMilliseconds, GC.GetAllocatedBytesForCurrentThread() - bytes);
    }

    public readonly record struct Cost(double MedianUs, double P95Us, double MaxUs, double Bytes)
    {
        public override string ToString() => $"median {MedianUs,8:F1} us  p95 {P95Us,8:F1} us  max {MaxUs,8:F1} us  garbage {Bytes,9:F0} B a call";
    }

    public static Cost Many(Action action, int count = 400, int warm = 30)
    {
        for (var i = 0; i < warm; i++)
            action();

        var times = new double[count];
        var bytes = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < count; i++)
        {
            var began = Stopwatch.GetTimestamp();
            action();
            times[i] = Stopwatch.GetElapsedTime(began).TotalMicroseconds;
        }

        var garbage = (GC.GetAllocatedBytesForCurrentThread() - bytes) / (double)count;
        Array.Sort(times);
        return new Cost(times[count / 2], times[(int)(count * 0.95)], times[^1], garbage);
    }

    private static void Say(string what, Cost cost, string? rate = null)
        => Console.WriteLine($"  {what,-74} {cost}{(rate != null ? $"   [{rate}]" : string.Empty)}");

    // ---- counting what is asked of the game's services ----

    /// <summary> Counts every call to the game's stand-in services from now on, by service and member. </summary>
    public static Dictionary<string, int> CountServices()
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var name in new[] { "ClientState", "Targets", "GameGui", "Framework", "Party", "Condition", "PluginInterface", "ObjectTable", "Log", "Chat" })
        {
            var property = typeof(Plugin).GetProperty(name, BindingFlags.NonPublic | BindingFlags.Static)!;
            if (property.GetValue(null) is not Stand stand)
                continue;

            var old = stand.Answer;
            stand.Answer = (method, arguments) =>
            {
                var key = $"{name}.{method.Name.Replace("get_", string.Empty)}";
                lock (counts)
                    counts[key] = counts.TryGetValue(key, out var had) ? had + 1 : 1;
                return old?.Invoke(method, arguments);
            };
        }

        return counts;
    }

    private static string Calls(Dictionary<string, int> counts, int per)
    {
        lock (counts)
        {
            var text = counts.Count == 0 ? "none" : string.Join(", ", counts.OrderByDescending(pair => pair.Value).Select(pair => $"{pair.Key} x{(double)pair.Value / per:0.##}"));
            counts.Clear();
            return text;
        }
    }

    // ---- cold: what the first call of a thing costs ----

    private static void Cold(string fonts)
    {
        Console.WriteLine("first calls in a fresh process (code not compiled yet, as right after the plugin loads), then the same call again:");

        var config = new Configuration();
        config.Prepare();
        var setup = config.SetupFor("Aria Vale");

        var (firstEncode, _) = Once(() => ShareCode.EncodeForPairs(setup, adult: true));
        var code = ShareCode.EncodeForPairs(setup, adult: true);
        var (againEncode, _) = Once(() => ShareCode.EncodeForPairs(setup, adult: true));
        Console.WriteLine($"  the user's setup made into a code for pairs (ShareCode.EncodeForPairs): first {firstEncode:F1} ms, again {againEncode:F2} ms; the code is {code.Length} characters");

        var (firstDecode, _) = Once(() => ShareCode.TryDecode(code, out _, out _));
        var (againDecode, _) = Once(() => ShareCode.TryDecode(code, out _, out _));
        Console.WriteLine($"  a pair's code read (ShareCode.TryDecode): first {firstDecode:F1} ms, again {againDecode:F2} ms");

        var (firstLog, _) = Once(() => _ = Changelog.Versions.Count);
        var (againLog, _) = Once(() => _ = Changelog.Versions.Count);
        Console.WriteLine($"  \"What's new\" read from the plugin (Changelog.Versions): first {firstLog:F1} ms, again {againLog:F3} ms; {Changelog.Versions.Count} versions");

        var text = SerializeLikeDalamud(Sized(497, out var setups));
        var (firstLoad, _) = Once(() => DeserializeLikeDalamud(text));
        var (againLoad, _) = Once(() => DeserializeLikeDalamud(text));
        Console.WriteLine($"  settings file of {text.Length / 1024} KB ({setups} saved setups) read as Dalamud reads it: first {firstLoad:F1} ms, again {againLoad:F1} ms");

        var (firstBox, _) = Once(() => new HttpMailbox(new Uri("https://relay.invalid/"), "probe").Dispose());
        var (againBox, _) = Once(() => new HttpMailbox(new Uri("https://relay.invalid/"), "probe").Dispose());
        Console.WriteLine($"  the mailbox client made (no request sent): first {firstBox:F1} ms, again {againBox:F2} ms");

        var (firstGame, _) = Once(() => _ = new FakeGame());
        Console.WriteLine($"  every service of the plugin made but the hook and the windows (offline stand-ins for the game): {firstGame:F1} ms");

        var game = new FakeGame();
        game.LogIn("Aria Vale");
        game.Config.SetupFor("Aria Vale");
        game.Config.PairingEnabled = true;
        var (firstTick, _) = Once(game.Pairing.Tick);
        typeof(PairService).GetField("lastTick", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(game.Pairing, 0L);
        var (againTick, _) = Once(game.Pairing.Tick);
        Console.WriteLine($"  pairing's first look around after it is switched on (PairService.Tick, starts its mailbox work): first {firstTick:F1} ms, again {againTick:F2} ms");
        game.Config.PairingEnabled = false;
        game.Pairing.Tick();

        Shots.ProbeFirstFrames(fonts);
    }

    /// <summary>
    /// The plugin's first frames in a fresh process, in the order the game runs them: the scene's first upkeep (which
    /// makes the user's setup into a code when a sync plugin is to hear of it), pairing's first look around, the
    /// engine's first step, and in the same frame the first frame of each window. The windows are built, and their
    /// screen is up, before the clock runs, as the plugin builds them while it loads; nothing else runs between the
    /// timed parts. With "warm", the work the plugin does beside the game as it loads (see Warmup) has been done
    /// first, as at a game start, where the first frame with a character comes long after the load: it is timed apart,
    /// since the game does not wait for it. Reading the emotes needs the game and is left out both times (the plugin
    /// reads them on a pool thread as it loads, not on the game's thread, where they take 38 ms).
    /// With "warm race=MS" the warm-up is not done first: it starts on another thread, as in the plugin, and the first
    /// frame comes MS milliseconds later, with the windows in the same frame. That is a reload with a character already
    /// there and the windows open, where the frames do not wait for the warm-up to finish.
    /// "threads=N" has the warm-up compile on N threads instead of as many as it picks for this computer.
    /// </summary>
    private static void FirstFrames(string fonts, bool warm, int race = -1, int threads = 0)
    {
        var warmup = typeof(Plugin).Assembly.GetType("Entwine.Warmup");
        if (warm && warmup == null)
        {
            Console.WriteLine("  this build has no warm-up");
            return;
        }

        var game = new FakeGame();
        game.LogIn("Aria Vale");
        game.Config.SetupFor("Aria Vale");
        game.Config.ShareWithPairs = true;
        game.Config.Enabled = true;
        game.Config.AdultContent = true;
        game.Add("Aria Vale", FakeCharacter.WithPlug(default, 0f), SetupSource.Mine);

        // Somebody close enough for hands and parts to link, so the engine's first step has all of its work to do.
        game.Config.DebugSetups = true;
        game.Add("Brio Two", FakeCharacter.WithSockets(new System.Numerics.Vector3(0f, 0f, 0.40f), 180f), SetupSource.Debug);
        for (var i = 0; i < 4; i++)
        {
            // Pairs made earlier, with nothing in their boxes yet: making a setup into a code here would do, before
            // the clock runs, the very work the first frame is timed for.
            var name = new[] { "Mira Sol", "Brio Two", "Nym Tavi", "Tali Moon" }[i];
            game.Paired(name, FakeGame.HomeWorld, FakeGame.HomeWorldName);
            if (i < 2)
                game.Players.Add(new Seen(10 + i, (ulong)(1010 + i), name, FakeGame.HomeWorld, FakeGame.HomeWorldName, 2f + i, false, FakeGame.AddressAt(10 + i)));
        }

        // The windows as the plugin has them once it is loaded: built, not yet drawn.
        var drawWindows = Shots.PrepareFirstFrames(fonts, game);

        var aside = 0.0;
        var what = string.Empty;
        System.Threading.Tasks.Task? racing = null;
        var racingSince = 0L;
        var racingDone = 0L;
        if (warm && race >= 0)
        {
            var run = warmup!.GetMethod("Run", BindingFlags.NonPublic | BindingFlags.Static)!;
            racingSince = Stopwatch.GetTimestamp();
            racing = System.Threading.Tasks.Task.Run(() =>
            {
                run.Invoke(null, [typeof(Plugin).Assembly, threads]);
                racingDone = Stopwatch.GetTimestamp();
            });
            Thread.Sleep(race);
        }
        else if (warm)
        {
            var run = warmup!.GetMethod("Run", BindingFlags.NonPublic | BindingFlags.Static)!;
            using var process = Process.GetCurrentProcess();
            var memory = process.PrivateMemorySize64;
            var processor = process.TotalProcessorTime;
            object? done = null;
            (aside, _) = Once(() => done = run.Invoke(null, [typeof(Plugin).Assembly, threads]));
            process.Refresh();
            what = $" ({done}; processor time of the whole process meanwhile {(process.TotalProcessorTime - processor).TotalMilliseconds:F0} ms; the process grew by {(process.PrivateMemorySize64 - memory) / 1048576.0:F1} MB)";
        }

        var (maintain, _) = Once(game.Deformer.Maintain);
        game.Config.PairingEnabled = true;
        var (tick, _) = Once(game.Pairing.Tick);

        // The engine's first step ever with two characters close together, and in the same frame the windows' first
        // frames. Then the worst of the engine's next 120 frames (hands and parts take a few frames to find each other,
        // and each new thing they do runs code for the first time).
        var (step, _) = Once(() => game.Play(1));
        var windows = drawWindows();
        var firstDone = Stopwatch.GetTimestamp();
        var worst = 0.0;
        for (var i = 0; i < 120; i++)
            worst = Math.Max(worst, Once(() => game.Play(1)).Ms);
        if (racing != null)
        {
            var stillRunning = !racing.IsCompleted || racingDone > firstDone;
            racing.Wait();
            var at = Stopwatch.GetElapsedTime(racingSince, firstDone).TotalMilliseconds;
            var finished = Stopwatch.GetElapsedTime(racingSince, racingDone).TotalMilliseconds;
            Console.WriteLine($"  warm-up begun {race} ms before the first frame: scene upkeep {maintain,6:F1} ms, pairing's first look around {tick,6:F1} ms, the engine's first step {step,6:F1} ms (worst of the next 120: {worst,5:F1} ms), first window frames {windows,6:F1} ms, together {maintain + tick + step + windows,6:F1} ms on the game's thread; the warm-up {(stillRunning ? $"was still going {at:F0} ms in, when these frames were done, and finished {finished:F0} ms after it began" : $"had finished {finished:F0} ms after it began, before these frames were done ({at:F0} ms in)")}");
            game.Config.PairingEnabled = false;
            game.Pairing.Tick();
            return;
        }

        Console.WriteLine($"  {(warm ? "warm-up done first" : "no warm-up")}: scene upkeep {maintain,6:F1} ms, pairing's first look around {tick,6:F1} ms, the engine's first step {step,6:F1} ms (worst of the next 120: {worst,5:F1} ms), first window frames {windows,6:F1} ms, together {maintain + tick + step + windows,6:F1} ms on the game's thread{(warm ? $"; the warm-up itself took {aside:F0} ms beside the game{what}" : string.Empty)}");
        game.Config.PairingEnabled = false;
        game.Pairing.Tick();
    }

    /// <summary> The first save of the settings after the plugin loads, at the size the file has on this computer (16 setups). </summary>
    private static void ColdSave()
    {
        var config = new Configuration();
        config.Prepare();
        for (var i = 0; i < 16; i++)
            config.SetupFor($"Somebody Number{i}");

        var text = string.Empty;
        var (first, _) = Once(() => text = SerializeLikeDalamud(config));
        var (again, _) = Once(() => text = SerializeLikeDalamud(config));
        Console.WriteLine($"  settings of {text.Length / 1024} KB made into text for the first time after a load: {first:F1} ms; again: {again:F1} ms (writing the file comes on top)");
    }

    // ---- what runs every frame or on a timer ----

    private static void Ticks()
    {
        var game = new FakeGame();
        game.LogIn("Aria Vale");
        var mine = game.Config.SetupFor("Aria Vale");
        game.Add("Aria Vale", FakeCharacter.WithPlug(default, 0f), SetupSource.Mine);
        var counts = CountServices();

        Console.WriteLine("on the game's main thread (offline; the game's own services are stand-ins here, so only what the plugin itself does is timed):");

        // The user's setup as a code: asked for 4 times a second while pairing runs, changed or not.
        game.Config.AdultContent = true;
        Say("Deformer.LocalCodeForLinks (the setup made into a code), all content", Many(() => game.Deformer.LocalCodeForLinks()), "4 a second while pairing is on");
        game.Config.AdultContent = false;
        Say("the same with adult content off", Many(() => game.Deformer.LocalCodeForLinks()), "4 a second while pairing is on");
        game.Config.AdultContent = true;
        var code = game.Deformer.LocalCodeForLinks();
        Say("ShareCode.TryDecode (a pair's code read)", Many(() => ShareCode.TryDecode(code, out _, out _)), "once per setup a pair sends, and per sync plugin hand-over");

        // Pairing's look around, forced each time; and the every-frame part.
        var lastTick = typeof(PairService).GetField("lastTick", BindingFlags.NonPublic | BindingFlags.Instance)!;
        void Forced()
        {
            lastTick.SetValue(game.Pairing, 0L);
            game.Pairing.Tick();
        }

        Say("PairService.Tick, pairing off, the look around", Many(Forced), "4 a second");
        Say("PairService.Tick, pairing off, every other frame", Many(game.Pairing.Tick), "every frame");
        Calls(counts, 1);

        game.Config.PairingEnabled = true;
        Forced();
        Say("PairService.Tick, on, no pairs, nobody around, the look around", Many(Forced), "4 a second");
        for (var i = 0; i < 4; i++)
        {
            var name = new[] { "Mira Sol", "Brio Two", "Nym Tavi", "Tali Moon" }[i];
            var theirs = CharacterSetup.CreateOpen(name);
            theirs.Sanitize();
            game.Paired(name, FakeGame.HomeWorld, FakeGame.HomeWorldName, theirs);
            if (i < 2)
                game.Players.Add(new Seen(10 + i, (ulong)(1010 + i), name, FakeGame.HomeWorld, FakeGame.HomeWorldName, 2f + i, false, FakeGame.AddressAt(10 + i)));
        }

        game.Config.ActsEnabled = true;
        for (var i = 0; i < 40; i++)
        {
            Forced();
            Thread.Sleep(25);
        }

        Say("PairService.Tick, on, 4 pairs, 2 in sight, the look around", Many(Forced), "4 a second");
        Say("PairService.Tick, on, 4 pairs, 2 in sight, every other frame", Many(game.Pairing.Tick), "every frame");
        for (var i = 0; i < 40; i++)
            game.Players.Add(new Seen(40 + i, (ulong)(5000 + i), $"Stranger Number{i}", FakeGame.HomeWorld, FakeGame.HomeWorldName, 3f + i, false, FakeGame.AddressAt(40 + i)));
        for (var i = 0; i < 10; i++)
            Forced();
        Say("PairService.Tick, on, 4 pairs, 2 in sight, 40 players around, the look around", Many(Forced), "4 a second");
        Say("  of which the code of the user's setup alone", Many(() => game.Deformer.LocalCodeForLinks()));
        Calls(counts, 1);
        game.Config.PairingEnabled = false;
        game.Pairing.Tick();

        // A place's name as it travels: worked out for every place of a body, every frame a pair's hand holds on.
        var spots = (mine.Spots ?? []).Select(spot => spot.Name).ToArray();
        Say($"PairCrypto.PlaceTag for the {spots.Length} places of one body (Deformer.AskFrom)", Many(() =>
        {
            foreach (var spot in spots)
                PairCrypto.PlaceTag(spot);
        }), "every frame for each hold a pair's hand has going");

        // The companions' part with none out, and the scene's upkeep: what they ask of the game.
        const int frames = 200;
        Calls(counts, 1);
        var companions = Many(game.Companions.Tick, frames, 0);
        Console.WriteLine($"  Companions.Tick with none out: asks of the game, per frame: {Calls(counts, frames)}");
        try
        {
            var lastMaintain = typeof(Deformer).GetField("lastMaintain", BindingFlags.NonPublic | BindingFlags.Instance)!;
            for (var i = 0; i < frames; i++)
            {
                lastMaintain.SetValue(game.Deformer, 0L);
                game.Deformer.Maintain();
            }

            Console.WriteLine($"  Deformer.Maintain (once a second), 1 character in the scene: asks of the game, per run: {Calls(counts, frames)}");
        }
        catch (Exception e)
        {
            Console.WriteLine($"  Deformer.Maintain cannot run offline: {e.GetType().Name}: {e.Message}");
        }

        for (var i = 0; i < frames; i++)
            game.Plugin.Toys.Tick();
        Console.WriteLine($"  Toys.Tick with the toy link off: asks of the game, per frame: {Calls(counts, frames)}");
        Say("Toys.Tick with the toy link off", Many(game.Plugin.Toys.Tick), "every frame");

        // What reading one player's name costs, about as Dalamud does it for IGameObject.Name.TextValue: the look
        // around reads every player's name 4 times a second (PairService.GamePlayers), the game's own table not timed.
        try
        {
            var raw = System.Text.Encoding.UTF8.GetBytes("Kio Aster");
            Say("one player's name read as text (SeString.Parse + TextValue), for scale", Many(() => _ = Dalamud.Game.Text.SeStringHandling.SeString.Parse(raw).TextValue, 2000, 200),
                "once per player in the object table, 4 a second, while pairing is on");
        }
        catch (Exception e)
        {
            Console.WriteLine($"  a player's name cannot be read offline: {e.GetType().Name}");
        }

        // The cost of one stand-in call, to judge the numbers above and the windows' by.
        Say("(one call to a stand-in service, for scale; the game's own are faster)", Many(() => _ = Plugin.ClientState.IsGPosing));
    }

    // ---- the settings file ----

    /// <summary> Settings with as many saved setups as it takes to be about this large on disk. </summary>
    private static Configuration Sized(int kiloBytes, out int setups)
    {
        var config = new Configuration();
        config.Prepare();
        setups = 0;
        var empty = SerializeLikeDalamud(config).Length;
        config.SetupFor("Aria Vale");
        setups = 1;
        var one = SerializeLikeDalamud(config).Length - empty;
        while (empty + setups * one < kiloBytes * 1024)
            config.SetupFor($"Somebody Number{setups++}");
        return config;
    }

    private static readonly Type? Configurations = typeof(Dalamud.Plugin.IDalamudPlugin).Assembly.GetType("Dalamud.Configuration.PluginConfigurations");

    internal static string SerializeLikeDalamud(Configuration config)
    {
        var method = Configurations?.GetMethod("SerializeConfig", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static);
        if (method != null)
            return (string)method.Invoke(null, [config])!;

        return Newtonsoft.Json.JsonConvert.SerializeObject(config, Newtonsoft.Json.Formatting.Indented, new Newtonsoft.Json.JsonSerializerSettings
        {
            TypeNameAssemblyFormatHandling = Newtonsoft.Json.TypeNameAssemblyFormatHandling.Simple,
            TypeNameHandling = Newtonsoft.Json.TypeNameHandling.Objects,
        });
    }

    internal static object? DeserializeLikeDalamud(string text)
        => Newtonsoft.Json.JsonConvert.DeserializeObject<Configuration>(text, new Newtonsoft.Json.JsonSerializerSettings
        {
            TypeNameAssemblyFormatHandling = Newtonsoft.Json.TypeNameAssemblyFormatHandling.Simple,
            TypeNameHandling = Newtonsoft.Json.TypeNameHandling.Objects,
        });

    private static void Save(int kiloBytes)
    {
        Console.WriteLine($"Dalamud's own way to write settings is {(Configurations?.GetMethod("SerializeConfig", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static) != null ? "used as it is (PluginConfigurations.SerializeConfig)" : "copied (indented, with type names)")}");
        var empty = new Configuration();
        empty.Prepare();
        var none = SerializeLikeDalamud(empty).Length;
        empty.SetupFor("Aria Vale");
        var one = SerializeLikeDalamud(empty).Length;
        Console.WriteLine($"  settings with no saved setup: {none / 1024.0:F1} KB; each saved setup (a character seen once is enough) adds {(one - none) / 1024.0:F1} KB");

        var folder = Path.Combine(Path.GetTempPath(), "entwine-opprobe");
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, "settings-probe.json");
        foreach (var size in new[] { 50, 150, kiloBytes })
        {
            var config = Sized(size, out var setups);
            var text = string.Empty;
            var serialize = Many(() => text = SerializeLikeDalamud(config), 40, 5);
            var write = Many(() =>
            {
                // As Dalamud's ReliableFileStorage does for the file itself: a temporary file, flushed to the disk, moved over the old one.
                var temp = file + ".tmp";
                using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    var bytes = System.Text.Encoding.UTF8.GetBytes(text);
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(flushToDisk: true);
                }

                File.Move(temp, file, overwrite: true);
            }, 20, 2);
            Console.WriteLine($"  {text.Length / 1024,4} KB, {setups,2} setups: made into text {serialize.MedianUs / 1000:F1} ms (p95 {serialize.P95Us / 1000:F1}), {serialize.Bytes / 1024:F0} KB of garbage; written and flushed {write.MedianUs / 1000:F1} ms (p95 {write.P95Us / 1000:F1}); Dalamud also keeps a copy in its database, not timed here");
        }

        try
        {
            Directory.Delete(folder, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    // ---- the log ----

    private static void Log()
    {
        var folder = Path.Combine(Path.GetTempPath(), "entwine-opprobe-log");
        Directory.CreateDirectory(folder);
        typeof(Plugin).GetProperty("Log", BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, Stand.Make<IPluginLog>());
        FileLog.Start(folder);
        Thread.Sleep(200);
        var line = "Kio Aster: spot \"Left side of the waist\" found";
        Say("FileLog.Write, for the caller (the line is queued; a pool thread writes it)", Many(() => FileLog.Write(line), 2000, 100));
        Thread.Sleep(500);

        // A burst as the engine makes when a body's parts are found: 37 lines within a frame, 60 times, a frame apart.
        var file = Path.Combine(folder, "entwine.log");
        var opens = 0;
        using (var watcher = new FileSystemWatcher(folder, "entwine.log") { NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size, EnableRaisingEvents = true })
        {
            watcher.Changed += (_, _) => Interlocked.Increment(ref opens);
            for (var burst = 0; burst < 60; burst++)
            {
                for (var i = 0; i < 37; i++)
                    FileLog.Write(line);
                Thread.Sleep(16);
            }

            Thread.Sleep(500);
        }

        Console.WriteLine($"  60 bursts of 37 lines, a frame apart: the file changed {opens} times as Windows tells it (each time it is opened, added to and closed)");
        FileLog.Stop();
        try
        {
            Directory.Delete(folder, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}
