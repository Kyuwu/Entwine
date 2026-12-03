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

var t = new T { ShowPasses = args.Contains("all") };

SolverTests.Run(t);
var solver = t.Passed + t.Failed;
RigTests.Run(t);
var scenes = t.Passed + t.Failed - solver;
HandTests.Run(t);
HandLookTests.Run(t);
EmoteTests.Run(t);
StayTests.Run(t);
TouchTests.Run(t);
HugTests.Run(t);
ToyTests.Run(t);
var hands = t.Passed + t.Failed - solver - scenes;
ShareTests.Run(t);
var codes = t.Passed + t.Failed - solver - scenes - hands;
PairTests.Run(t);
var pairs = t.Passed + t.Failed - solver - scenes - hands - codes;
TreeTests.Run(t);
var parts = t.Passed + t.Failed - solver - scenes - hands - codes - pairs;
PairingTests.Run(t);
var pairing = t.Passed + t.Failed - solver - scenes - hands - codes - pairs - parts;
RelayTests.Run(t);

Console.WriteLine();
Console.WriteLine($"solver maths: {solver} checks, scenes on made-up skeletons: {scenes} checks, hand-holding: {hands} checks, setup codes: {codes} checks, setups from pairs: {pairs} checks, picking and ready-made parts: {parts} checks, Entwine's own pairing: {pairing} checks, the mailbox's own limits: {t.Passed + t.Failed - solver - scenes - hands - codes - pairs - parts - pairing} checks");
Console.WriteLine($"{t.Passed} passed, {t.Failed} failed");
return t.Failed == 0 ? 0 : 1;
