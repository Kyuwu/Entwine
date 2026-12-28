using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> Holding and petting: a hand doing something to a place on another body because its player says so. </summary>
internal static class ActTests
{
    private const int Right = 0;
    private const int Left = 1;
    private static int serial;

    public static void Run(T t)
    {
        OnlyWhereAllowed(t);
        APat(t);
        PetsOnly(t);
        TakesAHoldingHandAtOnce(t);
        APlacedHandGoesBack(t);
        AHold(t);
        LeansOverForALowPlace(t);
        OutOfReach(t);
        OverForGood(t);
        NotBehindTheBack(t);
        NotAcrossTheBody(t);
        EmotesComeFirst(t);
        NotTooMany(t);
        NoAdultBodies(t);
        TenderPlaces(t);
        DownTheLeg(t);
        PlacesThatGo(t);
        WhatTravels(t);
        OldSlapSettings(t);
    }

    /// <summary> One facing Two, close enough for One's hands to reach Two's chest, shoulders and head. </summary>
    private static (World World, Member A, Member B) Facing(FakeCharacter one, FakeCharacter two)
    {
        var world = new World { HandsEnabled = true, PlainHands = true };
        world.Engine.AllowActs = true;
        var a = world.Add(one, "One");
        var b = world.Add(two, "Two");
        a.IsLocal = true;
        b.Kin = Kin.Pair;
        foreach (var hand in b.Setup.Hands!)
            hand.Enabled = false;
        return (world, a, b);
    }

    private static ActAsk Ask(Member target, string place, ActKind kind, float strength = 0.6f, Vector2 way = default, Vector3 pull = default)
        => new() { Serial = ++serial, Kind = kind, Target = target, Spot = target.Spots.First(s => s.Setup.Name == place), Strength = strength, Way = way, Pull = pull };

    private static void Allow(World world, Member member, string template, bool grab = true, bool pet = true)
    {
        PartTemplates.SetAllow(member.Setup, template, Deform.Allow.Grab, grab);
        PartTemplates.SetAllow(member.Setup, template, Deform.Allow.Pet, pet);
        world.Run(1);
    }

    /// <summary> Runs until the hand has nothing to do with an act any more, or for so many frames; says how many it took. </summary>
    private static int Finish(World world, HandState hand, int most = 240)
    {
        var frames = 0;
        while (frames < most && (hand.Act != null || hand.Asked != null))
        {
            world.Frame();
            frames++;
        }

        return frames;
    }

    private static void OnlyWhereAllowed(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.45f), 180f);
        var (world, a, b) = Facing(one, two);

        PartTemplates.Set(b.Setup, PartTemplates.Shoulders, true);
        world.Run(2);
        var hand = a.Hands[Right];
        hand.Asked = Ask(b, "Left shoulder", ActKind.Tap);
        world.Run(30);
        t.Check("acts: a place only switched on for resting takes no tap", hand.Act == null && hand.Asked == null && world.Engine.Landed.Count == 0 && one.PoseIsUntouched(out _) && two.PoseIsUntouched(out _));

        hand.Asked = Ask(b, "Left shoulder", ActKind.Hold);
        world.Run(30);
        t.Check("acts: nor a hold", hand.Act == null && one.PoseIsUntouched(out _));

        Allow(world, b, PartTemplates.Shoulders, grab: false, pet: true);
        hand.Asked = Ask(b, "Left shoulder", ActKind.Hold);
        world.Run(2);
        var held = hand.Act != null;
        hand.Asked = Ask(b, "Left shoulder", ActKind.Tap);
        world.Run(2);
        t.Check("acts: with pats switched on there and holds not, a tap begins and a hold does not", !held && hand.Act is { Kind: ActKind.Tap });
        Finish(world, hand);

        world.Engine.AllowActs = false;
        hand.Asked = Ask(b, "Left shoulder", ActKind.Tap);
        world.Run(30);
        t.Check("acts: with petting and holding switched off, nothing begins", hand.Act == null && one.PoseIsUntouched(out _));
        world.Engine.AllowActs = true;

        world.Engine.LinkWith = LinkWith.PairsOnly;
        b.Kin = Kin.Other;
        hand.Asked = Ask(b, "Left shoulder", ActKind.Tap);
        world.Run(30);
        t.Check("acts: nor with somebody the user's own parts do not link with", hand.Act == null);
    }

    private static void APat(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.45f), 180f);
        var (world, a, b) = Facing(one, two);
        Allow(world, b, PartTemplates.Chest);
        var hand = a.Hands[Right];
        var place = b.Spots.First(s => s.Setup.Name == "Left side of the chest");
        var chestBefore = two.WorldNow("j_mune_l");

        hand.Asked = Ask(b, "Left side of the chest", ActKind.Tap, 0.8f, new Vector2(1f, 0f));
        hand.Asked.Strokes = 1;
        world.Frame();
        t.Check("pat: the hand is the act's from the first frame", hand.Use == HandUse.Act && hand.Act is { Phase: ActPhase.Out } && LinkEngine.Owner(hand) == HandUse.Act);

        var landedAt = -1;
        var movedEarly = false;
        var palmGap = float.MaxValue;
        var furthest = 0f;
        float strength = 0f;
        for (var frame = 0; frame < 240 && hand.Act != null; frame++)
        {
            world.Frame();
            if (landedAt < 0 && world.Engine.Landed.Count > 0)
            {
                landedAt = frame;
                strength = world.Engine.Landed[0].Strength;
                palmGap = Vector3.Distance(hand.ShownGripWorld, world.Engine.Landed[0].World + place.WorldOut * (HandShape.HalfThickness * hand.PalmLength + hand.LieLift));
            }

            var off = Vector3.Distance(two.WorldNow("j_mune_l"), chestBefore);
            if (landedAt < 0 && off > 1e-5f)
                movedEarly = true;
            furthest = MathF.Max(furthest, off);
        }

        t.Check($"pat: it lands once, within a second (frame {landedAt}), with the palm at the skin ({palmGap * 100f:F1} cm off)", landedAt is > 8 and < 60 && palmGap < 0.03f);
        t.Check("pat: nothing on the body moves before it lands", !movedEarly);
        t.Check($"pat: what is soft there gives a little ({furthest * 100f:F1} cm at the most), no further than it gives", furthest is > 0.001f and < 0.04f);
        t.Near("pat: never firmer than a pet, however firm it was asked for", strength, LinkEngine.PetMost, 1e-4f);
        t.Check("pat: the body felt it", b.PetPeak > 0.2f);

        world.Run(240);
        t.Check("pat: afterwards the hand is free and back where the animation has it, and the body has come to rest",
            hand.Act == null && hand.Use == HandUse.None && hand.Weight == 0f && b.Give.Count == 0 && a.Lean == Vector3.Zero && !world.Engine.HasWeight);
        world.Frame();
        t.Check("pat: and no bone holds anything of it", one.PoseIsUntouched(out var first) && two.PoseIsUntouched(out var second));

        world.Regenerate = false;
        hand.Asked = Ask(b, "Left side of the chest", ActKind.Tap, 0.8f);
        world.Run(400);
        world.Regenerate = true;
        world.Enabled = false;
        world.Run(3);
        world.Enabled = true;
        t.Check("pet: with poses kept between frames, it does not add up", one.PoseIsUntouched(out _) && two.PoseIsUntouched(out _) && b.Give.Count == 0);
    }

    private static void PetsOnly(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.45f), 180f);
        var (world, a, b) = Facing(one, two);
        Allow(world, b, PartTemplates.Chest);
        var hand = a.Hands[Right];

        hand.Asked = Ask(b, "Left side of the chest", ActKind.Tap, 1f);
        var strength = -1f;
        for (var frame = 0; frame < 120 && strength < 0f; frame++)
        {
            world.Frame();
            if (world.Engine.Landed.Count > 0)
                strength = world.Engine.Landed[0].Strength;
        }

        t.Check($"limit: a pet is light however hard it was asked for ({strength:F2})", strength is > 0f and <= LinkEngine.PetMost);
        Finish(world, hand);

        // Where no slap may be, one asked for is a pet (SlapTests has the rest).
        a.Stranger = true;
        Allow(world, b, PartTemplates.Shoulders);
        hand.Asked = Ask(b, "Left shoulder", ActKind.Slap, 1f);
        world.Frame();
        var began = world.Engine.Began.Select(x => x.Act.Kind).ToList();
        var asPet = hand.Act is { Kind: ActKind.Tap, Strokes: LinkEngine.PetStrokes } && began.Count == 1 && began[0] == ActKind.Tap;
        var landed = new List<ActLanded>();
        for (var frame = 0; frame < 300 && hand.Act != null; frame++)
        {
            world.Frame();
            landed.AddRange(world.Engine.Landed);
            asPet &= hand.Act is null or { Kind: ActKind.Tap };
        }

        t.Check("no slap: a stranger's plays as a pet of the usual strokes, and lands as one, no firmer",
            asPet && landed.Count == 1 && landed[0].Kind == ActKind.Tap && landed[0].Strength <= LinkEngine.PetMost + 1e-6f);
    }

    private static void TakesAHoldingHandAtOnce(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.45f), 180f);
        var (world, a, b) = Facing(one, two);
        b.Setup.Hands![Left].Enabled = true;
        a.Setup.Hands![Left].Enabled = false;
        a.Setup.Hands[Right].GrabDistance = 0.6f;
        b.Setup.Hands[Left].GrabDistance = 0.6f;
        Allow(world, b, PartTemplates.Chest);
        world.Run(120);
        var hand = a.Hands[Right];
        var theirs = b.Hands.First(h => h.Setup.End == "j_te_l");
        var holding = hand.Partner == theirs && hand.Weight > 0.9f;

        var before = one.WorldNow("j_te_r");
        hand.Asked = Ask(b, "Left side of the chest", ActKind.Tap, 0.7f);
        world.Frame();
        var jump = Vector3.Distance(one.WorldNow("j_te_r"), before);
        t.Check($"hand-over: a hand that holds another is the act's at once, and does not jump as it is taken ({jump * 100f:F1} cm in the frame)",
            holding && hand.Use == HandUse.Act && hand.Partner == null && jump < 0.03f);

        var worst = 0f;
        var last = one.WorldNow("j_te_r");
        var theirLast = two.WorldNow("j_te_l");
        var theirWorst = 0f;
        for (var frame = 0; frame < 300; frame++)
        {
            world.Frame();
            var now = one.WorldNow("j_te_r");
            worst = MathF.Max(worst, Vector3.Distance(now, last));
            last = now;
            var theirNow = two.WorldNow("j_te_l");
            theirWorst = MathF.Max(theirWorst, Vector3.Distance(theirNow, theirLast));
            theirLast = theirNow;
        }

        t.Check($"hand-over: the arm never jumps on the way there and back ({worst * 100f:F1} cm in a frame at the most), nor does the hand it let go of ({theirWorst * 100f:F1} cm)",
            worst < 0.09f && theirWorst < 0.03f);
        t.Check("hand-over: and afterwards the two hold hands again", hand.Act == null && hand.Partner == theirs && hand.Weight > 0.9f);
    }

    private static void APlacedHandGoesBack(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.45f), 180f);
        var (world, a, b) = Facing(one, two);
        PartTemplates.Set(b.Setup, PartTemplates.Shoulders, true);
        Allow(world, b, PartTemplates.Chest);
        a.Setup.Hands![Right].PinTo = "Two";
        a.Setup.Hands[Right].PinSpot = "Left shoulder";
        world.Run(120);
        var hand = a.Hands[Right];
        var shoulder = b.Spots.First(s => s.Setup.Name == "Left shoulder");
        var placed = hand.Use == HandUse.Placed && hand.Spot == shoulder;

        hand.Asked = Ask(b, "Left side of the chest", ActKind.Tap);
        world.Frame();
        var taken = hand.Use == HandUse.Act && hand.PinOwner == shoulder;
        world.Run(240);
        t.Check("placed: a hand the user put on a place does the act, keeps belonging to its place meanwhile, and goes back to it after",
            placed && taken && hand.Act == null && hand.Use == HandUse.Placed && hand.Spot == shoulder && hand.Weight > 0.9f);
    }

    private static void AHold(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.45f), 180f);
        var (world, a, b) = Facing(one, two);
        Allow(world, b, PartTemplates.Chest);
        var hand = a.Hands[Right];
        var place = b.Spots.First(s => s.Setup.Name == "Left side of the chest");
        var rest = two.WorldNow("j_mune_l");

        var ask = Ask(b, "Left side of the chest", ActKind.Hold, pull: new Vector3(0f, 0.2f, 0f));
        hand.Asked = ask;
        for (var frame = 0; frame < 120; frame++)
        {
            ask.Quiet = 0f;
            world.Frame();
        }

        var pulled = two.WorldNow("j_mune_l") - rest;
        var gap = Vector3.Distance(hand.ShownGripWorld, place.WorldPos + place.WorldOut * (HandShape.HalfThickness * hand.PalmLength));
        t.Check($"hold: the hand takes hold and stays ({gap * 100f:F1} cm from the skin), fingers closed", hand.Act is { Phase: ActPhase.Held } && hand.Use == HandUse.Act && gap < 0.03f);
        t.Check($"hold: what is soft there goes where it is pulled, as far as it gives and no further ({pulled.Y * 100f:F1} cm up)", pulled.Y is > 0.02f and < 0.06f && MathF.Abs(pulled.X) < 0.01f);
        t.Check("hold: the body feels it for as long as it lasts", b.GrabbedLevel > 0.9f);

        hand.Asked = null;
        world.Frame();
        var letGo = hand.Act is { Phase: ActPhase.Return };
        world.Run(300);
        t.Check("hold: let go, the hand comes away and the skin swings back to rest",
            letGo && hand.Act == null && b.Give.Count == 0 && b.GrabbedLevel == 0f && Vector3.Distance(two.WorldNow("j_mune_l"), rest) < 1e-5f);

        hand.Asked = Ask(b, "Left side of the chest", ActKind.Hold);
        world.Run((int)(60 * (LinkEngine.HoldQuietMost - 0.5f)));
        var still = hand.Act is { Phase: ActPhase.Held };
        world.Run(60);
        t.Check("hold: one nobody speaks for any more lets go by itself after a few seconds", still && hand.Act is null or { Phase: ActPhase.Return });
        world.Run(120);

        ask = Ask(b, "Left side of the chest", ActKind.Hold);
        hand.Asked = ask;
        world.Run(60);
        var on = hand.Act is { Phase: ActPhase.Held };
        PartTemplates.SetAllow(b.Setup, PartTemplates.Chest, Deform.Allow.Grab, false);
        world.Run(2);
        t.Check("hold: it lets go the moment the body's owner switches the place off for it", on && hand.Act is null or { Phase: ActPhase.Return });
    }

    private static void LeansOverForALowPlace(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.36f), 0f);
        var (world, a, b) = Facing(one, two);
        Allow(world, b, PartTemplates.Butt);
        var hand = a.Hands[Right];
        var place = b.Spots.First(s => s.Setup.Name == "Right buttock");
        var straight = Vector3.Distance(hand.ShoulderWorld, place.WorldPos);

        hand.Asked = Ask(b, "Right buttock", ActKind.Tap, 0.7f);
        var leaned = 0f;
        var landed = false;
        for (var frame = 0; frame < 120; frame++)
        {
            world.Frame();
            leaned = MathF.Max(leaned, a.Lean.Length() * 180f / MathF.PI);
            landed |= world.Engine.Landed.Count > 0;
        }

        t.Check($"lean: a place {straight * 100f:F0} cm from the shoulder, past the arm's {hand.ReachWorld * 100f:F0} cm, is reached by leaning over ({leaned:F0} degrees), and the pet lands",
            straight > hand.ReachWorld && leaned > 3f && leaned <= LinkEngine.LeanMostFor(hand, place.WorldPos) + 0.01f && landed);
        world.Run(240);
        t.Check("lean: afterwards the body is upright again", a.Lean == Vector3.Zero && one.PoseIsUntouched(out _));
    }

    private static void OutOfReach(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 1.6f), 180f);
        var (world, a, b) = Facing(one, two);
        Allow(world, b, PartTemplates.Chest);
        var hand = a.Hands[Right];
        hand.Asked = Ask(b, "Left side of the chest", ActKind.Tap);
        world.Run(30);
        t.Check("reach: a place too far off is not petted, and nothing moves", hand.Act == null && one.PoseIsUntouched(out _));

        two.Place(new Vector3(0f, 0f, 0.45f), 180f, 1f);
        world.Run(60);
        t.Check("reach: and the click is not kept for when the two are close", hand.Act == null && hand.Asked == null && world.Engine.Landed.Count == 0 && one.PoseIsUntouched(out _));

        var ask = Ask(b, "Left side of the chest", ActKind.Hold);
        hand.Asked = ask;
        for (var frame = 0; frame < 60; frame++)
        {
            ask.Quiet = 0f;
            world.Frame();
        }

        var held = hand.Act is { Phase: ActPhase.Held };
        two.Place(new Vector3(0f, 0f, 2f), 180f, 1f);
        for (var frame = 0; frame < 40; frame++)
        {
            ask.Quiet = 0f;
            world.Frame();
        }

        t.Check("reach: a hold lets go when the other walks off", held && hand.Act is null or { Phase: ActPhase.Return });
        t.Check($"reach: and that is for good, as on a thing ({LinkEngine.GoneForGood(hand, ask.Serial) ?? "it may come back"})", LinkEngine.GoneForGood(hand, ask.Serial) == "out of reach");
    }

    /// <summary> A hold on somebody an emote took the hand from may come back; not once they are out of its reach by then, and one on the body itself always may. </summary>
    private static void OverForGood(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.45f), 180f);
        var (world, a, b) = Facing(one, two);
        Allow(world, b, PartTemplates.Chest);
        var hand = a.Hands[Right];

        void Hold(ActAsk ask, int frames)
        {
            hand.Asked = ask;
            for (var frame = 0; frame < frames; frame++)
            {
                ask.Quiet = 0f;
                world.Frame();
            }
        }

        var first = Ask(b, "Left side of the chest", ActKind.Hold);
        Hold(first, 60);
        var held = hand.Act is { Phase: ActPhase.Held };
        a.Emoting = true;
        Hold(first, 120);
        t.Check($"over: a hold an emote ended may come back ({hand.Ended})", held && hand.Act == null && hand.EndedSerial == first.Serial && LinkEngine.GoneForGood(hand, first.Serial) == null);

        var second = Ask(b, "Left side of the chest", ActKind.Hold);
        Hold(second, 5);
        var busy = (hand.Refused, LinkEngine.CannotReach(hand, second.Serial));
        two.Place(new Vector3(0f, 0f, 1.6f), 180f, 1f);
        a.Emoting = false;
        Hold(second, 30);
        var far = LinkEngine.CannotReach(hand, second.Serial);
        two.Place(new Vector3(0f, 0f, 0.45f), 180f, 1f);
        Hold(second, 60);
        t.Check($"over: while the emote goes on nothing is said of reach ({busy.Item1}); it over and the other gone, it is out of reach ({far ?? "nothing"}); near again it holds and is not",
            busy.Item2 == null && far == "out of reach" && hand.Act is { Phase: ActPhase.Held } && LinkEngine.CannotReach(hand, second.Serial) == null);
    }

    /// <summary> Seen in the game: a pet on somebody standing behind, the arm bent back over its own shoulder. </summary>
    private static void NotBehindTheBack(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.Soft(new Vector3(0f, 0f, -0.40f), 0f);
        var (world, a, b) = Facing(one, two);
        Allow(world, b, PartTemplates.Shoulders);
        Allow(world, b, PartTemplates.Head);
        var hand = a.Hands[Right];
        var place = b.Spots.First(s => s.Setup.Name == "Head");
        var near = Vector3.Distance(hand.ShoulderWorld, place.WorldPos) < hand.ReachWorld;

        foreach (var kind in new[] { ActKind.Tap, ActKind.Hold })
        {
            hand.Asked = Ask(b, "Head", kind);
            world.Run(30);
            t.Check($"behind: no {kind.ToString().ToLowerInvariant()} on somebody standing behind, however near, and nothing moves",
                near && hand.Act == null && world.Engine.Landed.Count == 0 && one.PoseIsUntouched(out _));
        }

        t.Check("behind: and the log says why", world.Notes.Any(n => n.Contains("behind its own back")));
        t.Check("behind: the mouse is told the same, so nothing there lights up as in reach", !LinkEngine.Reaches(hand, place.WorldPos, 1f));

        two.Place(new Vector3(0f, 0f, 0.45f), 180f, 1f);
        world.Run(2);
        hand.Asked = Ask(b, "Head", ActKind.Tap);
        world.Run(20);
        t.Check("behind: in front of them the same pet goes ahead", hand.Act != null || world.Engine.Landed.Count > 0);
        Finish(world, hand);

        two.Place(new Vector3(-0.45f, 0f, 0f), 0f, 1f);
        world.Run(2);
        var side = b.Spots.First(s => s.Setup.Name == "Left shoulder");
        t.Check("behind: somebody right beside the hand's own side is still in reach", LinkEngine.Reaches(hand, side.WorldPos, 1f) && !LinkEngine.BehindBack(hand, side.WorldPos, false));

        two.Place(new Vector3(0f, 0f, 0.45f), 180f, 1f);
        world.Run(2);
        var ask = Ask(b, "Head", ActKind.Hold);
        hand.Asked = ask;
        for (var frame = 0; frame < 60; frame++)
        {
            ask.Quiet = 0f;
            world.Frame();
        }

        var held = hand.Act is { Phase: ActPhase.Held };
        two.Place(new Vector3(0f, 0f, -0.40f), 0f, 1f);
        for (var frame = 0; frame < 60; frame++)
        {
            ask.Quiet = 0f;
            world.Frame();
        }

        t.Check("behind: a hold lets go when the other steps round behind", held && hand.Act is null or { Phase: ActPhase.Return });
    }

    /// <summary> The right hand is not for somebody on the left, where the arm would go through its own body; nor the left for the right. </summary>
    private static void NotAcrossTheBody(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.Soft(new Vector3(0.45f, 0f, 0f), 0f);
        var (world, a, b) = Facing(one, two);
        Allow(world, b, PartTemplates.Shoulders);
        Allow(world, b, PartTemplates.Head);
        var (right, left) = (a.Hands[Right], a.Hands[1 - Right]);
        var place = b.Spots.First(s => s.Setup.Name == "Head");

        var through = b.Spots.First(s => s.Setup.Name == "Right shoulder");
        var near = Vector3.Distance(right.ShoulderWorld, through.WorldPos) < right.ReachWorld;

        foreach (var kind in new[] { ActKind.Tap, ActKind.Hold })
        {
            right.Asked = Ask(b, "Right shoulder", kind);
            world.Run(30);
            t.Check($"across: no {kind.ToString().ToLowerInvariant()} with the right hand on somebody on the left, however near, and nothing moves",
                near && right.Act == null && world.Engine.Landed.Count == 0 && one.PoseIsUntouched(out _));
        }

        t.Check("across: and the log says why", world.Notes.Any(n => n.Contains("across its own body")));
        t.Check("across: the mouse is told the same for that hand", !LinkEngine.Reaches(right, through.WorldPos, 1f) && LinkEngine.AcrossBody(right, through.WorldPos, false) && LinkEngine.AcrossBody(right, place.WorldPos, false));
        t.Check("across: the left hand gets there, so the place stays in reach", LinkEngine.Reaches(left, place.WorldPos, 1f) && !LinkEngine.AcrossBody(left, place.WorldPos, false));

        left.Asked = Ask(b, "Head", ActKind.Tap);
        world.Run(20);
        t.Check("across: the left hand's pet on them goes ahead", left.Act != null || world.Engine.Landed.Count > 0);
        Finish(world, left);

        two.Place(new Vector3(-0.45f, 0f, 0f), 0f, 1f);
        world.Run(2);
        t.Check("across: on the right it is the other way round", LinkEngine.Reaches(right, place.WorldPos, 1f) && !LinkEngine.Reaches(left, place.WorldPos, 1f) && LinkEngine.AcrossBody(left, place.WorldPos, false));

        two.Place(new Vector3(0f, 0f, 0.45f), 180f, 1f);
        world.Run(2);
        var front = true;
        foreach (var spot in b.Spots.Where(s => s.Found && s.Setup.Name is "Head" or "Left shoulder" or "Right shoulder"))
            front &= !LinkEngine.AcrossBody(right, spot.WorldPos, false) && !LinkEngine.AcrossBody(left, spot.WorldPos, false);
        t.Check("across: right in front either hand goes to the head and to both shoulders", front);

        // Straight down the body there is no "round the body": a hand between its own legs lies a few centimetres to one side of a long line down from the chest. So the
        // further below the chest a point lies, the further past the middle it has to be to count as across.
        var middle = (right.ShoulderWorld + left.ShoulderWorld) * 0.5f;
        var toRight = Vector3.Normalize(right.ShoulderWorld - left.ShoulderWorld);
        var ahead = Vector3.Cross(Vector3.UnitY, toRight);
        Vector3 Past(float past, float down, float before) => middle - toRight * past - Vector3.UnitY * down + ahead * before;
        bool Across(HandState hand, Vector3 point) => LinkEngine.AcrossBody(hand, point, false);
        var (high, low) = (LinkEngine.AcrossBy(right, Past(0.04f, 0f, 0.06f)), LinkEngine.AcrossBy(right, Past(0.04f, 0.40f, 0.06f)));
        t.Check($"across: four centimetres past the middle is across for the right hand at the chest's own height ({high?.Sine:F2} of the way round) and for neither hand forty centimetres "
                + $"further down the body ({low?.Sine:F2}, {-(low?.Lateral ?? 0f) * 100f:F1} cm past the middle and {(low?.Forward ?? 0f) * 100f:F1} ahead); ten centimetres past it down there still is",
            Across(right, Past(0.04f, 0f, 0.06f)) && !Across(left, Past(0.04f, 0f, 0.06f)) && Across(left, Past(-0.04f, 0f, 0.06f)) && !Across(right, Past(0.04f, 0.40f, 0.06f))
            && !Across(left, Past(0.04f, 0.40f, 0.06f)) && !Across(left, Past(-0.04f, 0.40f, 0.06f)) && !Across(right, Past(-0.04f, 0.40f, 0.06f)) && Across(right, Past(0.10f, 0.40f, 0.03f))
            && Across(left, Past(-0.10f, 0.40f, 0.03f)));

        var ask = Ask(b, "Head", ActKind.Hold);
        right.Asked = ask;
        for (var frame = 0; frame < 60; frame++)
        {
            ask.Quiet = 0f;
            world.Frame();
        }

        var held = right.Act is { Phase: ActPhase.Held };
        two.Place(new Vector3(0.45f, 0f, 0f), 0f, 1f);
        for (var frame = 0; frame < 60; frame++)
        {
            ask.Quiet = 0f;
            world.Frame();
        }

        t.Check("across: a hold lets go when the other steps round to the far side", held && right.Act is null or { Phase: ActPhase.Return });
        t.Check("across: and the log says that was why", world.Notes.Any(n => n.Contains("lets go") && n.Contains("across its own body")) || world.Notes.Count(n => n.Contains("across its own body")) > 1);
    }

    private static void EmotesComeFirst(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.45f), 180f);
        var (world, a, b) = Facing(one, two);
        Allow(world, b, PartTemplates.Chest);
        var hand = a.Hands[Right];

        a.Emoting = true;
        world.Run(2);
        hand.Asked = Ask(b, "Left side of the chest", ActKind.Tap);
        world.Run(30);
        t.Check("emote: a character playing an emote does not pet meanwhile", hand.Act == null && world.Engine.Landed.Count == 0);
        a.Emoting = false;
        world.Run(2);

        var ask = Ask(b, "Left side of the chest", ActKind.Hold);
        hand.Asked = ask;
        for (var frame = 0; frame < 60; frame++)
        {
            ask.Quiet = 0f;
            world.Frame();
        }

        var held = hand.Act is { Phase: ActPhase.Held };
        a.Emoting = true;
        world.Frame();
        t.Check("emote: and one that begins during a hold has the hand let go", held && hand.Act is { Phase: ActPhase.Return });
    }

    private static void NotTooMany(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.45f), 180f);
        var (world, a, b) = Facing(one, two);
        Allow(world, b, PartTemplates.Shoulders);
        var landed = 0;
        for (var frame = 0; frame < 60; frame++)
        {
            foreach (var (index, place) in new[] { (Right, "Left shoulder"), (Left, "Right shoulder") })
            {
                if (a.Hands[index].Asked == null && a.Hands[index].Act is null or { Phase: ActPhase.Return })
                    a.Hands[index].Asked = Ask(b, place, ActKind.Tap);
            }

            world.Frame();
            landed += world.Engine.Landed.Count;
        }

        t.Check($"pace: however fast they are asked for, no more than {LinkEngine.ActsASecond} land in a second ({landed})", landed is > 1 and <= LinkEngine.ActsASecond);
    }

    private static void NoAdultBodies(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.45f), 180f);
        var (world, a, b) = Facing(one, two);
        Allow(world, b, PartTemplates.Chest);
        Allow(world, b, PartTemplates.Shoulders);
        PartTemplates.Set(b.Setup, PartTemplates.Chest, true);
        world.Run(1);
        var hand = a.Hands[Right];

        b.NoAdult = true;
        hand.Asked = Ask(b, "Left side of the chest", ActKind.Tap);
        world.Run(30);
        var refused = hand.Act == null && world.Engine.Landed.Count == 0;
        hand.Asked = Ask(b, "Left shoulder", ActKind.Tap);
        world.Run(3);
        t.Check("no adult: an adult place on such a body takes no pet, an everyday one still does", refused && hand.Act is { Kind: ActKind.Tap });
        Finish(world, hand);

        b.NoAdult = false;
        a.NoAdult = true;
        hand.Asked = Ask(b, "Left side of the chest", ActKind.Tap);
        world.Run(30);
        t.Check("no adult: nor does such a body's own hand pet an adult place", hand.Act == null && world.Engine.Landed.Count == 0);

        a.Setup.Hands![Right].Touch = true;
        a.Setup.Hands[Right].TouchDistance = 0.7f;
        world.Run(150);
        var reached = a.Hands[Right].Spot is { Adult: true };
        a.NoAdult = false;
        b.NoAdult = true;
        world.Run(150);
        var reachedOther = a.Hands[Right].Spot is { Adult: true };
        a.Setup.Hands[Right].Touch = false;
        a.Setup.Hands[Right].PinTo = "Two";
        a.Setup.Hands[Right].PinSpot = "Left side of the chest";
        a.Setup.Hands[Right].PinAdult = true;
        world.Run(150);
        var pinned = a.Hands[Right].PinOwner != null;
        b.NoAdult = false;
        world.Run(150);
        t.Check("no adult: no hand rests on an adult place of such a body, by reaching out or put there, nor does such a body's own hand; without the rule it does",
            !reached && !reachedOther && !pinned && a.Hands[Right].PinOwner is { Adult: true });

        // It is there already when one of the two is drawn as such a body from one frame to the next: held with the mouse, resting there by itself, put there.
        a.Setup.LeanOver = false;
        var late = new List<string>();
        foreach (var (how, small) in new[] { ("held", a), ("held", b), ("resting", a), ("resting", b), ("put there", a), ("put there", b) })
        {
            (hand.Asked, a.Setup.Hands[Right].Touch, a.Setup.Hands[Right].PinTo) = (null, how == "resting", how == "put there" ? "Two" : string.Empty);
            world.Run(200);
            var hold = Ask(b, "Left side of the chest", ActKind.Hold);
            for (var frame = 0; frame < 60; frame++)
            {
                if (how == "held")
                    (hand.Asked, hold.Quiet) = (hold, 0f);
                world.Frame();
            }

            var there = hand.Weight > 0.9f && (hand.Act?.Spot ?? hand.Spot ?? hand.PinOwner) is { Adult: true };
            small.NoAdult = true;
            world.Frame();

            // What gave under the hand swings back softly on a body that still takes part, and on the other one it is over as well.
            var (mine, theirs) = (one.PoseIsUntouched(out var first), two.PoseIsUntouched(out var second));
            if (!there || !mine || !theirs && small == b)
                late.Add($"{how}, {(small == a ? "the one whose hand it is" : "the other")}: there {there} {first} {second}");
            small.NoAdult = false;
        }

        t.Check($"no adult: a hand on an adult place is off it in the very frame in which one of the two becomes such a body ({(late.Count == 0 ? "held, resting there and put there" : string.Join("; ", late))})", late.Count == 0);

        using var plugBody = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var socketBody = FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.30f), 180f);
        var scene = new World();
        var p = scene.Add(plugBody, "Plug");
        var s = scene.Add(socketBody, "Socket");
        s.NoAdult = true;
        scene.Run(90);
        var withSmallSocket = p.Plugs[0].Target != null;
        s.NoAdult = false;
        p.NoAdult = true;
        scene.Run(90);
        var withSmallPlug = p.Plugs[0].Target != null;
        p.NoAdult = false;
        scene.Run(90);
        t.Check("no adult: a plug does not go to a socket on such a body, nor does such a body's own plug go anywhere; without the rule it does",
            !withSmallSocket && !withSmallPlug && p.Plugs[0].Target != null);
    }

    private static void PlacesThatGo(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.45f), 180f);
        var (world, a, b) = Facing(one, two);
        Allow(world, b, PartTemplates.Chest);
        var hand = a.Hands[Right];
        var ask = Ask(b, "Left side of the chest", ActKind.Hold);
        hand.Asked = ask;
        for (var frame = 0; frame < 60; frame++)
        {
            ask.Quiet = 0f;
            world.Frame();
        }

        var held = hand.Act is { Phase: ActPhase.Held };
        b.Setup = CharacterSetup.CreateDefault("Two");
        world.Run(2);
        t.Check("stale: when the place is gone from the other's setup, the act is over and nothing asks for it any more", held && hand.Act == null && hand.Asked == null);
        world.Run(120);
        t.Check("stale: and the arm is back where the animation has it", one.PoseIsUntouched(out _));
    }

    /// <summary> How far a bone is turned from where the animation has it, in degrees. </summary>
    private static float Turned(FakeCharacter body, string bone, int partial = 0)
    {
        var rest = body.Partials[partial].Bones[body.Partials[partial].IndexOf(bone)].Rot;
        return 2f * MathF.Acos(Math.Clamp(MathF.Abs(Quaternion.Dot(body.Now(bone, partial).Rot, rest)), 0f, 1f)) * 180f / MathF.PI;
    }

    /// <summary> Places that feel a hand more: one for adults, the ears and the tail. </summary>
    private static void TenderPlaces(T t)
    {
        const int Face = 1;
        (float Level, float Thigh, bool Touched, bool Hips, bool Said, bool Back) Held(bool reacts, bool reactions = true)
        {
            using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
            using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.45f), 180f);
            var (world, a, b) = Facing(one, two);
            world.Reactions = reactions;
            b.Setup.Reacts = reacts;
            Allow(world, b, PartTemplates.Chest);
            var hand = a.Hands[Right];
            var ask = Ask(b, "Left side of the chest", ActKind.Hold);
            hand.Asked = ask;
            for (var frame = 0; frame < 180; frame++)
            {
                ask.Quiet = 0f;
                world.Frame();
            }

            var seen = (b.React.Level, Turned(two, "j_asi_a_l"), b.React.Touched, b.React.Hips, world.Notes.Any(n => n.Contains("reacts to being touched")));
            Finish(world, hand);
            world.Run(300);
            return (seen.Level, seen.Item2, seen.Touched, seen.Hips, seen.Item5, b.React.Level == 0f && one.PoseIsUntouched(out _) && two.PoseIsUntouched(out _));
        }

        var held = Held(reacts: true);
        t.Check($"tender: held at a place for adults, a body reacts as to something in it, by half at the most ({held.Level:F2}), without the hips (thighs {held.Thigh:F2} degrees), and the log says so",
            held is { Level: > 0.2f, Touched: true, Hips: false, Said: true } && held.Level <= LinkEngine.TouchReacts + 0.02f && held.Thigh < 0.01f);
        t.Check("tender: let go, it settles, and no bone holds anything of it", held.Back);
        var still = Held(reacts: false);
        var older = Held(reacts: true, reactions: false);
        t.Check($"tender: not with \"Reacts\" off in its setup ({still.Level:F2}), nor with the reactions off ({older.Level:F2})", still.Level == 0f && still.Thigh < 0.01f && older.Level == 0f && older.Thigh < 0.01f);

        {
            using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
            using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.45f), 180f);
            var (world, a, b) = Facing(one, two);
            world.Reactions = true;
            Allow(world, b, PartTemplates.Ears);
            var hand = a.Hands[Right];
            hand.Asked = Ask(b, "Left ear", ActKind.Tap);
            var (ear, brow, shiver, early) = (0f, 0f, 0f, false);
            var landed = false;
            for (var frame = 0; frame < 400; frame++)
            {
                world.Frame();
                landed |= world.Engine.Landed.Count > 0;
                early |= !landed && (Turned(two, "j_mimi_l", Face) > 0.01f || b.React.Shiver > 0f);
                ear = MathF.Max(ear, MathF.Min(Turned(two, "j_mimi_l", Face), Turned(two, "j_mimi_r", Face)));
                brow = MathF.Max(brow, b.React.Pleased);
                shiver = MathF.Max(shiver, b.React.Shiver);
            }

            t.Check($"tender: a pet on an ear: nothing before it lands; then both ears fold and flick ({ear:F1} degrees), the face is pleased ({brow:F2}) and a shiver goes through ({shiver:F2})",
                landed && !early && ear is > 2f and < 16f && brow is > 0.15f and <= 0.71f && shiver > 0.3f);
            t.Check("tender: afterwards the ears and the face are as the animation has them", hand.Act == null && b.EarsFelt == 0f && b.React.Pleased < 1e-3f && two.PoseIsUntouched(out _));
        }

        {
            using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
            using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.55f), 0f);
            var (world, a, b) = Facing(one, two);
            world.Reactions = true;
            Allow(world, b, PartTemplates.Tail);
            var hand = a.Hands[Right];
            hand.Asked = Ask(b, "Tail", ActKind.Tap);
            var (root, tip) = (0f, 0f);
            var rest = (Root: two.WorldNow("n_sippo_b"), Tip: two.WorldNow("n_sippo_e"));
            for (var frame = 0; frame < 400; frame++)
            {
                world.Frame();
                root = MathF.Max(root, MathF.Abs((two.WorldNow("n_sippo_b") - rest.Root).X));
                tip = MathF.Max(tip, MathF.Abs((two.WorldNow("n_sippo_e") - rest.Tip).X));
            }

            t.Check($"tender: a pet on the tail: it sways, {tip * 1000f:F0} mm at its tip and {root * 1000f:F0} mm near its root, and is still again afterwards",
                tip is > 0.004f and < 0.06f && tip > 2f * root && b.TailFelt == 0f && two.PoseIsUntouched(out _));
        }
    }

    /// <summary> The leg below the knee is a place of its own, between the thigh and the foot: a hand takes hold there, and slides down the whole leg. </summary>
    private static void DownTheLeg(T t)
    {
        using var one = FakeCharacter.Seated(Vector3.Zero, 0f);
        using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.45f), 180f);
        var (world, a, b) = Facing(one, two);
        foreach (var template in new[] { PartTemplates.Thighs, PartTemplates.LowerLegs, PartTemplates.Feet })
            Allow(world, b, template);
        world.Run(1);

        var (thigh, leg, foot) = (b.Spots.First(s => s.Setup.Name == "Left thigh"), b.Spots.First(s => s.Setup.Name == "Left lower leg"), b.Spots.First(s => s.Setup.Name == "Left foot"));
        t.Check($"leg: the lower leg lies between the thigh and the foot ({thigh.WorldPos.Y * 100f:F0}, {leg.WorldPos.Y * 100f:F0} and {foot.WorldPos.Y * 100f:F0} cm up), on the outside of the leg",
            leg.Found && leg.WorldPos.Y < thigh.WorldPos.Y - 0.15f && leg.WorldPos.Y > foot.WorldPos.Y + 0.1f && MathF.Sign(leg.WorldOut.X) == MathF.Sign(thigh.WorldOut.X));
        t.Check("leg: on the skin's map the thigh goes on to the lower leg and that to the foot, each on its own side; the thigh does not go straight to the foot",
            SkinMap.NextTo(PartTemplates.Thighs, PartTemplates.LowerLegs, true) && SkinMap.NextTo(PartTemplates.LowerLegs, PartTemplates.Feet, true)
            && !SkinMap.NextTo(PartTemplates.Thighs, PartTemplates.LowerLegs, false) && !SkinMap.NextTo(PartTemplates.Thighs, PartTemplates.Feet, true));

        var map = new SkinMap();
        map.Build(b.Spots, s => s.Setup.Grab);
        var node = map.IndexOf(thigh);
        var down = leg.WorldPos - thigh.WorldPos;
        var half = node >= 0 ? map.At(node, new Vector2(Vector3.Dot(down, map.Nodes[node].Across), Vector3.Dot(down, map.Nodes[node].Along)) * 0.5f) : null;
        t.Check($"leg: halfway down from the thigh to the lower leg there is skin under a hand ({(half is { } h ? Vector3.Distance(h.At, (thigh.WorldPos + leg.WorldPos) * 0.5f) * 100f : -1f):F1} cm from the middle between them)",
            half is { } at && Vector3.Distance(at.At, (thigh.WorldPos + leg.WorldPos) * 0.5f) < 0.06f);

        var hand = a.Hands[Right];
        var ask = Ask(b, "Left lower leg", ActKind.Hold);
        hand.Asked = ask;
        for (var frame = 0; frame < 150; frame++)
        {
            ask.Quiet = 0f;
            world.Frame();
        }

        var gap = Vector3.Distance(hand.ShownGripWorld, leg.WorldPos);
        t.Check($"leg: a hand takes hold of the lower leg, leaning over for it ({a.Lean.Length() * 180f / MathF.PI:F0} degrees), and is on it ({gap * 100f:F1} cm from its middle)",
            hand.Act is { Phase: ActPhase.Held } && ReferenceEquals(hand.Act.Spot, leg) && gap < 0.06f && !world.Notes.Any(n => n.Contains("does not take hold")));
        Finish(world, hand);
        world.Run(300);
        t.Check("leg: let go, both are as the animation has them", one.PoseIsUntouched(out _) && two.PoseIsUntouched(out _));
    }

    private static void WhatTravels(T t)
    {
        var setup = CharacterSetup.CreateDefault("Someone");
        PartTemplates.SetAllow(setup, PartTemplates.Ears, Deform.Allow.Grab, true);
        PartTemplates.Set(setup, PartTemplates.Waist, true);
        PartTemplates.SetAllow(setup, PartTemplates.Waist, Deform.Allow.Pet, true);
        PartTemplates.SetAllow(setup, PartTemplates.Chest, Deform.Allow.Pet, true);
        setup.Give = 1.25f;
        setup.Watched = false;
        var ok = ShareCode.TryDecode(ShareCode.EncodeForPairs(setup), out var sent, out _);
        var spots = sent.Spots ?? [];
        t.Check("travels: a place made only for taking hold is not one a hand may rest on, here or at the other end",
            ok && !PartTemplates.IsOn(setup, PartTemplates.Ears) && PartTemplates.IsOffered(setup, PartTemplates.Ears)
            && spots.Where(s => s.Template == PartTemplates.Ears).All(s => !s.Enabled && s.Grab && !s.Pet) && spots.Count(s => s.Template == PartTemplates.Ears) == 2);
        t.Check("travels: places a hand may rest on go first, so a plugin that keeps only so many loses none of them",
            spots.Count == 6 && spots[0].Enabled && spots[1].Enabled && spots.Skip(2).All(s => !s.Enabled) && spots[0].Pet);
        t.Check("travels: the owner's limits go along, and what is done to them is always seen by their other pairs nearby", MathF.Abs(sent.Give - 1.25f) < 1e-6f && sent.Watched);

        var json = CodeJson(ShareCode.EncodeForPairs(setup));
        t.Check("travels: older plugins read where a hand may pet as before, and that a slap lands no firmer than a pet",
            json.Contains("\"Slap\":true") && !json.Contains("\"Pet\"") && json.Contains($"\"SlapMost\":{ShareCode.OldSlapMost.ToString(System.Globalization.CultureInfo.InvariantCulture)}"));

        ok = ShareCode.TryDecode(ShareCode.EncodeForPairs(setup, adult: false), out sent, out _);
        t.Check("travels: with adult content off, an adult place does not go out, whatever it was switched on for",
            ok && (sent.Spots ?? []).All(s => !PartTemplates.IsAdult(s.Template)) && (sent.Spots ?? []).Count == 4);

        var old = CharacterSetup.CreateDefault("Old");
        old.Sanitize();
        t.Check("travels: a setup from before grabbing allows none of it", (old.Spots ?? []).All(s => !s.Grab && !s.Pet) && old.Give == 1f && old.Watched);

        var odd = new CharacterSetup { Give = 40f };
        odd.Sanitize();
        t.Check("travels: values that make no sense are put right", odd.Give == 1.5f);

        var all = CharacterSetup.CreateDefault("All");
        foreach (var template in PartTemplates.Spots)
        {
            PartTemplates.Set(all, template.Id, true);
            PartTemplates.SetAllow(all, template.Id, Deform.Allow.Grab, true);
            PartTemplates.SetAllow(all, template.Id, Deform.Allow.Pet, true);
        }

        all.Sanitize();
        t.Check($"travels: every ready-made place fits a setup, switched on for everything ({all.Spots!.Count} of {CharacterSetup.MaxSpots})",
            all.Spots.Count == 34 && all.Spots.All(s => (s.Enabled || PartTemplates.Find(s.Template) is { Rests: false }) && s.Grab && s.Pet) && PartTemplates.Spots.All(p => PartTemplates.Allows(all, p.Id, Deform.Allow.Grab)));
    }

    /// <summary> What a setup code carries, as the text inside it. </summary>
    private static string CodeJson(string code)
    {
        using var input = new System.IO.Compression.DeflateStream(new System.IO.MemoryStream(Convert.FromBase64String(code[(code.IndexOf(':') + 1)..])), System.IO.Compression.CompressionMode.Decompress);
        using var reader = new System.IO.StreamReader(input);
        return reader.ReadToEnd();
    }

    /// <summary> A setup code holding this text, as any plugin would make it. </summary>
    private static string CodeOf(string json)
    {
        using var packed = new System.IO.MemoryStream();
        using (var deflate = new System.IO.Compression.DeflateStream(packed, System.IO.Compression.CompressionLevel.SmallestSize, leaveOpen: true))
            deflate.Write(System.Text.Encoding.UTF8.GetBytes(json));
        return "ENT1:" + Convert.ToBase64String(packed.ToArray());
    }

    /// <summary> Settings and codes saved before slapping was taken out: a hardest slap, and places switched on for pats and slaps. </summary>
    private static void OldSlapSettings(T t)
    {
        const string old = """
            {"Name":"Old","SlapMost":0.9,"Give":1.2,"Spots":[{"Name":"Left shoulder","Template":"spot.shoulders","Bone":"j_sako_l","Enabled":true,"Grab":false,"Slap":true}]}
            """;

        var saved = Newtonsoft.Json.JsonConvert.DeserializeObject<CharacterSetup>(old)!;
        saved.Sanitize();
        var spot = saved.Spots![0];
        var again = Newtonsoft.Json.JsonConvert.SerializeObject(saved);
        t.Check("old settings: a setup saved with a hardest slap still loads, and a place that allowed pats and slaps allows pets",
            saved.Name == "Old" && MathF.Abs(saved.Give - 1.2f) < 1e-6f && spot.Pet && !spot.Grab && spot.Enabled);
        t.Check("old settings: and it is saved under the same name, so an older plugin reads it as before", again.Contains("\"Slap\":true") && !again.Contains("SlapMost"));

        var ok = ShareCode.TryDecode(CodeOf(old), out var pasted, out _);
        t.Check($"old settings: an older plugin's code with a hardest slap reads as well, its pat places as pet places",
            ok && pasted.Spots is [{ Pet: true, Grab: false }] && MathF.Abs(pasted.Give - 1.2f) < 1e-6f);
    }
}
