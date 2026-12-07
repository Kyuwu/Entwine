using System;
using System.Linq;
using Entwine.Tests;

// Offline checks. Nothing here needs the game. Add "all" to also list the checks that pass.
// "emotes" spells out the worst frames of hands held through an emote instead.
if (args.Contains("emotes"))
{
    EmoteTests.Probe();
    return 0;
}

// "actwrist [word] [fps=N]" plays every pet and hold of the wrist scan (or those with the word in their name) and lists
// the worst wrists, turns from frame to frame, and hands off or into the skin.
// "only NAME" runs one group of checks: fold, acts, feet, stroke, touch, grip, placed, actwrist.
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

// "owners" prints, frame by frame, who has which hand through an evening like the one in the field.
if (args.Contains("owners"))
{
    OwnerTests.Probe();
    return 0;
}

// "skin [kind] file.mdl ..." measures a body that shows these model files and prints what the log would say.
if (args.Contains("skin"))
{
    SkinTests.Probe(args.Where(a => a != "skin").ToArray());
    return 0;
}

// "frame" prints what the user's body holds of the opening and the reactions after a whole frame, still and thrusting.
if (args.Contains("frame"))
{
    EnteringTests.ProbeFrame();
    return 0;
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

var t = new T { ShowPasses = args.Contains("all") };

SolverTests.Run(t);
var solver = t.Passed + t.Failed;
RigTests.Run(t);
var scenes = t.Passed + t.Failed - solver;
HandTests.Run(t);
HandLookTests.Run(t);
HoldSeatedTests.Run(t);
ClaspChecks.Run(t);
NaturalHoldTests.Run(t);
HandSwitchTests.Run(t);
EmoteTests.Run(t);
EmoteLetGoTests.Run(t);
PoseHoldTests.Run(t);
TwistTests.Run(t);
StayTests.Run(t);
TouchTests.Run(t);
PinTests.Run(t);
HugTests.Run(t);
HugHandOverTests.Run(t);
HugFaceTests.Run(t);
HugSteadyTests.Run(t);
HugReturnTests.Run(t);
OwnerTests.Run(t);
PlacedHandTests.Run(t);
PlacedRedrawTests.Run(t);
ShoulderFoldTests.Run(t);
FarSideTests.Run(t);
ActTests.Run(t);
ActWristTests.Run(t);
StrokeTests.Run(t);
FeetTests.Run(t);
GiveTests.Run(t);
EnteringTests.Run(t);
FeelTests.Run(t);
GestureTests.Run(t);
ToyTests.Run(t);
var hands = t.Passed + t.Failed - solver - scenes;
ShareTests.Run(t);
var codes = t.Passed + t.Failed - solver - scenes - hands;
PairTests.Run(t);
var pairs = t.Passed + t.Failed - solver - scenes - hands - codes;
TreeTests.Run(t);
var parts = t.Passed + t.Failed - solver - scenes - hands - codes - pairs;
PairingTests.Run(t);
AutoPairTests.Run(t);
PairLiveTests.Run(t);
var pairing = t.Passed + t.Failed - solver - scenes - hands - codes - pairs - parts;
RelayTests.Run(t);
OnlineTests.Run(t);
var mailbox = t.Passed + t.Failed - solver - scenes - hands - codes - pairs - parts - pairing;
CompanionTests.Run(t);
PairCompanionTests.Run(t);
PairLookTests.Run(t);
CompanionFeatureTests.Run(t);
var companions = t.Passed + t.Failed - solver - scenes - hands - codes - pairs - parts - pairing - mailbox;
GripTests.Run(t);
SkinTests.Run(t);
var skin = t.Passed + t.Failed - solver - scenes - hands - codes - pairs - parts - pairing - mailbox - companions;
ChangelogTests.Run(t);

Console.WriteLine();
Console.WriteLine($"solver maths: {solver} checks, scenes on made-up skeletons: {scenes} checks, hand-holding: {hands} checks, setup codes: {codes} checks, setups from pairs: {pairs} checks, picking and ready-made parts: {parts} checks, Entwine's own pairing: {pairing} checks, the mailbox's own limits: {mailbox} checks, companions: {companions} checks, the real surface and a holding hand: {skin} checks, what's new: {t.Passed + t.Failed - solver - scenes - hands - codes - pairs - parts - pairing - mailbox - companions - skin} checks");
Console.WriteLine($"{t.Passed} passed, {t.Failed} failed");
return t.Failed == 0 ? 0 : 1;
