using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary>
/// How acts feel: a hand moved freely over the skin another body's owner allows, a pet that strokes, and a slap
/// with a wind-up and weight. "One" stands at the origin facing +Z and does things to "Two", a body with soft parts
/// that stands in front of it and faces back. "--feel" on the command line prints what each act does frame by frame.
/// </summary>
internal static class FeelTests
{
    private const int Right = 0;
    private const int Left = 1;
    private static int serial = 5000;

    public static void Run(T t)
    {
        TheSkin(t);
        OnlyWhereAllowed(t);
        AFreeHand(t);
        AFarHandFollowsSoftly(t);
        APet(t);
        APat(t);
        PetsGoWithTheBody(t);
        PettingOn(t);
        ASlapWithWeight(t);
        WhatTheBodyTakes(t);
        WhatGoesToPairs(t);
    }

    private static (World World, Member A, Member B) Facing(FakeCharacter one, FakeCharacter two, bool everywhere = true)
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
        if (everywhere)
            PartTemplates.AllowEverywhere(b.Setup);
        world.Run(2);
        return (world, a, b);
    }

    private static void Allow(World world, Member member, string template, bool grab = true, bool slap = true)
    {
        PartTemplates.SetAllow(member.Setup, template, Deform.Allow.Grab, grab);
        PartTemplates.SetAllow(member.Setup, template, Deform.Allow.Slap, slap);
        world.Run(1);
    }

    private static SpotState Place(Member member, string name) => member.Spots.First(s => s.Setup.Name == name);

    private static ActAsk Ask(Member target, string place, ActKind kind, float strength = 0.6f, Vector2 way = default, Vector2 on = default, int strokes = 0)
        => new() { Serial = ++serial, Kind = kind, Target = target, Spot = Place(target, place), Strength = strength, Way = way, On = on, Strokes = strokes };

    /// <summary> How far a point is from the nearest allowed skin: the areas of the places, and the straight lines between two that are joined. A rough measure from outside the map, for telling "on it" from "off it". </summary>
    private static float OffAllowed(Member body, Vector3 point, params string[] places)
    {
        var best = float.MaxValue;
        foreach (var name in places)
        {
            var one = Place(body, name);
            best = MathF.Min(best, Vector3.Distance(point, one.WorldPos) - SkinMap.Radius(one.Setup.Template));
            foreach (var other in places)
            {
                var two = Place(body, other);
                var sameSide = SoftParts.SideOf(one.Setup) == SoftParts.SideOf(two.Setup) || SoftParts.SideOf(one.Setup).Length == 0 || SoftParts.SideOf(two.Setup).Length == 0;
                if (ReferenceEquals(one, two) || !SkinMap.NextTo(one.Setup.Template, two.Setup.Template, sameSide))
                    continue;

                var line = two.WorldPos - one.WorldPos;
                var along = Math.Clamp(Vector3.Dot(point - one.WorldPos, line) / line.LengthSquared(), 0f, 1f);
                var width = SkinMap.Radius(one.Setup.Template) + (SkinMap.Radius(two.Setup.Template) - SkinMap.Radius(one.Setup.Template)) * along;
                best = MathF.Min(best, Vector3.Distance(point, one.WorldPos + line * along) - width);
            }
        }

        return best;
    }

    private static void TheSkin(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.45f), 180f);
        var (world, a, b) = Facing(one, two);
        var map = new SkinMap();
        world.Engine.BuildSkin(a, b, hold: true, map);
        var shoulder = map.IndexOf(Place(b, "Left shoulder"));
        var arm = map.IndexOf(Place(b, "Left upper arm"));
        var top = map.At(shoulder, Vector2.Zero)!.Value;
        t.Check("skin: every place the body's owner switched on for it is on the map, and a place's middle is where its ring was",
            map.Count == b.Spots.Count(s => s.Found && s.Setup.Grab) && shoulder >= 0 && arm >= 0 && Vector3.Distance(top.At, Place(b, "Left shoulder").WorldPos) < 1e-5f);

        // From the top of the shoulder toward the upper arm: over the round of the shoulder, without a step, to the arm's own middle.
        var shoulderNode = map.Nodes[shoulder];
        var toArm = Place(b, "Left upper arm").WorldPos - shoulderNode.At;
        var way = Vector2.Normalize(new Vector2(Vector3.Dot(toArm, shoulderNode.Across), Vector3.Dot(toArm, shoulderNode.Along)));
        var last = top;
        var worstStep = 0f;
        var nearest = float.MaxValue;
        var chord = float.MaxValue;
        var bulge = 0f;
        var turned = 0f;
        for (var far = 0.002f; far <= 0.30f; far += 0.002f)
        {
            var here = map.At(shoulder, way * far)!.Value;
            worstStep = MathF.Max(worstStep, Vector3.Distance(here.At, last.At));
            turned = MathF.Max(turned, MathF.Acos(Math.Clamp(Vector3.Dot(here.Out, last.Out), -1f, 1f)) * 180f / MathF.PI);
            var toMiddle = Vector3.Distance(here.At, Place(b, "Left upper arm").WorldPos);
            nearest = MathF.Min(nearest, toMiddle);

            // How far outside the straight line between the two middles the skin lies: a shoulder is round.
            var line = Vector3.Normalize(toArm);
            var along = Vector3.Dot(here.At - shoulderNode.At, line);
            if (along > 0f && along < toArm.Length())
            {
                var off = here.At - shoulderNode.At - line * along;
                bulge = MathF.Max(bulge, Vector3.Dot(off, Vector3.Normalize(shoulderNode.Out + map.Nodes[arm].Out)));
                chord = MathF.Min(chord, off.Length());
            }

            last = here;
        }

        t.Check($"skin: from a shoulder to its upper arm the way goes over skin without a step ({worstStep * 1000f:F1} mm for each 2 mm asked, the skin turning {turned:F1} degrees at the most between two)",
            worstStep < 0.004f && turned < 6f);
        t.Check($"skin: it arrives at the upper arm's own middle ({nearest * 1000f:F1} mm off), round the shoulder rather than straight through it ({bulge * 100f:F1} cm outside the straight line)",
            nearest < 0.004f && bulge > 0.01f);
        var facing = map.At(shoulder, way * 0.30f)!.Value.Out;
        t.Check("skin: on the way the skin turns from facing up to facing out to the side", Vector3.Dot(top.Out, Vector3.UnitY) > 0.95f && MathF.Abs(Vector3.Dot(facing, Vector3.UnitY)) < 0.3f);

        // The same point, named from either end of the band between two places.
        var worstName = 0f;
        for (var far = 0.01f; far < 0.30f; far += 0.01f)
        {
            var (node, on) = map.Nearest(shoulder, way * far);
            worstName = MathF.Max(worstName, Vector3.Distance(map.At(shoulder, way * far)!.Value.At, map.At(node, on)!.Value.At));
        }

        var (nearEnd, _) = map.Nearest(shoulder, way * 0.02f);
        var (farEnd, _) = map.Nearest(shoulder, way * 0.9f);
        t.Check($"skin: a point is named from the place nearest to it, and is the same point whichever end names it ({worstName * 1000f:F1} mm apart at the most)",
            nearEnd == shoulder && farEnd == arm && worstName < 0.004f);

        // The other pairs of neighbours the user named.
        foreach (var (from, to) in new[] { ("Left side of the waist", "Left hip"), ("Left side of the chest", "Belly"), ("Head", "Left cheek"), ("Left hip", "Left thigh") })
        {
            var start = map.IndexOf(Place(b, from));
            var node = map.Nodes[start];
            var line = Place(b, to).WorldPos - node.At;
            var toward = Vector2.Normalize(new Vector2(Vector3.Dot(line, node.Across), Vector3.Dot(line, node.Along)));
            var close = float.MaxValue;
            var step = 0f;
            var was = map.At(start, Vector2.Zero)!.Value.At;
            for (var far = 0.002f; far <= SkinMap.OnMost; far += 0.002f)
            {
                var here = map.At(start, toward * far)!.Value.At;
                step = MathF.Max(step, Vector3.Distance(here, was));
                close = MathF.Min(close, Vector3.Distance(here, Place(b, to).WorldPos));
                was = here;
            }

            t.Check($"skin: {from.ToLowerInvariant()} to {to.ToLowerInvariant()} is one stretch of skin ({close * 1000f:F1} mm from its middle at the nearest, {step * 1000f:F1} mm a step at the most)", close < 0.01f && step < 0.005f);
        }

        // What is not next to each other is not joined, however near: with only the waist switched on, each side of it is an area by itself.
        using var third = FakeCharacter.Soft(new Vector3(0f, 0f, 0.45f), 180f);
        var (waistWorld, waistA, waistB) = Facing(one, third, everywhere: false);
        Allow(waistWorld, waistB, PartTemplates.Waist);
        var waists = new SkinMap();
        waistWorld.Engine.BuildSkin(waistA, waistB, hold: true, waists);
        var waist = waists.IndexOf(Place(waistB, "Left side of the waist"));
        var reached = 0f;
        var short_ = float.MaxValue;
        for (var angle = 0f; angle < 6.3f; angle += 0.1f)
        {
            var asked = new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * 0.3f;
            reached = MathF.Max(reached, Vector3.Distance(waists.At(waist, asked)!.Value.At, Place(waistB, "Left side of the waist").WorldPos));
            waists.Clamp(waist, asked, out var over);
            short_ = MathF.Min(short_, over.Length());
        }

        t.Check($"skin: the two sides of the waist are not joined through the body; a point asked for 30 cm out comes back to the edge of the side it was named from ({reached * 100f:F1} cm from its middle, {short_ * 100f:F1} cm short of what was asked)",
            waists.Count == 2 && reached <= SkinMap.Radius(PartTemplates.Waist) + 1e-4f && short_ > 0.19f);

        // A bigger body has bigger areas.
        using var big = FakeCharacter.Soft(new Vector3(0f, 0f, 0.6f), 180f, 1.3f);
        var (bigWorld, bigA, bigB) = Facing(one, big);
        var bigMap = new SkinMap();
        bigWorld.Engine.BuildSkin(bigA, bigB, hold: true, bigMap);
        var bigHead = bigMap.IndexOf(Place(bigB, "Head"));
        t.Near("skin: on a body drawn larger the areas are larger by as much", bigMap.Nodes[bigHead].Radius, SkinMap.Radius(PartTemplates.Head) * 1.3f, 1e-4f);
    }

    private static void OnlyWhereAllowed(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.45f), 180f);
        var (world, a, b) = Facing(one, two, everywhere: false);
        Allow(world, b, PartTemplates.Shoulders);
        var map = new SkinMap();
        world.Engine.BuildSkin(a, b, hold: true, map);
        var shoulder = map.IndexOf(Place(b, "Left shoulder"));
        var middle = Place(b, "Left shoulder").WorldPos;
        var furthest = 0f;
        var random = new Random(3);
        for (var k = 0; k < 400; k++)
        {
            var on = new Vector2((float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f) * 1.2f;
            furthest = MathF.Max(furthest, Vector3.Distance(map.At(shoulder, on)!.Value.At, middle));
        }

        t.Check($"consent: with only the shoulders switched on, no point asked for is further from a shoulder's middle than its own area goes ({furthest * 100f:F1} cm)",
            map.Count == 2 && furthest <= SkinMap.Radius(PartTemplates.Shoulders) + 1e-4f);

        // Switched on for a pat only, a place is no skin for a hand that holds, and the other way round.
        Allow(world, b, PartTemplates.UpperArms, grab: false, slap: true);
        var holds = new SkinMap();
        var pats = new SkinMap();
        world.Engine.BuildSkin(a, b, hold: true, holds);
        world.Engine.BuildSkin(a, b, hold: false, pats);
        t.Check("consent: a place switched on for pats only is skin for a pet and none for a hand that holds", holds.Count == 2 && pats.Count == 4);

        // What is for adults is skin only while both take part in it.
        Allow(world, b, PartTemplates.Chest);
        world.Engine.BuildSkin(a, b, hold: true, holds);
        var withChest = holds.Count;
        b.NoAdult = true;
        world.Engine.BuildSkin(a, b, hold: true, holds);
        t.Check("consent: an adult place is skin for nobody on a body that takes no part in it", withChest == 4 && holds.Count == 2);
        b.NoAdult = false;

        // A hold dragged from the shoulder toward the upper arm, which may only be patted: the hand stops at the edge of the shoulder.
        var hand = a.Hands[Right];
        var ask = Ask(b, "Left shoulder", ActKind.Hold);
        hand.Asked = ask;
        var node = map.Nodes[shoulder];
        var toArm = Place(b, "Left upper arm").WorldPos - node.At;
        var way = Vector2.Normalize(new Vector2(Vector3.Dot(toArm, node.Across), Vector3.Dot(toArm, node.Along)));
        var worst = float.MinValue;
        for (var frame = 0; frame < 150; frame++)
        {
            ask.Quiet = 0f;
            ask.On = way * MathF.Min(frame * 0.004f, 0.3f);
            world.Frame();
            if (frame > 30)
                worst = MathF.Max(worst, Vector3.Distance(hand.Act!.Point, Place(b, "Left shoulder").WorldPos));
        }

        t.Check($"consent: a held hand dragged toward a place it may not hold stops at the edge of the one it is on ({worst * 100f:F1} cm from the shoulder's middle)",
            hand.Act is { Phase: ActPhase.Held } && worst <= SkinMap.Radius(PartTemplates.Shoulders) + 0.002f && worst > 0.05f);

        // And asked outright for the other place, it stays where it is.
        ask.Spot = Place(b, "Left upper arm");
        ask.On = Vector2.Zero;
        for (var frame = 0; frame < 60; frame++)
        {
            ask.Quiet = 0f;
            world.Frame();
        }

        t.Check("consent: nor does it go there when whoever asks names that place itself", hand.Act is { Phase: ActPhase.Held } && ReferenceEquals(hand.Act.Spot, Place(b, "Left shoulder")));

        // What may not begin at all is told to the log with the reason, once, however long it is asked for.
        var free = a.Hands[Left];
        var notes = world.Notes.Count;
        var refused = Ask(b, "Left upper arm", ActKind.Hold);
        free.Asked = refused;
        for (var frame = 0; frame < 90; frame++)
        {
            refused.Quiet = 0f;
            world.Frame();
        }

        free.Asked = null;
        var said = world.Notes.Skip(notes).Where(n => n.Contains("does not take hold of", StringComparison.Ordinal)).ToList();
        t.Check($"consent: a hold that may not begin is told to the log with its reason, once ({(said.Count > 0 ? said[0] : "nothing")})",
            free.Act == null && said.Count == 1 && said[0] == "One \"Left hand\" does not take hold of Two \"Left upper arm\" (not allowed there)");

        // The owner switches the upper arm on while the hand is held: now it goes.
        Allow(world, b, PartTemplates.UpperArms);
        for (var frame = 0; frame < 90; frame++)
        {
            ask.Quiet = 0f;
            world.Frame();
        }

        t.Check("consent: once its owner switches that place on for holding, the hand moves on to it",
            hand.Act is { Phase: ActPhase.Held } && ReferenceEquals(hand.Act.Spot, Place(b, "Left upper arm")) && Vector3.Distance(hand.Act.Point, Place(b, "Left upper arm").WorldPos) < 0.01f);
    }

    /// <summary> Moves a held hand as the mouse does: a little further along the skin each frame, named from the place nearest to it. </summary>
    private sealed class Dragger
    {
        private readonly World world;
        private readonly Member actor, body;
        private readonly SkinMap map = new();
        public int Node;
        public Vector2 On;
        public Vector2 Over;

        public Dragger(World world, Member actor, Member body, string place)
        {
            (this.world, this.actor, this.body) = (world, actor, body);
            world.Engine.BuildSkin(actor, body, hold: true, map);
            Node = map.IndexOf(Place(body, place));
        }

        public SpotState Spot => map.Nodes[Node].Spot;

        /// <summary> The way toward another place, along the skin of the one the hand is named from. </summary>
        public Vector2 Toward(string place)
        {
            world.Engine.BuildSkin(actor, body, hold: true, map);
            var here = map.Nodes[Node];
            var line = Place(body, place).WorldPos - map.At(Node, On)!.Value.At;
            var way = new Vector2(Vector3.Dot(line, here.Across), Vector3.Dot(line, here.Along));
            return way.LengthSquared() > 1e-8f ? Vector2.Normalize(way) : Vector2.Zero;
        }

        public void Move(Vector2 by, ActAsk ask)
        {
            world.Engine.BuildSkin(actor, body, hold: true, map);
            On = map.Clamp(Node, On + by, out Over);
            (Node, On) = map.Nearest(Node, On);
            (ask.Spot, ask.On, ask.Quiet) = (Spot, On, 0f);
        }
    }

    private static void AFreeHand(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.45f), 180f);
        var (world, a, b) = Facing(one, two);
        var hand = a.Hands[Right];
        var ask = Ask(b, "Left shoulder", ActKind.Hold);
        hand.Asked = ask;
        var drag = new Dragger(world, a, b, "Left shoulder");
        for (var frame = 0; frame < 40; frame++)
        {
            ask.Quiet = 0f;
            world.Frame();
        }

        // From here on the hand is on the skin, and only goes where it is dragged.
        var jumps = new SceneKit.Jumps(one, ("j_te_r", 0), ("j_ude_b_r", 0), ("j_naka_a_r", 0));

        var onShoulder = hand.Act is { Phase: ActPhase.Held } && Vector3.Distance(hand.Act.Point, Place(b, "Left shoulder").WorldPos) < 0.005f;

        // Dragged down over the shoulder to the upper arm, then on down the arm for as far as the arm's own area goes, and further.
        var offSkin = 0f;
        var offAllowed = float.MinValue;
        var path = 0f;
        var was = hand.Act!.Point;
        var places = new[] { "Left shoulder", "Left upper arm" };
        var reachedArm = -1;
        for (var frame = 0; frame < 170; frame++)
        {
            var way = reachedArm < 0 ? drag.Toward("Left upper arm") : new Vector2(0f, -1f);
            if (reachedArm < 0 && ReferenceEquals(drag.Spot, Place(b, "Left upper arm")) && drag.On.Length() < 0.01f)
                reachedArm = frame;

            drag.Move(way * 0.004f, ask);
            world.Frame();
            jumps.Sample();
            var palm = hand.Act!.Point + hand.Act.Normal * (HandShape.HalfThickness * hand.PalmLength);
            offSkin = MathF.Max(offSkin, Vector3.Distance(hand.ShownGripWorld, palm));
            offAllowed = MathF.Max(offAllowed, OffAllowed(b, hand.Act.Point, places));
            path += Vector3.Distance(hand.Act.Point, was);
            was = hand.Act.Point;
        }

        var (name, step, at) = jumps.MaxBeyond();
        var (kickName, kick, kickAt) = jumps.MaxKick();
        t.Check("free hand: a hold begins on the place that was pressed", onShoulder);
        t.Check($"free hand: dragged, the hand goes from the shoulder over to the upper arm and on down it ({path * 100f:F0} cm over the skin), its place now the upper arm",
            reachedArm > 0 && path > 0.2f && ReferenceEquals(hand.Act!.Spot, Place(b, "Left upper arm")) && hand.Act.Phase == ActPhase.Held);
        t.Check($"free hand: the palm stays on the skin all the way ({offSkin * 100f:F1} cm off at the most)", offSkin < 0.03f);
        t.Check($"free hand: and never leaves what is allowed ({offAllowed * 100f:F1} cm past it at the most)", offAllowed < 0.02f);
        t.Check($"free hand: past the edge of the last place it stops, and the rest of the drag is left over ({drag.Over.Length() * 1000f:F1} mm a frame)",
            drag.Over.Length() > 0.003f && Vector3.Distance(hand.Act.Point, Place(b, "Left upper arm").WorldPos) <= SkinMap.Radius(PartTemplates.UpperArms) + 0.01f);
        t.Check($"free hand: wrist, elbow and fingers never jump on the way ({name} {step * 100f:F1} cm in a frame at the most, {kickName} changing by {kick * 100f:F2} cm between two frames, at frame {kickAt})",
            step < 0.03f && kick < 0.012f && at >= 0);

        // Let go: the hand comes back, and everything is as the animation has it.
        hand.Asked = null;
        world.Run(240);
        world.Frame();
        t.Check("free hand: let go, the hand comes away and no bone holds anything of it", hand.Act == null && one.PoseIsUntouched(out _) && two.PoseIsUntouched(out _));

        // Over something soft the skin goes along with the hand a little, and comes back when it stops.
        var chest = Ask(b, "Left side of the chest", ActKind.Hold);
        hand.Asked = chest;
        var rest = two.WorldNow("j_mune_l");
        var chestDrag = new Dragger(world, a, b, "Left side of the chest");
        world.Run(1);
        for (var frame = 0; frame < 240; frame++)
        {
            chest.Quiet = 0f;
            world.Frame();
        }

        var still = two.WorldNow("j_mune_l") - rest;
        var dragged = 0f;
        for (var frame = 0; frame < 20; frame++)
        {
            chestDrag.Move(new Vector2(0f, -0.004f), chest);
            world.Frame();
            dragged = MathF.Max(dragged, rest.Y + still.Y - two.WorldNow("j_mune_l").Y);
        }

        for (var frame = 0; frame < 240; frame++)
        {
            chest.Quiet = 0f;
            world.Frame();
        }

        var back = Vector3.Distance(two.WorldNow("j_mune_l") - rest, still);
        t.Check($"free hand: what is soft goes along with a hand moving over it ({dragged * 1000f:F1} mm down with a hand going down) and comes back when the hand stops ({back * 1000f:F2} mm off)",
            dragged > 0.002f && dragged < 0.05f && back < 0.001f);
    }

    private static void AFarHandFollowsSoftly(T t)
    {
        // A pair's hand: where it is comes in a few times a second, in steps. On this screen it glides.
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.45f), 180f);
        var (world, a, b) = Facing(one, two);
        a.IsLocal = false;
        var hand = a.Hands[Right];
        var ask = Ask(b, "Left shoulder", ActKind.Hold);
        hand.Asked = ask;
        for (var frame = 0; frame < 40; frame++)
        {
            ask.Quiet = 0f;
            world.Frame();
        }

        var jumps = new SceneKit.Jumps(one, ("j_te_r", 0), ("j_ude_b_r", 0));
        var drag = new Dragger(world, a, b, "Left shoulder");
        var last = new ActAsk();
        for (var frame = 0; frame < 150; frame++)
        {
            // The sender's hand moves every frame; what arrives here is every fifteenth of them.
            var way = ReferenceEquals(drag.Spot, Place(b, "Left upper arm")) ? new Vector2(0f, -1f) : drag.Toward("Left upper arm");
            drag.Move(way * 0.003f, last);
            if (frame % 15 == 0)
                (ask.Spot, ask.On) = (last.Spot, last.On);
            ask.Quiet = 0f;
            world.Frame();
            jumps.Sample();
        }

        var (name, step, _) = jumps.MaxBeyond();
        var (kickName, kick, _) = jumps.MaxKick();
        t.Check($"far hand: told where a pair's hand is only four times a second, the hand glides there ({name} {step * 100f:F1} cm in a frame at the most, {kickName} changing by {kick * 100f:F2} cm between two frames)",
            step < 0.02f && kick < 0.006f && ReferenceEquals(hand.Act!.Spot, Place(b, "Left upper arm")));
    }

    /// <summary> Runs one act from the frame after it was asked for until the hand is free again, and notes how the hand and the body moved. </summary>
    private sealed class Watch
    {
        public readonly List<Vector3> Palm = new(), Wrist = new(), Skin = new(), Facing = new();
        public readonly List<ActPhase?> Phase = new();
        public int LandedAt = -1, Frames;
        public float Strength;
        public SceneKit.Jumps Jumps = null!;

        public static Watch Of(World world, FakeCharacter body, HandState hand, int most = 400)
        {
            var watch = new Watch { Jumps = new SceneKit.Jumps(body, ("j_te_r", 0), ("j_ude_b_r", 0), ("j_naka_a_r", 0)) };
            for (var frame = 0; frame < most && (hand.Act != null || hand.Asked != null); frame++)
            {
                world.Frame();
                watch.Jumps.Sample();
                watch.Phase.Add(hand.Act?.Phase);
                watch.Palm.Add(hand.ShownGripWorld);
                watch.Wrist.Add(body.WorldNow("j_te_r"));
                watch.Skin.Add(hand.Act?.Point ?? Vector3.Zero);
                watch.Facing.Add(hand.Act?.Normal ?? Vector3.UnitY);
                if (watch.LandedAt < 0 && world.Engine.Landed.Count > 0)
                {
                    watch.LandedAt = frame;
                    watch.Strength = world.Engine.Landed[0].Strength;
                }

                watch.Frames++;
            }

            return watch;
        }

        /// <summary> The frames a phase lasted, first and last. </summary>
        public (int From, int To) Of(ActPhase phase) => (Phase.IndexOf(phase), Phase.LastIndexOf(phase));

        /// <summary> The fastest the wrist went between two frames, in metres a second, within some frames. </summary>
        public float Fastest(int from, int to)
        {
            var most = 0f;
            for (var k = Math.Max(from, 1); k <= to && k < Wrist.Count; k++)
                most = MathF.Max(most, Vector3.Distance(Wrist[k], Wrist[k - 1]) * 60f);
            return most;
        }
    }

    private static void APet(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.45f), 180f);
        var (world, a, b) = Facing(one, two);
        var hand = a.Hands[Right];
        var head = Place(b, "Head");
        var skull = two.Now("j_kao");

        hand.Asked = Ask(b, "Head", ActKind.Tap, 0.25f);
        var bowed = 0f;
        var watch = new Watch { Jumps = new SceneKit.Jumps(one, ("j_te_r", 0), ("j_ude_b_r", 0), ("j_naka_a_r", 0)) };
        var movedBeforeLanding = false;
        for (var frame = 0; frame < 400 && (hand.Act != null || hand.Asked != null); frame++)
        {
            world.Frame();
            watch.Jumps.Sample();
            watch.Phase.Add(hand.Act?.Phase);
            watch.Palm.Add(hand.ShownGripWorld);
            watch.Skin.Add(hand.Act?.Point ?? Vector3.Zero);
            watch.Facing.Add(hand.Act?.Normal ?? Vector3.UnitY);
            if (watch.LandedAt < 0 && world.Engine.Landed.Count > 0)
                (watch.LandedAt, watch.Strength) = (frame, world.Engine.Landed[0].Strength);

            var turn = Quaternion.Normalize(two.Now("j_kao").Rot * Quaternion.Conjugate(skull.Rot));
            var angle = 2f * MathF.Acos(Math.Clamp(MathF.Abs(turn.W), 0f, 1f)) * 180f / MathF.PI;
            if (watch.LandedAt < 0 && angle > 0.01f)
                movedBeforeLanding = true;
            bowed = MathF.Max(bowed, angle);
            watch.Frames++;
        }

        var (first, last) = watch.Of(ActPhase.Stroke);
        var strokes = first >= 0;

        // How the palm goes along the top of the head: its way from the front to the back, and how often it turns round.
        var front = Vector3.Transform(Vector3.UnitZ, head.FrameRot);
        var turns = 0;
        var reach = (Min: float.MaxValue, Max: float.MinValue);
        var offSkin = 0f;
        var sideways = 0f;
        var direction = 0;
        for (var k = first + 1; strokes && k <= last; k++)
        {
            var along = Vector3.Dot(watch.Skin[k] - head.WorldPos, front);
            var before = Vector3.Dot(watch.Skin[k - 1] - head.WorldPos, front);
            reach = (MathF.Min(reach.Min, along), MathF.Max(reach.Max, along));
            var now = along - before > 2e-4f ? 1 : along - before < -2e-4f ? -1 : 0;
            if (now != 0 && direction != 0 && now != direction)
                turns++;
            if (now != 0)
                direction = now;
            var palm = watch.Skin[k] + watch.Facing[k] * (HandShape.HalfThickness * hand.PalmLength);
            offSkin = MathF.Max(offSkin, Vector3.Distance(watch.Palm[k], palm));
            sideways = MathF.Max(sideways, MathF.Abs(Vector3.Dot(watch.Palm[k] - head.WorldPos, Vector3.Transform(Vector3.UnitX, head.FrameRot))));
        }

        var lasted = strokes ? (last - first + 1) / 60f : 0f;
        t.Check($"pet: a click is a pet: the palm comes down on the skin and stays on it for {lasted:F1} s ({offSkin * 100f:F1} cm off it at the most)",
            strokes && watch.LandedAt > 0 && watch.LandedAt <= first && lasted is > 0.9f and < 1.6f && offSkin < 0.015f);
        t.Check($"pet: it strokes back and forth: {turns + 1} times across, {(reach.Max - reach.Min) * 100f:F0} cm from end to end", turns == LinkEngine.PetStrokes - 1 && reach.Max - reach.Min is > 0.07f and < 0.14f);
        t.Check($"pet: over the head it goes from the front to the back and back again, not sideways ({sideways * 100f:F1} cm to the side at the most)", sideways < 0.02f);
        t.Check($"pet: it lands lightly ({watch.Strength:F2} of full strength), and nothing on the body moves before it does", watch.Strength is > 0f and <= 0.25f && !movedBeforeLanding);
        t.Check($"pet: the head bows a little under it and no more ({bowed:F1} degrees)", bowed is > 0.5f and < 6f);

        // On the skin the hand moves slowly; on the way there and back it is quicker, and nowhere does anything jump.
        var (slowest, sharpest) = (0f, 0f);
        for (var k = first + 2; strokes && k <= last; k++)
        {
            slowest = MathF.Max(slowest, Vector3.Distance(watch.Palm[k], watch.Palm[k - 1]));
            sharpest = MathF.Max(sharpest, Vector3.Distance(watch.Palm[k] - watch.Palm[k - 1], watch.Palm[k - 1] - watch.Palm[k - 2]));
        }

        var (name, step, at) = watch.Jumps.MaxBeyond();
        var (kickName, kick, kickAt) = watch.Jumps.MaxKick();
        t.Check($"pet: while it strokes the palm goes {slowest * 100f:F1} cm in a frame at the most, changing by {sharpest * 100f:F2} cm between two frames", slowest < 0.015f && sharpest < 0.004f);
        t.Check($"pet: wrist, elbow and fingers never jump from the first frame to the last ({name} {step * 100f:F1} cm in a frame at the most at {at}, {kickName} changing by {kick * 100f:F2} cm between two frames at {kickAt})",
            step < 0.06f && kick < 0.02f);
        var (lift, _) = watch.Of(ActPhase.Lift);
        t.Check("pet: at the end it lifts off and the hand goes back", lift > last && watch.Phase[^1] is null or ActPhase.Return && hand.Act == null);
        world.Run(200);
        world.Frame();
        t.Check("pet: afterwards the body has come to rest and no bone holds anything of it", b.Give.Count == 0 && one.PoseIsUntouched(out _) && two.PoseIsUntouched(out _));

        // Along an arm it goes along the arm, whatever way the body faces.
        hand.Asked = Ask(b, "Left upper arm", ActKind.Tap, 0.25f);
        watch = Watch.Of(world, one, hand);
        (first, last) = watch.Of(ActPhase.Stroke);
        var line = Vector3.Normalize(two.WorldNow("j_ude_b_l") - two.WorldNow("j_ude_a_l"));
        var alongArm = 0f;
        var acrossArm = 0f;
        for (var k = first + 1; first >= 0 && k <= last; k++)
        {
            var moved = watch.Palm[k] - watch.Palm[first];
            alongArm = MathF.Max(alongArm, MathF.Abs(Vector3.Dot(moved, line)));
            acrossArm = MathF.Max(acrossArm, (moved - line * Vector3.Dot(moved, line)).Length());
        }

        t.Check($"pet: on an upper arm it strokes along the arm ({alongArm * 100f:F1} cm along, {acrossArm * 100f:F1} cm across)", alongArm > 0.06f && acrossArm < alongArm * 0.35f);

        // With a little movement of the mouse in the click, it goes that way instead.
        world.Run(120);
        hand.Asked = Ask(b, "Left upper arm", ActKind.Tap, 0.25f, way: new Vector2(1f, 0f));
        watch = Watch.Of(world, one, hand);
        (first, last) = watch.Of(ActPhase.Stroke);
        var asked = 0f;
        var other = 0f;
        for (var k = first + 1; first >= 0 && k <= last; k++)
        {
            var moved = watch.Skin[k] - watch.Skin[first];
            other = MathF.Max(other, MathF.Abs(Vector3.Dot(moved, line)));
            asked = MathF.Max(asked, (moved - line * Vector3.Dot(moved, line)).Length());
        }

        t.Check($"pet: with a way given by the click it strokes that way ({asked * 100f:F1} cm across the arm, {other * 100f:F1} cm along)", asked > 0.04f && other < asked * 0.5f);

        // Something soft gives gently under it.
        world.Run(120);
        var rest = two.WorldNow("j_mune_l");
        hand.Asked = Ask(b, "Left side of the chest", ActKind.Tap, 0.25f);
        var gave = 0f;
        for (var frame = 0; frame < 300 && (hand.Act != null || hand.Asked != null); frame++)
        {
            world.Frame();
            gave = MathF.Max(gave, Vector3.Distance(two.WorldNow("j_mune_l"), rest));
        }

        world.Run(200);
        t.Check($"pet: what is soft gives gently under the palm ({gave * 1000f:F1} mm at the most) and is back at rest after", gave is > 0.001f and < 0.02f && Vector3.Distance(two.WorldNow("j_mune_l"), rest) < 1e-5f && b.Give.Count == 0);
    }

    private static void APat(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.45f), 180f);
        var (world, a, b) = Facing(one, two);
        var hand = a.Hands[Right];
        hand.Asked = Ask(b, "Head", ActKind.Tap, 0.25f, strokes: 1);
        var pat = Watch.Of(world, one, hand);
        var (first, last) = pat.Of(ActPhase.Stroke);
        world.Run(120);
        hand.Asked = Ask(b, "Head", ActKind.Tap, 0.25f);
        var pet = Watch.Of(world, one, hand);
        var (petFirst, petLast) = pet.Of(ActPhase.Stroke);
        var (name, step, _) = pat.Jumps.MaxBeyond();
        var (kickName, kick, _) = pat.Jumps.MaxKick();
        t.Check($"pat: a very quick click is a short pat: once across in {(last - first + 1) / 60f:F2} s, where a pet takes {(petLast - petFirst + 1) / 60f:F2} s; over in {pat.Frames / 60f:F1} s against {pet.Frames / 60f:F1} s",
            first >= 0 && last - first + 1 is > 8 and < 20 && petLast - petFirst > 3 * (last - first) && pat.Frames < pet.Frames - 40);
        t.Check($"pat: as smooth as a pet ({name} {step * 100f:F1} cm in a frame at the most, {kickName} changing by {kick * 100f:F2} cm between two frames)", step < 0.06f && kick < 0.02f);
    }

    private static void PetsGoWithTheBody(T t)
    {
        // The one being petted sways as an idle animation does: the palm stays on the skin.
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.45f), 180f);
        var (world, a, b) = Facing(one, two);
        var sway = new SceneKit.IdleSway(two);
        var hand = a.Hands[Right];
        hand.Asked = Ask(b, "Left shoulder", ActKind.Tap, 0.25f);
        var off = 0f;
        for (var frame = 0; frame < 300 && (hand.Act != null || hand.Asked != null); frame++)
        {
            sway.Set(new Vector3(0.015f * MathF.Sin(frame * 0.05f), 0.006f * MathF.Sin(frame * 0.08f), 0.01f * MathF.Cos(frame * 0.045f)));
            world.Frame();
            if (hand.Act is { Phase: ActPhase.Stroke } act)
                off = MathF.Max(off, Vector3.Distance(hand.ShownGripWorld, act.Point + act.Normal * (HandShape.HalfThickness * hand.PalmLength)));
        }

        t.Check($"pet: on a body that sways the palm stays on the skin ({off * 100f:F1} cm off at the most)", off is > 0f and < 0.02f);
    }

    private static void PettingOn(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.45f), 180f);
        var (world, a, b) = Facing(one, two);
        var hand = a.Hands[Right];
        hand.Asked = Ask(b, "Head", ActKind.Tap, 0.25f);
        var began = 0;
        var strokeFrames = 0;
        var again = -1;
        var jumps = new SceneKit.Jumps(one, ("j_te_r", 0), ("j_ude_b_r", 0));
        for (var frame = 0; frame < 500 && (hand.Act != null || hand.Asked != null); frame++)
        {
            // Two more clicks while it strokes.
            if (hand.Act is { Phase: ActPhase.Stroke } && hand.Asked == null && (frame == 60 || frame == 85))
            {
                hand.Asked = Ask(b, "Head", ActKind.Tap, 0.25f);
                again = hand.Asked.Serial;
            }

            world.Frame();
            jumps.Sample();
            began += world.Engine.Began.Count;
            if (hand.Act is { Phase: ActPhase.Stroke })
                strokeFrames++;
        }

        var (name, step, _) = jumps.MaxBeyond();
        t.Check($"petting on: clicking again while a pet strokes keeps it stroking ({strokeFrames / 60f:F1} s on the skin instead of {LinkEngine.PetStrokes * LinkEngine.PetStrokeFor:F1} s), without the hand leaving the skin or jumping ({name} {step * 100f:F1} cm in a frame at the most)",
            strokeFrames > 60 * LinkEngine.PetStrokes * LinkEngine.PetStrokeFor * 1.4f && step < 0.06f);
        t.Check("petting on: each of those clicks is told like an act that began, so pairs see the pet go on too", began == 3 && hand.ActSerial == again);

        // However often it is clicked, a pet ends.
        hand.Asked = Ask(b, "Head", ActKind.Tap, 0.25f);
        var frames = 0;
        var offSkinAt = 0;
        for (; frames < 1200 && (hand.Act != null || hand.Asked != null); frames++)
        {
            if (hand.Asked == null && frames < 300 && frames % 13 == 0)
                hand.Asked = Ask(b, "Head", ActKind.Tap, 0.25f);
            world.Frame();
            if (hand.Act is { Phase: ActPhase.Stroke })
                offSkinAt = frames;
        }

        t.Check($"petting on: once the clicking stops, so does the pet: the palm is off the skin {(offSkinAt - 300) / 60f:F1} s after five seconds of clicking, the hand back {(frames - 300) / 60f:F1} s after",
            offSkinAt is > 300 and < 400 && frames < 540);

        // A slap asked for while the hand is still on its way to pet is not kept waiting, nor lost.
        world.Run(200);
        hand.Asked = Ask(b, "Head", ActKind.Tap, 0.25f);
        world.Run(8);
        var onItsWay = hand.Act is { Kind: ActKind.Tap, Phase: ActPhase.Back };
        var wristBefore = one.WorldNow("j_te_r");
        hand.Asked = Ask(b, "Left shoulder", ActKind.Slap, 0.6f);
        world.Frame();
        var wristMoved = Vector3.Distance(one.WorldNow("j_te_r"), wristBefore);
        var landed = false;
        for (var frame = 0; frame < 120 && hand.Act != null; frame++)
        {
            world.Frame();
            landed |= world.Engine.Landed.Any(l => l.Kind == ActKind.Slap);
        }

        t.Check($"petting on: a slap asked for while the hand is on its way to pet takes over at once and lands ({wristMoved * 100f:F1} cm in the frame it takes over)",
            onItsWay && landed && wristMoved < 0.04f);

        // A click somewhere else takes the hand there from the skin, without waiting for the pet to end.
        world.Run(60);
        hand.Asked = Ask(b, "Head", ActKind.Tap, 0.25f);
        world.Run(50);
        var stroking = hand.Act is { Phase: ActPhase.Stroke };
        var before = one.WorldNow("j_te_r");
        hand.Asked = Ask(b, "Left shoulder", ActKind.Tap, 0.25f);
        world.Frame();
        var moved = Vector3.Distance(one.WorldNow("j_te_r"), before);
        world.Frame();
        t.Check($"petting on: a click on another place takes the hand there at once, from where it is ({moved * 100f:F1} cm in that frame)",
            stroking && hand.Act is { Phase: ActPhase.Back } && ReferenceEquals(hand.Act.Spot, Place(b, "Left shoulder")) && moved < 0.03f);
    }

    private static void ASlapWithWeight(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.45f), 180f);
        var (world, a, b) = Facing(one, two);
        var hand = a.Hands[Right];
        var place = Place(b, "Left side of the chest");

        (Watch Watch, float Wound, float Along, float Bounce, float Peak, float Early, float Late) Slap(float strength)
        {
            world.Run(200);
            hand.Asked = Ask(b, "Left side of the chest", ActKind.Slap, strength, new Vector2(1f, 0f));
            var watch = Watch.Of(world, one, hand);
            var (back, backEnd) = watch.Of(ActPhase.Back);
            var (swing, swingEnd) = watch.Of(ActPhase.Swing);

            // How far off the skin the palm was at the top of the wind-up, measured along the way the skin faces.
            var wound = backEnd >= 0 ? Vector3.Dot(watch.Palm[backEnd] - place.WorldPos, place.WorldOut) : 0f;

            // After it landed: how far it went on along the skin, and how far it came off again before going back.
            var (slide, slideEnd) = watch.Of(ActPhase.Slide);
            var (lift, liftEnd) = watch.Of(ActPhase.Lift);
            var along = slide >= 0 ? Vector3.Distance(watch.Skin[slideEnd], watch.Skin[watch.LandedAt]) : 0f;
            var bounce = lift >= 0 ? Vector3.Dot(watch.Palm[liftEnd] - watch.Skin[liftEnd], watch.Facing[liftEnd]) : 0f;

            // The swing: the fastest of it, and its first half against its second.
            var middle = (swing + swingEnd + 1) / 2;
            return (watch, wound, along, bounce, watch.Fastest(swing, swingEnd + 1), watch.Fastest(swing, middle), watch.Fastest(middle + 1, swingEnd + 1));
        }

        var full = Slap(1f);
        var half = Slap(0.6f);
        var light = Slap(0.35f);
        var (backFrom, backTo) = full.Watch.Of(ActPhase.Back);
        t.Check($"slap: it winds up first, clearly back from the body: the palm {full.Wound * 100f:F0} cm off the skin for a full one, {half.Wound * 100f:F0} cm at 60 %, {light.Wound * 100f:F0} cm for a light one",
            full.Wound > 0.22f && half.Wound > 0.15f && light.Wound is > 0.08f and < 0.17f && full.Wound > half.Wound + 0.04f && half.Wound > light.Wound + 0.02f);
        t.Check($"slap: the wind-up takes its time ({(backTo - backFrom + 1) / 60f:F2} s for a full one), the swing does not ({(full.Watch.LandedAt - backTo) / 60f:F2} s)",
            backTo - backFrom + 1 is >= 14 and <= 30 && full.Watch.LandedAt - backTo is >= 4 and <= 9);
        t.Check($"slap: the swing gets faster and faster ({full.Early:F1} m/s in its first half, {full.Late:F1} m/s in its second), fastest as it lands",
            full.Late > full.Early * 1.5f);
        t.Check($"slap: a full one is fast ({full.Peak:F1} m/s at the wrist), one at 60 % less so ({half.Peak:F1} m/s), a light one gentle ({light.Peak:F1} m/s)",
            full.Peak is > 5f and < 11f && half.Peak < full.Peak - 0.5f && light.Peak < half.Peak - 0.4f && light.Peak < 4.5f);
        t.Check($"slap: landed, the hand goes on along the skin ({full.Along * 100f:F0} cm for a full one, {light.Along * 100f:F0} cm for a light one) and bounces off ({full.Bounce * 100f:F0} cm, {light.Bounce * 100f:F0} cm)",
            full.Along > 0.08f && light.Along is > 0.03f and < 0.08f && full.Bounce > 0.06f && light.Bounce is > 0.03f and < 0.07f);
        t.Check($"slap: it lands once each time, as hard as asked ({full.Watch.Strength:F2}, {half.Watch.Strength:F2}, {light.Watch.Strength:F2})",
            MathF.Abs(full.Watch.Strength - 1f) < 1e-4f && MathF.Abs(half.Watch.Strength - 0.6f) < 1e-4f && MathF.Abs(light.Watch.Strength - 0.35f) < 1e-4f);

        // Fast is not a jump: outside the swing itself nothing moves quickly, and within it never further in a frame than a fast hand does.
        var (swingFrom, swingTo) = full.Watch.Of(ActPhase.Swing);
        var outside = MathF.Max(full.Watch.Fastest(1, swingFrom - 1), full.Watch.Fastest(full.Watch.LandedAt + 2, full.Watch.Frames - 1));
        var (kickName, kick, kickAt) = full.Watch.Jumps.MaxKick();
        t.Check($"slap: outside the swing the hand never goes faster than {outside:F1} m/s; in it, never further than {full.Peak / 60f * 100f:F0} cm in a frame; the sharpest change between two frames is the landing itself ({kickName} {kick * 100f:F1} cm at frame {kickAt}, landing at {full.Watch.LandedAt})",
            outside < 4.5f && full.Peak / 60f < 0.18f && kickAt >= swingFrom && kickAt <= full.Watch.LandedAt + 2);

        // Without a way given, a hand swings the way it does by itself: the right hand across its own body, toward its left.
        world.Run(200);
        hand.Asked = Ask(b, "Left side of the chest", ActKind.Slap, 1f);
        var plain = Watch.Of(world, one, hand);
        var (slideFrom, slideTo) = plain.Of(ActPhase.Slide);
        var went = slideFrom >= 0 ? plain.Skin[slideTo] - plain.Skin[plain.LandedAt] : Vector3.Zero;
        t.Check($"slap: with no way given the right hand swings across its own body and goes on that way along the skin ({went.X * 100f:F0} cm toward its left)", went.X > 0.04f);

        // The owner's limit caps all of it, the wind-up included.
        b.Setup.SlapMost = 0.35f;
        var capped = Slap(1f);
        b.Setup.SlapMost = 1f;
        t.Check($"slap: with the body's owner allowing 35 %, a full slap is a light one in every way ({capped.Wound * 100f:F0} cm wind-up, {capped.Peak:F1} m/s, landing at {capped.Watch.Strength:F2})",
            MathF.Abs(capped.Wound - light.Wound) < 0.01f && MathF.Abs(capped.Peak - light.Peak) < 0.3f && MathF.Abs(capped.Watch.Strength - 0.35f) < 1e-4f);
    }

    private static void WhatTheBodyTakes(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.45f), 180f);
        var (world, a, b) = Facing(one, two);
        var hand = a.Hands[Right];

        (float Soft, float Head, float Trunk) Slap(string place, string bone, int partial, float strength)
        {
            world.Run(240);
            var rest = two.WorldNow(bone, partial);
            var (skull, spine) = (two.Now("j_kao"), two.Now("j_sebo_a"));
            hand.Asked = Ask(b, place, ActKind.Slap, strength, new Vector2(1f, 0f));
            var (soft, head, trunk) = (0f, 0f, 0f);
            for (var frame = 0; frame < 200; frame++)
            {
                world.Frame();
                soft = MathF.Max(soft, Vector3.Distance(two.WorldNow(bone, partial), rest));
                head = MathF.Max(head, Angle(two.Now("j_kao").Rot, skull.Rot));
                trunk = MathF.Max(trunk, Angle(two.Now("j_sebo_a").Rot, spine.Rot));
            }

            return (soft, head, trunk);
        }

        static float Angle(Quaternion now, Quaternion rest)
        {
            var turn = Quaternion.Normalize(now * Quaternion.Conjugate(rest));
            return 2f * MathF.Acos(Math.Clamp(MathF.Abs(turn.W), 0f, 1f)) * 180f / MathF.PI;
        }

        var full = Slap("Left side of the chest", "j_mune_l", 0, 1f);
        var half = Slap("Left side of the chest", "j_mune_l", 0, 0.6f);
        var light = Slap("Left side of the chest", "j_mune_l", 0, 0.35f);
        t.Check($"give: what is soft swings clearly under a full slap ({full.Soft * 100f:F1} cm), less at 60 % ({half.Soft * 100f:F1} cm), little under a light one ({light.Soft * 100f:F1} cm)",
            full.Soft is > 0.03f and < 0.09f && half.Soft is > 0.015f && half.Soft < full.Soft * 0.8f && light.Soft < half.Soft * 0.8f && light.Soft < 0.02f);
        t.Check($"give: the upper body takes the knock of a full slap ({full.Trunk:F1} degrees), and next to none of a light one ({light.Trunk:F1} degrees)",
            full.Trunk is > 3f and < 12f && light.Trunk < 1f);

        var cheek = Slap("Left cheek", "j_f_hoho_l", 1, 1f);
        var cheekLight = Slap("Left cheek", "j_f_hoho_l", 1, 0.35f);
        t.Check($"give: a full slap in the face turns the head ({cheek.Head:F0} degrees), a light one hardly ({cheekLight.Head:F1} degrees), and neither moves the upper body",
            cheek.Head is > 8f and < 26f && cheekLight.Head < 3f && cheek.Trunk < 0.01f);

        // The owner's limit and their softness setting have the last word here too.
        b.Setup.SlapMost = 0.35f;
        var capped = Slap("Left side of the chest", "j_mune_l", 0, 1f);
        b.Setup.SlapMost = 1f;
        b.Setup.Give = 0f;
        var stiff = Slap("Left side of the chest", "j_mune_l", 0, 1f);
        b.Setup.Give = 1f;
        t.Check($"give: capped by the body's owner, a full slap gives as a light one ({capped.Soft * 100f:F1} cm), and with softness at nothing, not at all ({stiff.Soft * 1000f:F2} mm)",
            MathF.Abs(capped.Soft - light.Soft) < 0.003f && stiff.Soft < 1e-5f && stiff.Trunk < 0.01f);
        world.Run(300);
        world.Frame();
        t.Check("give: afterwards the body is at rest and no bone holds anything of it", b.Give.Count == 0 && two.PoseIsUntouched(out _) && one.PoseIsUntouched(out _));
    }

    private static void WhatGoesToPairs(T t)
    {
        // Where on the skin a hand is fits what is sent: a place and a distance from its middle, never further than fits.
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.45f), 180f);
        var (world, a, b) = Facing(one, two);
        var map = new SkinMap();
        world.Engine.BuildSkin(a, b, hold: true, map);
        var furthest = 0f;
        var random = new Random(11);
        for (var node = 0; node < map.Count; node++)
        {
            for (var k = 0; k < 200; k++)
            {
                var asked = new Vector2((float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f) * 1.5f;
                var (near, on) = map.Nearest(node, asked);
                furthest = MathF.Max(furthest, on.Length());
                furthest = MathF.Max(furthest, map.Clamp(near, on, out _).Length());
            }
        }

        t.Check($"travels: wherever a hand is on the skin, it is named within {furthest * 100f:F0} cm of a place's middle, which fits what goes to pairs ({short.MaxValue / 100_000f * 100f:F0} cm)",
            furthest <= SkinMap.OnMost + 1e-4f && SkinMap.OnMost < short.MaxValue / 100_000f);

        // Nonsense from outside does no harm.
        var hand = a.Hands[Right];
        var ask = Ask(b, "Left shoulder", ActKind.Hold, on: new Vector2(float.NaN, 40f));
        hand.Asked = ask;
        var ok = true;
        for (var frame = 0; frame < 60; frame++)
        {
            ask.Quiet = 0f;
            if (frame == 30)
                ask.On = new Vector2(1e9f, -1e9f);
            world.Frame();
            ok &= hand.Act == null || float.IsFinite(hand.Act.Point.X + hand.Act.Point.Y + hand.Act.Point.Z);
        }

        t.Check("travels: a distance that makes no sense leaves the hand on allowed skin all the same",
            ok && hand.Act is { Phase: ActPhase.Held } && OffAllowed(b, hand.Act.Point, b.Spots.Where(s => s.Found).Select(s => s.Setup.Name).ToArray()) < 0.02f);
        hand.Asked = null;
        world.Run(200);
        hand.Asked = Ask(b, "Left shoulder", ActKind.Tap, 0.25f, way: new Vector2(float.NaN, 1f), strokes: 9999);
        var frames = 0;
        for (; frames < 2000 && (hand.Act != null || hand.Asked != null); frames++)
            world.Frame();
        world.Frame();
        t.Check($"travels: nor does a pet asked for with a nonsense way and thousands of strokes: it strokes at the most {LinkEngine.PetStrokesMost} times and ends ({frames / 60f:F1} s)",
            frames < 60 * (LinkEngine.PetStrokesMost * LinkEngine.PetStrokeFor + 3f) && one.PoseIsUntouched(out _));
    }
}
