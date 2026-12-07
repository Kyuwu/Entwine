using System;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary>
/// The link engine and the bone writer run against made-up characters.
/// The plug body stands at the origin facing +Z; its chain starts at (0, 0.85, 0.05) and is 0.15 long with its tip.
/// A socket body turned 180 degrees and placed at (x, 0.05, z) has its front socket at world (x, 0.85, z - 0.03).
/// </summary>
internal static unsafe class RigTests
{
    private static readonly string[] ChainNames = ["iv_ochinko_a", "iv_ochinko_b", "iv_ochinko_c", "iv_ochinko_d", "iv_ochinko_e", "iv_ochinko_f"];

    /// <summary> Where to put a socket body so its front socket is this far in front of the plug's base. </summary>
    private static Vector3 SocketBodyAt(float distance, float sideways = 0f) => new(sideways, 0.05f, 0.05f + distance + 0.03f);

    public static void Run(T t)
    {
        BasicLink(t);
        HangingBoneFollows(t);
        KeptPoseDoesNotPileUp(t);
        WholeBodyMotionCarriesFaceAndHair(t);
        ScaledChainIsBuiltOn(t);
        SeveralCharacters(t);
        NoLinkToOneself(t);
        SwitchingSocketsFades(t);
        StretchOnlyOnTheWayOut(t);
        RingSocket(t);
        MissingBonesStayQuiet(t);
        ScaledCharacters(t);
        MouthAndTongue(t);
        NoFlutterAtTheEdgeOfReach(t);
        MovedSpot(t);
        ReactionsStayInRange(t);
        PairSwitchesParts(t);
        SomeoneAway(t);
        KeptPoseShrinks(t);
        PushedInAllTheWay(t);
    }

    /// <summary>
    /// Seen in the game: pushed in so far that the plug's first bone got to the entrance and past it, the plug shot
    /// off sideways and let go. And what was in went straight on, out through the other side of the body.
    /// </summary>
    private static void PushedInAllTheWay(T t)
    {
        using var plugBody = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var socketBody = FakeCharacter.WithSockets(SocketBodyAt(0.10f), 180f);
        var world = new World();
        var a = world.Add(plugBody, "A");
        var b = world.Add(socketBody, "B");
        world.Run(120);
        var plug = a.Plugs[0];
        var socket = b.Sockets[0];
        t.Check("all the way: linked to begin with", ReferenceEquals(plug.Target, socket) && plug.Weight == 1f);

        // The socket knows the way on inside its body: up the spine from the hips, never down to the floor.
        var rising = socket.ChannelCount >= 3;
        for (var i = 0; i < socket.ChannelCount; i++)
            rising &= socket.ChannelWorld[i].Y > 0.8f && (i == 0 || socket.ChannelWorld[i].Y >= socket.ChannelWorld[i - 1].Y - 1e-4f);
        t.Check($"all the way: the way on inside runs up the body ({socket.ChannelCount} points, a turn of {socket.ChannelRadius * 100f:F0} cm)", rising && socket.ChannelRadius > 0.05f && socket.ChannelRadius < 0.15f);

        // A little to one side, settled there; then the other body comes on, a millimetre a frame, until the
        // entrance is 3 cm past the plug's first bone.
        socketBody.Place(SocketBodyAt(0.10f, sideways: 0.004f), 180f, 1f);
        world.Run(60);
        var held = true;
        var folded = false;
        var worstStep = 0f;
        var last = plugBody.Now("iv_ochinko_f").Pos;
        for (var k = 0; k <= 130; k++)
        {
            socketBody.Place(SocketBodyAt(0.10f - 0.001f * k, sideways: 0.004f), 180f, 1f);
            world.Frame();
            held &= ReferenceEquals(plug.Target, socket) && plug.Weight > 0.98f;
            var now = plugBody.Now("iv_ochinko_f").Pos;
            worstStep = MathF.Max(worstStep, Vector3.Distance(now, last));
            last = now;
            for (var i = 1; i + 1 < ChainNames.Length; i++)
            {
                var (one, two, three) = (plugBody.Now(ChainNames[i - 1]).Pos, plugBody.Now(ChainNames[i]).Pos, plugBody.Now(ChainNames[i + 1]).Pos);
                folded |= Vector3.Dot(Vector3.Normalize(three - two), Vector3.Normalize(two - one)) < 0.5f;
            }
        }

        world.Run(30);
        t.Check("all the way: the plug never lets go", held && ReferenceEquals(plug.Target, socket) && plug.Weight == 1f);
        t.Check($"all the way: it is in all the way ({plug.DepthFraction:F3})", plug.DepthFraction > 0.99f);
        t.Check($"all the way: the tip never jumps (largest step {worstStep * 1000f:F2} mm a frame)", worstStep < 0.004f);
        t.Check("all the way: no bone folds back on the one before it", !folded);
        t.NearV("all the way: the base bone stays", plugBody.Now("iv_ochinko_a").Pos, plugBody.Rest("iv_ochinko_a").Pos, 1e-6f);
        t.Check("all the way: the base of the plug still points as it did",
            DeformMath.AngleDegrees(plugBody.Now("iv_ochinko_b").Pos - plugBody.Now("iv_ochinko_a").Pos, plugBody.Rest("iv_ochinko_b").Pos - plugBody.Rest("iv_ochinko_a").Pos) < 12f);
    }

    /// <summary>
    /// However a socket's reactions are set, and however thick the plug, the bone they work on never shrinks to
    /// nothing, turns inside out, or grows past what one reaction may ask for.
    /// </summary>
    private static void ReactionsStayInRange(T t)
    {
        // The chain arrives half as thick again, as Customize+ can leave it, so every reaction follows it further.
        using var plugBody = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        foreach (var name in ChainNames)
            plugBody.Rest(name).Scale = new Vector3(1.5f, 1.5f, 1f);

        using var socketBody = FakeCharacter.WithSockets(SocketBodyAt(0.10f), 180f);
        var world = new World();
        world.Add(plugBody, "A");
        var b = world.Add(socketBody, "B");

        // Fully in from the first centimetres, so every reaction works at full strength.
        var front = b.Setup.Sockets![0];
        front.FullDepth = 0.1f;

        // Narrowing to 0.3, for a plug 1.5 times as thick, would go past nothing.
        front.Reactions = [new Reaction { Bone = "iv_omanko", Scale = new Vector3(0.3f) }];
        var least = float.MaxValue;
        for (var k = 0; k < 120; k++)
        {
            world.Frame();
            least = MathF.Min(least, MathF.Min(socketBody.Now("iv_omanko").Scale.X, socketBody.Now("iv_omanko").Scale.Y));
        }

        var socket = b.Sockets[0];
        t.Check($"reaction range: all the way in, with the thicker plug ({socket.Amount:F2} in, girth {socket.Girth:F2})", socket.Amount > 0.99f && MathF.Abs(socket.Girth - 1.5f) < 1e-3f);
        t.Near("reaction range: a narrowing one stops at a tenth", least, CharacterSetup.MinReactionScale, 1e-4f);

        // Two that widen the same bone four times each, followed by the thicker plug, would make it 16 times or more.
        front.Reactions = [new Reaction { Bone = "iv_omanko", Scale = new Vector3(4f) }, new Reaction { Bone = "iv_omanko", Scale = new Vector3(4f) }];
        var most = 0f;
        for (var k = 0; k < 60; k++)
        {
            world.Frame();
            most = MathF.Max(most, socketBody.Now("iv_omanko").Scale.X);
        }

        t.Near("reaction range: reactions on one bone stop at four times, together", most, CharacterSetup.MaxReactionScale, 1e-3f);
        t.NearV("reaction range: and the bone hanging on it stays where it is", socketBody.Now("iv_kuritto").Pos, socketBody.Rest("iv_kuritto").Pos, 1e-6f);
    }

    /// <summary>
    /// A pair's setup comes as a fresh copy holding only the parts they have switched on. Switching another part on
    /// or off moves the others about in that list; a plug that is in one of their sockets stays in, undisturbed.
    /// </summary>
    private static void PairSwitchesParts(T t)
    {
        using var plugBody = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var socketBody = FakeCharacter.WithSockets(SocketBodyAt(0.10f), 180f);
        var world = new World();
        var a = world.Add(plugBody, "A");
        var b = world.Add(socketBody, "B");
        world.Run(120);

        var plug = a.Plugs[0];
        var front = b.Sockets[0];
        t.Check("pair switches parts: in to begin with", ReferenceEquals(plug.Target, front) && plug.Weight == 1f);

        var links = world.Notes.Count(n => n.Contains("->"));
        var worst = 0f;
        var last = plugBody.Now("iv_ochinko_f").Pos;
        void Arrives(CharacterSetup fresh)
        {
            b.Setup = fresh;
            for (var k = 0; k < 30; k++)
            {
                world.Frame();
                var now = plugBody.Now("iv_ochinko_f").Pos;
                worst = MathF.Max(worst, Vector3.Distance(now, last));
                last = now;
            }
        }

        // They tick the mouth: one socket more, after the two there were.
        var withMouth = CharacterSetup.CreateDefault("B");
        PartTemplates.Set(withMouth, PartTemplates.Mouth, true);
        Arrives(withMouth);
        t.Check("pair switches parts: with a socket more the plug stays in", b.Sockets.Count == 3 && ReferenceEquals(b.Sockets[0], front) && ReferenceEquals(plug.Target, front) && plug.Weight == 1f);

        // They untick the back one: one socket fewer, and the mouth moves up the list.
        var withoutBack = CharacterSetup.CreateDefault("B");
        PartTemplates.Set(withoutBack, PartTemplates.Mouth, true);
        withoutBack.Sockets = withoutBack.Sockets!.FindAll(s => s.Template != PartTemplates.Anus);
        Arrives(withoutBack);
        t.Check("pair switches parts: with a socket fewer too", b.Sockets.Count == 2 && ReferenceEquals(b.Sockets[0], front) && ReferenceEquals(front.Setup, withoutBack.Sockets[0])
                                                               && ReferenceEquals(b.Sockets[1].Setup, withoutBack.Sockets[1]) && ReferenceEquals(plug.Target, front) && plug.Weight == 1f);
        t.Check($"pair switches parts: no link made or dropped meanwhile, and the tip held still (at most {worst * 1000f:F3} mm a frame)",
            world.Notes.Count(n => n.Contains("->")) == links && world.Notes.All(n => !n.Contains("let go")) && worst < 0.0005f);
    }

    /// <summary>
    /// A character the game stops drawing for a while (round a corner, or past the display limit) stays in the
    /// scene without a skeleton. Whoever was linked with it keeps the link for a moment, as it is, for a body that is
    /// only being made anew (a redraw); then it lets go, and links again once it is back.
    /// </summary>
    private static void SomeoneAway(T t)
    {
        using var plugBody = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var socketBody = FakeCharacter.WithSockets(SocketBodyAt(0.10f), 180f);
        var world = new World();
        var a = world.Add(plugBody, "A");
        var b = world.Add(socketBody, "B");
        world.Run(120);
        var plug = a.Plugs[0];
        t.Check("away: linked to begin with", ReferenceEquals(plug.Target, b.Sockets[0]) && plug.Weight == 1f);
        var bent = plugBody.Now("iv_ochinko_f").Pos;

        world.Away.Add(socketBody);
        world.Frame();
        t.Check("away: the moment the other goes, the plug stays as it was in its socket", ReferenceEquals(plug.Target, b.Sockets[0]) && plug.Weight == 1f
                                                                                         && Vector3.Distance(plugBody.Now("iv_ochinko_f").Pos, bent) < 1e-4f);
        world.Run(100);
        t.Check("away: after a second it has let go, and is as the animation has it", plug.Target == null && !b.Sockets[0].Found && b.Sockets[0].Problem == "character not here" && plugBody.PoseIsUntouched(out _));

        world.Away.Remove(socketBody);
        world.Run(120);
        t.Check($"away: back again, they link again ({world.Notes.Count(n => n.Contains("->"))} links in all)",
            ReferenceEquals(plug.Target, b.Sockets[0]) && plug.Weight == 1f && world.Notes.Count(n => n.Contains("->")) == 2);
    }

    /// <summary>
    /// A posing tool keeps the pose, and the model under it changes to one with fewer bones, in the same pose. What
    /// was written the frame before is put back only where bones still are, and nothing is written past the end.
    /// </summary>
    private static void KeptPoseShrinks(T t)
    {
        using var plugBody = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var socketBody = FakeCharacter.WithSockets(SocketBodyAt(0.08f, sideways: 0.05f), 180f);
        var world = new World { Regenerate = false };
        var a = world.Add(plugBody, "A");
        world.Add(socketBody, "B");
        world.Run(150);
        t.Check("shrinking pose: bent to begin with", a.Plugs[0].Weight == 1f && Vector3.Distance(plugBody.Now("iv_ochinko_f").Pos, plugBody.Rest("iv_ochinko_f").Pos) > 0.01f);

        // Everything from the chain's third bone on is cut off, while it still holds what was written.
        plugBody.ShortenPose(0, plugBody.Partials[0].IndexOf("iv_ochinko_c"));
        world.Run(30);
        t.Check("shrinking pose: nothing is put back or written past the new end", plugBody.PastTheEndUntouched(0));
        t.Check("shrinking pose: the plug, short of bones now, stays quiet", !a.Plugs[0].Found && a.Plugs[0].Weight == 0f);
        t.Check("shrinking pose: and the bones that are left are as the posing tool had them", plugBody.PoseIsUntouched(out _));
    }

    /// <summary> The spot plugs aim for can be moved off the socket bone, along the bone's own three directions. </summary>
    private static void MovedSpot(T t)
    {
        using var plugBody = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var socketBody = FakeCharacter.WithSockets(SocketBodyAt(0.10f), 180f);
        var world = new World();
        var a = world.Add(plugBody, "A");
        var b = world.Add(socketBody, "B");
        var bone = new Vector3(0, 0.85f, 0.15f);

        // Not moved: the spot is the bone.
        world.Frame();
        var front = b.Sockets[0];
        t.NearV("moved spot: unmoved, the spot is the bone", front.WorldPos, bone, 1e-5f);
        t.NearV("moved spot: which is where the test expects it", front.BoneWorld, bone, 1e-5f);
        var wayIn = front.WorldIntoBody;

        // The body is turned half round, so its own +X is the world's -X and its +Z the world's -Z.
        b.Setup.Sockets![0].Offset = new Vector3(0.02f, -0.01f, 0.03f);
        world.Run(120);
        var spot = bone + new Vector3(-0.02f, -0.01f, -0.03f);
        t.NearV("moved spot: the spot goes where the three numbers say", front.WorldPos, spot, 1e-5f);
        t.NearV("moved spot: the bone itself is not moved", front.BoneWorld, bone, 1e-5f);
        t.NearV("moved spot: nor is anything of it written into the pose", socketBody.WorldNow("iv_omanko"), bone, 1e-5f);
        t.NearV("moved spot: the way in is still told from the bone", front.WorldIntoBody, wayIn, 1e-6f);
        t.NearV("moved spot: the other socket stays on its bone", b.Sockets[1].WorldPos, b.Sockets[1].BoneWorld, 0f);

        var plug = a.Plugs[0];
        t.Check("moved spot: the plug still takes this socket", ReferenceEquals(plug.Target, front) && plug.Weight == 1f);
        t.Near("moved spot: the distance is to the spot", plug.Distance, Vector3.Distance(plugBody.WorldNow("iv_ochinko_a"), spot), 1e-4f);
        t.NearV("moved spot: the plug aims for the spot", plug.SocketWorld, spot, 1e-5f);
        t.Near("moved spot: the chain passes through the spot", DistanceToChain(plugBody, plug, spot), 0f, 0.002f);
        t.Check($"moved spot: and no longer through the bone ({DistanceToChain(plugBody, plug, bone) * 100f:F1} cm past it)", DistanceToChain(plugBody, plug, bone) > 0.005f);

        // A bone that is turned takes its three directions with it: a quarter turn about its Y puts its X where
        // its -Z was, which on this body is the world's +Z.
        socketBody.Rest("iv_omanko").Rot = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2f);
        b.Setup.Sockets[0].Offset = new Vector3(0.02f, 0f, 0f);
        world.Frame();
        t.NearV("moved spot: a turned bone takes its directions with it", front.WorldPos, bone + new Vector3(0, 0, 0.02f), 1e-5f);

        // What is drawn on the body meanwhile: the bone, its three directions, and the spot out along the X line.
        var marker = SpotMarker.Of(front);
        t.NearV("moved spot: the marker starts at the bone", marker.From, bone, 1e-5f);
        t.NearV("moved spot: and ends on the spot", marker.Spot, front.WorldPos, 0f);
        t.NearV("moved spot: its X line points the way X moves the spot", marker.X, bone + new Vector3(0, 0, SpotMarker.AxisLength), 1e-5f);
        t.NearV("moved spot: its Y line points up", marker.Y, bone + new Vector3(0, SpotMarker.AxisLength, 0), 1e-5f);
        t.NearV("moved spot: its Z line the third way", marker.Z, bone + new Vector3(-SpotMarker.AxisLength, 0, 0), 1e-5f);

        // The numbers are measured on the body: on a half-size body they move the spot half as far.
        socketBody.Rest("iv_omanko").Rot = Quaternion.Identity;
        socketBody.Place(SocketBodyAt(0.10f), 180f, 0.5f);
        b.Setup.Sockets[0].Offset = new Vector3(0f, 0.04f, 0f);
        world.Frame();
        t.NearV("moved spot: on a half-size body it moves half as far", front.WorldPos - front.BoneWorld, new Vector3(0, 0.02f, 0), 1e-5f);

        // Back to nothing: exactly the bone again.
        b.Setup.Sockets[0].Offset = Vector3.Zero;
        world.Frame();
        t.NearV("moved spot: put back, it is the bone again", front.WorldPos, front.BoneWorld, 0f);

        // Whatever arrives from elsewhere is kept within reach of the bone.
        var wild = new CharacterSetup
        {
            Sockets = [new SocketSetup { Bone = "s", Offset = new Vector3(9f, float.NaN, -9f) }],
            Hands = [new HandSetup { Offset = new Vector3(float.PositiveInfinity, 0.01f, -1f) }],
        };
        wild.Sanitize();
        t.Check("moved spot: a wild move is cut down", wild.Sockets![0].Offset == new Vector3(CharacterSetup.SpotLimit, 0f, -CharacterSetup.SpotLimit));
        t.Check("moved spot: for hands too", wild.Hands![0].Offset == new Vector3(0f, 0.01f, -CharacterSetup.SpotLimit));
    }

    /// <summary> Seen in the game with tongues: a plug hovering at the edge of its reach linked and let go many times a second. </summary>
    private static void NoFlutterAtTheEdgeOfReach(T t)
    {
        using var plugBody = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        // reach is 1.6 x 0.15 = 24 cm from the chain's base
        using var socketBody = FakeCharacter.WithSockets(SocketBodyAt(0.24f), 180f);
        var world = new World();
        var a = world.Add(plugBody, "A");
        world.Add(socketBody, "B");

        var worstStep = 0f;
        var last = plugBody.Now("iv_ochinko_f").Pos;
        for (var k = 0; k < 600; k++)
        {
            // sways 1.5 cm either side of the edge
            socketBody.Place(SocketBodyAt(0.24f + 0.015f * MathF.Sin(k * 0.13f)), 180f, 1f);
            world.Frame();
            var now = plugBody.Now("iv_ochinko_f").Pos;
            worstStep = MathF.Max(worstStep, Vector3.Distance(now, last));
            last = now;
        }

        var links = world.Notes.Count(n => n.Contains("->"));
        var letGo = world.Notes.Count(n => n.Contains("let go"));
        t.Check($"edge of reach: linked once and stayed linked ({links} links, {letGo} let go in 10 seconds)", links == 1 && letGo == 0);
        t.Check($"edge of reach: the tip moves gently (fastest {worstStep * 1000f:F2} mm per frame)", worstStep < 0.003f);

        socketBody.Place(SocketBodyAt(0.45f), 180f, 1f);
        world.Run(60);
        t.Check("edge of reach: clearly out of reach it lets go", a.Plugs[0].Target == null && plugBody.PoseIsUntouched(out _));
    }

    /// <summary> Parts in the face skeleton: one body's tongue into another body's mouth, face to face. </summary>
    private static void MouthAndTongue(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        // turned to face the first, its mouth socket 4 cm in front of the first one's tongue root
        using var two = FakeCharacter.WithSockets(new Vector3(0, 0, 0.21f), 180f);
        var world = new World();
        var a = world.Add(one, "One");
        var b = world.Add(two, "Two");

        // Standing this close the main plug would find a socket too; this test is about the face.
        PartTemplates.Set(a.Setup, PartTemplates.Plug, false);

        // Nothing in the face is part of a new setup.
        world.Run(30);
        t.Check("mouth: not part of a new setup", a.Plugs.Count == 1 && b.Sockets.Count == 2 && one.PoseIsUntouched(out _) && two.PoseIsUntouched(out _));

        PartTemplates.Set(a.Setup, PartTemplates.Tongue, true);
        PartTemplates.Set(b.Setup, PartTemplates.Mouth, true);
        world.Run(120);

        var tongue = a.Plugs[1];
        var mouth = b.Sockets[2];
        t.Check("mouth: both found in the face skeleton", tongue.Found && tongue.Count == 3 && tongue.Chain[0].Partial == 1 && mouth.Found && mouth.Bone.Partial == 1);
        t.Check("mouth: the way in leads back along the tongue", mouth.HasIntoBody && mouth.WorldIntoBody.Z > 0.99f);
        t.Check("mouth: the tongue takes the mouth", ReferenceEquals(tongue.Target, mouth) && tongue.Weight == 1f);
        t.Near("mouth: tongue length", tongue.Length, 0.045f, 1e-4f);
        t.Check($"mouth: it is in ({tongue.Depth * 1000f:F1} mm)", tongue.Depth > 0.003f && tongue.Depth < 0.01f);
        t.Check("mouth: the other body is not changed by a mouth", two.PoseIsUntouched(out _));
        t.NearV("mouth: the tongue's root stays", one.Now("j_f_bero_01").Pos, one.Rest("j_f_bero_01").Pos, 1e-6f);
        t.NearV("mouth: the head is untouched", one.Now("j_kao").Pos, one.Rest("j_kao").Pos, 0f);
        t.Check("mouth: the main plug is left alone", a.Plugs[0].Target == null && one.Now("iv_ochinko_f").Pos == one.Rest("iv_ochinko_f").Pos);

        // The face's pose goes missing for a moment, as while a part of the model is swapped: the tongue lets go
        // quietly and nothing else is touched. Once the pose is back, it goes in again.
        var links = world.Notes.Count(n => n.Contains("\" -> "));
        one.PoseMissing(1, true);
        world.Run(30);
        t.Check("mouth: with the face's pose gone for a moment the tongue keeps the mouth quietly", !tongue.Found && ReferenceEquals(tongue.Target, mouth) && one.PoseIsUntouched(out _) && two.PoseIsUntouched(out _));
        one.PoseMissing(1, false);
        world.Frame();
        t.Check("mouth: and is in it again at once when it is back, without a new start", ReferenceEquals(tongue.Target, mouth) && tongue.Weight == 1f && world.Notes.Count(n => n.Contains("\" -> ")) == links);

        // Gone for longer than a part of the model takes to be swapped: it lets go, quietly, and goes in again once it is back.
        one.PoseMissing(1, true);
        world.Run(90);
        t.Check("mouth: with the face's pose gone for longer the tongue lets go quietly", !tongue.Found && tongue.Target == null && one.PoseIsUntouched(out _) && two.PoseIsUntouched(out _));
        one.PoseMissing(1, false);
        world.Run(120);
        t.Check("mouth: and goes in again once it is back", ReferenceEquals(tongue.Target, mouth) && tongue.Weight == 1f);

        // Too far for a tongue: nothing.
        two.Place(new Vector3(0, 0, 0.40f), 180f, 1f);
        world.Run(120);
        t.Check("mouth: out of a tongue's reach it lets go", tongue.Target == null && tongue.Weight == 0f);
        world.Frame();
        t.Check("mouth: and leaves the face as it was", one.PoseIsUntouched(out _));
    }

    private static void BasicLink(T t)
    {
        using var plugBody = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var socketBody = FakeCharacter.WithSockets(SocketBodyAt(0.10f), 180f);
        var world = new World();
        var a = world.Add(plugBody, "A");
        var b = world.Add(socketBody, "B");

        t.NearV("basic: socket where the test expects it", socketBody.WorldNow("iv_omanko"), new Vector3(0, 0.85f, 0.15f), 1e-5f);

        // Capture the state the engine leaves in the pose by looking between the engine step and the next reset.
        world.Run(120);
        var plug = a.Plugs[0];
        var front = b.Sockets[0];
        t.Check("basic: plug found", plug.Found && plug.Count == 6);
        t.Check("basic: linked to the front socket", ReferenceEquals(plug.Target, front));
        t.Near("basic: full strength", plug.Weight, 1f, 0f);
        t.Near("basic: plug length", plug.Length, 0.15f, 1e-4f);
        t.Near("basic: distance", plug.Distance, 0.10f, 1e-4f);
        t.Check($"basic: depth about a third ({plug.DepthFraction:F3})", plug.DepthFraction > 0.27f && plug.DepthFraction < 0.34f);

        // The chain's base stays, the rest lies on a gentle curve ending in the socket.
        t.NearV("basic: base bone stays", plugBody.Now("iv_ochinko_a").Pos, plugBody.Rest("iv_ochinko_a").Pos, 1e-6f);
        var worst = 0f;
        for (var i = 0; i + 1 < ChainNames.Length; i++)
            worst = MathF.Max(worst, MathF.Abs(Vector3.Distance(plugBody.Now(ChainNames[i]).Pos, plugBody.Now(ChainNames[i + 1]).Pos) - 0.025f));
        t.Check($"basic: segments keep their length (worst {worst * 1000f:F3} mm)", worst < 0.0005f);

        // The socket bone grows with depth; the bone hanging on it keeps its place.
        var scale = socketBody.Now("iv_omanko").Scale;
        t.Near("basic: socket bone scaled by depth", scale.X, 1f + 0.25f * plug.DepthFraction, 1e-3f);
        t.Check("basic: scale is uniform", scale.X == scale.Y && scale.Y == scale.Z);
        t.NearV("basic: bone hanging on the socket stays", socketBody.Now("iv_kuritto").Pos, socketBody.Rest("iv_kuritto").Pos, 1e-6f);
        t.NearV("basic: back socket untouched", socketBody.Now("iv_koumon").Scale, Vector3.One, 0f);
        t.Check("basic: link was noted once", world.Notes.Count(n => n.Contains("->")) == 1);

        // Switching off fades out and leaves nothing behind.
        world.Enabled = false;
        var steps = 0;
        var worstJump = 0f;
        var last = plugBody.Now("iv_ochinko_f").Pos;
        while (world.Engine.HasWeight && steps++ < 600)
        {
            world.Frame();
            var now = plugBody.Now("iv_ochinko_f").Pos;
            worstJump = MathF.Max(worstJump, Vector3.Distance(now, last));
            last = now;
        }

        t.Check($"basic: fades out in {steps} frames without a jump (largest step {worstJump * 1000f:F2} mm)", steps > 5 && steps < 60 && worstJump < 0.004f);
        world.Frame();
        t.Check("basic: off leaves the plug body untouched", plugBody.PoseIsUntouched(out var d1));
        t.Check("basic: off leaves the socket body untouched", socketBody.PoseIsUntouched(out var d2));
        if (d1.Length + d2.Length > 0) Console.WriteLine($"      {d1} {d2}");
    }

    private static void HangingBoneFollows(T t)
    {
        using var plugBody = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var socketBody = FakeCharacter.WithSockets(SocketBodyAt(0.08f, sideways: 0.06f), 180f);
        var world = new World();
        world.Add(plugBody, "A");
        world.Add(socketBody, "B");
        world.Run(120);

        var baseBone = plugBody.Now("iv_ochinko_a");
        var hanging = plugBody.Now("iv_kougan_l");
        var restOffset = plugBody.Rest("iv_kougan_l").Pos - plugBody.Rest("iv_ochinko_a").Pos;

        t.Check("hanging: the base bone turned", MathF.Abs(Quaternion.Dot(baseBone.Rot, Quaternion.Identity)) < 0.9999f);
        t.Near("hanging: distance to the base bone kept", Vector3.Distance(hanging.Pos, baseBone.Pos), restOffset.Length(), 1e-6f);
        t.NearV("hanging: turned together with the base bone", hanging.Pos, baseBone.Pos + Vector3.Transform(restOffset, baseBone.Rot), 1e-6f);
        t.Check("hanging: its own rotation follows", MathF.Abs(Quaternion.Dot(hanging.Rot, baseBone.Rot)) > 0.999999f);
        t.NearV("hanging: bones above the chain stay", plugBody.Now("j_kosi").Pos, plugBody.Rest("j_kosi").Pos, 0f);
    }

    private static void KeptPoseDoesNotPileUp(T t)
    {
        using var plugBody = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var socketBody = FakeCharacter.WithSockets(SocketBodyAt(0.08f, sideways: 0.05f), 180f);
        var world = new World { Regenerate = false };
        var a = world.Add(plugBody, "A");
        world.Add(socketBody, "B");

        // A posing tool holds the skeleton: nothing rebuilds the pose between frames.
        world.Run(150);
        var early = ChainNames.Select(n => plugBody.Now(n)).ToArray();
        var earlySocket = socketBody.Now("iv_omanko").Scale;
        world.Run(600);
        var worst = 0f;
        for (var i = 0; i < ChainNames.Length; i++)
        {
            var now = plugBody.Now(ChainNames[i]);
            worst = MathF.Max(worst, Vector3.Distance(now.Pos, early[i].Pos));
            worst = MathF.Max(worst, Vector3.Distance(now.Scale, early[i].Scale));
        }

        t.Check($"kept pose: 600 more frames change nothing (worst {worst:E1})", worst < 1e-6f);
        t.NearV("kept pose: socket scale does not grow", socketBody.Now("iv_omanko").Scale, earlySocket, 1e-6f);
        t.Check("kept pose: it really is bent", Vector3.Distance(plugBody.Now("iv_ochinko_f").Pos, plugBody.Rest("iv_ochinko_f").Pos) > 0.01f);
        t.Check("kept pose: the writer noticed and undid its writes", world.Editors[0].RestoredTotal > 1000);
        t.Near("kept pose: strength", a.Plugs[0].Weight, 1f, 0f);

        // Main switch off: fades, then the bones are exactly where the posing tool had them.
        world.Enabled = false;
        var steps = 0;
        while (world.Engine.HasWeight && steps++ < 600)
            world.Frame();
        world.Frame();
        t.Check("kept pose: off puts the plug body back exactly", plugBody.PoseIsUntouched(out var d1));
        t.Check("kept pose: off puts the socket body back exactly", socketBody.PoseIsUntouched(out var d2));
        if (d1.Length + d2.Length > 0) Console.WriteLine($"      {d1} {d2}");

        // And on again works as before.
        world.Enabled = true;
        world.Run(150);
        t.NearV("kept pose: on again gives the same bend", plugBody.Now("iv_ochinko_f").Pos, early[5].Pos, 1e-5f);
    }

    private static void WholeBodyMotionCarriesFaceAndHair(T t)
    {
        foreach (var regenerate in new[] { true, false })
        {
            var mode = regenerate ? "rebuilt pose" : "kept pose";
            using var plugBody = FakeCharacter.WithPlug(Vector3.Zero, 0f);
            using var socketBody = FakeCharacter.WithSockets(SocketBodyAt(0.60f), 180f);
            var world = new World { Regenerate = regenerate };
            world.Add(plugBody, "A");
            var b = world.Add(socketBody, "B");
            world.Test = new TestMotion { Active = true, Mover = b, Bone = "n_hara", Amplitude = 0.10f, Period = 1f };

            var peak = 0f;
            var worstSpread = 0f;
            var rootMoved = 0f;
            for (var k = 0; k < 240; k++)
            {
                world.Frame();
                var offset = socketBody.Now("n_hara").Pos - socketBody.Rest("n_hara").Pos;
                peak = MathF.Max(peak, offset.Length());

                // Everything below the moved bone, in every partial skeleton, must have moved by the same amount.
                foreach (var (name, partial) in new[] { ("j_kosi", 0), ("iv_omanko", 0), ("iv_kuritto", 0), ("j_kubi", 0), ("j_kao", 0), ("j_kao", 1), ("j_f_face", 1), ("j_kao", 2), ("j_kami_a", 2) })
                {
                    var moved = socketBody.Now(name, partial).Pos - socketBody.Partials[partial].Bones[socketBody.Partials[partial].IndexOf(name)].Pos;
                    worstSpread = MathF.Max(worstSpread, Vector3.Distance(moved, offset));
                }

                rootMoved = MathF.Max(rootMoved, Vector3.Distance(socketBody.Now("n_root").Pos, socketBody.Rest("n_root").Pos));
            }

            t.Check($"test motion, {mode}: travels close to 10 cm (peak {peak * 100f:F2} cm)", peak > 0.095f && peak <= 0.1001f);
            t.Check($"test motion, {mode}: face and hair move with the body (worst gap {worstSpread:E1})", worstSpread < 1e-6f);
            t.Near($"test motion, {mode}: the root stays", rootMoved, 0f, 0f);

            // toward the other character: the socket body faces -Z, so in its own space the plug is at +Z
            world.Run(15);
            var direction = socketBody.Now("n_hara").Pos - socketBody.Rest("n_hara").Pos;
            t.Check($"test motion, {mode}: moves toward the partner", direction.Z > 0.001f && MathF.Abs(direction.X) < 1e-5f);

            world.Test = default;
            world.Run(120);
            world.Enabled = false;
            world.Run(60);
            t.Check($"test motion, {mode}: stopping leaves the body untouched", socketBody.PoseIsUntouched(out var d));
            if (d.Length > 0) Console.WriteLine($"      {d}");
        }
    }

    private static void ScaledChainIsBuiltOn(T t)
    {
        // What Customize+ does before this plugin runs: the chain bones arrive thicker and further apart.
        using var plugBody = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        for (var i = 0; i < ChainNames.Length; i++)
        {
            var bone = plugBody.Rest(ChainNames[i]);
            bone.Scale = new Vector3(1.5f, 1.5f, 1.2f);
            bone.Pos = new Vector3(0, 0.85f, 0.05f + i * 0.03f);
        }

        using var socketBody = FakeCharacter.WithSockets(SocketBodyAt(0.10f, sideways: 0.03f), 180f);
        var world = new World();
        var a = world.Add(plugBody, "A");
        var b = world.Add(socketBody, "B");
        world.Run(120);

        var plug = a.Plugs[0];
        t.Near("scaled chain: length measured from the scaled bones", plug.Length, 0.18f, 1e-4f);
        for (var i = 0; i < ChainNames.Length; i++)
        {
            var now = plugBody.Now(ChainNames[i]);
            t.Near($"scaled chain: bone {i} keeps its thickness", now.Scale.X, 1.5f, 1e-6f);
            t.Near($"scaled chain: bone {i} keeps its thickness (other axis)", now.Scale.Y, 1.5f, 1e-6f);
            // a bone on a curve spans a chord, which is a touch shorter than the arc
            t.Check($"scaled chain: bone {i} keeps its length scale ({now.Scale.Z:F4})", now.Scale.Z <= 1.2f + 1e-5f && now.Scale.Z > 1.2f * 0.975f);
        }

        t.Check("scaled chain: it bends", Vector3.Distance(plugBody.Now("iv_ochinko_f").Pos, plugBody.Rest("iv_ochinko_f").Pos) > 0.005f);
        t.Near("scaled chain: socket sees the thicker plug", b.Sockets[0].Girth, 1.5f, 1e-4f);
        t.Near("scaled chain: and opens further for it", socketBody.Now("iv_omanko").Scale.X, 1f + 0.25f * 1.5f * plug.DepthFraction, 1e-3f);
    }

    private static void SeveralCharacters(T t)
    {
        // One socket body between two plug bodies: one in front, one behind.
        using var frontBody = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var socketBody = FakeCharacter.WithSockets(SocketBodyAt(0.10f), 180f);
        var back = socketBody.WorldNow("iv_koumon");
        // a plug body turned 180 has its chain base at (x, y + 0.85, z - 0.05), pointing -Z
        using var backBody = FakeCharacter.WithPlug(new Vector3(0, back.Y - 0.85f, back.Z + 0.10f + 0.05f), 180f);

        var world = new World();
        var front = world.Add(frontBody, "Front");
        var middle = world.Add(socketBody, "Middle");
        var behind = world.Add(backBody, "Behind");
        world.Run(150);

        t.Check("several: front plug takes the front socket", ReferenceEquals(front.Plugs[0].Target, middle.Sockets[0]));
        t.Check("several: back plug takes the back socket", ReferenceEquals(behind.Plugs[0].Target, middle.Sockets[1]));
        t.Near("several: front at full strength", front.Plugs[0].Weight, 1f, 0f);
        t.Near("several: back at full strength", behind.Plugs[0].Weight, 1f, 0f);
        t.Check("several: front socket reacts", socketBody.Now("iv_omanko").Scale.X > 1.03f);
        t.Check("several: back socket reacts", socketBody.Now("iv_koumon").Scale.X > 1.03f);
        t.Check("several: each socket knows its plug", ReferenceEquals(middle.Sockets[0].Occupant, front.Plugs[0]) && ReferenceEquals(middle.Sockets[1].Occupant, behind.Plugs[0]));

        // Two plugs on one socket: the deeper one sets the reaction.
        using var secondFront = FakeCharacter.WithPlug(new Vector3(0, 0, 0.03f), 0f);
        var second = world.Add(secondFront, "Second");
        world.Run(150);
        t.Check("several: a second plug shares the front socket", ReferenceEquals(second.Plugs[0].Target, middle.Sockets[0]));
        t.Check("several: the deeper plug counts", ReferenceEquals(middle.Sockets[0].Occupant, second.Plugs[0]) && second.Plugs[0].DepthFraction > front.Plugs[0].DepthFraction);
        t.Near("several: reaction follows the deeper plug", socketBody.Now("iv_omanko").Scale.X, 1f + 0.25f * second.Plugs[0].DepthFraction, 1e-3f);

        // Someone leaves: their state goes, the others carry on.
        world.Characters.RemoveAt(0);
        world.Members.RemoveAt(0);
        world.Editors.RemoveAt(0);
        world.Run(60);
        t.Check("several: after one leaves the rest still link", ReferenceEquals(second.Plugs[0].Target, middle.Sockets[0]) && second.Plugs[0].Weight == 1f);
    }

    private static void NoLinkToOneself(T t)
    {
        // One body with both a chain and sockets, alone.
        var main = new FakePartial()
            .Add("n_root", -1, 0, 0, 0).Add("n_hara", 0, 0, 0.9f, 0).Add("j_kosi", 1, 0, 0.9f, 0)
            .Add("iv_ochinko_a", 2, 0, 0.85f, 0.05f).Add("iv_ochinko_b", 3, 0, 0.85f, 0.075f).Add("iv_ochinko_c", 4, 0, 0.85f, 0.10f)
            .Add("iv_ochinko_d", 5, 0, 0.85f, 0.125f).Add("iv_ochinko_e", 6, 0, 0.85f, 0.15f).Add("iv_ochinko_f", 7, 0, 0.85f, 0.175f)
            .Add("iv_omanko", 2, 0, 0.80f, 0.03f).Add("iv_koumon", 2, 0, 0.82f, -0.05f);
        using var both = new FakeCharacter(Vector3.Zero, 0f, 1f, main);
        var world = new World();
        var member = world.Add(both, "Both");
        world.Run(60);

        t.Check("oneself: everything found", member.Plugs[0].Found && member.Sockets[0].Found && member.Sockets[1].Found);
        t.Check("oneself: no link", member.Plugs[0].Target == null && member.Plugs[0].Weight == 0f);
        t.Check("oneself: pose untouched", both.PoseIsUntouched(out _));
    }

    private static void SwitchingSocketsFades(T t)
    {
        using var plugBody = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var first = FakeCharacter.WithSockets(SocketBodyAt(0.11f, sideways: -0.04f), 180f);
        using var second = FakeCharacter.WithSockets(SocketBodyAt(0.20f, sideways: 0.05f), 180f);
        var world = new World();
        var a = world.Add(plugBody, "A");
        var one = world.Add(first, "One");
        var two = world.Add(second, "Two");
        world.Run(120);
        var plug = a.Plugs[0];
        t.Check("switching: starts with the nearer one", ReferenceEquals(plug.Target, one.Sockets[0]) && plug.Weight == 1f);

        // A little closer is not enough to change over.
        second.Place(SocketBodyAt(0.105f, sideways: 0.05f), 180f, 1f);
        world.Run(60);
        t.Check("switching: stays put for a small difference", ReferenceEquals(plug.Target, one.Sockets[0]));

        // Clearly closer: fade out, change, fade in. The tip must never jump.
        second.Place(SocketBodyAt(0.06f, sideways: 0.03f), 180f, 1f);
        var changedAt = -1f;
        var worstStep = 0f;
        var worstKick = 0f;
        var last = plugBody.Now("iv_ochinko_f").Pos;
        var lastStep = Vector3.Zero;
        for (var k = 0; k < 180; k++)
        {
            var before = plug.Target;
            var weightBefore = plug.Weight;
            world.Frame();
            if (!ReferenceEquals(before, plug.Target) && changedAt < 0f)
                changedAt = weightBefore;
            var now = plugBody.Now("iv_ochinko_f").Pos;
            var step = now - last;
            worstStep = MathF.Max(worstStep, step.Length());
            worstKick = MathF.Max(worstKick, (step - lastStep).Length());
            last = now;
            lastStep = step;
        }

        t.Check("switching: ends on the closer one at full strength", ReferenceEquals(plug.Target, two.Sockets[0]) && plug.Weight == 1f);
        t.Check($"switching: changed over only once faded out (strength was {changedAt:F3})", changedAt >= 0f && changedAt <= 0.02f);
        t.Check($"switching: the tip moves at a steady pace (fastest {worstStep * 1000f:F2} mm per frame)", worstStep < 0.008f);
        // What is inside now turns along the body, so the tip, hidden in there, goes a little further in the same fade.
        t.Check($"switching: and never lurches (largest change of pace {worstKick * 1000f:F2} mm per frame)", worstKick < 0.0036f);
    }

    private static void StretchOnlyOnTheWayOut(T t)
    {
        using var plugBody = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var socketBody = FakeCharacter.WithSockets(SocketBodyAt(0.17f), 180f);
        var world = new World();
        var a = world.Add(plugBody, "A");
        world.Add(socketBody, "B");
        a.Setup.Plugs![0].Softness = 0f;

        world.Run(120);
        var plug = a.Plugs[0];
        t.Check("stretch: linked while just out of reach", plug.Target != null && plug.Weight > 0.9f);
        t.Near("stretch: none on the way in", plug.Stretch, 1f, 1e-5f);
        t.Near("stretch: not in yet", plug.Depth, 0f, 0f);

        socketBody.Place(SocketBodyAt(0.10f), 180f, 1f);
        world.Run(30);
        t.Check("stretch: in", plug.Depth > 0.03f);

        socketBody.Place(SocketBodyAt(0.17f), 180f, 1f);
        world.Frame();
        t.Check($"stretch: clings right after pulling out ({plug.Stretch:F3})", plug.Stretch > 1.1f);
        t.Near("stretch: tip still at the entrance", Vector3.Distance(plugBody.World(plug.Solver.TipEnd), socketBody.WorldNow("iv_omanko")), 0f, 0.003f);

        var previous = plug.Stretch;
        var monotone = true;
        var worstStep = 0f;
        for (var k = 0; k < 60; k++)
        {
            world.Frame();
            monotone &= plug.Stretch <= previous + 1e-6f;
            worstStep = MathF.Max(worstStep, previous - plug.Stretch);
            previous = plug.Stretch;
        }

        t.Near("stretch: lets go within a second", plug.Stretch, 1f, 1e-5f);
        t.Check($"stretch: lets go smoothly (largest step {worstStep:F4})", monotone && worstStep < 0.01f);
    }

    private static void RingSocket(T t)
    {
        using var plugBody = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var socketBody = FakeCharacter.WithSockets(SocketBodyAt(0.10f), 180f);
        var world = new World();
        var a = world.Add(plugBody, "A");
        var b = world.Add(socketBody, "B");
        b.Setup.Sockets![0].Kind = SocketKind.Ring;
        world.Run(120);

        t.Check("ring: something is through it", a.Plugs[0].Depth > 0.03f);
        t.Near("ring: reacts fully, whatever the depth", socketBody.Now("iv_omanko").Scale.X, 1.25f, 1e-3f);

        socketBody.Place(SocketBodyAt(0.02f), 180f, 1f);
        world.Run(60);
        t.Near("ring: no more for going deeper", socketBody.Now("iv_omanko").Scale.X, 1.25f, 1e-3f);
    }

    private static void MissingBonesStayQuiet(T t)
    {
        // Two socket bodies and nobody with a chain; then a setup whose bones are in the wrong order.
        using var one = FakeCharacter.WithSockets(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(0, 0, 0.4f), 180f);
        var world = new World();
        var a = world.Add(one, "One");
        world.Add(two, "Two");
        world.Run(30);
        t.Check("missing: no chain on this body is a quiet state", !a.Plugs[0].Found && a.Plugs[0].Problem == "not on this body");
        t.Check("missing: nothing written", one.PoseIsUntouched(out _) && two.PoseIsUntouched(out _));

        using var plugBody = FakeCharacter.WithPlug(new Vector3(0, 0, 0.2f), 180f);
        var setup = CharacterSetup.CreateDefault("Wrong");
        setup.Plugs![0].Bones = "iv_ochinko_c, iv_ochinko_a";
        var wrong = world.Add(plugBody, "Wrong", setup);
        world.Run(30);
        t.Check("missing: tip-first chain is refused with a reason", !wrong.Plugs[0].Found && wrong.Plugs[0].Problem.Contains("base to tip"));

        setup.Plugs[0].Bones = "iv_ochinko_a";
        world.Run(5);
        t.Check("missing: one bone is not a chain", !wrong.Plugs[0].Found && wrong.Plugs[0].Problem.Contains("at least two"));
        t.Check("missing: still nothing written", plugBody.PoseIsUntouched(out _));

        // A plug hidden by scaling it to nothing: all its bones sit at its base. It says so, instead of looking
        // for a socket it could never bend toward.
        using var hidden = FakeCharacter.WithPlug(new Vector3(0, 0, -0.2f), 0f);
        foreach (var name in ChainNames)
            hidden.Rest(name).Pos = hidden.Rest("iv_ochinko_a").Pos;
        var squeezed = world.Add(hidden, "Hidden");
        world.Run(5);
        t.Check("missing: a chain squeezed into one spot says so", !squeezed.Plugs[0].Found && squeezed.Plugs[0].Problem == "two chain bones sit at the same place" && hidden.PoseIsUntouched(out _));
    }

    private static void ScaledCharacters(T t)
    {
        // A tall plug body (1.28) and a small socket body (0.96): distances are world distances.
        using var plugBody = FakeCharacter.WithPlug(Vector3.Zero, 0f, 1.28f);
        var baseWorld = plugBody.WorldNow("iv_ochinko_a");
        using var socketBody = FakeCharacter.WithSockets(Vector3.Zero, 180f, 0.96f);
        // put the small body's front socket 12 cm in front of the tall body's chain base
        var socketOffset = socketBody.WorldNow("iv_omanko");
        socketBody.Place(baseWorld + new Vector3(0, 0, 0.12f) - socketOffset, 180f, 0.96f);

        var world = new World();
        var a = world.Add(plugBody, "Tall");
        world.Add(socketBody, "Small");
        world.Run(120);
        var plug = a.Plugs[0];
        t.Near("scaled bodies: plug length in metres", plug.Length, 0.15f * 1.28f, 1e-4f);
        t.Near("scaled bodies: distance in metres", plug.Distance, 0.12f, 1e-4f);
        t.Check("scaled bodies: linked and in", plug.Weight == 1f && plug.Depth > 0.05f);
        t.Near("scaled bodies: the chain passes through the socket", DistanceToChain(plugBody, plug, socketBody.WorldNow("iv_omanko")), 0f, 0.002f);
    }

    private static float DistanceToChain(FakeCharacter body, PlugState plug, Vector3 worldPoint)
    {
        var best = float.MaxValue;
        var points = ChainNames.Select(n => body.WorldNow(n)).Append(body.World(plug.Solver.TipEnd)).ToArray();
        for (var i = 0; i + 1 < points.Length; i++)
        {
            var ab = points[i + 1] - points[i];
            var u = Math.Clamp(Vector3.Dot(worldPoint - points[i], ab) / ab.LengthSquared(), 0f, 1f);
            best = MathF.Min(best, Vector3.Distance(worldPoint, points[i] + ab * u));
        }

        return best;
    }
}
