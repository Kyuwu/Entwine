using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using Entwine.Anims;
using Entwine.Deform;

namespace Entwine.Tests;

internal static partial class EnteringTests
{
    /// <summary> "slap-saved SCENE [list=FILE] [each=N] [seed=N] [most=SECONDS] [trace]": slaps on the real skin of two saved bodies, as they stood or in the animations of a list ("touch-list"),
    /// wherever a click by the place slaps and a hand gets there; and a pet at the very same spot, to tell what a slap does worse than that. </summary>
    internal static int SlapOnSaved(string scenePath, string[] args)
    {
        string Arg(string name, string otherwise) => args.FirstOrDefault(a => a.StartsWith(name + "=", StringComparison.Ordinal))?[(name.Length + 1)..] ?? otherwise;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var scene = ReadScene(scenePath);
        if (scene.Bodies.Count < 2)
        {
            Console.WriteLine($"{Path.GetFileName(scenePath)}: one body");
            return 0;
        }

        var me = Math.Max(scene.Bodies.FindIndex(b => b.Local), 0);
        int[] who = [me, me == 0 ? 1 : 0];
        var skins = new BodySurface?[2];
        using (var first = new PlayedStage(scene, who, null, false))
        {
            first.Step(1f / 60f);
            for (var b = 0; b < 2; b++)
                skins[b] = SkinAsInGame(scene, first.Bodies[b], first.World.Members[b]);
        }

        var lines = Arg("list", string.Empty) is { Length: > 0 } list ? File.ReadAllLines(list).Select(l => l.Split('\t')).ToList() : null;
        var (seed, each, most) = (int.Parse(Arg("seed", "1")), int.Parse(Arg("each", "24")), float.Parse(Arg("most", "50"), CultureInfo.InvariantCulture));
        var reader = new ClipReader();
        var all = new List<(SlapTry Slap, SlapTry Pet)>();
        if (Arg("case", string.Empty) is { Length: > 0 } only)
            (seed, each) = (0, 0);
        else
            only = string.Empty;
        for (var n = only.Length > 0 ? int.Parse(only) : 0; (only.Length > 0 ? n == int.Parse(only) : n < each) && clock.Elapsed.TotalSeconds < most; n++)
        {
            var slap = PlaySlap(scene, who, skins, lines, reader, seed * 10000 + n, ActKind.Slap, args.Contains("trace"));
            if (slap == null || slap.Place.Length == 0)
                continue;
            all.Add((slap, PlaySlap(scene, who, skins, lines, reader, seed * 10000 + n, ActKind.Tap, false)!));
        }

        string N(FormattableString text) => FormattableString.Invariant(text);
        foreach (var (slap, pet) in all.Where(one => !one.Slap.Landed && one.Pet.Landed || one.Slap.Broken.Length > 0 && one.Pet.Broken.Length == 0 || one.Slap.Through > one.Pet.Through + 0.03f || one.Slap.Fastest > MathF.Max(2000f, 1.5f * one.Pet.Fastest)))
            Console.WriteLine(N($"  {slap.Seed} {slap.Place}, {slap.Hand}{slap.What}: landed {slap.Landed} / {pet.Landed} {slap.Why}, through {slap.Through * 100f:F1} / {pet.Through * 100f:F1} cm, {slap.Fastest:F0} / {pet.Fastest:F0} deg/s, {slap.Broken} / {pet.Broken}"));
        float Mid(Func<(SlapTry Slap, SlapTry Pet), float> of) => all.Count == 0 ? 0f : all.Select(of).Order().ElementAt(all.Count / 2);
        float Worst(Func<(SlapTry Slap, SlapTry Pet), float> of) => all.Count == 0 ? 0f : all.Max(of);
        foreach (var hard in all.Where(o => o.Slap.Landed).GroupBy(o => (o.Slap.Strength, Chest: o.Slap.Place.Contains("chest", StringComparison.Ordinal))).OrderBy(g => g.Key))
            Console.WriteLine(N($"  {(hard.Key.Chest ? "chest" : "below")} at {hard.Key.Strength:F1}, its softness {hard.First().Slap.Give:F1}: {hard.Count()} swing {string.Join(" ", hard.Select(o => N($"{o.Slap.Soft * 100f:F0}/{o.Slap.Into * 100f:F0}")))} cm (all / into the skin), {hard.Average(o => o.Slap.Wobbles):F1} s"));
        Console.WriteLine(N($"{Path.GetFileName(scenePath)}{(lines != null ? " in animations" : string.Empty)}: {all.Count} spots ({string.Join(", ", all.GroupBy(o => o.Slap.Place).Select(g => $"{g.Count()} {g.Key.ToLowerInvariant()}"))}); landed: slap {all.Count(o => o.Slap.Landed)}, pet {all.Count(o => o.Pet.Landed)}; after {Mid(o => o.Slap.After):F2} s (most {Worst(o => o.Slap.After):F2}); palm off the skin {Mid(o => o.Slap.Gap) * 100f:F1} cm (most {Worst(o => o.Slap.Gap) * 100f:F1}); arm through skin, most: slap {Worst(o => o.Slap.Through) * 100f:F1}, pet {Worst(o => o.Pet.Through) * 100f:F1} cm, slap 3 cm deeper {all.Count(o => o.Slap.Through > o.Pet.Through + 0.03f)}, pet 3 cm deeper {all.Count(o => o.Pet.Through > o.Slap.Through + 0.03f)}; fastest turn: slap {Mid(o => o.Slap.Fastest):F0} (most {Worst(o => o.Slap.Fastest):F0}), pet {Mid(o => o.Pet.Fastest):F0} (most {Worst(o => o.Pet.Fastest):F0}) deg/s; soft part swings, slap {Mid(o => o.Slap.Soft) * 100f:F1} cm (most {Worst(o => o.Slap.Soft) * 100f:F1}, into the body {Worst(o => o.Slap.Into) * 100f:F1}) for {Mid(o => o.Slap.Wobbles):F1} s, pet {Mid(o => o.Pet.Soft) * 100f:F1}; broken arms: slap {all.Count(o => o.Slap.Broken.Length > 0)}, pet {all.Count(o => o.Pet.Broken.Length > 0)}; {clock.Elapsed.TotalSeconds:F0} s"));
        return 0;
    }

    private sealed class SlapTry
    {
        public string Place = string.Empty, Hand = string.Empty, What = string.Empty, Broken = string.Empty, Why = string.Empty;
        public bool Landed;
        public float After, Gap, Through, Fastest, Soft, Into, Wobbles, Strength, Give;
        public Vector3 Faces;
        public int Seed;
    }

    private static SlapTry? PlaySlap(SavedScene scene, int[] who, BodySurface?[] skins, List<string[]>? lines, ClipReader reader, int seed, ActKind kind, bool trace)
    {
        var random = new Random(seed);
        float Between(float low, float high) => low + (high - low) * random.NextSingle();
        var result = new SlapTry { Seed = seed };
        using var stage = new PlayedStage(scene, who, skins, true);
        if (lines != null)
        {
            var line = lines[random.Next(lines.Count)];
            var (adult, turned) = (bool.Parse(line[1]), bool.Parse(line[3]));
            float? opposite = line[2].Length > 0 ? float.Parse(line[2], CultureInfo.InvariantCulture) : null;
            PlayedPart? one, two;
            try
            {
                (one, two) = (OpenPart(reader, line[4], adult), OpenPart(reader, line[5], adult));
            }
            catch (InvalidDataException)
            {
                return null;
            }

            if (one == null || two == null)
                return null;
            ClipBody[] wearers = [stage.BonesOf(0), stage.BonesOf(1)];
            AnimRole Role(PlayedPart part, int b) => new(part.Motion, part.Body, wearers[b], stage.Roots[b].Scale.Y, !adult);
            if (FittedMotion.For(turned ? [Role(one, 1), Role(two, 0)] : [Role(one, 0), Role(two, 1)], opposite, turned ? 1 : 0) is not { } fitted)
                return null;
            stage.Play.Start(turned ? [fitted[1], fitted[0]] : fitted);
            result.What = $", {line[0]}{(turned ? " turned" : string.Empty)}";
        }

        var engine = stage.World.Engine;
        (engine.AllowActs, engine.AllowAdult) = (true, true);
        var (me, them) = (stage.World.Members[0], stage.World.Members[1]);
        foreach (var place in PartTemplates.Spots)
            PartTemplates.SetAllow(them.Setup, place.Id, Allow.Pet, true);
        me.Setup.LeanOver = random.Next(3) != 0;
        var pace = random.Next(3) switch { 0 => 1f / 30f, 1 => 1f / 60f, _ => 1f / 100f };
        for (var t = 0f; t < 1f; t += pace)
            stage.Step(pace);

        var map = new SkinMap();
        engine.BuildSkin(me, them, hold: false, map);
        var spots = Enumerable.Range(0, map.Count).Where(n => Clicks.Slaps(ClickDoes.Auto, map.Nodes[n].Spot.Setup.Template)).OrderBy(_ => random.Next()).ToArray();
        var hands = me.Hands.Where(h => h.Standard && h.Found).OrderBy(_ => random.Next()).ToArray();
        HandState? hand = null;
        ActAsk? ask = null;
        foreach (var node in spots)
        {
            var at = map.Clamp(node, new Vector2(Between(-1f, 1f), Between(-1f, 1f)) * map.Nodes[node].Radius * 0.6f, out _);
            foreach (var one in hands)
            {
                var spot = map.Nodes[node].Spot;
                if (ask != null || map.At(node, at) is not { } skin || !LinkEngine.SkinGets(one, them, spot, skin.At) || LinkEngine.FarSideFor(one, them, spot, skin.At))
                    continue;
                (hand, result.Place, result.Hand) = (one, spot.Setup.Name, one.Setup.Name);
                ask = new ActAsk { Serial = seed + 7, Kind = kind, Target = them, Spot = spot, On = at, Strength = Gesture.SlapOf((TouchFeel)random.Next(3)), Strokes = kind == ActKind.Tap ? 0 : 1 };
            }
        }

        if (ask == null || hand == null)
            return result;

        TouchSkin?[] real = [null, skins[1]?.WholeSkin is { } theirSkin ? new TouchSkin(theirSkin) : null];
        var (stamp, s) = (0, hand.IsRight ? "r" : "l");
        float Deep()
        {
            if (real[1] is not { } theirs || !stage.World.Editors[1].Ready || !theirs.Begin(stage.World.Editors[1], ++stamp))
                return 0f;
            var (elbow, wrist) = (stage.Fakes[0].WorldNow($"j_ude_b_{s}"), stage.Fakes[0].WorldNow($"j_te_{s}"));
            var deep = 0f;
            for (var k = 0; k <= 5; k++)
                deep = MathF.Max(deep, -theirs.Distance(Vector3.Lerp(elbow, wrist, 0.2f * k), out _, TouchSkin.SkipArms));
            return deep;
        }

        var ownDeep = 0f;
        stage.World.AfterStep = () => ownDeep = MathF.Max(ownDeep, Deep());
        for (var t = 0f; t < 0.3f; t += pace)
            stage.Step(pace);

        hand.Asked = ask;
        var time = 0f;
        stage.World.AfterStep = () =>
        {
            result.Through = MathF.Max(result.Through, Deep() - ownDeep);
            foreach (var give in them.Give)
            {
                if (give.Part.Chain || give.Part.ImpactDent <= 0f || stage.World.Editors[1] is not { Ready: true } body)
                    continue;
                var off = Vector3.Transform(give.Off, body.RootRotation) * body.WorldPerModel;
                if (give.Off.Length() * body.WorldPerModel > 0.005f && result.Landed)
                    result.Wobbles = time - result.After;
                (result.Soft, result.Into) = (MathF.Max(result.Soft, give.Off.Length() * body.WorldPerModel), MathF.Max(result.Into, -Vector3.Dot(off, result.Faces)));
            }

            foreach (var landed in engine.Landed)
                (result.Strength, result.Give, result.Faces, result.Landed, result.After, result.Gap) = (landed.Strength, them.Setup.Give, landed.Normal, true, time, MathF.Max(hand.Gap - MathF.Max(hand.LieLift, 0f), 0f));
        };
        var broken = new Dictionary<string, int>();
        string[] bones = [$"j_ude_a_{s}", $"j_ude_b_{s}"];
        var was = new Quaternion?[2];
        var ownWas = new[] { Quaternion.Identity, Quaternion.Identity };
        for (var began = false; time < 4f && (!began || hand.Act != null || them.Give.Count > 0); time += pace)
        {
            stage.Step(pace);
            if (trace && hand.Act is { } goes)
                Console.WriteLine(FormattableString.Invariant($"    {time:F2} {goes.Phase} {goes.Time:F2} hand {Vector3.Distance(hand.ShownGripWorld, hand.ShoulderPlain) / hand.ReachWorld:F2} of its reach, gap {hand.Gap * 100f:F0} cm, lift {hand.LieLift * 100f:F0} cm, landed {goes.Landed} missed {goes.Missed}"));
            began |= hand.Act != null || time > 0.5f;
            var now = NowOf(stage.Fakes[0], stage.Bodies[0]);
            for (var i = 0; i < 2; i++)
            {
                var bone = stage.Bodies[0].At[bones[i]];
                var added = Quaternion.Normalize(now[bone].Rot * Quaternion.Conjugate(stage.Found[0][bone].Rot));
                if (was[i] is { } before)
                {
                    var speed = 2f * MathF.Acos(Math.Min(1f, MathF.Abs(Quaternion.Dot(before, added)))) * 57.29578f / pace;
                    result.Fastest = MathF.Max(result.Fastest, speed);
                    if (trace && speed > 1500f)
                        Console.WriteLine(FormattableString.Invariant($"    FAST {time:F2} (a frame is {pace * 1000f:F0} ms) {bones[i]} {speed:F0} deg/s, {speed * pace:F0} in the frame, {hand.Act?.Phase} {hand.Act?.Time:F2} weight {hand.Weight:F2} from {hand.Act?.FromShare:F2} hand {Vector3.Distance(hand.ShownGripWorld, hand.ShoulderPlain) / hand.ReachWorld:F2} of its reach from the shoulder, gap {hand.Gap * 100f:F0} cm short {hand.Shortfall * 100f:F0} own turn {2f * MathF.Acos(Math.Min(1f, MathF.Abs(Quaternion.Dot(ownWas[i], stage.Found[0][bone].Rot)))) * 57.29578f:F0}"));
                }

                was[i] = added;
                ownWas[i] = stage.Found[0][bone].Rot;
            }

            if (hand.Act is not { Phase: ActPhase.Out or ActPhase.Down or ActPhase.Stroke or ActPhase.Lift, FromShare: <= 0f })
                continue;
            if (ArmLook.Of(stage.Bodies[0], now, hand.IsRight).Broken(ArmLook.Of(stage.Bodies[0], stage.Found[0], hand.IsRight)) is { Length: > 0 } how)
                broken[how] = broken.GetValueOrDefault(how) + 1;
        }

        if (broken.Count > 0)
            result.Broken = broken.MaxBy(b => b.Value).Key;
        if (!result.Landed)
            result.Why = hand.RefusedSerial == ask.Serial ? $"(refused: {hand.Refused})" : $"(ended: {hand.Ended})";
        return result;
    }
}
