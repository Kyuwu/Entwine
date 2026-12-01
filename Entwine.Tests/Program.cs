using System;
using Entwine.Tests;

// Offline checks. Nothing here needs the game.
var t = new T();

SolverTests.Run(t);
var solver = t.Passed + t.Failed;
RigTests.Run(t);
var scenes = t.Passed + t.Failed - solver;
HandTests.Run(t);
var hands = t.Passed + t.Failed - solver - scenes;
ShareTests.Run(t);
var codes = t.Passed + t.Failed - solver - scenes - hands;
TreeTests.Run(t);

Console.WriteLine();
Console.WriteLine($"solver maths: {solver} checks, scenes on made-up skeletons: {scenes} checks, hand-holding: {hands} checks, setup codes: {codes} checks, picking and ready-made parts: {t.Passed + t.Failed - solver - scenes - hands - codes} checks");
Console.WriteLine($"{t.Passed} passed, {t.Failed} failed");
return t.Failed == 0 ? 0 : 1;
