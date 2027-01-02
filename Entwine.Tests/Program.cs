using System;
using System.Linq;
using Entwine.Tests;

if (args.Contains("anims-find"))
{
    var atAf = Array.IndexOf(args, "anims-find");
    AnimsFind.Run(atAf + 1 < args.Length ? args[atAf + 1] : null);
    return 0;
}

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

if (args.Length > 3 && args[0] == "hear")
    return SoundStage.Run(args[1], args[2], args[3], args.Length > 4 ? float.Parse(args[4], System.Globalization.CultureInfo.InvariantCulture) : 1f, args.Length > 5 && args[5] == "mouth");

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

if (args.Contains("fingershape") && !args.Contains("only"))
{
    var atSh = Array.IndexOf(args, "fingershape");
    var wordSh = atSh + 1 < args.Length && !args[atSh + 1].Contains('=') ? args[atSh + 1] : null;
    var fpsSh = args.FirstOrDefault(a => a.StartsWith("fps=", StringComparison.Ordinal)) is { } rateSh ? float.Parse(rateSh[4..], System.Globalization.CultureInfo.InvariantCulture) : 60f;
    FingerShapeTests.Probe(wordSh, fpsSh);
    return 0;
}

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

if (args.Length == 2 && args[0] == "sounds") return SoundTests.Write(args[1]); // "sounds FOLDER": Entwine's own sounds as WAV files, and listen.wav
if (args.Contains("inside")) return EnteringTests.InsideWord(args); // "inside [every=N] [appear] [bend]": how far outside a body plugs get (EnteringTests.Inside.cs)
if (args.Contains("emotes"))
{
    EmoteTests.Probe();
    return 0;
}

if (args.Contains("bench"))
    return Bench.Run(args);

if (args.Contains("touchdepth") && Array.IndexOf(args, "touchdepth") + 2 < args.Length && args[Array.IndexOf(args, "touchdepth") + 1] is "dump" or "same")
    return TouchDepthTests.Dump(args);

if (args.Contains("touchprobe"))
{
    TouchDepthProbe.Run();
    return 0;
}

if (args is ["carry-saved", ..])
    return EnteringTests.CarrySaved(args[1..]);

if (args is ["friend-saved", ..])
    return EnteringTests.FriendSaved(args[1..]);

if (args is ["friends-saved", ..])
    return EnteringTests.FriendsSaved(args[1..]);

if (args is ["friend-aim", ..])
    return EnteringTests.FriendAims(args[1..]);

if (args is ["friend-fly", ..])
    return EnteringTests.FriendFly(args[1..]);

if (args is ["orbiter-models", var modelsFolder])
    return OrbiterTests.Dump(modelsFolder);

if (args is ["anims-faces", ..])
    return AnimsFaces.Run(args[1..]);

if (args is ["anims-facts", var factsTo])
    return AnimsFacts.Run(factsTo);

if (args is ["anims-choices", var choicesTo, ..])
    return AnimChoiceTests.Probe(choicesTo, args.Length > 2 ? args[2] : null);

if (args is ["anims-library", var libraryTo, ..])
    return AnimsLibrary.Run(libraryTo, args.Length > 2 ? args[2] : "library");

if (args is ["anims-thrust", var thrustTo, ..])
    return EnteringTests.AnimsThrust(thrustTo, args[2..]);
if (args is ["swap-saved", var swapCache, ..])
    return EnteringTests.SwapOnSaved(swapCache, args[2..]);
if (args is ["anims-walk", "saved", var savedTo, ..])
    return EnteringTests.AnimsWalkSaved(savedTo, args[3..]);
if (args is ["anims-walk", "look", var walkPicture])
    return AnimsPlayTests.WalkLook(walkPicture);
if (args is ["anims-walk", "clips"])
    return AnimsPlayTests.WalkClips();
if (args is ["anims-walk", var walkTo, ..])
    return AnimsWalk.Run(walkTo, args[2..]);

if (args is ["anims-solo", var soloTo, ..])
    return AnimsSolo.Run(soloTo, args[2..]);

if (args is ["anims-makes", "facts", var factsOf])
    return AnimsMakes.Facts(factsOf);

if (args is ["anims-makes", "for", var forOf])
    return AnimsMakes.For(forOf);

if (args is ["anims-makes", "send", var sendTo])
    return AnimsMakes.Send(sendTo);

if (args is ["anims-makes", "longs", var longsTo, var longsOf])
    return AnimsMakes.Longs(longsTo, longsOf);

if (args is ["anims-makes", "room", var roomTo, ..])
    return AnimsMakes.Room(roomTo, args.Length > 3 ? args[3] : string.Empty);

if (args is ["anims-makes", var makesTo])
    return AnimsMakes.Run(makesTo);

if (args is ["anims-score", ..])
    return AnimsScore.Run(args.Length > 1 ? args[1] : "now");

if (args is ["anims-clip", "same", ..])
    return AnimsClipSame.Run(args[2..]);

if (args is ["anims-clip", "pairs", ..])
    return AnimsClipPairs.Run(args[2..]);

if (args is ["anims-clip", "motion", ..])
    return AnimsClipMotion.Run(args[2..]);

if (args is ["anims-clip", "look", ..])
    return AnimsClipLook.Run(args[2..]);

if (args is ["anims-clip", "big", ..])
    return AnimsClipBig.Run(args[2..]);

if (args is ["anims-clip", "damage", ..])
    return AnimsClipBig.Damage(args[2..]);

if (args is ["anims-clip", ..])
    return AnimsClipWord.Run(args[1..]);

if (args is ["anims-play", "saved", var savedList, ..])
    return EnteringTests.AnimsSaved(savedList, args[3..]);

if (args is ["anims-play", "missing", var missingOf])
    return AnimsPlay.Missing(missingOf);

if (args is ["anims-play", "one", var oneOf, var oneName])
    return AnimsPlay.One(oneOf, oneName);

if (args is ["anims-play", "physics", var swungList, ..])
    return AnimsPlayTests.SwungClips(swungList, args.Length > 3 ? float.Parse(args[3]) : 45f);

if (args is ["anims-play", "rests"])
    return AnimsPlay.Rests();

if (args is ["anims-play", "builds", var buildsOf, ..])
    return AnimsPlay.Builds(buildsOf, args.Length > 3 ? int.Parse(args[3]) : 40);

if (args is ["anims-play", "wild", var wildOf, ..])
    return EnteringTests.AnimsWild(wildOf, args[3..]);

if (args is ["anims-play", "open", var openOf])
    return AnimsPlay.Open(openOf);

if (args is ["anims-play", "look", var lookOf, var lookTo, ..])
    return EnteringTests.AnimsLook(lookOf, lookTo, args.Length > 4 ? int.Parse(args[4]) : 3);

if (args is ["anims-pullout", var pulledOf, ..])
    return EnteringTests.AnimsPullOut(pulledOf, args[2..]);
if (args is ["anims-look", var gazeOf, ..])
    return EnteringTests.AnimsLook(gazeOf, args[2..]);

if (args is ["anims-keptout", var keptOf, ..])
    return EnteringTests.AnimsKeptOut(keptOf, args[2..]);

if (args is ["anims-play", "out", var outOf, ..])
    return AnimsPlay.Outs(outOf, args.Length > 3 ? int.Parse(args[3]) : 40);

if (args is ["anims-play", "cold"])
    return AnimsPlayTests.Cold();

if (args is ["touch-anims", var touchOf, var touchIn, ..])
    return EnteringTests.TouchInAnims(touchOf, touchIn, args[3..]);

if (args is ["touch-list", var listOf, var listIn, var listTo, ..])
    return EnteringTests.TouchList(listOf, listIn, listTo, args[4..]);

if (args is ["slap-saved", var slapIn, ..])
    return EnteringTests.SlapOnSaved(slapIn, args[2..]);

if (args is ["touch-tries", var triesOf, var triesIn, ..])
    return EnteringTests.TouchTries(triesOf, triesIn, args[3..]);

if (args is ["shots-seen", var shotsOf, ..])
    return ShotLookProbe.Run(shotsOf, args[2..]);

if (args is ["anims-play", "shifts", var shiftsOf])
    return AnimsPlay.Shifts(shiftsOf);

if (args is ["anims-formats", ..])
    return AnimsFormatsWord.Run(args[1..]);

if (args.Contains("only"))
{
    var which = args[Array.IndexOf(args, "only") + 1];
    var only = new T { ShowPasses = args.Contains("all") };
    switch (which)
    {
        case "choices": AnimChoiceTests.Run(only); break;
        case "pops": PopTests.Run(only); MomentTests.Run(only); break;
        case "effects": AnimEffectTests.Run(only); break;
        case "library": AnimsLibraryTests.Run(only); AnimsServiceTests.Run(only); break;
        case "portraits": PortraitTests.Run(only); break;
        case "fold": ShoulderFoldTests.Run(only); break;
        case "acts": ActTests.Run(only); break;
        case "slap": SlapTests.Run(only); break;
        case "feet": FeetTests.Run(only); break;
        case "footacts": FootActTests.Run(only); break;
        case "pairlive": PairLiveTests.Run(only); break;
        case "pairworld": PairLiveTests.RunWorld(only); break;
        case "stroke": StrokeTests.Run(only); break;
        case "rhythm": StrokeFlowTests.Run(only); break;
        case "keeps": KeepsGoingTests.Run(only); break;
        case "lock": StayTriesTests.Run(only); break;
        case "lean": LeanTests.Run(only); break;
        case "world": WorldTests.Run(only); break;
        case "worldhold": WorldHoldTests.Run(only); break;
        case "stance": StanceTests.Run(only); break;
        case "reach": ReachSolveTests.Run(only); ReachBodyTests.Run(only); break;
        case "shuteyes": ShutEyesFaceTests.Run(only); break;
        case "kiss": KissTests.Run(only); break;
        case "hugface": HugFaceTests.Run(only); break;
        case "hugs": HugTests.Run(only); break;
        case "holds": HugWayTests.Run(only); break;
        case "hugmore": HugHandOverTests.Run(only); HugSteadyTests.Run(only); HugReturnTests.Run(only); break;
        case "mix": MixTests.Run(only); break;
        case "hugskin": HugSkinTests.Run(only); break;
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
        case "fingershape": FingerShapeTests.Run(only); break;
        case "keepclear": KeepClearTests.Run(only); break;
        case "touchdepth": TouchDepthTests.Run(only); break;
        case "realskin": RealSkinTests.Run(only); break;
        case "selfacts": SelfActTests.Run(only); break;
        case "sound": SoundTests.Run(only); break;
        case "soundpack": SoundPackTests.Run(only); break;
        case "voicepack": VoicePackTests.Run(only); break;
        case "cumfloor": CumFloorTests.Run(only); break;
        case "cumsim": CumSimTests.Run(only); break;
        case "cummouth": CumMouthTests.Run(only); break;
        case "cumthin": CumThinTests.Run(only); break;
        case "cumwire": CumWireTests.Run(only); break;
        case "cumheld": CumHeldTests.Run(only); break;
        case "squirt": CumSquirtTests.Run(only); break;
        case "cumskeleton": CumSkeletonTests.Run(only); break;
        case "wiring": WiringTests.Run(only); break;
        case "relay": RelayTests.Run(only); break;
        case "penisshown": PenisShownTests.Run(only); break;
        case "fingering": FingeringTests.Run(only); break;
        case "fingermouth": EnteringTests.RunFingerMouth(only); break;
        case "finish": FinishTests.Run(only); break;
        case "outside": EnteringTests.RunOutside(only); break;
        case "physics": AnimsPlayTests.RunSwung(only); break;
        case "standsout": AnimsPlayTests.RunStandsOut(only); AnimsPairTests.RunGoesFrom(only); break;
        case "animstarts": AnimsPairTests.RunByItself(only); break;
        case "companions": CompanionTests.Run(only); break;
        case "paircompanions": PairCompanionTests.Run(only); break;
        case "companioncommands": CompanionCommandTests.Run(only); break;
        case "speeds": SpeedShareTests.Run(only); break;
        case "roles": RoleTests.Run(only); break;
        case "pairing": PairingTests.Run(only); break;
        case "share": ShareTests.Run(only); break;
        case "changelog": ChangelogTests.Run(only); break;
        case "together": TogetherTests.Run(only); break;
        case "faces": EnteringTests.RunFaces(only); break;
        case "sway": EnteringTests.RunSway(only); break;
        case "along": EnteringTests.RunAlong(only); break;
        case "skin": SkinTests.Run(only); break;
        case "bones": SubtreeTests.Run(only); break;
        case "cost": BenchChecks.Run(only); break;
        case "mouth": EnteringTests.RunMouth(only); break;
        case "edge": EnteringTests.RunEdge(only); break;
        case "mouthsteady": EnteringTests.RunMouthSteady(only); break;
        case "mouthsteadygame": EnteringTests.RunMouthSteadyGame(only); break;
        case "join": EnteringTests.RunJoin(only); break;
        case "cummodel": CumModelTests.Run(only); break;
        case "cumstandins": CumStandInTests.Run(only); break;
        case "orbiter": OrbiterTests.Run(only); break;
        case "friend": FriendTests.Run(only); break;
        case "ownsize": OwnSizeTests.Run(only); break;
        default:
            // Any suite by its own name, as "only RigTests".
            if (Suites.All.FirstOrDefault(s => s.Name.Equals(which, StringComparison.OrdinalIgnoreCase)) is not { } named)
            {
                Console.WriteLine($"FAIL  there is no group \"{which}\"");
                return 1;
            }

            named.Run(only);
            break;
    }

    Console.WriteLine($"{only.Passed} passed, {only.Failed} failed");
    return only.Failed == 0 ? 0 : 1;
}

if (args.Contains("holdwrist"))
{
    HoldWristTests.Probe();
    return 0;
}

if (args is ["lips-saved", ..])
{
    EnteringTests.LipsOnSaved(args[1..]);
    return 0;
}

if (args is ["touchshape-saved", ..])
{
    EnteringTests.TouchShapeOnSaved(args[1..]);
    return 0;
}

if (args.Contains("feet-saved"))
{
    var at = Array.IndexOf(args, "feet-saved");
    EnteringTests.FeetOnSavedScene(args[at + 1], at + 2 < args.Length ? args[at + 2] : "preview", at + 3 < args.Length ? args[at + 3] : "now");
    return 0;
}

if (args.Contains("feetdraw"))
{
    var at = Array.IndexOf(args, "feetdraw");
    FootActTests.Draw(at + 1 < args.Length ? args[at + 1] : "preview", at + 2 < args.Length ? args[at + 2] : "now");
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

if (args.Contains("hold"))
{
    var at = Array.IndexOf(args, "hold");
    HoldSeatedTests.Probe(at + 1 < args.Length ? args[at + 1] : null);
    return 0;
}

if (args.Length > 0 && args[0] == "walkelbow")
{
    var rates = args.FirstOrDefault(a => a.StartsWith("fps=", StringComparison.Ordinal)) is { } r
        ? r[4..].Split(',').Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray()
        : [60f, 144f];
    WalkElbowTests.Probe(args.Skip(1).FirstOrDefault(a => !a.StartsWith("fps=", StringComparison.Ordinal)), rates);
    return 0;
}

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

if (args.Contains("mouth-skin"))
{
    var at = Array.IndexOf(args, "mouth-skin");
    EnteringTests.DrawGameMouthSkin(at + 1 < args.Length ? args[at + 1] : "preview", at + 2 < args.Length ? args[at + 2] : "now", at + 3 < args.Length ? args[at + 3] : string.Empty);
    return 0;
}

if (args.Contains("scene-record"))
{
    EnteringTests.RecordMadeUpScene(args[Array.IndexOf(args, "scene-record") + 1]);
    return 0;
}

if (args.Contains("opening-saved"))
{
    EnteringTests.MeasureSavedOpening(args[Array.IndexOf(args, "opening-saved") + 1]);
    return 0;
}

if (args.Contains("kiss-saved"))
{
    var at = Array.IndexOf(args, "kiss-saved");
    EnteringTests.KissOnSavedScene(args[at + 1], args[at + 2], args[at + 3], args);
    return 0;
}

if (args.Contains("things-everywhere") || args.Contains("pointer-everywhere") || args.Contains("reach-map"))
{
    int Whole(string word, int otherwise) => args.FirstOrDefault(a => a.StartsWith(word + "=")) is { } said ? int.Parse(said[(word.Length + 1)..]) : otherwise;
    Action<string[], int, int, int> play = args.Contains("things-everywhere") ? EnteringTests.ThingsEverywhere : args.Contains("reach-map") ? EnteringTests.ReachMap : EnteringTests.PointerEverywhere;
    play(args.Where(System.IO.Directory.Exists).ToArray(), Whole("seed", 1), Whole("each", 20), Whole("case", -1));
    return 0;
}

if (args.Contains("kiss-everywhere"))
{
    int Whole(string word, int otherwise) => args.FirstOrDefault(a => a.StartsWith(word + "=")) is { } said ? int.Parse(said[(word.Length + 1)..]) : otherwise;
    EnteringTests.KissEverywhere(args.Where(System.IO.Directory.Exists).ToArray(), Whole("seed", 1), Whole("each", 12), args.FirstOrDefault(a => a.StartsWith("draw=")) is { } draw ? draw[5..] : null, Whole("case", -1), args.Contains("hugs"));
    return 0;
}

if (args.Contains("scene-after"))
{
    // "scene-after FOLDER... [draw=INTO] [every=12]": what a saved scene has of the plugin's own work in the game.
    var seen = args.FirstOrDefault(a => a.StartsWith("draw=")) is { } wanted ? wanted[5..] : null;
    var each = args.FirstOrDefault(a => a.StartsWith("every=")) is { } step ? int.Parse(step[6..]) : 12;
    foreach (var folder in args.Where(a => System.IO.Directory.Exists(a) && !a.StartsWith("draw=")))
        EnteringTests.SavedBeforeAfter(folder, seen, each);
    return 0;
}

if (args.Contains("shows-saved"))
{
    string? Word(string word) => args.FirstOrDefault(a => a.StartsWith(word + "=")) is { } said ? said[(word.Length + 1)..] : null;
    foreach (var folder in args.Where(System.IO.Directory.Exists))
        EnteringTests.ShowsInScene(folder, !args.Contains("noskin"), !args.Contains("nosize"), Enum.TryParse<Entwine.Deform.SocketPick>(Word("pick"), true, out var picked) ? picked : Entwine.Deform.SocketPick.None,
            float.Parse(Word("seconds") ?? "5", System.Globalization.CultureInfo.InvariantCulture), int.Parse(Word("every") ?? "20"));
    return 0;
}

if (args.Contains("stays-saved"))
{
    // "stays-saved FOLDER... [loads=2] [anus=0] [share=0.5] [seconds=3]": how far the real skin of a belly comes out for what it holds, and how far the opening stays open, on saved scenes.
    float Said(string word, float otherwise) => args.FirstOrDefault(a => a.StartsWith(word + "=")) is { } said ? float.Parse(said[(word.Length + 1)..], System.Globalization.CultureInfo.InvariantCulture) : otherwise;
    foreach (var folder in args.Where(System.IO.Directory.Exists))
        EnteringTests.StaysOnSaved(folder, Said("loads", 2f), Said("anus", 0f), Said("share", -1f), Said("seconds", 3f));
    return 0;
}

if (args.Contains("size-saved"))
{
    OwnSizeTests.OnSaved(args.Where(System.IO.Directory.Exists).ToArray());
    return 0;
}

if (args.Contains("shows-everywhere"))
{
    // "shows-everywhere SCENE.. [thick=1.0,1.35] [angles=0,30,55] [frames=1] [old] [socket=mouth|vagina|anus] [list=3] [moving]": how much of a penis shows through the body it is in.
    string? Word(string word) => args.FirstOrDefault(a => a.StartsWith(word + "=")) is { } said ? said[(word.Length + 1)..] : null;
    float[] Many(string word, float[] otherwise) => Word(word)?.Split(',').Select(v => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray() ?? otherwise;
    EnteringTests.ShowsEverywhere(args.Where(System.IO.Directory.Exists).ToArray(), Many("thick", [1f, 1.35f]), Many("angles", [0f, 30f, 55f]), int.Parse(Word("frames") ?? "1"), args.Contains("old"), Word("socket"), int.Parse(Word("list") ?? "3"), args.Contains("moving"), float.Parse(Word("longer") ?? "1", System.Globalization.CultureInfo.InvariantCulture));
    return 0;
}

if (args.Contains("clip-saved"))
{
    // "clip-saved FOLDER... [seconds=8] [every=6] [pick=vagina|anus] [way=auto|straight|intobody] [left=CM]": how far a penis in an opening goes under the other body's skin
    // before it gets there, in the game and in this replay; the replay with the openings' way in so, or with the body whose penis it is so far to the other's left.
    float Said(string word, float otherwise) => args.FirstOrDefault(a => a.StartsWith(word + "=")) is { } said ? float.Parse(said[(word.Length + 1)..], System.Globalization.CultureInfo.InvariantCulture) : otherwise;
    var pick = args.FirstOrDefault(a => a.StartsWith("pick=")) is { } picked && Enum.TryParse<Entwine.Deform.SocketPick>(picked[5..], true, out var socket) ? socket : Entwine.Deform.SocketPick.None;
    Entwine.Deform.WayIn? way = args.FirstOrDefault(a => a.StartsWith("way=")) is { } wayAsked && Enum.TryParse<Entwine.Deform.WayIn>(wayAsked[4..], true, out var wayIn) ? wayIn : null;
    foreach (var folder in args.Where(System.IO.Directory.Exists))
        EnteringTests.ClipOnSaved(folder, Said("seconds", 8f), (int)Said("every", 6f), pick, way, Said("left", 0f) / 100f);
    return 0;
}

if (args.Contains("strokes-saved"))
{
    // "strokes-saved FOLDER... [fps=60] [seconds=12] [reacts] [lined] [closer=CM] [nothings] [trace] [draw=INTO [from=6] [for=2.4] [every=2]]"
    float Said(string word, float otherwise) => args.FirstOrDefault(a => a.StartsWith(word + "=")) is { } said ? float.Parse(said[(word.Length + 1)..], System.Globalization.CultureInfo.InvariantCulture) : otherwise;
    var into = args.FirstOrDefault(a => a.StartsWith("draw=")) is { } drawn ? drawn[5..] : null;
    foreach (var folder in args.Where(a => System.IO.Directory.Exists(a) && !a.StartsWith("draw=")))
        EnteringTests.StrokesOnSaved(folder, Said("seconds", 12f), Said("fps", 60f), args.Contains("reacts"), Said("closer", 0f) / 100f, args.Contains("lined"), into, Said("from", 6f), Said("for", 2.4f), (int)Said("every", 2f), !args.Contains("nothings"), args.Contains("trace"));
    return 0;
}

if (args.Contains("outside-saved"))
{
    // "outside-saved FOLDER... [seconds=8] [every=4] [aim=face] [draw=INTO]": a saved scene with the penis kept out of the other body, as Outside and Pull out have it;
    // with draw, a picture at every printed frame.
    float Said(string word, float otherwise) => args.FirstOrDefault(a => a.StartsWith(word + "=")) is { } said ? float.Parse(said[(word.Length + 1)..], System.Globalization.CultureInfo.InvariantCulture) : otherwise;
    var aim = args.FirstOrDefault(a => a.StartsWith("aim=")) is { } aimed && Enum.TryParse<Entwine.Deform.FinishAim>(aimed[4..], true, out var parsed) ? parsed : Entwine.Deform.FinishAim.Auto;
    var outsideDraw = args.FirstOrDefault(a => a.StartsWith("draw=")) is { } outsideInto ? outsideInto[5..] : null;
    foreach (var folder in args.Where(a => System.IO.Directory.Exists(a) && !a.StartsWith("draw=")))
        EnteringTests.OutsideOnSaved(folder, Said("seconds", 8f), (int)Said("every", 4f), aim, outsideDraw);
    return 0;
}

if (args.Contains("strokes-past"))
    return EnteringTests.StrokesPast(args);

if (args.Contains("solo-everywhere"))
    return EnteringTests.SoloEverywhere(args);

if (args.Contains("holds-everywhere"))
{
    int Whole(string word, int otherwise) => args.FirstOrDefault(a => a.StartsWith(word + "=")) is { } said ? int.Parse(said[(word.Length + 1)..]) : otherwise;
    EnteringTests.HoldsEverywhere(args.Where(System.IO.Directory.Exists).ToArray(), Whole("seed", 1), Whole("each", 12), Whole("case", -1));
    return 0;
}

if (args.Contains("kiss-guesses"))
{
    EnteringTests.KissGuesses(args.Where(System.IO.Directory.Exists).ToArray(), args.FirstOrDefault(a => a.StartsWith("seed=")) is { } seed ? int.Parse(seed[5..]) : 1, args.FirstOrDefault(a => a.StartsWith("each=")) is { } each ? int.Parse(each[5..]) : 60);
    return 0;
}

if (args.Contains("kiss-grid"))
{
    EnteringTests.KissGrid(args.Where(System.IO.Directory.Exists).ToArray(), args.Contains("deep"));
    return 0;
}

if (args.Contains("kiss-walk"))
{
    EnteringTests.KissWalk(args.Where(System.IO.Directory.Exists).ToArray(), args.FirstOrDefault(a => a.StartsWith("seed=")) is { } seed ? int.Parse(seed[5..]) : 1, args.FirstOrDefault(a => a.StartsWith("each=")) is { } each ? int.Parse(each[5..]) : 40);
    return 0;
}

if (args.Contains("kiss-proof"))
{
    EnteringTests.KissProof(args.Where(System.IO.Directory.Exists).ToArray(), args.FirstOrDefault(a => a.StartsWith("seed=")) is { } seed ? int.Parse(seed[5..]) : 1, args.FirstOrDefault(a => a.StartsWith("each=")) is { } each ? int.Parse(each[5..]) : 60);
    return 0;
}

if (args.Contains("kiss-replay"))
{
    EnteringTests.KissReplay(args[Array.IndexOf(args, "kiss-replay") + 1], show: true, ways: args.Contains("ways") || args.Contains("inputs"), inputs: args.Contains("inputs"), into: args.FirstOrDefault(a => a.StartsWith("draw=")) is { } draw ? draw[5..] : null);
    return 0;
}

if (args.Contains("kiss-look"))
{
    var at = Array.IndexOf(args, "kiss-look");
    EnteringTests.KissLook(args[at + 1], args[at + 2], args[at + 3]);
    return 0;
}

if (args.Contains("things-saved"))
{
    var at = Array.IndexOf(args, "things-saved");
    EnteringTests.ThingsOnSavedScene(args[at + 1], args[at + 2], args);
    return 0;
}

if (args.Contains("scene-look"))
{
    var at = Array.IndexOf(args, "scene-look");
    EnteringTests.DrawSavedScene(args[at + 1], args[at + 2], args.Length > at + 3 ? args[at + 3] : "look", args.Length > at + 4 ? args[at + 4] : string.Empty);
    return 0;
}

if (args.Contains("face-look"))
{
    var at = Array.IndexOf(args, "face-look");
    EnteringTests.DrawFaces(args[at + 1], args[at + 2], args.Length > at + 3 ? args[at + 3] : string.Empty, args.Length > at + 4 ? args[at + 4] : string.Empty,
        args.Length > at + 5 && float.TryParse(args[at + 5], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var strength) ? strength : 1f);
    return 0;
}

if (args.Contains("mouth-look"))
{
    var at = Array.IndexOf(args, "mouth-look");
    EnteringTests.DrawGameMouthLook(at + 1 < args.Length ? args[at + 1] : "preview", at + 2 < args.Length ? args[at + 2] : "now", at + 3 < args.Length ? args[at + 3] : string.Empty);
    return 0;
}

if (args.Contains("mouth-pictures"))
{
    var at = Array.IndexOf(args, "mouth-pictures");
    if (args.Contains("game"))
        EnteringTests.DrawGameMouth(at + 1 < args.Length ? args[at + 1] : "preview", at + 2 < args.Length ? args[at + 2] : "now");
    else
        EnteringTests.DrawMouth(at + 1 < args.Length ? args[at + 1] : "preview", at + 2 < args.Length ? args[at + 2] : "now");
    return 0;
}

if (args.Contains("arms-pictures"))
{
    var at = Array.IndexOf(args, "arms-pictures");
    ArmPictures.Draw(at + 1 < args.Length ? args[at + 1] : "preview", at + 2 < args.Length ? args[at + 2] : "now");
    return 0;
}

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

if (args.Contains("handinhand"))
{
    var only = new T { ShowPasses = args.Contains("all") };
    HandInHandTests.Run(only);
    Console.WriteLine($"{only.Passed} passed, {only.Failed} failed");
    return only.Failed == 0 ? 0 : 1;
}

if (args.Contains("clasp"))
{
    var at = Array.IndexOf(args, "clasp");
    ClaspTests.Trace = args.Contains("trace");
    ClaspTests.Probe(at + 1 < args.Length && args[at + 1] != "trace" ? args[at + 1] : null);
    return 0;
}

if (args.Contains("hands"))
{
    var at = Array.IndexOf(args, "hands");
    ClaspTests.Debug = args.Contains("debug");
    ClaspTests.Draw(at + 1 < args.Length ? args[at + 1] : "preview", at + 2 < args.Length ? args[at + 2] : "now");
    StrokeTests.Draw(at + 1 < args.Length ? args[at + 1] : "preview", at + 2 < args.Length ? args[at + 2] : "now");
    FeetTests.Draw(at + 1 < args.Length ? args[at + 1] : "preview", at + 2 < args.Length ? args[at + 2] : "now");
    return 0;
}

if (args.Contains("stroke"))
{
    var only = new T { ShowPasses = args.Contains("all") };
    StrokeTests.Run(only);
    FeetTests.Run(only);
    Console.WriteLine($"{only.Passed} passed, {only.Failed} failed");
    return only.Failed == 0 ? 0 : 1;
}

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

if (args.Contains("faces"))
{
    HugFaceTests.Probe();
    var (step, jolt, still, sweep, sweepJolt) = HugFaceTests.Steadiness();
    Console.WriteLine();
    Console.WriteLine($"nose of the large body: coming in at most {step * 1000f:F1} mm a frame (changing by {jolt * 1000f:F2}), in {still * 1000f:F2}, stepping closer {sweep * 1000f:F1} (changing by {sweepJolt * 1000f:F2})");
    return 0;
}

if (args.Contains("owners"))
{
    OwnerTests.Probe();
    return 0;
}

if (args.Contains("skin"))
{
    SkinTests.Probe(args.Where(a => a != "skin").ToArray());
    return 0;
}

if (args.Contains("pickprobe"))
{
    EnteringTests.ProbePick();
    return 0;
}

if (args.Contains("sockets"))
{
    var only = new T { ShowPasses = args.Contains("all") };
    EnteringTests.RunPick(only);
    EnteringTests.RunSwap(only);
    PickTests.Run(only);
    PairLiveTests.RunPick(only);
    EnteringTests.RunJoin(only);
    Console.WriteLine($"{only.Passed} passed, {only.Failed} failed");
    return only.Failed == 0 ? 0 : 1;
}

if (args.Contains("frame"))
{
    EnteringTests.ProbeFrame();
    return 0;
}

if (args.Contains("intimate"))
{
    EnteringTests.ProbeIntimateMode(args);
    return 0;
}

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
    {
        PaceTests.Run(only);
        PaceHoldTests.Run(only);
    }

    if (args.Contains("mode") || args.Contains("cues"))
        CueTests.Run(only);
    if (args.Contains("mode") || args.Contains("plan"))
        ClimaxPlanTests.Run(only);
    if (args.Contains("mode") || args.Contains("toys"))
        ToyTests.Run(only);
    Console.WriteLine($"{only.Passed} passed, {only.Failed} failed");
    return only.Failed == 0 ? 0 : 1;
}

if (args.Contains("lips"))
{
    var only = new T { ShowPasses = args.Contains("all") };
    AnimFaceTests.Run(only);
    AnimsLibraryTests.RunLips(only);
    Console.WriteLine($"{only.Passed} passed, {only.Failed} failed");
    return only.Failed == 0 ? 0 : 1;
}

if (args.Contains("wine"))
{
    var only = new T { ShowPasses = args.Contains("all") };
    WineCryptoTests.Run(only);
    Console.WriteLine($"{only.Passed} passed, {only.Failed} failed");
    return only.Failed == 0 ? 0 : 1;
}

if (args.Contains("sync"))
{
    var only = new T { ShowPasses = args.Contains("all") };
    LoopSyncTests.Run(only);
    Console.WriteLine($"{only.Passed} passed, {only.Failed} failed");
    return only.Failed == 0 ? 0 : 1;
}

if (args.Contains("wire"))
{
    var only = new T { ShowPasses = args.Contains("all") };
    PairLiveTests.RunWire(only);
    ToolsTests.Run(only);
    Console.WriteLine($"{only.Passed} passed, {only.Failed} failed");
    return only.Failed == 0 ? 0 : 1;
}

if (args.Contains("lineup"))
{
    var only = new T { ShowPasses = args.Contains("all") };
    LineUpTests.Run(only);
    Console.WriteLine($"{only.Passed} passed, {only.Failed} failed");
    return only.Failed == 0 ? 0 : 1;
}

if (args.Contains("entering"))
{
    var only = new T { ShowPasses = args.Contains("all") };
    EnteringTests.Run(only);
    Console.WriteLine($"{only.Passed} passed, {only.Failed} failed");
    return only.Failed == 0 ? 0 : 1;
}

HugHandOverTests.Verbose = args.Contains("hugs");
HugSteadyTests.Verbose = args.Contains("steady");
HandSwitchTests.Verbose = args.Contains("switchprobe");

return Suites.Run(args);
