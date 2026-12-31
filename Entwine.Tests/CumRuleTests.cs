using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.Json.Nodes;
using Entwine.Cum;
using Entwine.Deform;
using Entwine.Intimate;
using Entwine.Pairing;

namespace Entwine.Tests;

/// <summary> How far a pair's cum may go on the user, and the user's on them (PairCum): who it counts for, what lands, what fills,
/// what goes when it is picked, how a climax ends, and the code. </summary>
internal static class CumRuleTests
{
    private const ulong Her = 0xA11CE, Him = 0xB0B, Third = 0xCA7, Fourth = 0xD06;
    private const float Frame = 1f / 60f;
    private static readonly PairCum[] Levels = [PairCum.Nowhere, PairCum.Body, PairCum.Inside, PairCum.Anywhere];

    public static void Run(T t)
    {
        Who(t);
        Lands(t);
        PastAFace(t);
        TakenBack(t);
        InAMouth(t);
        LeftBehind(t);
        OutOfAThird(t);
        FilledByTwo(t);
        NoAllocations(t);
        Ends(t);
        EachInTheOther(t);
        EndsOut(t);
        HeldByTheRule(t);
        Aims(t);
        InTheMiddle(t);
        TwoScreens(t);
        TheCode(t);
    }

    // ---- who it counts for --------------------------------------------------------------------------------------------------------------------------------

    private static void Who(T t)
    {
        CumWho Of(ulong key, bool local = false, bool companion = false, bool pair = false, PairCum onUser = PairCum.Anywhere, PairCum fromUser = PairCum.Anywhere, bool adult = true, bool small = false, ulong partner = 0)
            => new(key, partner, Vector3.Zero, local, companion, pair, adult, small, onUser, fromUser);

        var (right, both, own, others) = (true, true, true, true);
        foreach (var level in Levels)
        {
            var (me, mine) = (Of(1, local: true, partner: 2), Of(4, companion: true));
            var them = Of(2, pair: true, onUser: level, partner: 1);
            right &= CumConsent.UpTo(me, them) == level && CumConsent.Takes(me, them) == level > PairCum.Nowhere && CumConsent.Fills(me, them) == level >= PairCum.Inside;

            // What the user picked for them says nothing of the user's cum on them, and the other way round.
            var asks = Of(2, pair: true, fromUser: level, partner: 1);
            both &= CumConsent.UpTo(them, me) == PairCum.Anywhere && CumConsent.UpTo(me, asks) == PairCum.Anywhere
                    && CumConsent.UpTo(asks, me) == level && CumConsent.Takes(asks, me) == level > PairCum.Nowhere && CumConsent.Fills(asks, me) == level >= PairCum.Inside
                    && CumConsent.UpTo(asks, mine) == level && CumConsent.Takes(asks, mine) == level > PairCum.Nowhere;

            own &= CumConsent.UpTo(me, me) == PairCum.Anywhere && CumConsent.UpTo(them, them) == PairCum.Anywhere && CumConsent.Takes(them, them) && CumConsent.UpTo(me, mine) == PairCum.Anywhere
                   && CumConsent.UpTo(mine, me) == PairCum.Anywhere && CumConsent.Takes(mine, me) && CumConsent.Fills(mine, me);
            var third = Of(3, pair: true, onUser: PairCum.Nowhere, fromUser: PairCum.Nowhere);
            others &= CumConsent.UpTo(third, them) == PairCum.Anywhere && CumConsent.Takes(third, them) && CumConsent.UpTo(them, third) == PairCum.Anywhere && CumConsent.UpTo(mine, them) == PairCum.Anywhere;
        }

        t.Check("cum rules: on the user it goes as far as they picked for the one who shoots, their partner too", right);
        t.Check("cum rules: on a pair the user's own and their companions' go as far as that pair picked, and neither says anything of the other way", both);
        t.Check("cum rules: nobody's own cum on themselves is kept off, nor what is between the user and their companions", own);
        t.Check("cum rules: between two others, and on the user's companions, it is as it was", others);
        t.Check("cum rules: a body that takes no part, and a pair with adult content off, is never filled, whatever was picked",
            !CumConsent.Fills(Of(1, local: true, small: true), Of(2, pair: true)) && !CumConsent.Fills(Of(1, local: true), Of(2, pair: true, small: true)) && !CumConsent.Fills(Of(2, pair: true, adult: false), Of(1, local: true)));

        // Nobody is with anybody, only near: the same.
        var near = Of(1, local: true);
        t.Check("cum rules: a pair who only stands near lands on the user as ever with anywhere, and not at all with nowhere",
            CumConsent.Takes(near, Of(2, pair: true)) && CumConsent.Takes(near, Of(2, pair: true, onUser: PairCum.Body)) && !CumConsent.Takes(near, Of(2, pair: true, onUser: PairCum.Nowhere)));

        var (user, pair, companion) = (Body("Aria Vale"), Body("Mira Sol"), Body("Nym Tavi"));
        (user.IsLocal, companion.Companion, pair.CumOnUser, pair.CumFromUser) = (true, true, PairCum.Body, PairCum.Inside);
        t.Check("cum rules: the same for the bodies the engine has",
            CumConsent.UpTo(user, pair) == PairCum.Body && CumConsent.UpTo(pair, user) == PairCum.Inside && CumConsent.UpTo(pair, companion) == PairCum.Inside && CumConsent.UpTo(user, user) == PairCum.Anywhere
            && CumConsent.UpTo(user, companion) == PairCum.Anywhere && CumConsent.UpTo(companion, pair) == PairCum.Anywhere);
    }

    private static Member Body(string name) => new(CharacterSetup.CreateDefault(name), name);

    // ---- what lands and fills -----------------------------------------------------------------------------------------------------------------------------

    /// <summary> His pulses at one place of hers from in front, a while apart. </summary>
    private static void ShootAt(CumSimTests.Scene scene, Vector3 at, Vector3 from, uint seed, int pulses = Climax.Pulses, ulong shooter = Him)
    {
        scene.Him.Tip = from;
        scene.Him.TipWay = Vector3.Normalize(at - from);
        for (var k = 0; k < pulses; k++)
        {
            scene.Sim.Shoot(shooter, from, scene.Him.TipWay, Climax.PulseStrengths[k % Climax.Pulses], seed + (uint)k);
            scene.Step(20);
        }
    }

    private static Vector3 Head(CumSimTests.Scene scene) => scene.Her.ToWorld(scene.Her.HeadModel);

    /// <summary> On the skin of her head rather than on her neck or anything else of her: nearer to the head's ball by more than a piece's own size. </summary>
    private static bool OnHead(CumSimTests.Scene scene, Vector3 at)
    {
        var (model, ball, rest) = (scene.Her.ToModel(at), 0f, float.PositiveInfinity);
        foreach (var piece in scene.Her.Pieces)
        {
            var line = piece.To - piece.From;
            var on = line.LengthSquared() < 1e-10f ? piece.From : piece.From + line * Math.Clamp(Vector3.Dot(model - piece.From, line) / line.LengthSquared(), 0f, 1f);
            var far = Vector3.Distance(model, on) - piece.Round;
            if (piece.Bone == "j_kao")
                ball = far;
            else
                rest = MathF.Min(rest, far);
        }

        return ball < rest - 0.004f;
    }

    /// <summary> What of the pieces is on her body, on her head, in her head, and still in the air: with nothing it hangs from, as a drip hangs from his tip and a rope's end off an edge. </summary>
    private static (int Body, int Head, int InHead, int Air) Count(CumSimTests.Scene scene)
    {
        scene.Look();
        var (body, head, within, air) = (0, 0, 0, 0);
        var held = new HashSet<int>();
        for (var k = 0; k < scene.Count; k++)
        {
            if (scene.Views[k] is { Rope: >= 0, Stage: CumPieceStage.Skin or CumPieceStage.Floor or CumPieceStage.Held } down)
                held.Add(down.Rope);
        }

        for (var k = 0; k < scene.Count; k++)
        {
            ref var v = ref scene.Views[k];
            var far = Vector3.Distance(v.At, Head(scene));
            var on = v.Stage == CumPieceStage.Skin && v.Body == Her;
            var onHead = on && OnHead(scene, v.At);
            head += onHead ? 1 : 0;
            body += on && !onHead ? 1 : 0;
            within += v.Stage != CumPieceStage.Waiting && far < 0.088f ? 1 : 0;
            air += v.Stage == CumPieceStage.Flying && (v.Rope < 0 || !held.Contains(v.Rope)) ? 1 : 0;
        }

        return (body, head, within, air);
    }

    private static void Lands(T t)
    {
        foreach (var level in Levels)
        {
            using var scene = CumSimTests.Make();
            scene.World.Rules[(Her, Him)] = level;
            ShootAt(scene, new Vector3(0f, 1.15f, 0.1f), new Vector3(0f, 1.1f, 0.5f), 300);
            ShootAt(scene, Head(scene) + new Vector3(0f, 0f, 0.09f), Head(scene) + new Vector3(0f, 0f, 0.45f), 330);
            scene.Step(20);
            var now = Count(scene);
            var eyes = scene.Sim.TakeEyes().ToArray().Count(eye => eye.Shut > 0f);
            scene.Step(420);
            var late = Count(scene);
            var words = $"{now.Body} on her body, {now.Head} on her face, {eyes} eyes shut; seven seconds later {late.Air} in the air, {late.InHead} in her head";
            if (level == PairCum.Nowhere)
                t.Check($"cum rules, nowhere: it goes past her, none of it on her ({words})", now is { Body: 0, Head: 0 } && late is { Body: 0, Head: 0, Air: 0 } && eyes == 0);
            else
                t.Check($"cum rules, {level}: on her body, {(level < PairCum.Anywhere ? "none on her face" : "and on her face")} ({words})",
                    now.Body > 20 && (level < PairCum.Anywhere ? now.Head == 0 && late.Head == 0 && eyes == 0 : now.Head > 20 && eyes > 0) && late is { Air: 0, InHead: 0 });

            // What fills is the service's to ask for (CumConsent.Fills): the simulation only has to hold to what is on her.
        }

        // With nothing picked it is the very same cum as before.
        using var plain = CumSimTests.Make();
        using var picked = CumSimTests.Make();
        picked.World.Rules[(Her, Him)] = PairCum.Anywhere;
        CumSimTests.Climax(plain, 12);
        CumSimTests.Climax(picked, 12);
        plain.Step(120);
        picked.Step(120);
        plain.Look();
        picked.Look();
        var same = plain.Count == picked.Count && plain.Count > 20;
        for (var k = 0; same && k < plain.Count; k++)
            same = plain.Views[k].At == picked.Views[k].At;
        t.Check($"cum rules: anywhere is what it was, to the last piece ({plain.Count})", same);
    }

    /// <summary> Shot across her chin, her cheek, over her head and up from her chest: ropes touch the face with their front, their middle and their end. </summary>
    private static void PastAFace(T t)
    {
        var (onHead, inside, widest, usual, air, landed, met, frames) = (0, 0, 0f, 0f, 0, 0, 0, 0);
        for (var run = 0; run < 48; run++)
        {
            // Each of them once as ever too: how far apart a rope's points get by themselves.
            var (seed, ruled) = (run / 2, run % 2 == 0);
            using var scene = CumSimTests.Make();
            if (ruled)
                scene.World.Rules[(Her, Him)] = PairCum.Body;
            var head = Head(scene);
            var turn = seed * 0.7f;
            var from = seed % 3 == 0 ? new Vector3(0.45f * MathF.Sin(turn), 1.25f, 0.45f * MathF.Cos(turn)) : head + new Vector3(0.4f * MathF.Sin(turn), -0.12f + 0.012f * seed, 0.4f * MathF.Cos(turn));
            var at = head + new Vector3(0.09f * MathF.Cos(turn * 1.7f), -0.1f + 0.008f * seed, 0.06f);
            scene.Him.Tip = from;
            scene.Him.TipWay = Vector3.Normalize(at - from);
            for (var k = 0; k < Climax.Pulses; k++)
            {
                scene.Sim.Shoot(Him, from, scene.Him.TipWay, Climax.PulseStrengths[k], (uint)(900 + seed * 10 + k));
                for (var f = 0; f < 24; f++, frames++)
                {
                    scene.Step();
                    var now = Count(scene);
                    onHead += ruled ? now.Head : 0;
                    inside += ruled ? now.InHead : 0;
                    var last = new Dictionary<int, (int Point, Vector3 At)>();
                    for (var p = 0; p < scene.Count; p++)
                    {
                        ref var v = ref scene.Views[p];
                        if (v.Rope < 0 || !v.Shot || v.Stage == CumPieceStage.Waiting)
                            continue;
                        if (last.TryGetValue(v.Rope, out var was) && v.Point == was.Point + 1)
                            (widest, usual) = ruled ? (MathF.Max(widest, Vector3.Distance(was.At, v.At)), usual) : (widest, MathF.Max(usual, Vector3.Distance(was.At, v.At)));
                        last[v.Rope] = (v.Point, v.At);
                    }
                }
            }

            if (!ruled)
                continue;

            met += scene.Sim.Counts.Broke;
            scene.Step(420);
            var late = Count(scene);
            onHead += late.Head;
            air += late.Air;
            landed += late.Body;
        }

        t.Check($"cum rules: shot across a face it may not go on from 24 sides, not one piece on it or in the head in {frames} frames ({onHead}, {inside}), nothing left hanging in the air ({air}), and the rest lands on her ({landed})",
            onHead == 0 && inside == 0 && air == 0 && landed > 20);
        t.Check($"cum rules: a rope that lost its middle to a face goes on in two halves ({met} broke), none drawn out further than any rope is ({widest * 100f:F1} cm between two points at most, {usual * 100f:F1} cm without a rule)", met > 0 && widest < usual * 1.1f);
    }

    private static void TakenBack(T t)
    {
        CumSimTests.Scene Made(out int leaked)
        {
            var scene = CumSimTests.Make();
            var third = scene.World.Add(new CumTestBody(Third, new Vector3(0f, 1.2f, 0.5f), new Vector3(0f, 0f, -1f)));
            ShootAt(scene, new Vector3(0f, 1.1f, 0.1f), new Vector3(0f, 1.1f, 0.5f), 40, 3);
            ShootAt(scene, Head(scene) + new Vector3(0f, 0f, 0.09f), Head(scene) + new Vector3(0f, 0f, 0.4f), 50, 3);

            // Her own and somebody else's on her too: neither is the user's to take away with a word about him.
            scene.Sim.Shoot(Third, third.Tip, third.TipWay, 1f, 77);
            scene.Step(60);
            var before = Count(scene).Body;
            scene.Her.Depth = 0.05f;
            (scene.Him.Tip, scene.Her.InBy) = (scene.Her.ToWorld(scene.Her.Opening), Him);
            for (var k = 0; k < 6; k++)
            {
                scene.Sim.Fill(Her, 0, 1f, Him, 90 + k);
                scene.Step(30);
            }

            (scene.Her.Depth, scene.Her.InBy) = (0f, 0);
            scene.Step(90);
            leaked = Count(scene).Body - before;
            return scene;
        }

        int From(CumSimTests.Scene scene, ulong shooter)
        {
            // Counted by taking the shooter's out of a look at the whole.
            var was = scene.Sim.Live;
            scene.Sim.KeepTo(Her, shooter, PairCum.Nowhere);
            scene.Step();
            return was - scene.Sim.Live;
        }

        using (var scene = Made(out var leaked))
        {
            var (was, fill) = (Count(scene), scene.Sim.FillOf(Her, 0));
            scene.World.Rules[(Her, Him)] = PairCum.Inside;
            scene.Sim.KeepTo(Her, Him, PairCum.Inside);
            scene.Step();
            var now = Count(scene);
            var open = scene.Sim.TakeEyes().ToArray() is { Length: > 0 } eyes && eyes.All(eye => eye.Shut <= 0f);
            t.Check($"cum rules, taken back to inside: what is on her face goes at once ({was.Head} to {now.Head}) and her eyes open; her body ({was.Body} to {now.Body}, less the ropes that lay on both) and what fills her ({fill:F2}) stay",
                was.Head > 10 && now.Head == 0 && open && now.Body >= was.Body * 0.85f && fill > 0.1f && MathF.Abs(scene.Sim.FillOf(Her, 0) - fill) < 0.05f && leaked > 0);

            scene.World.Rules[(Her, Him)] = PairCum.Body;
            scene.Sim.KeepTo(Her, Him, PairCum.Body);
            scene.Step();
            var onBody = Count(scene).Body;
            var runs = scene.Sim.Counts.Drips;
            scene.Step(600);
            t.Check($"cum rules, taken back to the body: she is empty at once ({scene.Sim.FillOf(Her, 0):F2}) and drips no more ({scene.Sim.Counts.Drips - runs}); what is on her stays ({now.Body} to {onBody})",
                scene.Sim.FillOf(Her, 0) == 0f && scene.Sim.Counts.Drips == runs && onBody > 0 && onBody >= now.Body - 4);
        }

        using (var scene = Made(out _))
        {
            var gone = scene.Sim.KeepTo(Her, Him, PairCum.Nowhere);
            scene.World.Rules[(Her, Him)] = PairCum.Nowhere;
            scene.Step();
            var left = Count(scene);
            var (theirs, own) = (From(scene, Third), Count(scene));
            t.Check($"cum rules, taken back to nowhere: all of his goes, on her, in her and what ran out of her ({gone} pieces); only what somebody else left stays ({left.Body}, theirs {theirs}, then {own.Body})",
                gone > 20 && scene.Sim.FillOf(Her, 0) == 0f && theirs > 0 && own is { Body: 0, Head: 0 } && scene.Sim.KeepTo(Her, Him, PairCum.Nowhere) == 0);
        }

        using (var scene = CumSimTests.Make())
        {
            CumSimTests.Climax(scene, 5);
            scene.Step(5);
            var flying = Count(scene).Air;
            scene.World.Rules[(Her, Him)] = PairCum.Nowhere;
            scene.Sim.KeepTo(Her, Him, PairCum.Nowhere);
            scene.Step();
            var at = Count(scene);
            scene.Step(400);
            t.Check($"cum rules, taken back in the middle of a climax: nothing on her from that frame on, also of the {flying} in the air", at is { Body: 0, Head: 0 } && Count(scene) is { Body: 0, Head: 0, Air: 0 });
        }

        using (var scene = Made(out _))
        {
            var fill = scene.Sim.FillOf(Her, 0);
            scene.Sim.TakeOut(Him);
            scene.Step();
            t.Check($"cum rules: one who is paused leaves nothing in her either ({fill:F2} to {scene.Sim.FillOf(Her, 0):F2}), nor what ran out of her: only somebody else's is left", fill > 0.1f && scene.Sim.FillOf(Her, 0) == 0f && From(scene, Him) == 0 && From(scene, Third) > 0);
        }

        using (var scene = CumSimTests.Make())
        {
            ShootAt(scene, new Vector3(0f, 1.1f, 0.1f), new Vector3(0f, 1.1f, 0.5f), 40, 3, Her);
            scene.Step(30);
            var was = Count(scene).Body;
            t.Check($"cum rules: nothing takes off what is somebody's own ({was})", scene.Sim.KeepTo(Her, Her, PairCum.Nowhere) == 0 && Count(scene).Body == was);
        }
    }

    private static void InAMouth(T t)
    {
        foreach (var level in new[] { PairCum.Inside, PairCum.Anywhere })
        {
            using var scene = CumMouthTests.Make();
            scene.World.Rules[(Her, Him)] = level;
            scene.Her.InBy = Him;
            CumMouthTests.Fill(scene, 700);
            var fill = scene.Sim.FillOf(Her, CumSim.Mouth);
            scene.Step(660);
            var held = Count(scene);
            scene.Her.MouthDepth = 0f;
            var way = scene.Her.DirectionToWorld(Vector3.UnitZ);
            var strings = 0;
            for (var f = 0; f < 60; f++)
            {
                scene.Him.Tip += way * (0.08f * Frame);
                scene.Step();
                scene.Look();
                for (var k = 0; k < scene.Count; k++)
                    strings += scene.Views[k].Kind == CumKind.Tube && !scene.Views[k].Shot && !scene.Views[k].Drool ? 1 : 0;
            }

            var after = Count(scene);
            scene.Step(900);
            var words = $"filled to {fill:F2}; on her face {held.Head} while in, {after.Head} after; {strings} looks at a string; {scene.Sim.Counts.Swallows} swallowed";
            t.Check(level == PairCum.Inside
                    ? $"cum rules, inside but not on the face: a mouth is filled, but nothing runs out of it onto the face, and no string hangs from the lip; it is swallowed ({words})"
                    : $"cum rules, anywhere: a mouth drools as ever ({words})",
                fill > 0.3f && scene.Sim.Counts.Swallows == 1 && scene.Sim.FillOf(Her, CumSim.Mouth) == 0f && (level == PairCum.Inside ? held.Head == 0 && after.Head == 0 && strings == 0 : held.Head > 0 && strings > 0));
        }

        using var spat = CumMouthTests.Make();
        spat.World.Rules[(Her, Him)] = PairCum.Inside;
        CumMouthTests.Fill(spat, 700);
        spat.Her.MouthDepth = 0f;
        spat.Him.Tip += new Vector3(0f, 0f, 1f);
        spat.Step(2);
        var pushed = spat.Sim.PushOut(Her, CumSim.Mouth);
        var onFace = 0;
        for (var f = 0; f < 240; f++)
        {
            spat.Step();
            onFace += Count(spat).Head;
        }

        t.Check($"cum rules, inside but not on the face: it can be spat, and none of that is on the face either ({onFace})", pushed && spat.Sim.Counts.Spits == 1 && onFace == 0 && spat.Sim.FillOf(Her, CumSim.Mouth) == 0f);

        using var taken = CumMouthTests.Make();
        CumMouthTests.Fill(taken, 700);
        taken.Step(400);
        var drool = Count(taken).Head;
        taken.World.Rules[(Her, Him)] = PairCum.Inside;
        taken.Sim.KeepTo(Her, Him, PairCum.Inside);
        taken.Step();
        var left = Count(taken).Head;
        taken.Step(600);
        t.Check($"cum rules: the drool goes with the word about the face ({drool} to {left}), and none comes after it", drool > 0 && left == 0 && Count(taken).Head == 0 && taken.Sim.FillOf(Her, CumSim.Mouth) > 0.2f);
    }

    /// <summary> What ran out of her is still his: past her face it goes by his word too. </summary>
    private static void LeftBehind(T t)
    {
        foreach (var bare in new[] { true, false })
        {
            using var scene = CumSimTests.Make();
            if (bare)
                scene.World.Rules[(Her, Him)] = PairCum.Inside;

            // An opening over her face, letting out onto it: as lying with her legs over her head.
            scene.Her.Opening = scene.Her.HeadModel + new Vector3(0f, 0.2f, 0.09f);
            scene.Her.OpeningOut = -Vector3.UnitY;
            scene.Her.Depth = 0.05f;
            for (var k = 0; k < 6; k++)
                scene.Sim.Fill(Her, 0, 1f, Him, 5 + k);
            scene.Step(10);
            scene.Her.Depth = 0f;
            scene.Step(10);
            scene.Sim.PushOut(Her, 0);
            scene.Step(200);
            var on = Count(scene).Head;
            t.Check($"cum rules: what runs out of her over her own face {(bare ? "is kept off it" : "lands there")} ({on})", bare ? on == 0 : on > 0);
        }
    }

    /// <summary> Someone right in front of her, with an opening over her chest that lets out onto her. </summary>
    private static (CumSimTests.Scene Scene, CumTestBody Over) MadeUnder()
    {
        var scene = CumSimTests.Make();
        var over = scene.World.Add(new CumTestBody(Third, new Vector3(0f, 0.35f, 0.32f), 180f));
        (over.HasOpening, over.Opening, over.OpeningOut) = (true, new Vector3(0f, 0.822f, 0.104f), Vector3.Normalize(new Vector3(0f, -0.4f, 0.9f)));
        scene.Him.Tip = new Vector3(0f, 1f, 3f);
        return (scene, over);
    }

    /// <summary> Fills that opening for so many pulses each, pulls out and pushes it out over her: how many pieces are on her in the end, and how many drips fell. </summary>
    private static (int On, int Dripped) RunsOver((CumSimTests.Scene Scene, CumTestBody Over) made, params ulong[] givers)
    {
        var (scene, over) = made;
        over.Depth = 0.05f;
        var most = 0;
        foreach (var giver in givers)
        {
            for (var k = 0; k < 3; k++)
                scene.Sim.Fill(Third, 0, 1f, giver, 5 + k);
        }

        void Go(int frames)
        {
            for (var f = 0; f < frames; f += 10)
            {
                scene.Step(10);
                var now = Count(scene);
                most = Math.Max(most, now.Body + now.Head);
            }
        }

        Go(10);
        over.Depth = 0f;
        Go(900);
        scene.Sim.PushOut(Third, 0);
        Go(300);
        return (most, scene.Sim.Counts.Dripped);
    }

    /// <summary> His cum out of somebody else lands on her only as far as his own may: it is his still. </summary>
    private static void OutOfAThird(T t)
    {
        var on = new Dictionary<PairCum, int>();
        foreach (var level in Levels)
        {
            var made = MadeUnder();
            using var scene = made.Scene;
            scene.World.Rules[(Her, Him)] = level;
            (on[level], _) = RunsOver(made, Him, Him);
        }

        t.Check($"cum rules, out of a third: what he left in somebody over her runs out onto her as far as his own may ({string.Join(", ", on.Select(one => $"{one.Key} {one.Value}"))} pieces on her)",
            on[PairCum.Nowhere] == 0 && on[PairCum.Body] > 10 && on[PairCum.Body] == on[PairCum.Inside] && on[PairCum.Anywhere] >= on[PairCum.Body]);

        // Hers out of the same one is hers, and with a no for whoever it runs out of it is none of his: neither changes.
        var own = MadeUnder();
        using var ownScene = own.Scene;
        ownScene.World.Rules[(Her, Him)] = PairCum.Nowhere;
        var hers = RunsOver(own, Her, Her).On;
        var over = MadeUnder();
        using var overScene = over.Scene;
        overScene.World.Rules[(Her, Third)] = PairCum.Nowhere;
        var none = RunsOver(over, Him, Him).On;
        t.Check($"cum rules, out of a third: her own runs back onto her whatever was picked for him ({hers}), and with nowhere for the one it runs out of nothing does ({none})", hers == on[PairCum.Anywhere] && none == 0);

        // Mixed in there with somebody else's it is no less his, whoever came last.
        var (first, last) = (0, 0);
        foreach (var givers in new[] { new[] { Him, Fourth }, new[] { Fourth, Him }, new[] { Him, Fourth, Her } })
        {
            var made = MadeUnder();
            using var scene = made.Scene;
            scene.World.Rules[(Her, Him)] = PairCum.Nowhere;
            (first, last) = (last + first, RunsOver(made, givers).On);
        }

        t.Check($"cum rules, out of a third: nor does it with somebody else's in there too, before his or after it ({first + last})", first + last == 0);
    }

    /// <summary> One opening filled by two: a no for either of them empties it, and takes what ran out of it. </summary>
    private static void FilledByTwo(T t)
    {
        foreach (var givers in new[] { new[] { Him, Third }, new[] { Him, Third, Fourth }, new[] { Third, Him }, new[] { Him, Third, Him, Fourth, Third } })
        {
            using var scene = CumSimTests.Make();
            scene.Her.Depth = 0.05f;
            for (var k = 0; k < givers.Length; k++)
            {
                for (var p = 0; p < (k == 0 ? 3 : 1); p++)
                    scene.Sim.Fill(Her, 0, k == 0 ? 1f : 0.3f, givers[k], 90 + k);
                scene.Step(30);
            }

            scene.Her.Depth = 0f;
            scene.Step(120);
            var (fill, was) = (scene.Sim.FillOf(Her, 0), Count(scene).Body);
            scene.World.Rules[(Her, Him)] = PairCum.Body;
            scene.Sim.KeepTo(Her, Him, PairCum.Body);
            var (left, drips) = (scene.Sim.FillOf(Her, 0), scene.Sim.Counts.Drips);
            scene.Step(900);
            var after = scene.Sim.Counts.Drips - drips;
            scene.World.Rules[(Her, Him)] = PairCum.Nowhere;
            scene.Sim.KeepTo(Her, Him, PairCum.Nowhere);
            scene.Step();
            t.Check($"cum rules, filled by {string.Join(", ", givers.Select(giver => giver == Him ? "him" : giver == Third ? "another" : "a third"))}: taken back to the body for him she is empty at once ({fill:F2} to {left:F2}) and drips no more ({after}); to nowhere, nothing that ran out of her is left on her ({was} to {Count(scene).Body})",
                fill > 0.1f && left == 0f && after == 0 && was > 0 && Count(scene).Body == 0);
        }

        // Emptied in between, it is only of whoever filled it since.
        using (var scene = CumSimTests.Make())
        {
            scene.Her.Depth = 0.05f;
            for (var k = 0; k < 3; k++)
                scene.Sim.Fill(Her, 0, 1f, Him, 90 + k);
            scene.Step(10);
            scene.Her.Depth = 0f;
            scene.Step(10);
            scene.Sim.PushOut(Her, 0);
            scene.Step(150);
            scene.Her.Depth = 0.05f;
            for (var k = 0; k < 3; k++)
                scene.Sim.Fill(Her, 0, 1f, Third, 95 + k);
            scene.Step(10);
            var fill = scene.Sim.FillOf(Her, 0);
            scene.Sim.KeepTo(Her, Him, PairCum.Body);
            t.Check($"cum rules, filled anew: pushed out and filled by another since, a no for him leaves it ({fill:F2} to {scene.Sim.FillOf(Her, 0):F2})", fill > 0.1f && scene.Sim.FillOf(Her, 0) == fill);
        }

        // A mouth: his may be in it, but not on the face; the other's may.
        foreach (var level in new[] { PairCum.Inside, PairCum.Anywhere })
        {
            using var scene = CumMouthTests.Make();
            scene.World.Rules[(Her, Him)] = level;
            CumMouthTests.Fill(scene, 700);
            scene.Sim.Fill(Her, CumSim.Mouth, 0.3f, Third, 720);
            var most = 0;
            for (var f = 0; f < 1300; f++)
            {
                if (f == 300)
                    scene.Her.MouthDepth = 0f;
                scene.Step();
                most = f % 10 == 0 ? Math.Max(most, Count(scene).Head) : most;
            }

            t.Check($"cum rules, a mouth filled by two, {level} for the first: {(level == PairCum.Inside ? "nothing runs out of it onto the face" : "it drools as ever")} ({most} pieces), and it is swallowed ({scene.Sim.Counts.Swallows})",
                (level == PairCum.Inside ? most == 0 : most > 0) && scene.Sim.Counts.Swallows == 1);
        }

        // Drool that another's began and his went on: it goes with a word about him.
        using (var scene = CumMouthTests.Make())
        {
            for (var k = 0; k < 5; k++)
                scene.Sim.Fill(Her, CumSim.Mouth, 1f, Third, 700 + k);
            scene.Step(600);
            var began = Count(scene).Head;
            for (var k = 0; k < 5; k++)
                scene.Sim.Fill(Her, CumSim.Mouth, 1f, Him, 710 + k);
            scene.Step(900);
            var was = Count(scene).Head;
            scene.World.Rules[(Her, Him)] = PairCum.Inside;
            scene.Sim.KeepTo(Her, Him, PairCum.Inside);
            scene.Step(600);
            t.Check($"cum rules, a mouth filled by two: drool of another's that his ran on down goes with a word about his ({began}, {was} to {Count(scene).Head})", began > 0 && was > 0 && Count(scene).Head == 0);
        }
    }

    private static void NoAllocations(T t)
    {
        using var scene = CumSimTests.Make();
        scene.World.Rules[(Her, Him)] = PairCum.Inside;
        void Through(uint seed)
        {
            ShootAt(scene, new Vector3(0f, 1.1f, 0.1f), new Vector3(0f, 1.1f, 0.5f), seed);
            ShootAt(scene, scene.Her.ToWorld(scene.Her.HeadModel), scene.Her.ToWorld(scene.Her.HeadModel) + new Vector3(0.1f, 0f, 0.4f), seed + 20);
            scene.Sim.Fill(Her, 0, 1f, Him, 5);
            scene.Sim.KeepTo(Her, Him, PairCum.Body);
            scene.Step(120);
            scene.Sim.KeepTo(Her, Him, PairCum.Nowhere);
        }

        Through(1);
        var before = GC.GetAllocatedBytesForCurrentThread();
        Through(60);
        var after = GC.GetAllocatedBytesForCurrentThread();
        t.Check($"cum rules: keeping to them allocates nothing ({after - before} bytes)", after == before);
    }

    // ---- how a climax ends --------------------------------------------------------------------------------------------------------------------------------

    private static readonly PickSockets Facing = new("Vagina", "Anus", SocketPick.Vagina, true, true, Side: 1, Finishes: true);

    private static IntimateRun Begun(PairCum onMe = PairCum.Anywhere, PairCum onThem = PairCum.Anywhere, bool gives = true, PickSockets? sockets = null, bool before18 = false, bool paired = true)
        => new IntimateRun { Sockets = sockets ?? Facing, Gives = gives, OnMe = onMe, OnThem = onThem, PartnerBefore18 = before18, Paired = paired }.Begin();

    /// <summary> Whether a climax from here ends pulled out: out by its first pulse, and in all along before. </summary>
    private static bool ComesOut(IntimateRun run)
    {
        run.Press(IntimateButton.Climax);
        run.Until(() => run.State.Now.Phase == IntimatePhase.Climax, 30f);
        return run.State.KeepsOut(run.Micros) && run.View.SocketIn == 2;
    }

    private static void Ends(T t)
    {
        foreach (var level in Levels)
        {
            var out_ = level < PairCum.Inside;
            var (giver, taker) = (Begun(onThem: level), Begun(onMe: level, gives: false));
            giver.Wait(1f);
            taker.Wait(1f);
            var (inside, settled) = (!giver.State.KeepsOut(giver.Micros) && !taker.State.KeepsOut(taker.Micros), (giver.View.FinishSettled, taker.View.FinishSettled));
            t.Check($"finish by the rules, {level}: on the giver's screen by what they picked, on the taken's by the user's own; in until then, and the climax ends {(out_ ? "pulled out" : "inside")}",
                inside && settled == (out_, out_) && ComesOut(giver) == out_ && ComesOut(taker) == out_);

            // The other's rule is about the other's cum: it says nothing here.
            var (wrongWay, wrongToo) = (Begun(onMe: level), Begun(onThem: level, gives: false));
            wrongWay.Wait(1f);
            wrongToo.Wait(1f);
            t.Check($"finish by the rules, {level}: what counts is only the rule of the one it would go into", !wrongWay.View.FinishSettled && !wrongToo.View.FinishSettled && !ComesOut(wrongWay) && !ComesOut(wrongToo));
        }

        var mouth = Begun(onThem: PairCum.Body, sockets: new PickSockets(string.Empty, string.Empty, SocketPick.None, false, false, Elsewhere: true, Mouth: true, Finishes: true));
        var into = Begun(onThem: PairCum.Inside, sockets: new PickSockets(string.Empty, string.Empty, SocketPick.None, false, false, Elsewhere: true, Mouth: true, Finishes: true));
        mouth.Wait(0.5f);
        into.Wait(0.5f);
        t.Check("finish by the rules: the mouth counts as inside", mouth.View.FinishSettled && !into.View.FinishSettled);

        var toy = Begun(onThem: PairCum.Nowhere, sockets: Facing with { Finishes = false });
        toy.Wait(0.5f);
        toy.To(IntimatePhase.Climax);
        t.Check("finish by the rules: a toy or a tail in stays in: nothing comes of it", !toy.View.FinishSettled && !toy.State.Socket.Out && !toy.State.KeepsOut(toy.Micros));

        var both = Begun(onMe: PairCum.Nowhere, onThem: PairCum.Anywhere, sockets: Facing with { GivesBack = true });
        both.State.BothGive = true;
        both.Frame();
        t.Check("finish by the rules: with each in the other the one who allows less counts for both", both.View.FinishSettled && both.View.PullOutHeld == "You picked: not inside you.");
    }

    /// <summary> A body with a penis on one side in front and an opening on the other: face to face with another like it each goes into the other. </summary>
    private static FakeCharacter BothWays(Vector3 at, float yaw, float further)
    {
        var main = new FakePartial().Add("n_root", -1, 0, 0, 0).Add("n_hara", 0, 0, 0.90f, 0).Add("j_kosi", 1, 0, 0.90f, 0).Add("j_sebo_a", 1, 0, 1.00f, 0).Add("j_kubi", 3, 0, 1.30f, 0).Add("j_kao", 4, 0, 1.40f, 0);
        for (var k = 0; k < 6; k++)
            main.Add($"iv_ochinko_{(char)('a' + k)}", k == 0 ? 2 : main.Bones.Count - 1, 0.1f, 0.85f, 0.05f + 0.025f * k + further);
        main.Add("iv_omanko", 2, -0.1f, 0.85f, 0.03f);
        FakeCharacter.AddArms(main);
        return new FakeCharacter(at, yaw, 1f, main, FakeCharacter.Face(main), FakeCharacter.Hair(main));
    }

    /// <summary> The screen of one of two who are each in the other, stepped as the plugin steps it: the real engine, the real state, and what each of the two picked. </summary>
    private sealed class InBoth : IDisposable
    {
        public readonly World World = new() { Reactions = true };
        public readonly IntimateState State = new();
        public readonly Member Own, Other;
        public PairCum OnMe = PairCum.Anywhere, OnThem = PairCum.Anywhere;
        public long Micros = 5_000_000;

        public InBoth(bool first, float further)
        {
            var (one, two) = (World.Add(BothWays(Vector3.Zero, 0f, further), "Aria Vale"), World.Add(BothWays(new Vector3(0f, 0f, 0.12f), 180f, 0f), "Mira Sol"));
            (Own, Other) = first ? (one, two) : (two, one);
            Own.IsLocal = true;
            foreach (var member in World.Members)
                (member.Setup.Adult, member.Setup.Reacts) = (true, false);
            World.BeforeStep = Before;
        }

        public void Dispose() => World.Characters.ForEach(body => body.Dispose());

        /// <summary> What the deformer does before the engine's step (Deformer.StepIntimate). </summary>
        private void Before()
        {
            Micros += 16_667;
            var link = LinkEngine.IntimateLinkOf(Own);
            State.Step(IntimateBridge.See(State, Own, link, _ => true, _ => true, true), link.Gives, Micros, Frame);
            State.Sockets = IntimateBridge.SocketsOf(State, Own);
            State.BothGive = State.Active && LinkEngine.GivesInto(Own, Other) && LinkEngine.GivesInto(Other, Own);
            State.KeepTo(OnMe, OnThem, Micros);
            foreach (var member in World.Members)
                (member.KeepOut, member.KeepOutAim) = IntimateBridge.KeepOutFor(State, member, Own, Micros);
        }

        public (bool Own, bool Other) In => (LinkEngine.GivesInto(Own, Other), LinkEngine.GivesInto(Other, Own));
    }

    /// <summary> Both of their screens, which tell each other twice a second by the real record. "Further": Aria is the deeper one with more than nothing, Mira with less. </summary>
    private sealed class BothScreens(float further) : IDisposable
    {
        public readonly InBoth Aria = new(true, further), Mira = new(false, further);
        private int frames;

        /// <summary> For how many of the frames looked at each was in the other, on both screens together; and how often a rule, or the word for it, came or went. </summary>
        public int AriaIn, MiraIn, Turns, Words, Looked;
        private readonly (bool Ruled, bool Word)[] had = new (bool, bool)[2];

        public void Dispose()
        {
            Aria.Dispose();
            Mira.Dispose();
        }

        /// <summary> How far Mira's may go on Aria, as Aria picked, and Aria's on Mira. </summary>
        public void Picked(PairCum ofMira, PairCum ofAria)
        {
            (Aria.OnMe, Aria.OnThem) = (ofMira, ofAria);
            (Mira.OnMe, Mira.OnThem) = (ofAria, ofMira);
        }

        public void Go(float most, Func<bool>? until = null, Action? each = null)
        {
            for (var f = 0; f < most * 60f && until?.Invoke() != true; f++)
            {
                Aria.World.Frame();
                Mira.World.Frame();
                if (++frames % 30 == 0)
                {
                    Tell(Aria, Mira, false);
                    Tell(Mira, Aria, true);
                }

                each?.Invoke();
            }
        }

        private static void Tell(InBoth from, InBoth to, bool wins)
        {
            var bytes = new byte[IntimateWire.Bytes];
            IntimateWire.Write(bytes, from.State.Says, from.State.Share(from.Micros) with { KnowsSync = true, KnowsLineUp = true, KnowsFinish = true }, default);
            if (IntimateWire.TryRead(bytes, out var says, out var flow, out _))
                to.State.Hear(says, flow, to.Micros, wins, to.Micros);
        }

        public bool Now(IntimatePhase phase) => Aria.State.Now.Phase == phase && Mira.State.Now.Phase == phase;

        /// <summary> Going on for a while, each in the other on both; then to the moment something comes out, or to the first pulse where nothing does. </summary>
        public bool ToTheEnd()
        {
            Go(5f, () => Aria.State.Active && Mira.State.Active);
            Go(2f);
            var each = Aria is { In: (true, true), State.BothGive: true } && Mira is { In: (true, true), State.BothGive: true } && Aria.State.Gives == further > 0f && Mira.State.Gives == further < 0f;
            Aria.State.Press(IntimateButton.Climax, Aria.Micros);
            Go(40f, () => Aria.State.PulledOut(Aria.Micros) || Now(IntimatePhase.Climax));
            Watch(true);
            return each;
        }

        public void Watch() => Watch(false);

        private void Watch(bool first)
        {
            foreach (var (k, one) in new[] { (0, Aria), (1, Mira) })
            {
                var now = (one.State.Socket.Ruled, one.State.Share(one.Micros).PullOut);
                (Turns, Words) = (Turns + (!first && now.Ruled != had[k].Ruled ? 1 : 0), Words + (!first && now.PullOut != had[k].Word ? 1 : 0));
                had[k] = now;
            }
        }

        /// <summary> Looks at who is in for this frame. </summary>
        public void Look()
        {
            var (here, there) = (Aria.In, Mira.In);
            (AriaIn, MiraIn, Looked) = (AriaIn + (here.Own ? 1 : 0) + (there.Other ? 1 : 0), MiraIn + (here.Other ? 1 : 0) + (there.Own ? 1 : 0), Looked + 2);
        }

        /// <summary> All pulses of the climax and a second of the rest. </summary>
        public void Climax()
        {
            Go(3f, () => Now(IntimatePhase.Climax), Watch);
            Go(20f, () => Now(IntimatePhase.After), () =>
            {
                Watch();
                Look();
            });
            Go(1f, null, Watch);
        }

        public bool OnlyIn(bool aria, bool mira) => Looked > 200 && AriaIn == (aria ? Looked : 0) && MiraIn == (mira ? Looked : 0);
    }

    /// <summary> Each has a penis in the other, and they picked different things: whoever may not be inside comes out, whichever of the two is deeper, and stays out until it is over. </summary>
    private static void EachInTheOther(T t)
    {
        foreach (var further in new[] { 0.02f, -0.02f })
        {
            var deeper = further > 0f ? "Aria" : "Mira";
            foreach (var (ofMira, ofAria) in new[] { (PairCum.Body, PairCum.Anywhere), (PairCum.Anywhere, PairCum.Body), (PairCum.Body, PairCum.Nowhere), (PairCum.Inside, PairCum.Anywhere) })
            {
                using var two = new BothScreens(further);
                two.Picked(ofMira, ofAria);
                var each = two.ToTheEnd();
                two.Climax();
                var (aria, mira) = (ofAria >= PairCum.Inside, ofMira >= PairCum.Inside);
                t.Check($"finish by the rules, each in the other, {deeper} deeper, Mira's on Aria {ofMira}, Aria's on Mira {ofAria}: Aria {(aria ? "stays in" : "comes out")} and Mira {(mira ? "stays in" : "comes out")}, "
                        + $"on both screens (in for {two.AriaIn} and {two.MiraIn} of {two.Looked} frames), once and for all (the rule turned {two.Turns} times, the word to the other {two.Words} times)",
                    each && two.OnlyIn(aria, mira) && two is { Turns: 0, Words: 0 } && two.Aria.State.Share(two.Aria.Micros).PullOut == !mira && two.Mira.State.Share(two.Mira.Micros).PullOut == !aria);
            }

            // Allowed again in the middle of it: out for the rest of that climax. Picked in the middle of it: out at once.
            using var again = new BothScreens(further);
            again.Picked(PairCum.Body, PairCum.Anywhere);
            again.ToTheEnd();
            again.Go(3f, () => again.Now(IntimatePhase.Climax));
            again.Picked(PairCum.Anywhere, PairCum.Anywhere);
            again.Climax();
            using var late = new BothScreens(further);
            late.ToTheEnd();
            late.Go(3f, () => late.Now(IntimatePhase.Climax));
            late.Go(0.5f, null, late.Look);
            var before = late is { AriaIn: 60, MiraIn: 60, Looked: 60 };
            late.Picked(PairCum.Body, PairCum.Anywhere);
            late.Go(0.6f);
            (late.AriaIn, late.MiraIn, late.Looked) = (0, 0, 0);
            late.Climax();
            t.Check($"finish by the rules, each in the other, {deeper} deeper: allowed again in the middle of it, Mira stays out for the rest (in for {again.AriaIn} and {again.MiraIn} of {again.Looked} frames); "
                    + $"taken back in the middle of it she is out from then on, and Aria is not ({late.AriaIn} and {late.MiraIn} of {late.Looked})", again.OnlyIn(true, false) && before && late.OnlyIn(true, false));

            // A pull-out Aria picked as well is hers besides: on her screen both are out, neither going back in.
            using var picks = new BothScreens(further);
            picks.Picked(PairCum.Body, PairCum.Anywhere);
            picks.Go(5f, () => picks.Aria.State.Active && picks.Mira.State.Active);
            picks.Go(1f);
            picks.Aria.State.PickFinish(true, FinishAim.Auto, picks.Aria.Micros);
            picks.ToTheEnd();
            var (own, others) = (0, 0);
            picks.Go(3f, () => picks.Now(IntimatePhase.Climax));
            picks.Go(20f, () => picks.Now(IntimatePhase.After), () => (own, others) = (own + (picks.Aria.In.Own ? 1 : 0), others + (picks.Aria.In.Other ? 1 : 0)));
            t.Check($"finish by the rules, each in the other, {deeper} deeper: with a pull-out picked beside the rule Mira is out all the same, and Aria too where it is hers that a pull-out takes ({own} and {others} frames in)", others == 0 && (own == 0) == further > 0f);

            // What ends neither inside nor out is no reason to come out, however deep; the one behind it still is.
            using var toy = new BothScreens(further);
            toy.Picked(PairCum.Body, PairCum.Body);
            foreach (var plug in new[] { toy.Aria.World.Members[0].Setup.Plugs[0], toy.Mira.World.Members[0].Setup.Plugs[0] })
                plug.Template = "plug.toy";
            var both = toy.ToTheEnd();
            toy.Climax();
            t.Check($"finish by the rules, each in the other, {deeper} deeper: Aria's is a toy and stays in, Mira's is none and comes out ({toy.AriaIn} and {toy.MiraIn} of {toy.Looked} frames)", both && toy.OnlyIn(true, false));
        }
    }

    private static void EndsOut(T t)
    {
        var (mine, theirs) = (Begun(onMe: PairCum.Body, gives: false), Begun(onThem: PairCum.Body));
        mine.Wait(1f);
        theirs.Wait(1f);
        t.Check($"finish by the rules: the menu has Pull out lit, Inside shut, and says why (\"{mine.View.PullOutHeld}\", \"{theirs.View.PullOutHeld}\")",
            mine.View is { ShowFinish: true, PullOut: true, FinishSettled: true, PullOutHeld: "You picked: not inside you." } && theirs.View is { ShowFinish: true, PullOut: true, FinishSettled: true, PullOutHeld: "Mira doesn't want it inside." });
        t.Check("finish by the rules: a partner without a name to say", IntimateBridge.SettledNote(string.Empty, false, true) == "They don't want it inside." && IntimateBridge.SettledNote(string.Empty, true, false) == "You picked: not there.");

        var said = mine.State.Share(mine.Micros);
        t.Check("finish by the rules: whoever picked it says the pull-out word for it, with a number, as an Entwine from before takes no word without one; the other says nothing they did not pick",
            said is { PullOut: true, SocketRev: > 0 } && !mine.State.Socket.OutMine && theirs.State.Share(theirs.Micros) is { PullOut: false });
    }

    private static void HeldByTheRule(T t)
    {
        var run = Begun(onThem: PairCum.Nowhere);
        run.Wait(1f);
        run.PickFinish(false);
        run.PartnerFinishes(false, FinishAim.Auto);
        run.Wait(1f);
        t.Check("finish by the rules: Inside pressed here, and said by the partner: still pulled out, and nothing is kept for the next round", run.State.Socket.Out && run.View is { PullOut: true, FinishSettled: true } && run.Finishes.Count == 0);

        run.PickFinish(true);
        run.PickFinish(false);
        t.Check("finish by the rules: a pull-out of the user's own is not taken back meanwhile", run.State.Socket.OutMine);

        run.OnThem = PairCum.Inside;
        run.Wait(0.2f);
        var own = run.State.Socket.Out && !run.View.FinishSettled;
        run.PickFinish(false);
        t.Check("finish by the rules: allowed again, the user's own pick counts as it was, and can be taken back", own && !run.State.Socket.Out && !run.View.PullOut && run.State.Share(run.Micros) is { PullOut: false });
    }

    private static void Aims(T t)
    {
        t.Check("aim by the rules: the face becomes the chest, and with nowhere every aim goes straight ahead",
            IntimateState.AimFor(FinishAim.Face, PairCum.Inside) == FinishAim.Chest && IntimateState.AimFor(FinishAim.Face, PairCum.Body) == FinishAim.Chest && IntimateState.AimFor(FinishAim.Face, PairCum.Anywhere) == FinishAim.Face
            && IntimateState.AimFor(FinishAim.Belly, PairCum.Body) == FinishAim.Belly && IntimateState.AimFor(FinishAim.Belly, PairCum.Nowhere) == FinishAim.Auto && IntimateState.AimFor(FinishAim.Auto, PairCum.Nowhere) == FinishAim.Auto);

        var run = Begun(onThem: PairCum.Inside);
        run.PickFinish(true).PickAim(FinishAim.Face);
        var refused = run.State.Socket.Aim == FinishAim.Auto && run.Finishes.Count == 1;
        t.Check($"aim by the rules: the face cannot be picked, and says why (\"{run.View.AimNot[1]}\"); the chest can",
            refused && !run.View.AimReach[1] && run.View.AimNot[1] == "Mira doesn't want it there." && run.View.AimReach[2] && run.View.AimNot[2].Length == 0 && run.PickAim(FinishAim.Chest).State.Socket.Aim == FinishAim.Chest);

        var picked = Begun(onMe: PairCum.Inside, gives: false);
        picked.PartnerFinishes(true, FinishAim.Face);
        var rev = picked.State.Socket.Rev;
        picked.Frame();
        t.Check($"aim by the rules: the partner picks the user's face: it is the chest from the next frame on, said back as a newer pick ({rev} to {picked.State.Socket.Rev})",
            picked.State.Socket is { Aim: FinishAim.Chest, Out: true } && picked.State.Socket.Rev == rev + 1 && picked.State.Share(picked.Micros) is { Aim: FinishAim.Chest } && !picked.View.SocketNoteFresh);

        var begins = Begun(onThem: PairCum.Body);
        begins.State.BeginFinish(true, FinishAim.Face);
        begins.Frame();
        t.Check("aim by the rules: nor does a round begin with a face picked last time that may not be", begins.State.Socket is { Aim: FinishAim.Chest, OutMine: true });

        var free = Begun();
        free.PickFinish(true).PickAim(FinishAim.Face);
        // What the rule made of the aim is not the user's: with Inside or Pull out pressed, only that is reported to be kept.
        var kept = Begun(onThem: PairCum.Inside);
        kept.State.BeginFinish(true, FinishAim.Face);
        kept.Frame();
        kept.PickFinish(false).PickFinish(true);
        var pressed = kept.State.Socket.Aim == FinishAim.Chest && kept.Finishes.SequenceEqual([(false, null), (true, null)]);
        kept.PickAim(FinishAim.Belly);
        t.Check($"aim by the rules: a place the rule put there is not told to be kept for the next round ({string.Join(", ", kept.Finishes.Select(one => $"{one.PullOut} {one.Aim?.ToString() ?? "no place"}"))}); one that was pressed is",
            pressed && kept.Finishes[^1] == (true, FinishAim.Belly));

        t.Check("aim by the rules: with anywhere the face stays one of the places", free.State.Socket.Aim == FinishAim.Face && free.View.AimReach[1] && free.View.AimNot[1].Length == 0);
    }

    private static void InTheMiddle(T t)
    {
        // Picked while the climax inside goes on: out at once.
        var run = Begun(onMe: PairCum.Anywhere, gives: false);
        run.To(IntimatePhase.Climax);
        run.Wait(0.5f);
        var before = run.State.KeepsOut(run.Micros);
        run.OnMe = PairCum.Body;
        run.Frame();
        var at = run.State.KeepsOut(run.Micros);
        t.Check("finish by the rules, in the middle: taken back during a climax inside, it is kept out from that frame on, and the partner is told", !before && at && run.State.Now.Phase == IntimatePhase.Climax && run.State.Dirty);

        // Allowed again in the same climax: no going back in between two pulses.
        run.OnMe = PairCum.Anywhere;
        run.Frame();
        var still = run.State.KeepsOut(run.Micros);
        run.Until(() => run.State.Now.Phase == IntimatePhase.After, 20f);
        run.Wait(0.1f);
        t.Check("finish by the rules, in the middle: allowed again it stays out for the rest of that climax, then it goes by what is picked", still && !run.State.KeepsOut(run.Micros) && !run.View.FinishSettled);

        var over = Begun(onThem: PairCum.Nowhere);
        over.Wait(1f);
        over.In = false;
        over.Until(() => !over.State.Active, 10f);
        over.Frame();
        t.Check("finish by the rules: the round over, nothing of it is left", !over.State.Socket.Out && !over.State.Settled && !over.State.KeepsOut(over.Micros));
    }

    /// <summary> Two screens of one round, telling each other by the real record twice a second. "Old": one of them is from before the rules and knows only the pull-out word. </summary>
    private static void TwoScreens(T t)
    {
        (IntimateState Giver, IntimateState Taker, bool GiverOut, bool TakerOut, int Told) Play(PairCum rule, bool giverOld = false, bool takerOld = false, FinishAim aim = FinishAim.Auto, bool insidePressed = false)
        {
            var (giver, taker) = (new IntimateState(), new IntimateState());
            var (a, b) = (new object(), new object());
            var (micros, told, frames) = (5_000_000L, 0, 0);
            void Tell(IntimateState from, IntimateState to, bool wins)
            {
                var bytes = new byte[IntimateWire.Bytes];
                IntimateWire.Write(bytes, from.Says, from.Share(micros) with { KnowsSync = true, KnowsLineUp = true, KnowsFinish = true }, default);
                if (!IntimateWire.TryRead(bytes, out var says, out var flow, out _))
                    return;
                to.Hear(says, flow, micros, wins, micros);
                told += from.Dirty ? 1 : 0;
                from.Dirty = false;
            }

            void Go(float seconds)
            {
                for (var f = 0; f < seconds * 60f; f++)
                {
                    if (++frames % 30 == 0)
                    {
                        Tell(giver, taker, false);
                        Tell(taker, giver, true);
                    }

                    micros += 16_667;
                    giver.Step(new IntimateSeen(true, b, true, true, true, true, false, false), true, micros, Frame);
                    taker.Step(new IntimateSeen(true, a, true, true, true, true, false, false), false, micros, Frame);
                    giver.Sockets = taker.Sockets = Facing;

                    // The user is the one entered: their rule is OnMe there, and here what their setup said. One from before neither has nor heard any.
                    if (!giverOld)
                        giver.KeepTo(PairCum.Anywhere, takerOld ? PairCum.Anywhere : rule, micros);
                    if (!takerOld)
                        taker.KeepTo(rule, PairCum.Anywhere, micros);
                }
            }

            // As the service does: the one who gives begins with the finish picked last, in the frame the round begins.
            for (var k = 0; k < 600 && !giver.Active; k++)
                Go(Frame);
            if (aim != FinishAim.Auto)
                giver.BeginFinish(true, aim);
            Go(3f);
            if (insidePressed)
                giver.PickFinish(false, giver.Socket.Aim, micros);
            Go(1f);
            giver.Press(IntimateButton.Climax, micros);
            var (giverOut, takerOut) = (false, false);
            for (var k = 0; k < 40 && giver.Now.Phase != IntimatePhase.Climax; k++)
                Go(0.5f);
            Go(0.2f);
            (giverOut, takerOut) = (giver.KeepsOut(micros), taker.KeepsOut(micros));
            return (giver, taker, giverOut, takerOut, told);
        }

        var (wrong, calm, most) = (0, true, 0);
        foreach (var rule in Levels)
        {
            var out_ = rule < PairCum.Inside;
            foreach (var pressed in new[] { false, true })
            {
                var both = Play(rule, insidePressed: pressed);
                wrong += both.GiverOut == out_ && both.TakerOut == out_ ? 0 : 1;
                most = Math.Max(most, both.Told);
                calm &= both.Told < 12;
            }
        }

        t.Check($"finish by the rules, two screens: with both new they end alike at every level, whatever is pressed ({wrong} apart), and stop telling each other of it ({most} times at most)", wrong == 0 && calm);

        var older = Play(PairCum.Body, giverOld: true, insidePressed: true);
        t.Check("finish by the rules, two screens: an Entwine from before that gives pulls out too, by the word of the one entered; it cannot take that back",
            older.GiverOut && older.TakerOut && older.Giver.Socket is { OutTheirs: true, OutMine: false } && !older.Giver.Settled);

        var theirsOld = Play(PairCum.Nowhere, takerOld: true);
        t.Check("finish by the rules, two screens: one entered whose Entwine is from before has picked nothing, so it ends as ever", !theirsOld.GiverOut && !theirsOld.TakerOut);

        var (face, faceOld, belly) = (Play(PairCum.Body, aim: FinishAim.Face), Play(PairCum.Body, giverOld: true, aim: FinishAim.Face), Play(PairCum.Body, aim: FinishAim.Belly));
        t.Check($"aim by the rules, two screens: the face the giver began with is the chest on both, also where the giver's Entwine is from before ({face.Giver.Socket.Aim}, {face.Taker.Socket.Aim}; {faceOld.Giver.Socket.Aim}, {faceOld.Taker.Socket.Aim}); the belly stays the belly",
            face.Giver.Socket.Aim == FinishAim.Chest && face.Taker.Socket.Aim == FinishAim.Chest && faceOld.Giver.Socket.Aim == FinishAim.Chest && faceOld.Taker.Socket.Aim == FinishAim.Chest
            && belly.Giver.Socket.Aim == FinishAim.Belly && belly.Taker.Socket.Aim == FinishAim.Belly);
        t.Check("aim by the rules, two screens: with anywhere the face stays the face", Play(PairCum.Anywhere, aim: FinishAim.Face) is { Giver.Socket.Aim: FinishAim.Face, Taker.Socket.Aim: FinishAim.Face });
    }

    // ---- the code -----------------------------------------------------------------------------------------------------------------------------------------

    private static JsonObject JsonOf(string code)
    {
        using var input = new System.IO.Compression.DeflateStream(new System.IO.MemoryStream(Convert.FromBase64String(code["ENT1:".Length..])), System.IO.Compression.CompressionMode.Decompress);
        return (JsonObject)JsonNode.Parse(input)!;
    }

    private static string CodeOf(JsonObject json)
    {
        using var packed = new System.IO.MemoryStream();
        using (var deflate = new System.IO.Compression.DeflateStream(packed, System.IO.Compression.CompressionLevel.SmallestSize, true))
            deflate.Write(System.Text.Encoding.UTF8.GetBytes(json.ToJsonString()));
        return "ENT1:" + Convert.ToBase64String(packed.ToArray());
    }

    private static void TheCode(T t)
    {
        var setup = CharacterSetup.CreateOpen("Aria Vale");
        var usual = ShareCode.EncodeForPairs(setup, adult: true, intimate: true);
        var (read, extra) = (true, true);
        foreach (var level in Levels)
        {
            var code = ShareCode.EncodeFor(setup, PairClose.All, level);
            read &= ShareCode.TryDecode(code, out var back, out _) && back.CumUpTo == (int)level;

            // All an Entwine from before sees is what it always got: the one field more is by itself, and it skips what it does not know.
            var json = JsonOf(code);
            var had = json.Remove(nameof(CharacterSetup.CumUpTo));
            extra &= had == level < PairCum.Anywhere && JsonNode.DeepEquals(json, JsonOf(usual));
        }

        t.Check("cum rules, the code: each level comes through as it was picked", read);
        t.Check("cum rules, the code: anywhere is the usual code to the letter, and the others have one field more, which an Entwine from before skips", extra && ShareCode.EncodeFor(setup, PairClose.All, PairCum.Anywhere) == usual);
        t.Check("cum rules, the code: a setup that says nothing of it, as every one from before, is anywhere", ShareCode.TryDecode(usual, out var old, out _) && old.CumUpTo == (int)PairCum.Anywhere);
        t.Check("cum rules, the code: with nothing for adults in it there is nothing to say either",
            new[] { PairClose.HandsOff, PairClose.Friends, PairClose.Everyday }.All(close => !JsonOf(ShareCode.EncodeFor(setup, close, PairCum.Nowhere)).ContainsKey(nameof(CharacterSetup.CumUpTo)))
            && !JsonOf(ShareCode.EncodeFor(setup, PairClose.All, PairCum.Nowhere, adult: false)).ContainsKey(nameof(CharacterSetup.CumUpTo)));

        var odd = JsonOf(ShareCode.EncodeFor(setup, PairClose.All, PairCum.Body));
        odd[nameof(CharacterSetup.CumUpTo)] = -7;
        var low = ShareCode.TryDecode(CodeOf(odd), out var under, out _) && under.CumUpTo == (int)PairCum.Nowhere;
        odd[nameof(CharacterSetup.CumUpTo)] = 99;
        t.Check("cum rules, the code: a number nobody knows is taken for the nearest there is", low && ShareCode.TryDecode(CodeOf(odd), out var over, out _) && over.CumUpTo == (int)PairCum.Anywhere);

        var skipped = JsonOf(usual);
        skipped["SomethingFromLater"] = 3;
        t.Check("cum rules, the code: a field nobody knows yet is skipped, as an Entwine from before skips this one", ShareCode.TryDecode(CodeOf(skipped), out _, out _));
    }
}
