using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Entwine.Tests;

/// <summary> Every suite of offline checks, and the two ways to run them all. </summary>
internal static class Suites
{
    internal sealed record Suite(string Name, Action<T> Run, int Group, int Process);

    private static readonly string[] Groups =
    [
        "solver maths", "scenes on made-up skeletons", "hand-holding", "setup codes", "setups from pairs", "picking and ready-made parts",
        "Entwine's own pairing", "the mailbox's own limits", "companions", "the real surface and a holding hand", "what a frame leaves and costs", "what's new",
        "around the engine", "intimate mode", "the cum stand-in's files", "the cum stand-ins", "the animations in the mods",
    ];

    private const int Twist = 0, Wrists = 1, Waiting = 2, Rest = 3, Processes = 4;

    public static readonly Suite[] All =
    [
        new("SolverTests", SolverTests.Run, 0, Rest),
        new("RigTests", RigTests.Run, 1, Rest),
        new("SubtreeTests", SubtreeTests.Run, 1, Rest),
        new("OwnSizeTests", OwnSizeTests.Run, 1, Rest),
        new("ShotLookTests", ShotLookTests.Run, 1, Rest),
        new("HandTests", HandTests.Run, 2, Rest),
        new("HandLookTests", HandLookTests.Run, 2, Rest),
        new("HoldSeatedTests", HoldSeatedTests.Run, 2, Rest),
        new("SeatedTakeTests", SeatedTakeTests.Run, 2, Waiting),
        new("WalkElbowTests", WalkElbowTests.Run, 2, Wrists),
        new("ClaspChecks", ClaspChecks.Run, 2, Rest),
        new("NaturalHoldTests", NaturalHoldTests.Run, 2, Rest),
        new("HandSwitchTests", HandSwitchTests.Run, 2, Rest),
        new("EmoteTests", EmoteTests.Run, 2, Rest),
        new("EmoteLetGoTests", EmoteLetGoTests.Run, 2, Rest),
        new("PoseHoldTests", PoseHoldTests.Run, 2, Rest),
        new("TwistTests", TwistTests.Run, 2, Twist),
        new("PairRuleTests", PairRuleTests.Run, 2, Rest),
        new("FingerSteadyTests", FingerSteadyTests.Run, 2, Rest),
        new("FingerShapeTests", FingerShapeTests.Run, 2, Rest),
        new("RingTwistTests", RingTwistTests.Run, 2, Wrists),
        new("KeepClearTests", KeepClearTests.Run, 2, Rest),
        new("StayTests", StayTests.Run, 2, Rest),
        new("TouchTests", TouchTests.Run, 2, Rest),
        new("PinTests", PinTests.Run, 2, Rest),
        new("HugTests", HugTests.Run, 2, Rest),
        new("HugHandOverTests", HugHandOverTests.Run, 2, Rest),
        new("HugFaceTests", HugFaceTests.Run, 2, Rest),
        new("KissTests", KissTests.Run, 1, Rest),
        new("KissPartingTests", KissPartingTests.Run, 1, Rest),
        new("KissPlaceTests", KissPlaceTests.Run, 1, Rest),
        new("TurnedBodyTests", TurnedBodyTests.Run, 1, Rest),
        new("AnimFaceTests", AnimFaceTests.Run, 16, Rest),
        new("AnimsLibraryTests.RunLips", AnimsLibraryTests.RunLips, 16, Rest),
        new("AnimSoundTests", AnimSoundTests.Run, 16, Rest),
        new("AnimEffectTests", AnimEffectTests.Run, 16, Rest),
        new("AnimChoiceTests", AnimChoiceTests.Run, 16, Rest),
        new("LoneTests", LoneTests.Run, 16, Rest),
        new("OwnAnimsTests", OwnAnimsTests.Run, 16, Rest),
        new("PortraitTests", PortraitTests.Run, 16, Rest),
        new("ShutEyesFaceTests", ShutEyesFaceTests.Run, 1, Rest),
        new("HugSkinTests", HugSkinTests.Run, 1, Rest),
        new("HugWayTests", HugWayTests.Run, 2, Rest),
        new("MixTests", MixTests.Run, 4, Rest),
        new("HugSteadyTests", HugSteadyTests.Run, 2, Rest),
        new("HugReturnTests", HugReturnTests.Run, 2, Rest),
        new("OwnerTests", OwnerTests.Run, 2, Rest),
        new("PlacedHandTests", PlacedHandTests.Run, 2, Rest),
        new("PlacedRedrawTests", PlacedRedrawTests.Run, 2, Rest),
        new("ShoulderFoldTests", ShoulderFoldTests.Run, 2, Rest),
        new("FarSideTests", FarSideTests.Run, 2, Rest),
        new("ActTests", ActTests.Run, 2, Wrists),
        new("SlapTests", SlapTests.Run, 2, Wrists),
        new("PenisShownTests", PenisShownTests.Run, 2, Wrists),
        new("FingeringTests", FingeringTests.Run, 2, Wrists),
        new("FingerMouthTests", EnteringTests.RunFingerMouth, 2, Wrists),
        new("SelfActTests", SelfActTests.Run, 2, Rest),
        new("ActWristTests", ActWristTests.Run, 2, Wrists),
        new("StrokeTests", StrokeTests.Run, 2, Wrists),
        new("StrokeFlowTests", StrokeFlowTests.Run, 2, Wrists),
        new("KeepsGoingTests", KeepsGoingTests.Run, 1, Wrists),
        new("StayTriesTests", StayTriesTests.Run, 1, Wrists),
        new("LeanTests", LeanTests.Run, 2, Wrists),
        new("WorldTests", WorldTests.Run, 0, Rest),
        new("WorldHoldTests", WorldHoldTests.Run, 2, Rest),
        new("StanceTests", StanceTests.Run, 2, Rest),
        new("ReachSolveTests", ReachSolveTests.Run, 2, Rest),
        new("ReachBodyTests", ReachBodyTests.Run, 2, Rest),
        new("ThingPickTests", ThingPickTests.Run, 2, Rest),
        new("RealHoldTests", RealBodyTests.RunHolds, 2, Rest),
        new("FootActTests", FootActTests.Run, 2, Wrists),
        new("FeetTests", FeetTests.Run, 2, Wrists),
        new("GiveTests", GiveTests.Run, 2, Wrists),
        new("EnteringTests", EnteringTests.Run, 2, Wrists),
        new("FeelTests", FeelTests.Run, 2, Wrists),
        new("GestureTests", GestureTests.Run, 2, Wrists),
        new("ToyTests", ToyTests.Run, 2, Waiting),
        new("RecordTests", RecordTests.Run, 3, Waiting),
        new("ShareTests", ShareTests.Run, 3, Waiting),
        new("PairTests", PairTests.Run, 4, Waiting),
        new("TreeTests", TreeTests.Run, 5, Waiting),
        new("RoleTests", RoleTests.Run, 5, Waiting),
        new("PairingTests", PairingTests.Run, 6, Waiting),
        new("AutoPairTests", AutoPairTests.Run, 6, Waiting),
        new("StrangerTests", StrangerTests.Run, 6, Waiting),
        new("PairChoiceTests", PairChoiceTests.Run, 1, Waiting),
        new("PairLiveTests", PairLiveTests.Run, 6, Waiting),
        new("WineCryptoTests", WineCryptoTests.Run, 6, Wrists),
        new("RelayTests", RelayTests.Run, 7, Waiting),
        new("OnlineTests", OnlineTests.Run, 7, Waiting),
        new("CompanionTests", CompanionTests.Run, 8, Waiting),
        new("CompanionCommandTests", CompanionCommandTests.Run, 1, Waiting),
        new("SpeedShareTests", SpeedShareTests.Run, 13, Rest),
        new("PairCompanionTests", PairCompanionTests.Run, 8, Waiting),
        new("PairLookTests", PairLookTests.Run, 8, Waiting),
        new("CompanionFeatureTests", CompanionFeatureTests.Run, 8, Waiting),
        new("HandInHandTests", HandInHandTests.Run, 8, Waiting),
        new("GripTests", GripTests.Run, 9, Waiting),
        new("SkinTests", SkinTests.Run, 9, Waiting),
        new("TouchDepthTests", TouchDepthTests.Run, 9, Rest),
        new("RealSkinTests", RealSkinTests.Run, 9, Rest),
        new("BenchChecks", BenchChecks.Run, 10, Wrists),
        new("ChangelogTests", ChangelogTests.Run, 11, Waiting),
        new("MainMenuTests", MainMenuTests.Run, 11, Waiting),
        new("DialogTests", DialogTests.Run, 11, Waiting),
        new("PopTests", PopTests.Run, 11, Rest),
        new("MomentTests", MomentTests.Run, 11, Rest),
        new("TogetherTests", TogetherTests.Run, 11, Waiting),
        new("WiringTests", WiringTests.Run, 11, Waiting),
        new("AroundTests", AroundTests.Run, 12, Waiting),
        new("IntimateModeTests", IntimateModeTests.Run, 13, Wrists),
        new("EnteringTests.RunClimax", EnteringTests.RunClimax, 13, Rest),
        new("EnteringTests.RunTails", EnteringTests.RunTails, 13, Rest),
        new("EnteringTests.RunPick", EnteringTests.RunPick, 13, Rest),
        new("EnteringTests.RunSwap", EnteringTests.RunSwap, 13, Rest),
        new("PickTests", PickTests.Run, 13, Rest),
        new("AnimHoldTests", AnimHoldTests.Run, 13, Rest),
        new("FinishTests", FinishTests.Run, 13, Rest),
        new("CumRuleTests", CumRuleTests.Run, 13, Rest),
        new("EnteringTests.RunOutside", EnteringTests.RunOutside, 13, Rest),
        new("PairLiveTests.RunPick", PairLiveTests.RunPick, 13, Waiting),
        new("PairLiveTests.RunWire", PairLiveTests.RunWire, 13, Rest),
        new("PairLiveTests.RunWorld", PairLiveTests.RunWorld, 13, Rest),
        new("PairLiveTests.RunWatched", PairLiveTests.RunWatched, 13, Rest),
        new("LineUpTests.RunWatched", LineUpTests.RunWatched, 13, Rest),
        new("ToolsTests", ToolsTests.Run, 13, Rest),
        new("EnteringTests.RunMouth", EnteringTests.RunMouth, 13, Rest),
        new("SoundTests", SoundTests.Run, 13, Rest),
        new("SoundPackTests", SoundPackTests.Run, 13, Rest),
        new("VoicePackTests", VoicePackTests.Run, 13, Rest),
        new("CumFloorTests", CumFloorTests.Run, 13, Rest),
        new("CumSimTests", CumSimTests.Run, 13, Rest),
        new("CumHeldTests", CumHeldTests.Run, 13, Rest),
        new("CumMouthTests", CumMouthTests.Run, 13, Rest),
        new("CumThinTests", CumThinTests.Run, 13, Rest),
        new("CumWireTests", CumWireTests.Run, 13, Rest),
        new("CumSquirtTests", CumSquirtTests.Run, 13, Rest),
        new("EnteringTests.RunMouthSteady", EnteringTests.RunMouthSteady, 13, Waiting),
        new("EnteringTests.RunJoin", EnteringTests.RunJoin, 13, Rest),
        new("EnteringTests.RunInside", EnteringTests.RunInside, 13, Rest),
        new("EnteringTests.RunFaces", EnteringTests.RunFaces, 3, Rest),
        new("EnteringTests.RunSway", EnteringTests.RunSway, 3, Rest),
        new("EnteringTests.RunAlong", EnteringTests.RunAlong, 3, Rest),
        new("PaceTests", PaceTests.Run, 13, Waiting),
        new("PaceHoldTests", PaceHoldTests.Run, 13, Waiting),
        new("CueTests", CueTests.Run, 13, Waiting),
        new("ClimaxPlanTests", ClimaxPlanTests.Run, 13, Waiting),

        new("LoopSyncTests", LoopSyncTests.Run, 13, Waiting),
        new("LineUpTests", LineUpTests.Run, 13, Waiting),
        new("CumSkeletonTests", CumSkeletonTests.Run, 14, Rest),
        new("CumModelTests", CumModelTests.Run, 13, Rest),
        new("CumStandInTests", CumStandInTests.Run, 15, Rest),
        new("OrbiterTests", OrbiterTests.Run, 8, Rest),
        new("FriendTests", FriendTests.Run, 8, Rest),
        new("AnimsFindTests", AnimsFindTests.Run, 16, Rest),
        new("AnimsFormatsTests", AnimsFormatsTests.Run, 16, Rest),
        new("AnimsClipTests", AnimsClipTests.Run, 16, Rest),
        new("AnimsLibraryTests", AnimsLibraryTests.Run, 16, Rest),
        new("AnimsMakesTests", AnimsMakesTests.Run, 16, Rest),
        new("AnimsKindTests", AnimsKindTests.Run, 16, Rest),
        new("AnimsPlayTests", AnimsPlayTests.Run, 16, Rest),
        new("AnimsPlayTests.RunStandsOut", AnimsPlayTests.RunStandsOut, 16, Rest),
        new("AnimsServiceTests", AnimsServiceTests.Run, 16, Rest),
        new("AnimsPairTests", AnimsPairTests.Run, 16, Waiting),
        new("AnimsTogetherTests", AnimsTogetherTests.Run, 16, Rest),
        new("PartTests", PartTests.Run, 1, Rest),
        new("SoloTests", SoloTests.Run, 3, Rest),
        new("SoloHandTests", SoloHandTests.Run, 4, Rest),
        new("RealBodyTests", RealBodyTests.Run, 9, Rest),

        // Last of all: it has the whole process write numbers with a point from then on, and the others should run as this computer writes them.
        new("GroupHoldChecks", t => GroupHoldChecks.Run(t, slow: false), 2, Rest),
    ];

    private const string Begins = "\u0001suite ";
    private const string Ends = "\u0001done ";

    /// <summary> Suites that another suite runs as part of itself, and so have no line of their own in <see cref="All"/>. </summary>
    private static readonly string[] RunByAnother = ["CompanionMoreTests", "HoldWristTests", "FacingProbe"];

    /// <summary> Suites that exist but are not in <see cref="All"/>: any class here with a Run that takes the counter of checks. </summary>
    private static List<string> NotListed()
    {
        var listed = new HashSet<System.Reflection.MethodInfo>(All.Select(suite => suite.Run.Method));
        var missing = new List<string>();
        foreach (var type in typeof(Suites).Assembly.GetTypes())
        {
            if (type.Namespace != typeof(Suites).Namespace || Array.IndexOf(RunByAnother, type.Name) >= 0)
                continue;

            var run = type.GetMethod("Run", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static, [typeof(T)]);
            if (run != null && run.ReturnType == typeof(void) && !listed.Contains(run))
                missing.Add(type.Name);
        }

        missing.Sort(StringComparer.Ordinal);
        return missing;
    }

    /// <summary> Says every suite that is not listed, as a failed check each. </summary>
    private static int FailNotListed()
    {
        var missing = NotListed();
        foreach (var name in missing)
            Console.WriteLine($"FAIL  {name} has checks to run but is not in the list of suites (Suites.All), nor among those another suite runs (Suites.RunByAnother): add it, or it never runs");
        return missing.Count;
    }

    public static int Run(string[] args)
    {
        var at = Array.IndexOf(args, "process");
        if (at >= 0 && at + 1 < args.Length && int.TryParse(args[at + 1], out var which))
            return RunSome(which, args.Contains("all"));

        return args.Contains("serial") ? RunSerial(args.Contains("all")) : RunSideBySide(args);
    }

    /// <summary> One after another in this process. </summary>
    private static int RunSerial(bool showPasses)
    {
        var t = new T { ShowPasses = showPasses };
        var counts = new int[Groups.Length];
        foreach (var suite in All)
        {
            var before = t.Passed + t.Failed;
            suite.Run(t);
            counts[suite.Group] += t.Passed + t.Failed - before;
        }

        return Summary(counts, t.Passed, t.Failed + FailNotListed());
    }

    /// <summary> The suites of one process, each between two lines that say where it begins and how it ended. </summary>
    private static int RunSome(int process, bool showPasses)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        var failed = 0;
        foreach (var suite in All)
        {
            if (suite.Process != process)
                continue;

            var t = new T { ShowPasses = showPasses };
            Console.WriteLine(Begins + suite.Name);
            suite.Run(t);
            Console.WriteLine($"{Ends}{suite.Name} {t.Passed} {t.Failed}");
            failed += t.Failed;
        }

        return failed == 0 ? 0 : 1;
    }

    private sealed class Heard
    {
        public readonly List<string> Lines = new();
        public int Passed, Failed;
        public bool Ended;
    }

    /// <summary> Every process at once; then the lines of each suite in the usual order, and the same summary. </summary>
    private static int RunSideBySide(string[] args)
    {
        var program = Environment.ProcessPath;
        if (string.IsNullOrEmpty(program))
            return RunSerial(args.Contains("all"));

        var began = Stopwatch.GetTimestamp();
        var heard = All.ToDictionary(suite => suite.Name, _ => new Heard(), StringComparer.Ordinal);
        var loose = new List<string>[Processes];
        var errors = new string[Processes];
        var codes = new int[Processes];
        var seconds = new double[Processes];
        var running = new Task[Processes];
        for (var i = 0; i < Processes; i++)
        {
            var process = i;
            loose[process] = new List<string>();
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
                foreach (var arg in args)
                    info.ArgumentList.Add(arg);
                info.ArgumentList.Add("process");
                info.ArgumentList.Add(process.ToString());

                using var child = Process.Start(info)!;
                var said = child.StandardError.ReadToEndAsync();
                Heard? current = null;
                while (await child.StandardOutput.ReadLineAsync().ConfigureAwait(false) is { } line)
                {
                    if (line.StartsWith(Begins, StringComparison.Ordinal))
                    {
                        heard.TryGetValue(line[Begins.Length..], out current);
                    }
                    else if (line.StartsWith(Ends, StringComparison.Ordinal))
                    {
                        var parts = line[Ends.Length..].Split(' ');
                        if (parts.Length == 3 && heard.TryGetValue(parts[0], out var done) && int.TryParse(parts[1], out var passed) && int.TryParse(parts[2], out var failed))
                            (done.Passed, done.Failed, done.Ended) = (passed, failed, true);
                        current = null;
                    }
                    else
                    {
                        (current?.Lines ?? loose[process]).Add(line);
                    }
                }

                errors[process] = await said.ConfigureAwait(false);
                await child.WaitForExitAsync().ConfigureAwait(false);
                codes[process] = child.ExitCode;
                seconds[process] = Stopwatch.GetElapsedTime(began).TotalSeconds;
            });
        }

        Task.WaitAll(running);

        var counts = new int[Groups.Length];
        var (allPassed, allFailed) = (0, 0);
        foreach (var suite in All)
        {
            var got = heard[suite.Name];
            foreach (var line in got.Lines)
                Console.WriteLine(line);

            if (!got.Ended)
            {
                Console.WriteLine($"FAIL  {suite.Name}: its process ended before the suite was through (exit code {codes[suite.Process]})");
                got.Failed++;
            }

            counts[suite.Group] += got.Passed + got.Failed;
            allPassed += got.Passed;
            allFailed += got.Failed;
        }

        for (var i = 0; i < Processes; i++)
        {
            foreach (var line in loose[i])
                Console.WriteLine(line);
            if (!string.IsNullOrWhiteSpace(errors[i]))
                Console.Error.WriteLine(errors[i].TrimEnd());
        }

        var result = Summary(counts, allPassed, allFailed + FailNotListed());
        if (args.Contains("times"))
        {
            string[] names = ["the twist scan", "the act wrist scan and what follows it", "what waits on a clock or a server", "the rest"];
            for (var i = 0; i < Processes; i++)
                Console.WriteLine($"process {i} ({names[i]}): {seconds[i]:F1} s");
            Console.WriteLine($"all of it: {Stopwatch.GetElapsedTime(began).TotalSeconds:F1} s");
        }

        return result;
    }

    private static int Summary(int[] counts, int passed, int failed)
    {
        Console.WriteLine();
        Console.WriteLine(string.Join(", ", Groups.Select((group, i) => $"{group}: {counts[i]} checks")));
        Console.WriteLine($"{passed} passed, {failed} failed");
        return failed == 0 ? 0 : 1;
    }
}
