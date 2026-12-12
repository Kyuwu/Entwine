using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary>
/// Petting and holding one's own body: the user's own hands on the user's own places, while Touch myself is on.
/// "One", the user's own character, stands at the origin facing +Z with every ready-made place made, but only for
/// resting: nobody else may pet or hold any of them, and that has no say on one's own body.
/// </summary>
internal static class SelfActTests
{
    private const int Right = 0;
    private const int Left = 1;
    private static int serial;

    public static void Run(T t)
    {
        OffUnlessSwitchedOn(t);
        OnlyTheUser(t);
        Lands(t);
        EachHandItsOwnSide(t);
        NotWhereNoHandGoes(t);
        AHoldStops(t);
        NearTheShoulder(t);
        NoLeaning(t);
        NoLeaningForTheOtherHand(t);
        AdultPlaces(t);
        ArmsStayOutOfTheBody(t);
        NoJumpAtTheStart(t);
        OwnShaft(t);
        TwoMaps(t, pairFirst: false);
        TwoMaps(t, pairFirst: true);
        NothingByItself(t);
        NothingForPairs(t);
    }

    /// <summary> One alone, the user's own character, with every ready-made place made for resting only. </summary>
    private static (World World, Member Me) Alone(FakeCharacter body, bool on = true)
    {
        var world = new World { HandsEnabled = true };
        world.Engine.AllowActs = true;
        world.Engine.AllowSelfActs = on;
        world.Engine.AllowAdult = true;
        var me = world.Add(body, "One");
        me.IsLocal = true;
        foreach (var template in PartTemplates.Spots)
            PartTemplates.Set(me.Setup, template.Id, true);
        world.Run(2);
        return (world, me);
    }

    private static SpotState Place(Member member, string name) => member.Spots.First(s => s.Setup.Name == name);

    private static ActAsk Ask(Member target, string place, ActKind kind, Vector2 on = default)
        => new() { Serial = ++serial, Kind = kind, Target = target, Spot = Place(target, place), Strength = 0.6f, On = on };

    /// <summary> Runs until the hand has nothing to do with an act any more, or for so many frames. </summary>
    private static void Finish(World world, HandState hand, int most = 300)
    {
        for (var frame = 0; frame < most && (hand.Act != null || hand.Asked != null); frame++)
            world.Frame();
    }

    /// <summary> Runs until nothing moves any more (what was soft swings on a while after a hand), and one frame after. </summary>
    private static void Settle(World world)
    {
        for (var frame = 0; frame < 600 && world.Engine.HasWeight; frame++)
            world.Frame();
        world.Frame();
    }

    /// <summary> True when the log says this hand would not do it, for this reason. </summary>
    private static bool Refused(World world, HandState hand, string place, string why)
        => world.Notes.Exists(n => n.Contains($"\"{hand.Setup.Name}\" does not", StringComparison.Ordinal) && n.Contains($"\"{place}\" ({why})", StringComparison.Ordinal));

    /// <summary> Asks a hand, with whatever it was last refused for forgotten, so the log says it again. </summary>
    private static void Try(HandState hand, ActAsk ask)
    {
        hand.Refused = null;
        hand.Asked = ask;
    }

    /// <summary>
    /// A pet on one's own place: the frame it lands on (-1 for never), and how far the palm's middle is from where it
    /// lies on the skin then (see ActTests.APat).
    /// </summary>
    private static (int Frame, float Gap) Pet(World world, HandState hand, Member me, string place, Vector2 on = default, int most = 120)
    {
        Try(hand, Ask(me, place, ActKind.Tap, on));
        for (var frame = 0; frame < most; frame++)
        {
            world.Frame();
            if (world.Engine.Landed.Count > 0 && hand.Act is { } act)
            {
                var landed = world.Engine.Landed[0];
                var gap = Vector3.Distance(hand.ShownGripWorld, landed.World + act.Normal * (HandShape.HalfThickness * hand.PalmLength + hand.LieLift));
                return (frame, gap);
            }
        }

        return (-1, float.MaxValue);
    }

    private static void OffUnlessSwitchedOn(T t)
    {
        using var body = FakeCharacter.Soft(Vector3.Zero, 0f);
        var (world, me) = Alone(body, on: false);
        t.Check("self: the engine's switch for one's own body is off as it comes", !new LinkEngine().AllowSelfActs);

        var hand = me.Hands[Right];
        Try(hand, Ask(me, "Belly", ActKind.Tap));
        world.Run(30);
        t.Check("self: switched off, a pet on one's own belly does not begin, and nothing moves",
            hand.Act == null && hand.Asked == null && world.Engine.Landed.Count == 0 && body.PoseIsUntouched(out _) && Refused(world, hand, "Belly", "no such place"));

        hand.Asked = Ask(me, "Belly", ActKind.Hold);
        var held = false;
        for (var frame = 0; frame < 60; frame++)
        {
            world.Frame();
            held |= hand.Act != null;
        }

        t.Check("self: nor a hold, and the pose stays untouched", !held && body.PoseIsUntouched(out _));
        hand.Asked = null;

        // Switched off while one's own body is held: the hold ends.
        world.Engine.AllowSelfActs = true;
        hand.Asked = Ask(me, "Belly", ActKind.Hold);
        world.Run(20);
        var began = hand.Act is { Kind: ActKind.Hold };
        world.Engine.AllowSelfActs = false;
        world.Run(2);
        t.Check("self: switched off while one's own body is held, the hand lets go", began && hand.Act is null or { Phase: ActPhase.Return });
        hand.Asked = null;
        Finish(world, hand);
        Settle(world);
        t.Check("self: and the pose is untouched again", body.PoseIsUntouched(out _));
    }

    private static void OnlyTheUser(T t)
    {
        using var body = FakeCharacter.Soft(Vector3.Zero, 0f);
        var (world, me) = Alone(body);
        me.IsLocal = false;
        var hand = me.Hands[Right];
        Try(hand, Ask(me, "Belly", ActKind.Tap));
        world.Run(30);
        t.Check("self: somebody else's character never pets itself, whatever is switched on",
            hand.Act == null && world.Engine.Landed.Count == 0 && body.PoseIsUntouched(out _) && Refused(world, hand, "Belly", "no such place"));
    }

    private static void Lands(T t)
    {
        using var body = FakeCharacter.Soft(Vector3.Zero, 0f);
        var (world, me) = Alone(body);
        var hand = me.Hands[Right];

        // Switched off for others altogether, and still one's own.
        PartTemplates.SetOffered(me.Setup, PartTemplates.Belly, false);
        world.Run(2);
        // The thigh high up, where the hand gets without leaning over: its middle is further down than an arm hangs.
        foreach (var (place, on) in new[] { ("Belly", Vector2.Zero), ("Right thigh", new Vector2(0f, 0.09f)), ("Head", Vector2.Zero) })
        {
            var (frame, gap) = Pet(world, hand, me, place, on);
            t.Check($"self: a pet on one's own {place.ToLowerInvariant()} lands within a second (frame {frame}), with the palm on the skin ({gap * 100f:F1} cm off)",
                frame is > 5 and < 60 && gap < 0.03f);
            Finish(world, hand);
        }

        Try(hand, Ask(me, "Right thigh", ActKind.Tap));
        world.Run(10);
        t.Check("self: the middle of one's own thigh is out of reach without leaning over", hand.Act == null && Refused(world, hand, "Right thigh", "out of reach"));

        t.Check("self: the places are switched off for others all the while", Place(me, "Belly").Setup is { Pet: false, Grab: false, Enabled: false });
    }

    private static void EachHandItsOwnSide(T t)
    {
        using var body = FakeCharacter.Soft(Vector3.Zero, 0f);
        var (world, me) = Alone(body);
        var (right, left) = (me.Hands[Right], me.Hands[Left]);

        var (leftFrame, leftGap) = Pet(world, left, me, "Left side of the chest");
        Finish(world, left);
        var (rightFrame, rightGap) = Pet(world, right, me, "Right side of the chest");
        Finish(world, right);
        t.Check($"self: the left hand pets the left side of one's own chest, the right hand the right (frames {leftFrame} and {rightFrame}, palms {leftGap * 100f:F1} and {rightGap * 100f:F1} cm off)",
            leftFrame is > 5 and < 60 && rightFrame is > 5 and < 60 && leftGap < 0.03f && rightGap < 0.03f);

        Try(right, Ask(me, "Left side of the chest", ActKind.Tap));
        left.Asked = null;
        world.Run(10);
        var rightRefused = right.Act == null && Refused(world, right, "Left side of the chest", "across its own body");
        Try(left, Ask(me, "Right side of the chest", ActKind.Tap));
        world.Run(10);
        t.Check("self: neither hand goes across its own body to the other side", rightRefused && left.Act == null && Refused(world, left, "Right side of the chest", "across its own body"));
        t.Check("self: and a hand across its own body is not what reaches it either", !LinkEngine.ReachesOwn(right, Place(me, "Left side of the chest"), Place(me, "Left side of the chest").WorldPos, 1f)
                                                                                     && LinkEngine.ReachesOwn(left, Place(me, "Left side of the chest"), Place(me, "Left side of the chest").WorldPos, 1f));
    }

    private static void NotWhereNoHandGoes(T t)
    {
        using var body = FakeCharacter.Soft(Vector3.Zero, 0f);
        var (world, me) = Alone(body);
        var hand = me.Hands[Right];
        foreach (var (place, why) in new[]
                 {
                     ("Back, right side", "behind its own back"), ("Back, left side", "behind its own back"), ("Right upper arm", "on an arm"),
                     ("Left upper arm", "on an arm"), ("Right shoulder", "on an arm"), ("Left shoulder", "on an arm"),
                 })
        {
            foreach (var kind in new[] { ActKind.Tap, ActKind.Hold })
            {
                Try(hand, Ask(me, place, kind));
                var began = false;
                for (var frame = 0; frame < 20; frame++)
                {
                    world.Frame();
                    began |= hand.Act != null;
                }

                hand.Asked = null;
                world.Frame();
                t.Check($"self: no {(kind == ActKind.Hold ? "hold" : "pet")} on one's own {place.ToLowerInvariant()} ({why})", !began && Refused(world, hand, place, why) && body.PoseIsUntouched(out _));
            }
        }

        t.Check("self: the places on the arms are known as such, and no other",
            me.Spots.Where(s => s.Found).All(s => s.OnArm == (s.Setup.Template is PartTemplates.Shoulders or PartTemplates.UpperArms)));
    }

    private static void AHoldStops(T t)
    {
        using var body = FakeCharacter.Soft(Vector3.Zero, 0f);
        var (world, me) = Alone(body);
        var hand = me.Hands[Right];
        var waist = Place(me, "Right side of the waist");
        hand.Asked = Ask(me, "Right side of the waist", ActKind.Hold);
        world.Run(40);
        var held = hand.Act is { Kind: ActKind.Hold, Phase: ActPhase.Held } && ReferenceEquals(hand.Act.Spot, waist);

        // Dragged on to places no hand of its own goes to: it stays where it is, still holding, never on them.
        foreach (var name in new[] { "Right upper arm", "Right shoulder", "Back, right side" })
        {
            var other = Place(me, name);
            hand.Asked!.Spot = other;
            var onIt = false;
            for (var frame = 0; frame < 40; frame++)
            {
                world.Frame();
                hand.Asked.Quiet = 0f;
                onIt |= hand.Act is { } act && ReferenceEquals(act.Spot, other);
            }

            t.Check($"self: a hold on one's own waist moved on to one's own {name.ToLowerInvariant()} stays on the waist, still holding",
                held && !onIt && hand.Act is { Kind: ActKind.Hold, Phase: ActPhase.Held } && ReferenceEquals(hand.Act.Spot, waist)
                && Vector3.Distance(hand.Act.Point, waist.WorldPos) < SkinMap.Radius(PartTemplates.Waist) + 0.01f);
            hand.Asked.Spot = waist;
        }

        // Moved on to a place it may be on: it goes there, as on anybody.
        var belly = Place(me, "Belly");
        hand.Asked!.Spot = belly;
        world.Run(40);
        t.Check("self: moved on to one's own belly, the hold goes there", hand.Act is { Phase: ActPhase.Held } && ReferenceEquals(hand.Act.Spot, belly));
        hand.Asked = null;
        Finish(world, hand);
        Settle(world);
        t.Check("self: let go, the hand comes back and nothing is left on the body", hand.Act == null && hand.Use == HandUse.None && body.PoseIsUntouched(out _));
    }

    private static void NearTheShoulder(T t)
    {
        using var body = FakeCharacter.Soft(Vector3.Zero, 0f);
        var (world, me) = Alone(body);
        me.Setup.Spots!.Add(new SpotSetup { Name = "Collar", Bone = "j_sako_r", Out = Vector3.UnitY, Depth = 0.03f, Enabled = true });
        world.Run(2);
        var hand = me.Hands[Right];
        var collar = Place(me, "Collar");
        var share = Vector3.Distance(hand.ShoulderPlain, collar.WorldPos) / hand.ReachWorld;
        Try(hand, Ask(me, "Collar", ActKind.Tap));
        world.Run(20);
        t.Check($"self: a place of one's own this near the hand's own shoulder ({share:F2} of the arm's reach) is not petted by that hand",
            share < LinkEngine.SelfNearest && !collar.OnArm && hand.Act == null && Refused(world, hand, "Collar", "too near its own shoulder"));

        var chest = Place(me, "Right side of the chest");
        var chestShare = Vector3.Distance(hand.ShoulderPlain, chest.WorldPos) / hand.ReachWorld;
        t.Check($"self: the side of the chest is not that near ({chestShare:F2} of the arm's reach)", chestShare > LinkEngine.SelfNearest);
    }

    private static void NoLeaning(T t)
    {
        using var body = FakeCharacter.Soft(Vector3.Zero, 0f);
        var (world, me) = Alone(body);
        var hand = me.Hands[Right];
        Try(hand, Ask(me, "Right thigh", ActKind.Tap, new Vector2(0f, 0.09f)));
        var leaned = 0f;
        var began = false;
        for (var frame = 0; frame < 240 && (hand.Act != null || hand.Asked != null); frame++)
        {
            world.Frame();
            began |= hand.Act != null;
            leaned = MathF.Max(leaned, MathF.Max(me.Lean.Length(), me.LeanWanted.Length()));
        }

        t.Check($"self: the body does not lean over for a pet on its own thigh ({leaned:F3} at the most)", began && leaned == 0f);

        // A foot is further than the arm goes without leaning over: no hand goes, where for somebody else's foot the body would bend over.
        Try(hand, Ask(me, "Right foot", ActKind.Tap));
        world.Run(20);
        t.Check("self: one's own foot is out of reach, as nobody leans over for it", hand.Act == null && Refused(world, hand, "Right foot", "out of reach") && me.Lean == Vector3.Zero);
    }

    private static void NoLeaningForTheOtherHand(T t)
    {
        // A pair to the left, a little further than the left arm goes without leaning over.
        using var one = FakeCharacter.Soft(Vector3.Zero, 0f);
        using var two = FakeCharacter.Soft(new Vector3(0.66f, 0f, 0.3f), -90f);
        var world = new World { HandsEnabled = true };
        world.Engine.AllowActs = world.Engine.AllowSelfActs = world.Engine.AllowAdult = true;
        var me = world.Add(one, "One");
        var pair = world.Add(two, "Two");
        me.IsLocal = true;
        pair.Kin = Kin.Pair;
        foreach (var hand in pair.Setup.Hands!)
            hand.Enabled = false;
        foreach (var template in PartTemplates.Spots)
            PartTemplates.Set(me.Setup, template.Id, true);
        PartTemplates.SetAllow(pair.Setup, PartTemplates.Belly, Allow.Pet, true);
        world.Run(2);

        var (right, left) = (me.Hands[Right], me.Hands[Left]);
        var belly = Place(pair, "Belly");
        var plain = Vector3.Distance(left.ShoulderPlain, belly.WorldPos) / left.ReachWorld;
        var leans = plain > 1f && LinkEngine.Reaches(left, belly.WorldPos, 1f);

        // The right hand on its own thigh high up, at the edge of where it gets without leaning over.
        var thigh = new Vector2(0f, 0.09f);
        void HoldThigh(int frames, Action<int>? each = null)
        {
            for (var frame = 0; frame < frames; frame++)
            {
                world.Frame();
                if (right.Asked != null)
                    right.Asked.Quiet = 0f;
                each?.Invoke(frame);
            }
        }

        // Holding it, the left hand is asked to pet the pair's belly, which wants leaning over: nothing leans, so it does not go.
        right.Asked = Ask(me, "Right thigh", ActKind.Hold, thigh);
        HoldThigh(40);
        Try(left, Ask(pair, "Belly", ActKind.Tap));
        var leaned = 0f;
        HoldThigh(40, _ => leaned = MathF.Max(leaned, MathF.Max(me.Lean.Length(), me.LeanWanted.Length())));
        t.Check($"self: holding one's own thigh, the other hand does not go to a pair it would lean over for ({plain:F2} of the arm's reach away), and nothing leans ({leaned:F3})",
            leans && right.Act is { Kind: ActKind.Hold, Phase: ActPhase.Held } && left.Act == null && Refused(world, left, "Belly", "out of reach") && leaned == 0f
            && right.Gap < 0.02f);
        right.Asked = null;
        Finish(world, right);
        Settle(world);

        // The other way round: the left hand pets the pair's belly, leaning over; the right then takes hold of its own
        // thigh. The lean goes, the pet that wanted it ends, and the right hand lies on the thigh.
        var longPet = Ask(pair, "Belly", ActKind.Tap);
        longPet.Strokes = LinkEngine.PetStrokesMost;
        Try(left, longPet);
        var wasLeaning = false;
        for (var frame = 0; frame < 120 && !(left.Act is { Phase: ActPhase.Stroke } && me.Lean.Length() > 0.05f); frame++)
        {
            world.Frame();
            wasLeaning = me.Lean.Length() > 0.05f;
        }

        right.Asked = Ask(me, "Right thigh", ActKind.Hold, thigh);
        var wanted = 0f;
        HoldThigh(60, frame =>
        {
            if (frame > 0)
                wanted = MathF.Max(wanted, me.LeanWanted.Length());
        });
        t.Check($"self: taking hold of one's own thigh while the other hand pets a pair it leans over for, the lean goes ({me.Lean.Length():F3} left, {wanted:F3} wanted), the pet ends, and the palm lies on the thigh ({right.Gap * 100f:F1} cm off)",
            wasLeaning && wanted == 0f && me.Lean.Length() < 0.01f && left.Act is null or { Phase: ActPhase.Return }
            && right.Act is { Kind: ActKind.Hold, Phase: ActPhase.Held } && right.Gap < 0.02f);
        right.Asked = null;
        Finish(world, right);
        Finish(world, left);
    }

    private static void AdultPlaces(T t)
    {
        using var body = FakeCharacter.Soft(Vector3.Zero, 0f);
        var (world, me) = Alone(body);
        var hand = me.Hands[Right];
        bool Begins()
        {
            Try(hand, Ask(me, "Right side of the chest", ActKind.Tap));
            var began = false;
            for (var frame = 0; frame < 20; frame++)
            {
                world.Frame();
                began |= hand.Act != null;
            }

            Finish(world, hand);
            return began;
        }

        world.Engine.AllowAdult = false;
        var withoutContent = Begins();
        world.Engine.AllowAdult = true;
        me.NoAdult = true;
        var noAdultBody = Begins();
        me.NoAdult = false;
        me.Setup.Adult = false;
        var setupOff = Begins();
        me.Setup.Adult = true;
        var allOn = Begins();
        t.Check($"self: one's own chest only with adult content on, the body taking part and its setup for adults ({withoutContent}, {noAdultBody}, {setupOff}, {allOn})",
            !withoutContent && !noAdultBody && !setupOff && allOn && Refused(world, hand, "Right side of the chest", "adults only"));
    }

    /// <summary> How near the spine the skin of one's own body comes within so far of a point on a place, at the nearest. </summary>
    private static float SkinFromSpine(World world, Member me, SpotState spot, Vector2 on, float within, Vector3 hips, Vector3 neck)
    {
        var map = new SkinMap();
        world.Engine.BuildSkin(me, me, hold: false, map);
        var node = map.IndexOf(spot);
        var nearest = float.MaxValue;
        for (var x = -within; x <= within + 1e-4f; x += 0.01f)
        {
            for (var y = -within; y <= within + 1e-4f; y += 0.01f)
            {
                if (x * x + y * y <= within * within && map.At(node, on + new Vector2(x, y)) is { } skin)
                    nearest = MathF.Min(nearest, SceneKit.FromBar(skin.At, hips, neck));
            }
        }

        return nearest;
    }

    private static void ArmsStayOutOfTheBody(T t)
    {
        // The thigh and the crotch high up, where the hand gets without leaning over.
        foreach (var (place, right, kind, on) in new[]
                 {
                     ("Belly", true, ActKind.Tap, Vector2.Zero), ("Belly", false, ActKind.Hold, Vector2.Zero), ("Right side of the chest", true, ActKind.Tap, Vector2.Zero),
                     ("Left side of the chest", false, ActKind.Hold, Vector2.Zero), ("Right side of the waist", true, ActKind.Hold, Vector2.Zero),
                     ("Right thigh", true, ActKind.Tap, new Vector2(0f, 0.09f)), ("Head", false, ActKind.Tap, Vector2.Zero), ("Head", true, ActKind.Hold, Vector2.Zero),
                     ("Crotch", true, ActKind.Tap, new Vector2(0f, 0.07f)),
                 })
        {
            using var body = FakeCharacter.Soft(Vector3.Zero, 0f);
            var (world, me) = Alone(body);
            var hand = me.Hands[right ? Right : Left];
            var side = right ? "r" : "l";

            // The body is a round piece about the spine (ArmScan.TorsoRadius). Where the skin the hand may be over during
            // the act lies nearer the spine than that, as the belly's and the crotch's do on this body, a palm lying on it
            // has its wrist no further out: never nearer than that skin, then.
            var (hips, neck) = (body.WorldNow("j_kosi"), body.WorldNow("j_kubi"));
            var least = MathF.Min(ArmScan.TorsoRadius, SkinFromSpine(world, me, Place(me, place), on, hand.PalmLength + SkinMap.Radius(Place(me, place).Setup.Template) * 0.6f, hips, neck));
            hand.Asked = Ask(me, place, kind, on);
            var (nearest, deepest) = (float.MaxValue, float.MinValue);
            var what = string.Empty;
            var frames = 0;
            var began = false;
            for (; frames < 400 && (hand.Act != null || hand.Asked != null || frames == 0); frames++)
            {
                world.Frame();
                began |= hand.Act != null;
                if (kind == ActKind.Hold && frames == 90)
                    hand.Asked = null;

                (hips, neck) = (body.WorldNow("j_kosi"), body.WorldNow("j_kubi"));
                foreach (var joint in new[] { "j_te", "j_ude_b" })
                {
                    var away = SceneKit.FromBar(body.WorldNow($"{joint}_{side}"), hips, neck);
                    if (least - away > deepest)
                        (nearest, deepest, what) = (away, least - away, $"{joint}_{side} at frame {frames}");
                }
            }

            Settle(world);
            var word = kind == ActKind.Hold ? "hold" : "pet";
            t.Check($"self: a {word} on one's own {place.ToLowerInvariant()} with the {(right ? "right" : "left")} hand keeps wrist and elbow out of the body ({nearest * 100f:F1} cm from the spine where nearest to it, {what}, {least * 100f:F1} cm allowed)",
                began && deepest <= 0f);
            t.Check($"self: after a {word} on one's own {place.ToLowerInvariant()} the body is as the animation has it ({frames} frames)",
                hand.Act == null && body.PoseIsUntouched(out _) && me.Give.Count == 0 && me.Lean == Vector3.Zero);
        }
    }

    /// <summary> How far the elbow of One's right or left hand moves in the frame a pet on somebody else's chest begins, from hanging as the animation has it. </summary>
    private static float FirstFrameOnOthers(bool right)
    {
        using var one = FakeCharacter.Soft(Vector3.Zero, 0f);
        using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.45f), 180f);
        var world = new World { HandsEnabled = true };
        world.Engine.AllowActs = true;
        var me = world.Add(one, "One");
        var pair = world.Add(two, "Two");
        me.IsLocal = true;
        pair.Kin = Kin.Pair;
        foreach (var hand in pair.Setup.Hands!)
            hand.Enabled = false;
        PartTemplates.SetAllow(pair.Setup, PartTemplates.Chest, Allow.Pet, true);
        world.Run(3);

        // Facing each other, One's right hand goes to Two's left side, and the other way round.
        var elbow = $"j_ude_b_{(right ? "r" : "l")}";
        var before = one.WorldNow(elbow);
        me.Hands[right ? Right : Left].Asked = Ask(pair, right ? "Left side of the chest" : "Right side of the chest", ActKind.Tap);
        world.Frame();
        return me.Hands[right ? Right : Left].Act != null ? Vector3.Distance(before, one.WorldNow(elbow)) : float.NaN;
    }

    private static void NoJumpAtTheStart(T t)
    {
        // What any act does to the arm in its first frame, from hanging: the same on one's own body, nothing more.
        var others = (Right: FirstFrameOnOthers(true), Left: FirstFrameOnOthers(false));
        foreach (var (place, right, kind, on) in new[]
                 {
                     ("Belly", true, ActKind.Tap, Vector2.Zero), ("Belly", false, ActKind.Hold, Vector2.Zero), ("Left side of the chest", false, ActKind.Tap, Vector2.Zero),
                     ("Right thigh", true, ActKind.Tap, new Vector2(0f, 0.09f)), ("Head", true, ActKind.Tap, Vector2.Zero),
                 })
        {
            using var body = FakeCharacter.Soft(Vector3.Zero, 0f);
            var (world, me) = Alone(body);
            var hand = me.Hands[right ? Right : Left];
            var elbow = $"j_ude_b_{(right ? "r" : "l")}";
            world.Frame();

            var last = body.WorldNow(elbow);
            hand.Asked = Ask(me, place, kind, on);
            world.Frame();
            var began = hand.Act != null;
            var first = Vector3.Distance(last, body.WorldNow(elbow));
            last = body.WorldNow(elbow);
            var most = 0f;
            for (var frame = 0; frame < 400 && (hand.Act != null || hand.Asked != null); frame++)
            {
                if (kind == ActKind.Hold && frame == 60)
                    hand.Asked = null;

                world.Frame();
                var now = body.WorldNow(elbow);
                most = MathF.Max(most, Vector3.Distance(last, now));
                last = now;
            }

            var word = kind == ActKind.Hold ? "hold" : "pet";
            var onOthers = right ? others.Right : others.Left;
            t.Check($"self: a {word} on one's own {place.ToLowerInvariant()} with the {(right ? "right" : "left")} hand moves the elbow in its first frame no more than a pet on somebody else does ({first * 100f:F1} cm, {onOthers * 100f:F1} cm on somebody else; {most * 100f:F1} cm a frame at the most after that)",
                began && first <= onOthers + 0.005f);
        }
    }

    /// <summary>
    /// The user's own body with a penis on it, five links of 4 cm from the hips forward and down: near the body it is
    /// within the right arm's reach, out toward the tip it is not.
    /// </summary>
    private static FakeCharacter WithShaft()
    {
        var main = new FakePartial()
            .Add("n_root", -1, 0, 0, 0)
            .Add("n_hara", 0, 0, 0.90f, 0)
            .Add("j_kosi", 1, 0, 0.90f, 0)
            .Add("j_sebo_a", 1, 0, 1.00f, 0)
            .Add("j_kubi", 3, 0, 1.30f, 0)
            .Add("j_kao", 4, 0, 1.40f, 0);
        var root = new Vector3(0f, 0.88f, 0.06f);
        var way = Vector3.Normalize(new Vector3(0f, -0.5f, 1f));
        main.Add("iv_ochinko_a", main.IndexOf("j_kosi"), root.X, root.Y, root.Z);
        for (var i = 1; i < 6; i++)
        {
            var at = root + way * (0.04f * i);
            main.Add($"iv_ochinko_{(char)('a' + i)}", main.Bones.Count - 1, at.X, at.Y, at.Z);
        }

        FakeCharacter.AddArms(main);
        FeetTests.Legs(main, seated: false);
        return new FakeCharacter(Vector3.Zero, 0f, 1f, main, FakeCharacter.Face(main), FakeCharacter.Hair(main));
    }

    private static void OwnShaft(T t)
    {
        using var body = WithShaft();
        var (world, me) = Alone(body);
        var hand = me.Hands[Right];
        var shaft = me.Spots.FirstOrDefault(s => s.IsShaft && s.Found);
        if (shaft == null)
        {
            t.Check($"self: one's own penis is there to touch ({string.Join(", ", me.Spots.Where(s => s.IsShaft).Select(s => s.Problem))})", false);
            return;
        }

        // Along it from the base: what the mouse is told is in reach (LinkEngine.ReachesOwn at the point under it) is what
        // the engine lets the hand go to, a pet asked for there.
        var said = new List<string>();
        var agree = true;
        var (inReach, outOfReach) = (0, 0);
        for (var s = 0.02f; s < shaft.ShaftLength - 0.01f; s += 0.03f)
        {
            var point = LinkEngine.ShaftAt(shaft, s);
            var mouse = LinkEngine.ReachesOwn(hand, shaft, point.At + shaft.WorldOut * point.Radius, 1f);
            Try(hand, Ask(me, shaft.Setup.Name, ActKind.Tap, new Vector2(0f, s - shaft.ShaftLength * 0.5f)));
            world.Frame();
            var engine = hand.Act != null;
            agree &= mouse == engine;
            said.Add($"{s * 100f:F0} cm: {(mouse ? "in" : "out")}/{(engine ? "goes" : "not")}");
            (inReach, outOfReach) = mouse ? (inReach + 1, outOfReach) : (inReach, outOfReach + 1);
            hand.Asked = null;
            Finish(world, hand);
        }

        t.Check($"self: along one's own penis, what shows as in reach is what the hand goes to ({string.Join(", ", said)})", agree && inReach > 0 && outOfReach > 0);

        // A pet near the body: it strokes only as far along as the arm gets, the hand on it all the while.
        var tip = LinkEngine.ShaftAt(shaft, shaft.ShaftLength).At;
        var tipFar = Vector3.Distance(hand.ShoulderPlain, tip) / hand.ReachWorld;
        Try(hand, Ask(me, shaft.Setup.Name, ActKind.Tap, new Vector2(0f, 0.05f - shaft.ShaftLength * 0.5f)));
        var (stroked, off, furthest, along) = (false, float.MinValue, 0f, 0f);
        for (var frame = 0; frame < 400 && (hand.Act != null || hand.Asked != null); frame++)
        {
            world.Frame();
            if (hand.Act is not { Phase: ActPhase.Stroke } act)
                continue;

            // How far the nearest part of the hand stays off the shaft (StrokeTests.Inside below zero), and how far along it the palm goes.
            stroked = true;
            off = MathF.Max(off, -StrokeTests.Inside(new HandBody(body, "r"), shaft));
            furthest = MathF.Max(furthest, Vector3.Distance(hand.ShoulderPlain, LinkEngine.ShaftNearSide(hand, shaft, act.ShaftS)) / hand.ReachWorld);
            along = MathF.Max(along, act.ShaftS);
        }

        t.Check($"self: a pet on one's own penis strokes no further along than the arm gets (to {along * 100f:F1} cm of {shaft.ShaftLength * 100f:F1}, {furthest:F2} of the arm's reach; the tip {tipFar:F2}), the hand on it all the while ({off * 1000f:F1} mm off at the most)",
            stroked && tipFar > 1f && furthest <= 1.001f && off < 0.005f);
        Settle(world);
    }

    /// <summary>
    /// A pair and the user's own hands on the user's own body in the same frames: each goes by its own map. Run with the
    /// pair added first and with the user first, so whichever map is worked out first in a frame, neither is taken for
    /// the other.
    /// </summary>
    private static void TwoMaps(T t, bool pairFirst)
    {
        using var one = FakeCharacter.Soft(Vector3.Zero, 0f);
        using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.45f), 180f);
        var world = new World { HandsEnabled = true };
        world.Engine.AllowActs = world.Engine.AllowSelfActs = world.Engine.AllowAdult = true;
        Member me, pair;
        if (pairFirst)
            (pair, me) = (world.Add(two, "Two"), world.Add(one, "One"));
        else
            (me, pair) = (world.Add(one, "One"), world.Add(two, "Two"));

        me.IsLocal = true;
        pair.Kin = Kin.Pair;
        pair.Setup.Hands![Left].Enabled = false;
        foreach (var template in PartTemplates.Spots)
            PartTemplates.Set(me.Setup, template.Id, true);
        PartTemplates.SetAllow(me.Setup, PartTemplates.Chest, Allow.Pet, true);
        PartTemplates.SetAllow(me.Setup, PartTemplates.Chest, Allow.Grab, true);
        world.Run(2);
        var order = pairFirst ? "the pair first" : "the user first";

        var own = new SkinMap();
        var theirs = new SkinMap();
        world.Engine.BuildSkin(me, me, hold: false, own);
        world.Engine.BuildSkin(pair, me, hold: false, theirs);
        string Names(SkinMap map) => string.Join(", ", map.Nodes.Select(n => n.Spot.Setup.Name));
        t.Check($"self ({order}): one's own map has every place found on the body but the arms ({Names(own)})",
            own.Count == me.Spots.Count(s => s.Found && !s.OnArm) && own.Nodes.All(n => !n.Spot.OnArm) && own.IndexOf(Place(me, "Belly")) >= 0 && own.IndexOf(Place(me, "Back, left side")) >= 0);
        t.Check($"self ({order}): a pair's map of the same body has only what others may pet ({Names(theirs)})",
            theirs.Count == 2 && theirs.Nodes.All(n => n.Spot.Setup.Template == PartTemplates.Chest));

        // In the same frames: the pair pets one side of the chest, which it may, and the user's own hand the belly,
        // which only the user may. Each goes by its own map.
        var mine = me.Hands[Right];
        var their = pair.Hands[Right];
        mine.Asked = Ask(me, "Belly", ActKind.Tap);
        their.Asked = Ask(me, "Left side of the chest", ActKind.Tap);
        var landed = new List<ActLanded>();
        for (var frame = 0; frame < 300 && (mine.Act != null || mine.Asked != null || their.Act != null || their.Asked != null); frame++)
        {
            world.Frame();
            landed.AddRange(world.Engine.Landed);
        }

        t.Check($"self ({order}): the user's own pet on the belly and the pair's on the chest both land ({string.Join(", ", landed.Select(l => $"{l.Actor.Label} on {l.Spot.Setup.Name}"))})",
            landed.Exists(l => ReferenceEquals(l.Actor, me) && l.Spot.Setup.Name == "Belly") && landed.Exists(l => ReferenceEquals(l.Actor, pair) && l.Spot.Setup.Name == "Left side of the chest"));

        // The pair holds that side of the chest and is asked to be far down from it, toward the belly, while the user's
        // own hand holds the belly: the pair's hand stops where the chest ends, and the user's stays on the belly.
        var chest = Place(me, "Left side of the chest");
        var belly = Place(me, "Belly");
        their.Asked = Ask(me, "Left side of the chest", ActKind.Hold);
        for (var frame = 0; frame < 40; frame++)
        {
            world.Frame();
            their.Asked.Quiet = 0f;
        }

        their.Asked.On = new Vector2(0f, -0.3f);
        mine.Asked = Ask(me, "Belly", ActKind.Hold);
        var (wentOn, mineLet) = (0f, false);
        for (var frame = 0; frame < 90; frame++)
        {
            world.Frame();
            (their.Asked.Quiet, mine.Asked.Quiet) = (0f, 0f);
            mineLet |= mine.Act is { Phase: ActPhase.Return };
            if (their.Act is { Phase: ActPhase.Held } held)
                wentOn = MathF.Max(wentOn, Vector3.Distance(held.Point, chest.WorldPos));
        }

        t.Check($"self ({order}): a pair's hold on the chest asked down toward the belly stops where the chest ends ({wentOn * 100f:F1} cm from its middle at the most), while the user's own hand holds the belly",
            their.Act is { Kind: ActKind.Hold, Phase: ActPhase.Held } && ReferenceEquals(their.Act.Spot, chest) && wentOn < SkinMap.Radius(PartTemplates.Chest) + 0.01f
            && !mineLet && mine.Act is { Kind: ActKind.Hold, Phase: ActPhase.Held } && ReferenceEquals(mine.Act.Spot, belly));
        (their.Asked, mine.Asked) = (null, null);
        Finish(world, their);
        Finish(world, mine);

        Try(their, Ask(me, "Belly", ActKind.Tap));
        world.Run(10);
        t.Check($"self ({order}): and the pair still may not pet the belly", their.Act == null && Refused(world, their, "Belly", "not allowed there"));
    }

    private static void NothingByItself(T t)
    {
        using var body = FakeCharacter.Soft(Vector3.Zero, 0f);
        var (world, me) = Alone(body);
        PartTemplates.AllowEverywhere(me.Setup);
        me.Setup.Hugs = true;
        foreach (var hand in me.Setup.Hands!)
        {
            hand.Touch = true;
            hand.TouchDistance = 0.8f;
        }

        (me.Setup.Hands[Right].PinTo, me.Setup.Hands[Right].PinSpot) = ("One", "Belly");
        (me.Setup.Hands[Left].PinTo, me.Setup.Hands[Left].PinSpot) = ("One", "Left side of the waist");
        var busy = string.Empty;
        for (var frame = 0; frame < 300; frame++)
        {
            world.Frame();
            foreach (var hand in me.Hands)
            {
                if (busy.Length == 0 && (hand.Use != HandUse.None || hand.Spot != null || hand.WantedSpot != null || hand.PinOwner != null || hand.Partner != null || hand.Act != null))
                    busy = $"{hand.Setup.Name} {hand.Use} at frame {frame}";
            }
        }

        t.Check($"self: alone, with every place on, hands that reach out, hugs and hands put on one's own places, nothing rests, is put or hugs on oneself by itself ({(busy.Length > 0 ? busy : "nothing")})",
            busy.Length == 0 && me.HugPartner == null && body.PoseIsUntouched(out _));
    }

    private static void NothingForPairs(T t)
    {
        using var one = FakeCharacter.Soft(Vector3.Zero, 0f);
        using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.45f), 180f);
        var world = new World { HandsEnabled = true };
        world.Engine.AllowActs = world.Engine.AllowSelfActs = world.Engine.AllowAdult = true;
        var me = world.Add(one, "One");
        var pair = world.Add(two, "Two");
        me.IsLocal = true;
        pair.Kin = Kin.Pair;
        foreach (var hand in pair.Setup.Hands!)
            hand.Enabled = false;
        foreach (var template in PartTemplates.Spots)
            PartTemplates.Set(me.Setup, template.Id, true);
        PartTemplates.SetAllow(pair.Setup, PartTemplates.Chest, Allow.Pet, true);
        world.Run(2);

        var began = new List<(HandState Hand, ActRun Act)>();
        void Watch(int frames)
        {
            for (var frame = 0; frame < frames; frame++)
            {
                world.Frame();
                began.AddRange(world.Engine.Began);
            }
        }

        me.Hands[Right].Asked = Ask(me, "Belly", ActKind.Tap);
        me.Hands[Left].Asked = Ask(me, "Left side of the waist", ActKind.Hold);
        Watch(20);
        var selfBegan = began.Count == 2 && began.All(b => ReferenceEquals(b.Act.Target, me));
        t.Check("self: what the user's own hands do to the user's own body is never for pairs, a pet or a hold",
            selfBegan && began.TrueForAll(b => !LinkEngine.ForPairs(b.Hand, b.Act)) && me.Hands[Left].Act is { Kind: ActKind.Hold } held && !LinkEngine.ForPairs(me.Hands[Left], held));
        me.Hands[Left].Asked = null;
        Finish(world, me.Hands[Right]);
        Finish(world, me.Hands[Left]);

        began.Clear();
        me.Hands[Right].Asked = Ask(pair, "Left side of the chest", ActKind.Tap);
        Watch(10);
        t.Check("self: what they do to somebody else still is", began.Count == 1 && LinkEngine.ForPairs(began[0].Hand, began[0].Act));
    }
}
