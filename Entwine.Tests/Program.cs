using System;
using System.Linq;
using Entwine.Tests;

// Probes of hands in groups: "facing [word] [trace]" / "facing checks [all]" (FacingProbe),
// "circle [word] [trace] [why]" / "circle many N" (CircleTests), "ringtwist [word] [trace] [arm=..] [frames=..] [axes]" (RingTwistTests),
// "ringtwist summary [word]" one line a scene; its checks run with "only armchecks".
// "fuzzseeds" prints FarSideTests' three-walking-about fuzz per seed; "fuzztrace SEED FROM TO" prints its notes and the
// first body's left hand between two frames.
if (args.Contains("fuzzseeds"))
{
    FuzzProbe.Run();
    return 0;
}

if (args.Contains("fuzztrace"))
{
    var atZ = Array.IndexOf(args, "fuzztrace");
    FuzzTrace.Trace(int.Parse(args[atZ + 1]), int.Parse(args[atZ + 2]), int.Parse(args[atZ + 3]));
    return 0;
}

// "groupchecks [all] [slow]" runs the checks of hands in groups and of wrists (GroupHoldChecks).
if (args.Contains("groupchecks"))
{
    if (args.Contains("overlap"))
    {
        var atO = Array.IndexOf(args, "overlap");
        GroupHoldChecks.Overlap(atO + 1 < args.Length ? args[atO + 1] : null);
        return 0;
    }


    var onlyG = new T { ShowPasses = args.Contains("all") };
    GroupHoldChecks.Run(onlyG, args.Contains("slow"));
    Console.WriteLine($"{onlyG.Passed} passed, {onlyG.Failed} failed");
    return onlyG.Failed == 0 ? 0 : 1;
}

// "pairrules" runs only the checks of how hands are paired among three and more (PairRuleTests).
if (args.Contains("pairrules"))
{
    var onlyP = new T { ShowPasses = args.Contains("all") };
    PairRuleTests.Run(onlyP);
    Console.WriteLine($"{onlyP.Passed} passed, {onlyP.Failed} failed");
    return onlyP.Failed == 0 ? 0 : 1;
}

if (args.Contains("facing"))
{
    if (args.Contains("checks"))
    {
        var onlyF = new T { ShowPasses = args.Contains("all") };
        FacingProbe.Run(onlyF);
        Console.WriteLine($"{onlyF.Passed} passed, {onlyF.Failed} failed");
        return onlyF.Failed == 0 ? 0 : 1;
    }

    var atF = Array.IndexOf(args, "facing");
    FacingProbe.Trace = args.Contains("trace");
    var wordF = args.Skip(atF + 1).FirstOrDefault(a => a != "trace");
    FacingProbe.Probe(wordF);
    return 0;
}

if (args.Contains("circle"))
{
    var atC = Array.IndexOf(args, "circle");
    var wordC = atC + 1 < args.Length && args[atC + 1] is not ("trace" or "why") ? args[atC + 1] : null;
    if (wordC == "many")
        CircleTests.Many(atC + 2 < args.Length && int.TryParse(args[atC + 2], out var countC) ? countC : 60, args.Contains("trace"));
    else
        CircleTests.Probe(wordC, args.Contains("trace"), args.Contains("why"));
    return 0;
}

if (args.Contains("ringtwist") && !args.Contains("only"))
{
    if (args.Contains("summary"))
    {
        var atS = Array.IndexOf(args, "summary");
        RingTwistTests.Summary(atS + 1 < args.Length ? args[atS + 1] : null);
        return 0;
    }

    var atR = Array.IndexOf(args, "ringtwist");
    var wordR = atR + 1 < args.Length && !args[atR + 1].Contains('=') && args[atR + 1] != "trace" && args[atR + 1] != "axes" ? args[atR + 1] : null;
    RingTwistTests.Arm = args.FirstOrDefault(a => a.StartsWith("arm=", StringComparison.Ordinal))?[4..];
    if (args.FirstOrDefault(a => a.StartsWith("frames=", StringComparison.Ordinal)) is { } frR)
        (RingTwistTests.From, RingTwistTests.To) = (int.Parse(frR[7..].Split('-')[0]), int.Parse(frR[7..].Split('-')[1]));
    RingTwistTests.Probe(wordR, args.Contains("trace"), args.Contains("axes"));
    return 0;
}

// "fingers [word] [fps=30,60,144] [trace] [each]": how steady held fingers are once a hold has settled (FingerSteadyTests);
// "fingers checks [all]" runs its checks alone.
if (args.Contains("fingers") && !args.Contains("only"))
{
    if (args.Contains("checks"))
    {
        var onlyFi = new T { ShowPasses = args.Contains("all") };
        FingerSteadyTests.Run(onlyFi);
        Console.WriteLine($"{onlyFi.Passed} passed, {onlyFi.Failed} failed");
        return onlyFi.Failed == 0 ? 0 : 1;
    }

    var atFi = Array.IndexOf(args, "fingers");
    var wordFi = atFi + 1 < args.Length && !args[atFi + 1].Contains('=') && args[atFi + 1] is not ("trace" or "each") ? args[atFi + 1] : null;
    var ratesFi = args.FirstOrDefault(a => a.StartsWith("fps=", StringComparison.Ordinal)) is { } fpsFi
        ? fpsFi[4..].Split(',').Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray()
        : new[] { 30f, 60f, 144f };
    FingerSteadyTests.Probe(wordFi, ratesFi, args.Contains("trace"), args.Contains("each"));
    return 0;
}

// "freeshape [word] [fps=30,60,144] [brief] [trace]" prints how a free plug bends against a body, scene by scene
// (EnteringTests.FreeShape.cs); "freeshape checks [all]" runs the free plug's checks alone.
if (args.Contains("freeshape"))
{
    if (args.Contains("checks"))
    {
        var onlyFs = new T { ShowPasses = args.Contains("all") };
        EnteringTests.RunFreeShape(onlyFs);
        Console.WriteLine($"{onlyFs.Passed} passed, {onlyFs.Failed} failed");
        return onlyFs.Failed == 0 ? 0 : 1;
    }

    var atFs = Array.IndexOf(args, "freeshape");
    var wordFs = atFs + 1 < args.Length && !args[atFs + 1].Contains('=') && args[atFs + 1] is not ("trace" or "brief") ? args[atFs + 1] : null;
    EnteringTests.ShapeTrace = args.Contains("trace");
    EnteringTests.ShapeBrief = args.Contains("brief");
    var ratesFs = args.FirstOrDefault(a => a.StartsWith("fps=", StringComparison.Ordinal)) is { } fpsFs
        ? fpsFs[4..].Split(',').Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray()
        : new[] { 30f, 60f, 144f };
    EnteringTests.ProbeFreeShape(wordFs, ratesFs);
    return 0;
}

// Offline checks. Nothing here needs the game. Add "all" to also list the checks that pass.
// "emotes" spells out the worst frames of hands held through an emote instead.
if (args.Contains("emotes"))
{
    EmoteTests.Probe();
    return 0;
}

// "bench [words] [game] [skin] [outer=off] [stages] [bytes] [parts]" prints what the engine costs a frame, scene by scene; "bench poses" holds
// what every scene leaves in the bones against bench-poses.txt; "bench compare=OTHER.exe" runs two builds in turn (see Bench.cs).
if (args.Contains("bench"))
    return Bench.Run(args);

// "touchdepth dump FILE" writes what every bone does in scenes on bodies nobody measured; "touchdepth same FILE" holds this
// build to such a file. "touchprobe" prints the made-up breasts' measures bit for bit (see TouchDepthTests).
if (args.Contains("touchdepth") && Array.IndexOf(args, "touchdepth") + 2 < args.Length && args[Array.IndexOf(args, "touchdepth") + 1] is "dump" or "same")
    return TouchDepthTests.Dump(args);

if (args.Contains("touchprobe"))
{
    TouchDepthProbe.Run();
    return 0;
}

// "actwrist [word] [fps=N]" plays every pet and hold of the wrist scan (or those with the word in their name) and lists
// the worst wrists, turns from frame to frame, and hands off or into the skin.
// "only NAME" runs one group of checks: fold, acts, feet, stroke, touch, grip, placed, actwrist, look, seated,
// seatedtakes, walkelbow, claspchecks, natural, switch, emote, twistchecks, stay, farside, hands, posehold, armchecks, fingers, keepclear,
// bones, cost, mouth, mouthsteady, mouthsteadygame (the steady mouth checks on the game's own face, not in the whole run), join,
// touchdepth, selfacts, sound, penisshown.
if (args.Contains("only"))
{
    var which = args[Array.IndexOf(args, "only") + 1];
    var only = new T { ShowPasses = args.Contains("all") };
    switch (which)
    {
        case "fold": ShoulderFoldTests.Run(only); break;
        case "acts": ActTests.Run(only); break;
        case "feet": FeetTests.Run(only); break;
        case "stroke": StrokeTests.Run(only); break;
        case "touch": TouchTests.Run(only); break;
        case "grip": GripTests.Run(only); break;
        case "placed": PlacedHandTests.Run(only); break;
        case "actwrist": ActWristTests.Run(only); break;
        case "look": HandLookTests.Run(only); break;
        case "seated": HoldSeatedTests.Run(only); break;
        case "seatedtakes": SeatedTakeTests.Run(only); break;
        case "walkelbow": WalkElbowTests.Run(only); break;
        case "claspchecks": ClaspChecks.Run(only); break;
        case "natural": NaturalHoldTests.Run(only); break;
        case "switch": HandSwitchTests.Run(only); break;
        case "emote": EmoteTests.Run(only); EmoteLetGoTests.Run(only); break;
        case "twistchecks": TwistTests.Run(only); break;
        case "stay": StayTests.Run(only); break;
        case "farside": FarSideTests.Run(only); break;
        case "hands": HandTests.Run(only); break;
        case "posehold": PoseHoldTests.Run(only); break;
        case "armchecks": RingTwistTests.Run(only); break;
        case "fingers": FingerSteadyTests.Run(only); break;
        case "keepclear": KeepClearTests.Run(only); break;
        case "touchdepth": TouchDepthTests.Run(only); break;
        case "selfacts": SelfActTests.Run(only); break;
        case "sound": SoundTests.Run(only); break;
        case "penisshown": PenisShownTests.Run(only); break;
        case "bones": SubtreeTests.Run(only); break;
        case "cost": BenchChecks.Run(only); break;
        case "mouth": EnteringTests.RunMouth(only); break;
        case "mouthsteady": EnteringTests.RunMouthSteady(only); break;
        case "mouthsteadygame": EnteringTests.RunMouthSteadyGame(only); break;
        case "join": EnteringTests.RunJoin(only); break;
    }

    Console.WriteLine($"{only.Passed} passed, {only.Failed} failed");
    return only.Failed == 0 ? 0 : 1;
}

if (args.Contains("holdwrist"))
{
    HoldWristTests.Probe();
    return 0;
}

if (args.Contains("acttrace"))
{
    foreach (var a in args)
    {
        if (a.StartsWith("frames=", StringComparison.Ordinal))
            (ActWristDebug.From, ActWristDebug.To) = (int.Parse(a[7..].Split('-')[0]), int.Parse(a[7..].Split('-')[1]));
    }

    ActWristDebug.Trace(args[Array.IndexOf(args, "acttrace") + 1]);
    return 0;
}

if (args.Contains("actpictures"))
{
    var at = Array.IndexOf(args, "actpictures");
    ActWristTests.Draw(args[at + 1], args[at + 2], at + 3 < args.Length ? args[at + 3] : null);
    return 0;
}

if (args.Contains("actwrist"))
{
    var at = Array.IndexOf(args, "actwrist");
    var fps = 60f;
    foreach (var a in args)
    {
        if (a.StartsWith("fps=", StringComparison.Ordinal))
            fps = float.Parse(a[4..], System.Globalization.CultureInfo.InvariantCulture);
    }

    ActWristTests.Probe(at + 1 < args.Length && !args[at + 1].StartsWith("fps=", StringComparison.Ordinal) ? args[at + 1] : null, fps);
    return 0;
}

// "hold" prints how held hands sit between a standing body and a seated one, scene by scene over the first three
// seconds; a folder after it gets the bones of a few frames for drawing. "holdscan" tries the seated body all round
// the standing one ("holdscan standing": a standing one) and lists the worst holds.
if (args.Contains("hold"))
{
    var at = Array.IndexOf(args, "hold");
    HoldSeatedTests.Probe(at + 1 < args.Length ? args[at + 1] : null);
    return 0;
}

// "walkelbow [word] [fps=60,144]": walking hand in hand with a companion, each scene's biggest one-frame elbow move
// beyond the animation and its kicks.
if (args.Length > 0 && args[0] == "walkelbow")
{
    var rates = args.FirstOrDefault(a => a.StartsWith("fps=", StringComparison.Ordinal)) is { } r
        ? r[4..].Split(',').Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray()
        : [60f, 144f];
    WalkElbowTests.Probe(args.Skip(1).FirstOrDefault(a => !a.StartsWith("fps=", StringComparison.Ordinal)), rates);
    return 0;
}

// "seatdrops [fps=30,60,144] [seconds=4]": the seated sweep at each frame rate: holds let go of for an arm up behind
// the shoulder, and scenes that end otherwise at another frame rate.
if (args.Contains("seatdrops"))
{
    var rates = args.FirstOrDefault(a => a.StartsWith("fps=", StringComparison.Ordinal)) is { } r
        ? r[4..].Split(',').Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray()
        : [30f, 60f, 144f];
    var seconds = args.FirstOrDefault(a => a.StartsWith("seconds=", StringComparison.Ordinal)) is { } sec ? float.Parse(sec[8..], System.Globalization.CultureInfo.InvariantCulture) : 4f;
    HoldSeatedTests.DropsProbe(rates, seconds);
    return 0;
}

if (args.Contains("holdscan"))
{
    HoldSeatedTests.Scan(standing: args.Contains("standing"));
    return 0;
}

// "twist" plays every scene of the scan for hands that wind round their forearms and lists the ones that do; a word
// after it picks the scenes with that in their name, and lists those whatever they do. With "trace" as well, the
// rolls of every sixth frame of those scenes, and of every frame between two given as "frames=600-660".
if (args.Contains("twist"))
{
    var at = Array.IndexOf(args, "twist");
    TwistTests.Trace = args.Contains("trace");
    foreach (var a in args)
    {
        if (a.StartsWith("frames=", StringComparison.Ordinal))
        {
            var range = a[7..].Split('-');
            TwistTests.EveryFrom = int.Parse(range[0]);
            TwistTests.EveryTo = int.Parse(range[1]);
        }
    }

    TwistTests.Probe(at + 1 < args.Length && args[at + 1] != "trace" ? args[at + 1] : null);
    return 0;
}

// "pairscan [word] [fps=..] [grab=..] [trace] [elbows]": which pairs of hands two bodies take, where the held hands end
// up, and how often holds come and go (see PairScan).
if (args.Contains("pairscan"))
{
    var at = Array.IndexOf(args, "pairscan");
    var word = at + 1 < args.Length && !args[at + 1].Contains('=') && args[at + 1] != "trace" && args[at + 1] != "elbows" ? args[at + 1] : null;
    static float[] List(string[] all, string key, float[] fallback)
        => all.FirstOrDefault(a => a.StartsWith(key + "=", StringComparison.Ordinal)) is { } found
            ? found[(key.Length + 1)..].Split(',').Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray()
            : fallback;
    PairScan.ElbowTrace = args.Contains("elbows");
    PairScan.Probe(word, List(args, "fps", [60f]), List(args, "grab", [0.2f]), args.Contains("trace"));
    return 0;
}

// "pairmap same|opposite|at walk|still GRAB [hih] [scale=..] [fps=..]": the pairing map round a body (see PairScan.Map).
if (args.Contains("pairmap"))
{
    var at = Array.IndexOf(args, "pairmap");
    var scaleArg = args.FirstOrDefault(a => a.StartsWith("scale=", StringComparison.Ordinal));
    var fpsArg = args.FirstOrDefault(a => a.StartsWith("fps=", StringComparison.Ordinal));
    PairScan.Map(args[at + 1], args[at + 2] == "walk", float.Parse(args[at + 3], System.Globalization.CultureInfo.InvariantCulture), args.Contains("hih"),
        scaleArg != null ? float.Parse(scaleArg[6..], System.Globalization.CultureInfo.InvariantCulture) : 1f,
        fpsArg != null ? float.Parse(fpsArg[4..], System.Globalization.CultureInfo.InvariantCulture) : 60f);
    return 0;
}

// "arms [word] [out=FILE] [trace]" measures the arm itself in every hold (elbow bend and its way, shoulder, wrist
// behind the back, jumps); a word after it picks the scenes; "arms pairs" splits the companion's walks by pair.
if (args.Contains("arms"))
{
    if (args.Contains("pairs"))
    {
        ArmScenes.PairSplit();
        return 0;
    }

    var at = Array.IndexOf(args, "arms");
    var word = at + 1 < args.Length && !args[at + 1].Contains('=') && args[at + 1] != "trace" ? args[at + 1] : null;
    var outFile = args.FirstOrDefault(a => a.StartsWith("out=", StringComparison.Ordinal))?[4..];
    ArmScenes.Probe(word, outFile, args.Contains("trace"));
    return 0;
}

// "mouthsweep [still|in|deep] [fps=N]" prints the mouth face over many scenes (EnteringTests.MouthSteady.cs); "mouthsweep game"
// prints the game's own face round a thin, a usual and a thick plug, lip by lip (EnteringTests.MouthSeal.cs).
if (args.Contains("mouthsweep"))
{
    var at = Array.IndexOf(args, "mouthsweep");
    var word = at + 1 < args.Length && !args[at + 1].Contains('=') ? args[at + 1] : null;
    var fps = args.FirstOrDefault(a => a.StartsWith("fps=", StringComparison.Ordinal)) is { } f ? float.Parse(f[4..], System.Globalization.CultureInfo.InvariantCulture) : 60f;
    if (word == "game")
        EnteringTests.ProbeGameMouth();
    else
        EnteringTests.ProbeMouth(word, fps);
    return 0;
}

// "mouth-pictures FOLDER WORD [game]" draws the face round a plug in the mouth, from the front and the side (see EnteringTests.DrawMouth);
// with "game", the lips of the game's own face from the front (see EnteringTests.DrawGameMouth).
if (args.Contains("mouth-pictures"))
{
    var at = Array.IndexOf(args, "mouth-pictures");
    if (args.Contains("game"))
        EnteringTests.DrawGameMouth(at + 1 < args.Length ? args[at + 1] : "preview", at + 2 < args.Length ? args[at + 2] : "now");
    else
        EnteringTests.DrawMouth(at + 1 < args.Length ? args[at + 1] : "preview", at + 2 < args.Length ? args[at + 2] : "now");
    return 0;
}

// "arms-pictures FOLDER WORD" draws whole arms and bodies in a few holds (see ArmPictures).
if (args.Contains("arms-pictures"))
{
    var at = Array.IndexOf(args, "arms-pictures");
    ArmPictures.Draw(at + 1 < args.Length ? args[at + 1] : "preview", at + 2 < args.Length ? args[at + 2] : "now");
    return 0;
}

// "walks [word] [grab=..] [fps=..] [trace] [frames=FROM-TO] [shots=K,K folder=DIR]": walking hand in hand with a
// companion on every course (see HandInHandWalks), each run measured and held to its checks; the checks not met at the
// end. frames= prints every arm on those frames, shots= draws the first two bodies on those frames into folder=.
if (args.Contains("walks"))
{
    var at = Array.IndexOf(args, "walks");
    var word = at + 1 < args.Length && !args[at + 1].Contains('=') && args[at + 1] != "trace" ? args[at + 1] : null;
    static float[] Rates(string[] all, string key, float[] fallback)
        => all.FirstOrDefault(a => a.StartsWith(key + "=", StringComparison.Ordinal)) is { } found
            ? found[(key.Length + 1)..].Split(',').Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray()
            : fallback;
    if (args.FirstOrDefault(a => a.StartsWith("frames=", StringComparison.Ordinal)) is { } frames)
        HandInHandWalks.Frames = (int.Parse(frames[7..].Split('-')[0], System.Globalization.CultureInfo.InvariantCulture), int.Parse(frames[7..].Split('-')[1], System.Globalization.CultureInfo.InvariantCulture));
    if (args.FirstOrDefault(a => a.StartsWith("shots=", StringComparison.Ordinal)) is { } shots)
        HandInHandWalks.Shots = shots[6..].Split(',').Select(x => int.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
    if (args.FirstOrDefault(a => a.StartsWith("folder=", StringComparison.Ordinal)) is { } folder)
        HandInHandWalks.ShotFolder = folder[7..];
    HandInHandWalks.Probe(word, Rates(args, "fps", [60f]), Rates(args, "grab", [0.2f, 0.4f]), args.Contains("trace"));
    return 0;
}

// "steer [word|word] [fps=..] [grab=..] [trace] [dump=N dumpfrom=A-B]": walking hand in hand while steering as a player
// steers (see SteerWalks), each run measured; dump= prints the user's held hand every N frames between two times.
// "steer checks" runs the ones the suite holds to SteerWalks.Checks and lists every check.
if (args.Contains("steer"))
{
    var at = Array.IndexOf(args, "steer");
    var word = at + 1 < args.Length && !args[at + 1].Contains('=') && args[at + 1] != "trace" ? args[at + 1] : null;
    static float[] Each(string[] all, string key, float[] fallback)
        => all.FirstOrDefault(a => a.StartsWith(key + "=", StringComparison.Ordinal)) is { } found
            ? found[(key.Length + 1)..].Split(',').Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray()
            : fallback;
    if (args.FirstOrDefault(a => a.StartsWith("dump=", StringComparison.Ordinal)) is { } dump)
        SteerWalks.Dump = int.Parse(dump[5..], System.Globalization.CultureInfo.InvariantCulture);
    if (args.FirstOrDefault(a => a.StartsWith("dumpfrom=", StringComparison.Ordinal)) is { } from)
        (SteerWalks.DumpFrom, SteerWalks.DumpTo) = (float.Parse(from[9..].Split('-')[0], System.Globalization.CultureInfo.InvariantCulture), float.Parse(from[9..].Split('-')[1], System.Globalization.CultureInfo.InvariantCulture));
    if (word == "checks")
        SteerWalks.ProbeChecks();
    else
        SteerWalks.Probe(word, Each(args, "fps", [60f]), Each(args, "grab", [0.2f]), args.Contains("trace"));
    return 0;
}

// "handinhand" runs only the checks of walking hand in hand: which pairs hold, how often, and what the arms do.
if (args.Contains("handinhand"))
{
    var only = new T { ShowPasses = args.Contains("all") };
    HandInHandTests.Run(only);
    Console.WriteLine($"{only.Passed} passed, {only.Failed} failed");
    return only.Failed == 0 ? 0 : 1;
}

// "clasp" measures every hold of the twist scan: how far the held wrists bend and how far the hands pass into each
// other, by kind of scene and the worst scenes; a word after it picks the scenes with that in their name.
if (args.Contains("clasp"))
{
    var at = Array.IndexOf(args, "clasp");
    ClaspTests.Trace = args.Contains("trace");
    ClaspTests.Probe(at + 1 < args.Length && args[at + 1] != "trace" ? args[at + 1] : null);
    return 0;
}

// "hands" draws a few typical holds to PNG files: "hands FOLDER WORD" writes FOLDER\hands-NAME-WORD.png; with
// "debug" as well it prints how far each finger joint closes.
if (args.Contains("hands"))
{
    var at = Array.IndexOf(args, "hands");
    ClaspTests.Debug = args.Contains("debug");
    ClaspTests.Draw(at + 1 < args.Length ? args[at + 1] : "preview", at + 2 < args.Length ? args[at + 2] : "now");
    StrokeTests.Draw(at + 1 < args.Length ? args[at + 1] : "preview", at + 2 < args.Length ? args[at + 2] : "now");
    FeetTests.Draw(at + 1 < args.Length ? args[at + 1] : "preview", at + 2 < args.Length ? args[at + 2] : "now");
    return 0;
}

// "stroke" runs only the checks of a hand round a shaft and of the feet.
if (args.Contains("stroke"))
{
    var only = new T { ShowPasses = args.Contains("all") };
    StrokeTests.Run(only);
    FeetTests.Run(only);
    Console.WriteLine($"{only.Passed} passed, {only.Failed} failed");
    return only.Failed == 0 ? 0 : 1;
}

// "pins" prints, frame by frame, how put-on hands and holding hands share a hand; "pinscan" tries a range of
// distances and sways.
if (args.Contains("pins"))
{
    PinTests.Probe();
    return 0;
}

if (args.Contains("pinscan"))
{
    PinTests.Scan();
    return 0;
}

// "faces" prints where the two faces go in a hug, for bodies of the same and of different heights.
if (args.Contains("faces"))
{
    HugFaceTests.Probe();
    var (step, jolt, still, sweep, sweepJolt) = HugFaceTests.Steadiness();
    Console.WriteLine();
    Console.WriteLine($"nose of the large body: coming in at most {step * 1000f:F1} mm a frame (changing by {jolt * 1000f:F2}), in {still * 1000f:F2}, stepping closer {sweep * 1000f:F1} (changing by {sweepJolt * 1000f:F2})");
    return 0;
}

// "owners" prints, frame by frame, who has which hand through a scripted evening (see OwnerTests).
if (args.Contains("owners"))
{
    OwnerTests.Probe();
    return 0;
}

// "skin [kind] [words] file.mdl ..." measures a body that shows these model files and prints what the log would say
// (see SkinTests.Probe for the words).
if (args.Contains("skin"))
{
    SkinTests.Probe(args.Where(a => a != "skin").ToArray());
    return 0;
}

// "pickprobe" prints how a plug goes over to a socket picked in intimate mode's menu; "sockets" runs only the checks
// of picking a socket: on the made-up skeletons, in the menu's state, on the wire, between two screens, and with the
// mouth face.
if (args.Contains("pickprobe"))
{
    EnteringTests.ProbePick();
    return 0;
}

if (args.Contains("sockets"))
{
    var only = new T { ShowPasses = args.Contains("all") };
    EnteringTests.RunPick(only);
    PickTests.Run(only);
    PairLiveTests.RunPick(only);
    EnteringTests.RunJoin(only);
    Console.WriteLine($"{only.Passed} passed, {only.Failed} failed");
    return only.Failed == 0 ? 0 : 1;
}

// "frame" prints what the user's body holds of the opening and the reactions after a whole frame, still and thrusting.
if (args.Contains("frame"))
{
    EnteringTests.ProbeFrame();
    return 0;
}

// "intimate [part]" prints what intimate mode does on the made-up skeletons: the timeline, the pump bone by bone,
// the same at 30, 60 and 144 fps, when it begins and ends, two screens, the bytes, and the game's own fields.
if (args.Contains("intimate"))
{
    EnteringTests.ProbeIntimateMode(args);
    return 0;
}

// "mode" runs only the checks of intimate mode: the menu on the state and when it begins and ends, the climax on
// the bodies, the pace on the animations' speed, the cues of the pulses, and the toys.
// "pace", "cues" and "toys" run one of those areas alone.
if (args.Contains("mode") || args.Contains("pace") || args.Contains("cues") || args.Contains("toys") || args.Contains("plan"))
{
    var only = new T { ShowPasses = args.Contains("all") };
    if (args.Contains("mode"))
    {
        IntimateModeTests.Run(only);
        EnteringTests.RunClimax(only);
        EnteringTests.RunTails(only);
    }

    if (args.Contains("mode") || args.Contains("pace"))
        PaceTests.Run(only);
    if (args.Contains("mode") || args.Contains("cues"))
        CueTests.Run(only);
    if (args.Contains("mode") || args.Contains("plan"))
        ClimaxPlanTests.Run(only);
    if (args.Contains("mode") || args.Contains("toys"))
        ToyTests.Run(only);
    Console.WriteLine($"{only.Passed} passed, {only.Failed} failed");
    return only.Failed == 0 ? 0 : 1;
}

// "wine" runs only the checks of pairing on a computer whose system has no crypto for it, as a Linux player's under Wine.
if (args.Contains("wine"))
{
    var only = new T { ShowPasses = args.Contains("all") };
    WineCryptoTests.Run(only);
    Console.WriteLine($"{only.Passed} passed, {only.Failed} failed");
    return only.Failed == 0 ? 0 : 1;
}

// "sync" runs only the checks of Sync: the loops, the presses, a companion standing in, and two screens.
if (args.Contains("sync"))
{
    var only = new T { ShowPasses = args.Contains("all") };
    LoopSyncTests.Run(only);
    Console.WriteLine($"{only.Passed} passed, {only.Failed} failed");
    return only.Failed == 0 ? 0 : 1;
}

// "wire" runs only the checks of the bytes Sync and Line up add to the live boxes, and who they act on.
if (args.Contains("wire"))
{
    var only = new T { ShowPasses = args.Contains("all") };
    PairLiveTests.RunWire(only);
    ToolsTests.Run(only);
    Console.WriteLine($"{only.Passed} passed, {only.Failed} failed");
    return only.Failed == 0 ? 0 : 1;
}

// "lineup" runs only the checks of Line up: the partner drawn on the user's spot, with and without intimate mode.
if (args.Contains("lineup"))
{
    var only = new T { ShowPasses = args.Contains("all") };
    LineUpTests.Run(only);
    Console.WriteLine($"{only.Passed} passed, {only.Failed} failed");
    return only.Failed == 0 ? 0 : 1;
}

// "entering" runs only the checks of what a body does by itself as something goes in.
if (args.Contains("entering"))
{
    var only = new T { ShowPasses = args.Contains("all") };
    EnteringTests.Run(only);
    Console.WriteLine($"{only.Passed} passed, {only.Failed} failed");
    return only.Failed == 0 ? 0 : 1;
}

// "hugs" tells the story of each hug hand-over case as it runs the checks; "steady" that of each case of hugs
// turning away, the other not drawn, and walking up; "switchprobe" when one hand between two partners changes.
HugHandOverTests.Verbose = args.Contains("hugs");
HugSteadyTests.Verbose = args.Contains("steady");
HandSwitchTests.Verbose = args.Contains("switchprobe");

// Every suite: side by side in a few processes of this same program, their lines printed in the order they always
// had (see Suites). "serial" runs them one after another in this process; "times" adds how long
// each process took.
return Suites.Run(args);
