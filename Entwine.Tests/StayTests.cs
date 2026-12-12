using System;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary>
/// Links that start and end when they should: somebody walking past is not grabbed, an arm swung out for a
/// moment does not drop a hold, and the user's character links only with the people the user allows.
/// </summary>
internal static class StayTests
{
    private const int Right = 0;
    private const int Left = 1;

    public static void Run(T t)
    {
        PasserByHands(t);
        PasserByPlug(t);
        SwingKeepsHold(t);
        LongSwingLetsGo(t);
        WalkingApartLetsGo(t);
        WhoCanLink(t);
        HoldingSwitch(t);
    }

    /// <summary> Holding hands switched off for one character, on its Touch card, with the rest of the hands left on. </summary>
    private static void HoldingSwitch(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(-0.60f, 0, 0), 0f);
        var world = new World { HandsEnabled = true, PlainHands = true };
        var a = world.Add(one, "One");
        var b = world.Add(two, "Two");
        world.Run(120);
        t.Check("holding switch: on, the two hold hands", ReferenceEquals(a.Hands[Right].Partner, b.Hands[Left]) && a.Hands[Right].Weight == 1f);

        a.Setup.Holding = false;
        world.Run(120);
        t.Check("holding switch: off for one of them, they let go and nobody holds", a.Hands.TrueForAll(h => h.Partner == null) && b.Hands.TrueForAll(h => h.Partner == null) && one.PoseIsUntouched(out _));

        var sent = ShareCode.TryDecode(ShareCode.EncodeForPairs(a.Setup), out var arrived, out _) && !arrived.Holding;
        var old = ShareCode.TryDecode(ShareCode.EncodeForPairs(CharacterSetup.CreateDefault("Someone")), out var fresh, out _) && fresh.Holding;
        t.Check("holding switch: it goes to pairs, and a setup that says nothing about it holds hands as before", sent && old);

        a.Setup.Holding = true;
        world.Run(120);
        t.Check("holding switch: on again, they hold again", ReferenceEquals(a.Hands[Right].Partner, b.Hands[Left]));
    }

    /// <summary> Seen in the game: hands grabbing for a moment as somebody walked past. </summary>
    private static void PasserByHands(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(-0.60f, 0, 1.2f), 0f);
        var world = new World { HandsEnabled = true, PlainHands = true };
        var a = world.Add(one, "One");
        world.Add(two, "Two");

        // Walks past at a walking pace, 2.4 m/s, the two hands passing within a few centimetres of each other.
        var most = 0f;
        for (var k = 0; k <= 60; k++)
        {
            two.Place(new Vector3(-0.60f, 0, 1.2f - 2.4f * k / 60f), 0f, 1f);
            world.Frame();
            most = MathF.Max(most, a.Hands[Right].Weight);
        }

        t.Check($"passer-by: hands that only pass each other do not take hold ({world.Notes.Count(n => n.Contains(" takes "))} takes, strongest hold {most:F2})",
            world.Notes.All(n => !n.Contains(" takes ")) && most == 0f && one.PoseIsUntouched(out _));

        // Somebody who stops next to them is taken by the hand, after a moment.
        two.Place(new Vector3(-0.60f, 0, 0f), 0f, 1f);
        var frames = 0;
        while (frames < 120 && a.Hands[Right].Partner == null)
        {
            world.Frame();
            frames++;
        }

        t.Check($"passer-by: who stays close is taken by the hand after a moment ({frames / 60f:F2} s)",
            a.Hands[Right].Partner != null && frames >= (int)(LinkEngine.TakeAfter * 60f) && frames <= (int)(LinkEngine.TakeAfter * 60f) + 3);
    }

    /// <summary> Seen in the game: a plug linking for a fifth of a second as somebody walked past. </summary>
    private static void PasserByPlug(T t)
    {
        using var plugBody = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var socketBody = FakeCharacter.WithSockets(new Vector3(-1.2f, 0.05f, 0.18f), 180f);
        var world = new World();
        var a = world.Add(plugBody, "A");
        world.Add(socketBody, "B");

        var most = 0f;
        for (var k = 0; k <= 60; k++)
        {
            socketBody.Place(new Vector3(-1.2f + 2.4f * k / 60f, 0.05f, 0.18f), 180f, 1f);
            world.Frame();
            most = MathF.Max(most, a.Plugs[0].Weight);
        }

        t.Check($"passer-by: a plug does not link with a socket walking past ({world.Notes.Count(n => n.Contains("\" -> "))} links, strongest {most:F2})",
            world.Notes.All(n => !n.Contains("\" -> ")) && most == 0f);

        socketBody.Place(new Vector3(0f, 0.05f, 0.18f), 180f, 1f);
        world.Run(60);
        t.Check("passer-by: and links once the socket stays in reach", a.Plugs[0].Target != null && a.Plugs[0].Weight > 0.5f);
    }

    /// <summary> Seen in the game: a hold dropped and taken again within a second while one of the two moved an arm. </summary>
    private static void SwingKeepsHold(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(-0.60f, 0, 0), 0f);
        var world = new World { HandsEnabled = true, PlainHands = true };
        var a = world.Add(one, "One");
        var b = world.Add(two, "Two");
        world.Run(120);
        var right = a.Hands[Right];
        t.Check("swing: holding to begin with", ReferenceEquals(right.Partner, b.Hands[Left]) && right.Weight == 1f);

        // The animation swings the held arm out and back over half a second, far past the grab distance.
        var arm = new ArmMover(one, "r");
        var weakest = 1f;
        var widest = 0f;
        for (var k = 0; k < 30; k++)
        {
            var out_ = MathF.Sin(k / 30f * MathF.PI);
            arm.Pose(25f * out_, 70f * out_, 20f * out_, 0f, 0f);
            world.Frame();
            weakest = MathF.Min(weakest, right.Weight);
            widest = MathF.Max(widest, right.Gap);
        }

        world.Run(30);
        t.Check($"swing: an arm swung out for a moment keeps the hold (hands up to {widest * 100f:F0} cm apart in the animation, the hold at least {weakest:F2})",
            widest > 0.3f && weakest > 0.95f && world.Notes.All(n => !n.Contains("lets go")) && ReferenceEquals(right.Partner, b.Hands[Left]));
    }

    /// <summary> An arm that stays swung out does let go, and gently. </summary>
    private static void LongSwingLetsGo(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(-0.60f, 0, 0), 0f);
        var world = new World { HandsEnabled = true, PlainHands = true };
        var a = world.Add(one, "One");
        world.Add(two, "Two");
        world.Run(120);
        var right = a.Hands[Right];

        var arm = new ArmMover(one, "r");
        var before = one.Now("j_te_r").Pos;
        var fastest = 0f;
        for (var k = 0; k < 240; k++)
        {
            var out_ = DeformMath.SmoothStep(0f, 15f, k);
            arm.Pose(25f * out_, 70f * out_, 20f * out_, 0f, 0f);
            world.Frame();
            // Once the animation has the arm out and holds it there, what moves the hand is the hold letting go.
            var now = one.Now("j_te_r").Pos;
            if (k > 20)
                fastest = MathF.Max(fastest, Vector3.Distance(before, now));
            before = now;
        }

        t.Check($"swing: an arm that stays out lets go after a while (hold {right.Weight:F2} after 4 s)", right.Weight < 0.02f);
        t.Check($"swing: and goes back to its animation gently (the hand moves {fastest * 100f:F1} cm a frame at most)", fastest < 0.03f);
    }

    /// <summary> Characters walking apart let go as they go, as before: the slower take on a swing is for arms only. </summary>
    private static void WalkingApartLetsGo(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(-0.60f, 0, 0), 0f);
        var world = new World { HandsEnabled = true, PlainHands = true };
        var a = world.Add(one, "One");
        world.Add(two, "Two");
        world.Run(120);
        var right = a.Hands[Right];

        // Steps away at a walking pace.
        var frames = 0;
        while (frames < 60 && right.Weight > 0.02f)
        {
            two.Place(new Vector3(-0.60f - 2.4f * frames / 60f, 0, 0), 0f, 1f);
            world.Frame();
            frames++;
        }

        t.Check($"walking apart: the hold is gone within a second ({frames / 60f:F2} s)", right.Weight <= 0.02f && frames < 60);
    }

    /// <summary> "Who can link with me": only links that involve the user's own character are affected. </summary>
    private static void WhoCanLink(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(-0.60f, 0, 0), 0f);
        var world = new World { HandsEnabled = true, PlainHands = true };
        var a = world.Add(one, "One");
        var b = world.Add(two, "Two");
        a.IsLocal = true;
        b.Kin = Kin.Other;

        world.Engine.LinkWith = LinkWith.PairsOnly;
        world.Run(120);
        t.Check("who: only pairs, and the other is no pair: no hold", a.Hands[Right].Partner == null && one.PoseIsUntouched(out _));

        b.Kin = Kin.Party;
        world.Run(60);
        t.Check("who: only pairs, and the other is in the party: still no hold", a.Hands[Right].Partner == null);

        world.Engine.LinkWith = LinkWith.PairsAndParty;
        world.Run(60);
        t.Check("who: pairs and party, and the other is in the party: they hold", a.Hands[Right].Partner != null && a.Hands[Right].Weight > 0.9f);

        // Switched to only pairs while holding: the hold ends.
        world.Engine.LinkWith = LinkWith.PairsOnly;
        world.Run(60);
        t.Check("who: narrowed while holding, the hold ends", a.Hands[Right].Weight <= 0.02f);

        b.Kin = Kin.Pair;
        world.Run(60);
        t.Check("who: only pairs, and the other is a pair: they hold", a.Hands[Right].Partner != null && a.Hands[Right].Weight > 0.9f);

        // Between two characters who are not the user, the user's choice says nothing.
        var engine = new LinkEngine { LinkWith = LinkWith.PairsOnly };
        var others = (new Member(CharacterSetup.CreateDefault("X"), "X"), new Member(CharacterSetup.CreateDefault("Y"), "Y"));
        var me = new Member(CharacterSetup.CreateDefault("Me"), "Me") { IsLocal = true };
        t.Check("who: two other characters may always link with each other", engine.MayLink(others.Item1, others.Item2));
        t.Check("who: and the user's character with a stranger only as chosen",
            !engine.MayLink(me, others.Item1) && !engine.MayLink(others.Item2, me)
            && new LinkEngine { LinkWith = LinkWith.Everyone }.MayLink(me, others.Item1));

        // Plugs and sockets follow the same choice.
        using var plugBody = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var socketBody = FakeCharacter.WithSockets(new Vector3(0f, 0.05f, 0.18f), 180f);
        var plugWorld = new World();
        var p = plugWorld.Add(plugBody, "P");
        var s = plugWorld.Add(socketBody, "S");
        p.IsLocal = true;
        s.Kin = Kin.Other;
        plugWorld.Engine.LinkWith = LinkWith.PairsOnly;
        plugWorld.Run(90);
        var told = plugWorld.Notes.FindAll(n => n.Contains("takes no socket of S", StringComparison.Ordinal));
        t.Check($"who: a plug does not link with a stranger's socket when only pairs may, and the log says why once ({told.Count}: {told.FirstOrDefault()})",
            p.Plugs[0].Target == null && told.Count == 1 && told[0].Contains("Who can link with me", StringComparison.Ordinal));
        s.Kin = Kin.Pair;
        plugWorld.Run(90);
        t.Check("who: and does with a pair's", p.Plugs[0].Target != null);
    }
}
