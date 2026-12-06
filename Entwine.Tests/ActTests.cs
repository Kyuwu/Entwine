using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary>
/// Grabbing, slapping and patting: a hand doing something to a place on another body because its player says so.
/// "One" stands at the origin facing +Z; "Two", a body with soft parts, stands in front of it facing back, or with
/// its back to it. What may be done where is Two's to say, and the checks start there.
/// </summary>
internal static class ActTests
{
    private const int Right = 0;
    private const int Left = 1;
    private static int serial;

    public static void Run(T t)
    {
        OnlyWhereAllowed(t);
        ASlap(t);
        NoHarderThanAllowed(t);
        TakesAHoldingHandAtOnce(t);
        APlacedHandGoesBack(t);
        AHold(t);
        LeansOverForALowPlace(t);
        OutOfReach(t);
        NotBehindTheBack(t);
        NotAcrossTheBody(t);
        EmotesComeFirst(t);
        NotTooMany(t);
        NoAdultBodies(t);
        PlacesThatGo(t);
        WhatTravels(t);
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
        b.Setup.SlapMost = 1f;
        foreach (var hand in b.Setup.Hands!)
            hand.Enabled = false;
        return (world, a, b);
    }

    private static ActAsk Ask(Member target, string place, ActKind kind, float strength = 0.6f, Vector2 way = default, Vector3 pull = default)
        => new() { Serial = ++serial, Kind = kind, Target = target, Spot = target.Spots.First(s => s.Setup.Name == place), Strength = strength, Way = way, Pull = pull };

    private static void Allow(World world, Member member, string template, bool grab = true, bool slap = true)
    {
        PartTemplates.SetAllow(member.Setup, template, Deform.Allow.Grab, grab);
        PartTemplates.SetAllow(member.Setup, template, Deform.Allow.Slap, slap);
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

        // A place a hand may rest on is not thereby one to slap or grab.
        PartTemplates.Set(b.Setup, PartTemplates.Shoulders, true);
        world.Run(2);
        var hand = a.Hands[Right];
        hand.Asked = Ask(b, "Left shoulder", ActKind.Tap);
        world.Run(30);
        t.Check("acts: a place only switched on for resting takes no tap", hand.Act == null && hand.Asked == null && world.Engine.Landed.Count == 0 && one.PoseIsUntouched(out _) && two.PoseIsUntouched(out _));

        hand.Asked = Ask(b, "Left shoulder", ActKind.Hold);
        world.Run(30);
        t.Check("acts: nor a hold", hand.Act == null && one.PoseIsUntouched(out _));

        // Slaps on, grabs off: the one goes, the other does not.
        Allow(world, b, PartTemplates.Shoulders, grab: false, slap: true);
        hand.Asked = Ask(b, "Left shoulder", ActKind.Hold);
        world.Run(2);
        var held = hand.Act != null;
        hand.Asked = Ask(b, "Left shoulder", ActKind.Tap);
        world.Run(2);
        t.Check("acts: with pats switched on there and holds not, a tap begins and a hold does not", !held && hand.Act is { Kind: ActKind.Tap });
        Finish(world, hand);

        // The feature's own switch.
        world.Engine.AllowActs = false;
        hand.Asked = Ask(b, "Left shoulder", ActKind.Tap);
        world.Run(30);
        t.Check("acts: with grabbing and slapping switched off, nothing begins", hand.Act == null && one.PoseIsUntouched(out _));
        world.Engine.AllowActs = true;

        // Only the pairs may: the user's choice of who their own parts link with counts here too.
        world.Engine.LinkWith = LinkWith.PairsOnly;
        b.Kin = Kin.Other;
        hand.Asked = Ask(b, "Left shoulder", ActKind.Tap);
        world.Run(30);
        t.Check("acts: nor with somebody the user's own parts do not link with", hand.Act == null);
    }

    private static void ASlap(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.45f), 180f);
        var (world, a, b) = Facing(one, two);
        Allow(world, b, PartTemplates.Chest);
        var hand = a.Hands[Right];
        var place = b.Spots.First(s => s.Setup.Name == "Left side of the chest");
        var chestBefore = two.WorldNow("j_mune_l");

        hand.Asked = Ask(b, "Left side of the chest", ActKind.Slap, 0.8f, new Vector2(1f, 0f));
        world.Frame();
        t.Check("slap: the hand is the act's from the first frame", hand.Use == HandUse.Act && hand.Act is { Phase: ActPhase.Back } && LinkEngine.Owner(hand) == HandUse.Act);

        // Until it lands the body does not move; when it lands the palm is at the skin.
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
                palmGap = Vector3.Distance(hand.ShownGripWorld, place.WorldPos + place.WorldOut * (HandShape.HalfThickness * hand.PalmLength));
            }

            var off = Vector3.Distance(two.WorldNow("j_mune_l"), chestBefore);
            if (landedAt < 0 && off > 1e-5f)
                movedEarly = true;
            furthest = MathF.Max(furthest, off);
        }

        t.Check($"slap: it lands once, within half a second, wind-up and all (frame {landedAt}), with the palm at the skin ({palmGap * 100f:F1} cm off)", landedAt is > 8 and < 30 && palmGap < 0.03f);
        t.Check("slap: nothing on the body moves before it lands", !movedEarly);
        t.Check($"slap: what is soft there swings ({furthest * 100f:F1} cm at the most), no further than it gives", furthest is > 0.005f and < 0.08f);
        t.Near("slap: as hard as it was asked for, where the owner allows that much", strength, 0.8f, 1e-4f);
        t.Check("slap: the body felt it", b.SlapPeak > 0.7f);

        world.Run(240);
        t.Check("slap: afterwards the hand is free and back where the animation has it, and the body has come to rest",
            hand.Act == null && hand.Use == HandUse.None && hand.Weight == 0f && b.Give.Count == 0 && a.Lean == Vector3.Zero && !world.Engine.HasWeight);
        world.Frame();
        t.Check("slap: and no bone holds anything of it", one.PoseIsUntouched(out var first) && two.PoseIsUntouched(out var second));

        // Where the pose is kept between frames, as under a posing tool, nothing adds up either.
        world.Regenerate = false;
        hand.Asked = Ask(b, "Left side of the chest", ActKind.Slap, 0.8f);
        world.Run(400);
        world.Regenerate = true;
        world.Enabled = false;
        world.Run(3);
        world.Enabled = true;
        t.Check("slap: with poses kept between frames, the swing does not add up", one.PoseIsUntouched(out _) && two.PoseIsUntouched(out _) && b.Give.Count == 0);
    }

    private static void NoHarderThanAllowed(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.45f), 180f);
        var (world, a, b) = Facing(one, two);
        Allow(world, b, PartTemplates.Chest);
        b.Setup.SlapMost = 0.3f;
        var hand = a.Hands[Right];
        hand.Asked = Ask(b, "Left side of the chest", ActKind.Slap, 1f);
        var strength = -1f;
        for (var frame = 0; frame < 120 && strength < 0f; frame++)
        {
            world.Frame();
            if (world.Engine.Landed.Count > 0)
                strength = world.Engine.Landed[0].Strength;
        }

        t.Near("limit: a full slap lands as the hardest the body's owner allows", strength, 0.3f, 1e-4f);

        // A tap is always a tap.
        Finish(world, hand);
        b.Setup.SlapMost = 1f;
        hand.Asked = Ask(b, "Left side of the chest", ActKind.Tap, 1f);
        strength = -1f;
        for (var frame = 0; frame < 120 && strength < 0f; frame++)
        {
            world.Frame();
            if (world.Engine.Landed.Count > 0)
                strength = world.Engine.Landed[0].Strength;
        }

        t.Check($"limit: a tap is light however hard it was asked for ({strength:F2})", strength is > 0f and <= 0.25f);
    }

    private static void TakesAHoldingHandAtOnce(T t)
    {
        // The two hold hands: One's right, Two's left. Then One slaps Two's chest with the hand that holds.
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
        hand.Asked = Ask(b, "Left side of the chest", ActKind.Slap, 0.7f);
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

        // Pulled up, by more than it gives.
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

        // Let go: the hand comes back, and the skin swings back to where it was.
        hand.Asked = null;
        world.Frame();
        var letGo = hand.Act is { Phase: ActPhase.Return };
        world.Run(300);
        t.Check("hold: let go, the hand comes away and the skin swings back to rest",
            letGo && hand.Act == null && b.Give.Count == 0 && b.GrabbedLevel == 0f && Vector3.Distance(two.WorldNow("j_mune_l"), rest) < 1e-5f);

        // Nobody says so any more, as when a pair's plugin goes quiet: it ends by itself.
        hand.Asked = Ask(b, "Left side of the chest", ActKind.Hold);
        world.Run((int)(60 * (LinkEngine.HoldQuietMost - 0.5f)));
        var still = hand.Act is { Phase: ActPhase.Held };
        world.Run(60);
        t.Check("hold: one nobody speaks for any more lets go by itself after a few seconds", still && hand.Act is null or { Phase: ActPhase.Return });
        world.Run(120);

        // The place is switched off while it is held.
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
        // Two has its back to One, a step ahead: a buttock is lower than a straight arm gets from the shoulder.
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.36f), 0f);
        var (world, a, b) = Facing(one, two);
        Allow(world, b, PartTemplates.Butt);
        var hand = a.Hands[Right];
        var place = b.Spots.First(s => s.Setup.Name == "Right buttock");
        var straight = Vector3.Distance(hand.ShoulderWorld, place.WorldPos);

        hand.Asked = Ask(b, "Right buttock", ActKind.Slap, 0.7f);
        var leaned = 0f;
        var landed = false;
        for (var frame = 0; frame < 120; frame++)
        {
            world.Frame();
            leaned = MathF.Max(leaned, a.Lean.Length() * 180f / MathF.PI);
            landed |= world.Engine.Landed.Count > 0;
        }

        t.Check($"lean: a place {straight * 100f:F0} cm from the shoulder, past the arm's {hand.ReachWorld * 100f:F0} cm, is reached by leaning over ({leaned:F0} degrees), and the slap lands",
            straight > hand.ReachWorld && leaned is > 3f and <= LinkEngine.LeanMost + 0.01f && landed);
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
        hand.Asked = Ask(b, "Left side of the chest", ActKind.Slap);
        world.Run(30);
        t.Check("reach: a place too far off is not slapped, and nothing moves", hand.Act == null && one.PoseIsUntouched(out _));

        // Walking up later does not bring an old click back.
        two.Place(new Vector3(0f, 0f, 0.45f), 180f, 1f);
        world.Run(60);
        t.Check("reach: and the click is not kept for when the two are close", hand.Act == null && hand.Asked == null && world.Engine.Landed.Count == 0 && one.PoseIsUntouched(out _));

        // A hold whose place is carried off lets go.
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
    }

    /// <summary> Seen in the game: a pet on somebody standing behind, the arm bent back over its own shoulder. An arm does not go there. </summary>
    private static void NotBehindTheBack(T t)
    {
        // Two stands right behind One, well within an arm's length.
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.Soft(new Vector3(0f, 0f, -0.40f), 0f);
        var (world, a, b) = Facing(one, two);
        Allow(world, b, PartTemplates.Shoulders);
        Allow(world, b, PartTemplates.Head);
        var hand = a.Hands[Right];
        var place = b.Spots.First(s => s.Setup.Name == "Head");
        var near = Vector3.Distance(hand.ShoulderWorld, place.WorldPos) < hand.ReachWorld;

        foreach (var kind in new[] { ActKind.Tap, ActKind.Slap, ActKind.Hold })
        {
            hand.Asked = Ask(b, "Head", kind);
            world.Run(30);
            t.Check($"behind: no {kind.ToString().ToLowerInvariant()} on somebody standing behind, however near, and nothing moves",
                near && hand.Act == null && world.Engine.Landed.Count == 0 && one.PoseIsUntouched(out _));
        }

        t.Check("behind: and the log says why", world.Notes.Any(n => n.Contains("behind its own back")));
        t.Check("behind: the mouse is told the same, so nothing there lights up as in reach", !LinkEngine.Reaches(hand, place.WorldPos, 1f));

        // In front, and out to the hand's own side, it is as before.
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

        // A hold on somebody who then steps round behind lets go.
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

    /// <summary> Asked for by the user: the right hand is not for somebody on the left, where the arm would go through its own body; nor the left for the right. </summary>
    private static void NotAcrossTheBody(T t)
    {
        // Two stands right beside One, on the left hand's side, well within an arm's length of both shoulders.
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.Soft(new Vector3(0.45f, 0f, 0f), 0f);
        var (world, a, b) = Facing(one, two);
        Allow(world, b, PartTemplates.Shoulders);
        Allow(world, b, PartTemplates.Head);
        var (right, left) = (a.Hands[Right], a.Hands[1 - Right]);
        var place = b.Spots.First(s => s.Setup.Name == "Head");

        // Their near shoulder is within the right arm's length, straight through One's own chest.
        var through = b.Spots.First(s => s.Setup.Name == "Right shoulder");
        var near = Vector3.Distance(right.ShoulderWorld, through.WorldPos) < right.ReachWorld;

        foreach (var kind in new[] { ActKind.Tap, ActKind.Slap, ActKind.Hold })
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

        // The other way round: on the right, it is the right hand's and not the left's.
        two.Place(new Vector3(-0.45f, 0f, 0f), 0f, 1f);
        world.Run(2);
        t.Check("across: on the right it is the other way round", LinkEngine.Reaches(right, place.WorldPos, 1f) && !LinkEngine.Reaches(left, place.WorldPos, 1f) && LinkEngine.AcrossBody(left, place.WorldPos, false));

        // Right in front, either hand goes, also to the far shoulder.
        two.Place(new Vector3(0f, 0f, 0.45f), 180f, 1f);
        world.Run(2);
        var front = true;
        foreach (var spot in b.Spots.Where(s => s.Found && s.Setup.Name is "Head" or "Left shoulder" or "Right shoulder"))
            front &= !LinkEngine.AcrossBody(right, spot.WorldPos, false) && !LinkEngine.AcrossBody(left, spot.WorldPos, false);
        t.Check("across: right in front either hand goes to the head and to both shoulders", front);

        // A hold on somebody who then steps round to the other side lets go.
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
        hand.Asked = Ask(b, "Left side of the chest", ActKind.Slap);
        world.Run(30);
        t.Check("emote: a character playing an emote does not slap meanwhile", hand.Act == null && world.Engine.Landed.Count == 0);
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
            // Both hands, asked again and again as fast as they are free.
            foreach (var (index, place) in new[] { (Right, "Left shoulder"), (Left, "Right shoulder") })
            {
                if (a.Hands[index].Asked == null && a.Hands[index].Act is null or { Phase: ActPhase.Return })
                    a.Hands[index].Asked = Ask(b, place, ActKind.Tap);
            }

            world.Frame();
            landed += world.Engine.Landed.Count;
        }

        t.Check($"pace: however fast they are asked for, no more than {LinkEngine.SlapsASecond} land in a second ({landed})", landed is > 1 and <= LinkEngine.SlapsASecond);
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

        // A body that takes no part in anything for adults: not as the one touched...
        b.NoAdult = true;
        hand.Asked = Ask(b, "Left side of the chest", ActKind.Slap);
        world.Run(30);
        var refused = hand.Act == null && world.Engine.Landed.Count == 0;
        hand.Asked = Ask(b, "Left shoulder", ActKind.Tap);
        world.Run(3);
        t.Check("no adult: an adult place on such a body takes no slap, an everyday one still takes a tap", refused && hand.Act is { Kind: ActKind.Tap });
        Finish(world, hand);

        // ...nor as the one touching.
        b.NoAdult = false;
        a.NoAdult = true;
        hand.Asked = Ask(b, "Left side of the chest", ActKind.Slap);
        world.Run(30);
        t.Check("no adult: nor does such a body's own hand slap an adult place", hand.Act == null && world.Engine.Landed.Count == 0);

        // The same for resting hands: reaching out, and a hand the user put there.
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

        // Plugs and sockets.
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

        // A pair's setup comes as a fresh copy; this one no longer has the place at all.
        var held = hand.Act is { Phase: ActPhase.Held };
        b.Setup = CharacterSetup.CreateDefault("Two");
        world.Run(2);
        t.Check("stale: when the place is gone from the other's setup, the act is over and nothing asks for it any more", held && hand.Act == null && hand.Asked == null);
        world.Run(120);
        t.Check("stale: and the arm is back where the animation has it", one.PoseIsUntouched(out _));
    }

    private static void WhatTravels(T t)
    {
        // What may be done where, and the owner's limits, go to pairs; places a hand may rest on go first.
        var setup = CharacterSetup.CreateDefault("Someone");
        PartTemplates.SetAllow(setup, PartTemplates.Ears, Deform.Allow.Grab, true);
        PartTemplates.Set(setup, PartTemplates.Waist, true);
        PartTemplates.SetAllow(setup, PartTemplates.Waist, Deform.Allow.Slap, true);
        PartTemplates.SetAllow(setup, PartTemplates.Chest, Deform.Allow.Slap, true);
        setup.SlapMost = 0.35f;
        setup.Give = 1.25f;
        setup.Watched = false;
        var ok = ShareCode.TryDecode(ShareCode.EncodeForPairs(setup), out var sent, out _);
        var spots = sent.Spots ?? [];
        t.Check("travels: a place made only for taking hold is not one a hand may rest on, here or at the other end",
            ok && !PartTemplates.IsOn(setup, PartTemplates.Ears) && PartTemplates.IsOffered(setup, PartTemplates.Ears)
            && spots.Where(s => s.Template == PartTemplates.Ears).All(s => !s.Enabled && s.Grab && !s.Slap) && spots.Count(s => s.Template == PartTemplates.Ears) == 2);
        t.Check("travels: places a hand may rest on go first, so a plugin that keeps only so many loses none of them",
            spots.Count == 6 && spots[0].Enabled && spots[1].Enabled && spots.Skip(2).All(s => !s.Enabled) && spots[0].Slap);
        t.Check("travels: the owner's limits go along", MathF.Abs(sent.SlapMost - 0.35f) < 1e-6f && MathF.Abs(sent.Give - 1.25f) < 1e-6f && !sent.Watched);

        ok = ShareCode.TryDecode(ShareCode.EncodeForPairs(setup, adult: false), out sent, out _);
        t.Check("travels: with adult content off, an adult place does not go out, whatever it was switched on for",
            ok && (sent.Spots ?? []).All(s => !PartTemplates.IsAdult(s.Template)) && (sent.Spots ?? []).Count == 4);

        // A setup from before all this has none of it, and starts from the usual.
        var old = CharacterSetup.CreateDefault("Old");
        old.Sanitize();
        t.Check("travels: a setup from before grabbing allows none of it", (old.Spots ?? []).All(s => !s.Grab && !s.Slap) && old.SlapMost == 0.6f && old.Give == 1f && old.Watched);

        // Nonsense is put right.
        var odd = new CharacterSetup { SlapMost = float.NaN, Give = 40f };
        odd.Sanitize();
        t.Check("travels: values that make no sense are put right", odd.SlapMost == 0.6f && odd.Give == 1.5f);

        // Every place there is fits a setup.
        var all = CharacterSetup.CreateDefault("All");
        foreach (var template in PartTemplates.Spots)
        {
            PartTemplates.Set(all, template.Id, true);
            PartTemplates.SetAllow(all, template.Id, Deform.Allow.Grab, true);
            PartTemplates.SetAllow(all, template.Id, Deform.Allow.Slap, true);
        }

        all.Sanitize();
        t.Check($"travels: every ready-made place fits a setup, switched on for everything ({all.Spots!.Count} of {CharacterSetup.MaxSpots})",
            all.Spots.Count == 27 && all.Spots.All(s => s.Enabled && s.Grab && s.Slap) && PartTemplates.Spots.All(p => PartTemplates.Allows(all, p.Id, Deform.Allow.Grab)));
    }
}
