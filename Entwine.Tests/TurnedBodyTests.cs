using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> Some animations turn a body right round inside its character and move it: its chest is where the character has its back, and where the game has the character stand and face says nothing of the body.
/// One and the same scene, its bodies so turned and not, stands in the world the same to the bone: so whatever Entwine does there has to be the same too. </summary>
internal static unsafe class TurnedBodyTests
{
    private const int Right = 0, Left = 1;

    /// <summary> How far a bone may be from where it is with nobody turned, in metres: what rounding makes of it. </summary>
    private const float Same = 0.001f;

    /// <summary> How much more a bone may go in a frame than in the one before it as only a character turns round its body, in metres. </summary>
    private const float KickMost = 0.025f;

    public static void Run(T t)
    {
        EachTouch(t);
        LaidRound(t);
        OnlyRoundOnes(t);
        NoToAndFro(t);
        TurnsOnItsPlace(t);
        OnlyTheCharacterTurns(t);
        SavedAsItIs(t);
        StandsWhereItStands(t);
    }

    /// <summary> A made-up scene: who stands in it, what is done each frame before the engine's step, how long it runs, and what has to have come of it for the comparing to say anything. Round: arms in it go
    /// to where a body has its front, back or sides, and with those round it. </summary>
    private sealed record Scene(string What, int Frames, Func<World, (Action<int> Each, Func<bool> Came)> Make, bool Things = false, bool Round = false);

    private static readonly Scene[] Scenes =
    [
        new("a hug and a kiss", 260, world =>
        {
            var (a, b) = Two(world, FakeCharacter.Busty(Vector3.Zero, 0f), FakeCharacter.Soft(new Vector3(0.012f, 0f, 0.31f), 176f, 0.96f));
            foreach (var setup in new[] { a.Setup, b.Setup })
                (setup.Hugs, setup.Kiss) = (true, true);
            return (_ => { }, () => a.HugWeight > 0.95f && a.KissWeight > 0.95f && a.Hands[Right].Hugging);
        }, Round: true),
        new("a hold from behind", 200, world => Held(world, new Vector3(0.012f, 0f, 0.29f), HugWay.Behind), Round: true),
        new("an arm round each other", 200, world => Held(world, new Vector3(-0.41f, 0f, 0.02f), HugWay.Side), Round: true),
        new("hands that rest on a body", 120, world =>
        {
            var (a, b) = Two(world, FakeCharacter.Soft(Vector3.Zero, 0f), FakeCharacter.Soft(new Vector3(0.02f, 0f, 0.36f), 174f));
            foreach (var id in new[] { PartTemplates.Waist, PartTemplates.Shoulders })
                PartTemplates.Set(b.Setup, id, true);
            foreach (var hand in a.Setup.Hands!)
                (hand.Touch, hand.TouchDistance) = (true, 0.7f);
            return (_ => { }, () => a.Hands.Any(hand => hand.Use == HandUse.Reach && hand.Weight > 0.9f));
        }, Round: true),
        new("holding hands", 120, world =>
        {
            var (a, b) = Two(world, FakeCharacter.Soft(Vector3.Zero, 3f), FakeCharacter.Soft(new Vector3(-0.58f, 0f, 0.03f), -4f, 0.97f));
            (a.Setup.Holding, b.Setup.Holding) = (true, true);
            return (_ => { }, () => a.Hands[Right].Partner != null && a.Hands[Right].Weight > 0.95f);
        }),
        new("a shoulder held and pulled, a head petted", 150, world =>
        {
            var (a, b) = Two(world, FakeCharacter.Soft(Vector3.Zero, 0f), FakeCharacter.Soft(new Vector3(0.015f, 0f, 0.44f), 178f));
            foreach (var id in new[] { PartTemplates.Shoulders, PartTemplates.Head })
            {
                PartTemplates.SetAllow(b.Setup, id, Allow.Grab, true);
                PartTemplates.SetAllow(b.Setup, id, Allow.Pet, true);
            }

            var petted = false;
            return (k =>
            {
                if (k == 3)
                    (a.Hands[Right].Asked, a.Hands[Left].Asked) = (On(b, "Left shoulder", ActKind.Hold), On(b, "Head", ActKind.Tap));
                petted |= world.Engine.Landed.Count > 0;
                if (k > 3 && a.Hands[Right].Asked is { } hold)
                    (hold.Pull, hold.Quiet) = (new Vector3(0.02f, -0.01f, 0.03f), 0f);
            }, () => petted && a.Hands[Right].Act is { Phase: ActPhase.Held });
        }),
        new("a hand on a wall, a foot on a step", 170, world =>
        {
            var me = One(world, FakeCharacter.Soft(Vector3.Zero, 0f));
            (ActAsk Hand, ActAsk Foot)? asks = null;
            return (k =>
            {
                if (k == 3)
                {
                    asks = (On(world, new WorldPlace(new Vector3(-0.25f, 1.25f, 0.62f), -Vector3.UnitZ, Vector3.UnitY)), On(world, new WorldPlace(new Vector3(0.12f, 0.22f, 0.27f), Vector3.UnitY, Vector3.Zero)));
                    (me.Hands[Right].Asked, me.Feet[1].Asked) = (asks.Value.Hand, asks.Value.Foot);
                }

                if (asks is { } both)
                    (both.Hand.Quiet, both.Foot.Quiet) = (0f, 0f);
            }, () => LinkEngine.AtThing(me.Hands[Right]) && me.Feet[1].Act is { Phase: ActPhase.Held });
        }, Things: true),
        new("a head that looks", 90, world =>
        {
            var (_, b) = Two(world, FakeCharacter.Soft(Vector3.Zero, 0f), FakeCharacter.Soft(new Vector3(0.7f, 0f, 1.1f), 171f));
            (b.GazeAtLocal, b.Setup.Hands) = (true, []);
            return (_ => { }, () => b.Gaze.Weight > 0.95f);
        }),
        new("a hand on one's own thigh", 90, world =>
        {
            var me = One(world, FakeCharacter.Soft(Vector3.Zero, 0f));
            world.Engine.AllowSelfActs = true;
            foreach (var id in new[] { PartTemplates.Thighs, PartTemplates.Hips })
                PartTemplates.Set(me.Setup, id, true);
            return (k =>
            {
                if (k == 3)
                    me.Hands[Right].Asked = On(me, "Right hip", ActKind.Hold);
                if (k > 3 && me.Hands[Right].Asked is { } ask)
                    ask.Quiet = 0f;
            }, () => me.Hands[Right].Act is { Phase: ActPhase.Held });
        }),
        new("one in the other, in and out", 200, world =>
        {
            var (one, two) = (FakeCharacter.WithPlug(Vector3.Zero, 0f), FakeCharacter.WithSockets(new Vector3(0f, 0.03f, 0.19f), 0f));
            var (a, b) = Two(world, one, two);
            (world.Reactions, a.Setup.Plugs, b.Setup.Sockets) = (true, [PartTemplates.NewPlug(PartTemplates.Plug)], [PartTemplates.NewSocket(PartTemplates.Vagina), PartTemplates.NewSocket(PartTemplates.Anus)]);
            return (k => one.Place(new Vector3(0.011f, 0f, 0.02f * MathF.Sin(k * 0.12f)), 2f, 1f), () => a.Plugs[0].Weight > 0.9f && b.Sockets.Any(s => s.Enter.Open > 0.3f));
        }),
        new("the floating friend at an opening", 120, world =>
        {
            var me = One(world, FakeCharacter.WithSockets(Vector3.Zero, 0f));
            (world.Reactions, me.Setup.Sockets) = (true, [PartTemplates.NewSocket(PartTemplates.Vagina)]);
            return (k => (me.Friend.Asked, me.Friend.Socket, me.Friend.Depth, me.Friend.Most, me.Friend.Radius, me.Friend.Seated) = (true, FriendSocket.Vagina, MathF.Min(k * 0.002f, 0.11f) + 0.02f * MathF.Sin(k * 0.2f), 0.2f, 0.029f, true),
                () => world.Engine.FriendIn(me, out _, out _, out _) && world.Engine.FriendShaped(me));
        }),
        new("a hug with one that Adjust draws elsewhere", 200, world =>
        {
            var (a, b) = Two(world, FakeCharacter.Soft(Vector3.Zero, 0f), FakeCharacter.Soft(new Vector3(0.5f, 0f, 0.9f), 178f));
            (a.Setup.Hugs, b.Setup.Hugs) = (true, true);
            world.BeforeStep = () => world.Editors[1].DrawAt(world.Editors[1].GameRootPosition - new Vector3(0.49f, 0f, 0.58f), world.Editors[1].GameRootRotation);
            world.AfterStep = () => world.Editors[1].BakeDrawnAt();
            return (_ => { }, () => a.HugWeight > 0.95f);
        }, Round: true),
    ];

    /// <summary> Two who hold and touch nobody by themselves, for a scene to switch on what it is about. </summary>
    private static (Member A, Member B) Two(World world, FakeCharacter one, FakeCharacter two)
    {
        var a = One(world, one);
        var b = world.Add(two, "Two");
        b.Kin = Kin.Pair;
        Bare(b);
        return (a, b);
    }

    private static Member One(World world, FakeCharacter body)
    {
        (world.HandsEnabled, world.Engine.AllowActs, world.Engine.AllowAdult) = (true, true, true);
        var me = world.Add(body, "One");
        me.IsLocal = true;
        Bare(me);
        return me;
    }

    private static void Bare(Member member)
    {
        var setup = member.Setup;
        (setup.Hugs, setup.HugBehind, setup.HugSide, setup.Kiss, setup.Holding, setup.Plugs, setup.Sockets) = (false, false, false, false, false, [], []);
        foreach (var hand in setup.Hands!)
            hand.Touch = false;
    }

    private static (Action<int>, Func<bool>) Held(World world, Vector3 at, HugWay way)
    {
        var (a, b) = Two(world, FakeCharacter.Soft(Vector3.Zero, 0f), FakeCharacter.Soft(at, 3f, 0.96f));
        foreach (var setup in new[] { a.Setup, b.Setup })
            (setup.HugBehind, setup.HugSide) = (way == HugWay.Behind, way == HugWay.Side);
        return (_ => { }, () => a.HugWay == way && a.HugWeight > 0.95f && a.Hands.Any(hand => hand.Hugging));
    }

    private static int serial;

    private static ActAsk On(Member target, string place, ActKind kind)
        => new() { Serial = ++serial, Kind = kind, Target = target, Spot = target.Spots.First(s => s.Setup.Name == place), Strength = 0.6f };

    private static ActAsk On(World world, WorldPlace place)
        => new() { Serial = ++serial, Kind = ActKind.Hold, Target = world.Engine.Things, Spot = world.Engine.Thing, World = place, Strength = 1f };

    /// <summary> Every kind of touch, with nobody turned and with one or both turned a half and a quarter round: every bone where it is without. </summary>
    private static void EachTouch(T t)
    {
        foreach (var scene in Scenes)
        {
            foreach (var (who, turned) in new (string, Func<int, (float, float)?>)[]
                     {
                         ("all are", _ => (180f, 0.6f)), ("one is", i => i == 0 ? (180f, -0.4f) : null), ("all are a quarter", i => (i == 0 ? 90f : -90f, 0.3f)),
                     })
            {
                var (worst, where, came) = Apart(scene, turned);
                t.Check($"turned round inside the character, {scene.What}, {who} turned: every bone is where it is without ({worst * 1000f:F2} mm off at the most, {where})", came && worst < Same);
            }

            // A limb on a thing goes by where its character stands and faces, and lets go of it.
            if (scene.Things)
                continue;

            var frame = 0;
            var (moved, bone, _) = Apart(scene, _ => frame++ > scene.Frames ? (180f, 0f) : null);
            t.Check($"turned round inside the character, {scene.What}, all at once and the character with it the other way: nothing moves ({moved * 1000f:F2} mm off at the most, {bone})", moved < Same);
        }
    }

    /// <summary> Runs a scene twice, side by side: how far any bone is from where the other has it, in the world, at the most. </summary>
    private static (float Worst, string Where, bool Came) Apart(Scene scene, Func<int, (float, float)?> turned)
    {
        var (plain, round) = (new World { Turned = _ => null }, new World { Turned = turned });
        var (first, second) = (scene.Make(plain), scene.Make(round));
        var (worst, where, came) = (0f, "nowhere", false);
        for (var k = 0; k < scene.Frames; k++)
        {
            first.Each(k);
            plain.Frame();
            second.Each(k);
            round.Frame();
            for (var b = 0; b < plain.Characters.Count; b++)
            {
                var (one, two) = (plain.Characters[b], round.Characters[b]);
                for (var p = 0; p < one.Partials.Length; p++)
                {
                    foreach (var bone in one.Partials[p].Bones)
                    {
                        if (bone.Name != "n_root" && Vector3.Distance(one.WorldNow(bone.Name, p), two.WorldNow(bone.Name, p)) is var off && !(off <= worst))
                            (worst, where) = (off, $"{bone.Name} of {plain.Members[b].Label} at {k}");
                    }
                }
            }

            came |= first.Came() && second.Came();
        }

        foreach (var body in plain.Characters.Concat(round.Characters))
            body.Dispose();
        return (worst, where, came);
    }

    /// <summary> The Animations tab lays such an animation on one that kisses and hugs: as if its character stood the other way round. </summary>
    private static void LaidRound(T t)
    {
        (Vector3 Wrist, Vector3 Head, float Kiss, float Hug) Of(bool laid)
        {
            using var one = FakeCharacter.Soft(Vector3.Zero, laid ? 180f : 0f);
            using var two = FakeCharacter.Soft(new Vector3(0.01f, 0f, 0.31f), 177f);
            var world = new World { Turned = _ => null };
            var (a, b) = Two(world, one, two);
            foreach (var setup in new[] { a.Setup, b.Setup })
                (setup.Hugs, setup.Kiss) = (true, true);
            LaidBone[] hips = [new LaidBone { Index = one.Partials[0].IndexOf("n_hara"), Turn = new Quaternion(0f, 1f, 0f, 0f), At = one.Rest("n_hara").Pos, Size = Vector3.One }];
            if (laid)
                world.BeforeStep = () => world.Editors[0].Lay(hips);
            world.Run(240);
            return (one.WorldNow("j_te_r"), one.WorldNow("j_kao", 0), a.KissWeight, a.HugWeight);
        }

        var (stands, lies) = (Of(false), Of(true));
        t.Check($"turned round by the Animations tab: it hugs and kisses as one whose character stands so ({lies.Hug:F2} and {lies.Kiss:F2}, the wrist {Vector3.Distance(stands.Wrist, lies.Wrist) * 1000f:F2} mm off, the head {Vector3.Distance(stands.Head, lies.Head) * 1000f:F2})",
            stands.Hug > 0.95f && stands.Kiss > 0.95f && Vector3.Distance(stands.Wrist, lies.Wrist) < Same && Vector3.Distance(stands.Head, lies.Head) < Same);
    }

    /// <summary> A body that stands as its character does, give or take a twist of the hips or a bow, keeps its character's model space to the bit; one turned round has its own; and where the game has the
    /// character stand and face is said as it is either way, for what goes by that. </summary>
    private static void OnlyRoundOnes(T t)
    {
        foreach (var (inside, seen) in new[] { (0f, 0f), (25f, 0f), (-50f, 0f), (90f, 90f), (-80f, -90f), (135f, 180f), (180f, 180f), (-160f, 180f) })
        {
            foreach (var tipped in new[] { 0f, 70f, -90f })
            {
                using var body = FakeCharacter.Soft(new Vector3(1f, 0f, 2f), 40f);
                Inside(body, inside, tipped);
                var editor = new PoseEditor(0, 1);
                editor.Begin(body.Skel);
                var (root, wrist) = (editor.RootRotation, editor.Find("j_te_r"));
                editor.TryGet(wrist, out var before);
                var stood = editor.ToWorld(before.Pos);
                editor.FaceAsBody(1f / 60f);
                editor.TryGet(wrist, out var after);
                editor.TryGetAsGame(wrist, out var asGame);
                var front = Quaternion.Normalize(Quaternion.Conjugate(root) * editor.RootRotation);
                var off = MathF.Abs(MathF.IEEERemainder(2f * MathF.Atan2(front.Y, front.W) / DeformMath.RadiansPerDegree - seen, 360f));
                t.Check($"turned {inside:F0} degrees inside the character and tipped over {tipped:F0}: worked on as one turned {seen:F0} ({off:F2} off), where it stands, and the character said as it is",
                    off < 0.1f && Vector3.Distance(editor.ToWorld(after.Pos), stood) < 1e-5f && editor.GameRootRotation == root && editor.CharacterRotation == root && Vector3.Distance(asGame.Pos, before.Pos) < 1e-6f
                    && (seen != 0f || (editor.RootRotation == root && after.Pos == before.Pos && after.Rot == before.Rot)));

                // What it writes is where it meant it in the world, and the game's own pose comes back.
                var moved = after with { Pos = after.Pos + new Vector3(0f, 0.1f, 0.05f) };
                editor.Set(wrist, moved);
                var wrote = Vector3.Distance(body.WorldNow("j_te_r"), editor.ToWorld(moved.Pos));
                editor.End();
                editor.Begin(body.Skel);
                editor.End();
                t.Check($"turned {inside:F0} degrees inside the character and tipped over {tipped:F0}: a bone written lands where it was meant ({wrote * 1000f:F3} mm off), and is put back", wrote < 1e-5f && body.PoseIsUntouched(out _));
            }
        }
    }

    /// <summary> The body of a character turned that far inside it, and tipped over. </summary>
    private static void Inside(FakeCharacter body, float degrees, float tipped = 0f)
    {
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, degrees * DeformMath.RadiansPerDegree) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, tipped * DeformMath.RadiansPerDegree);
        foreach (var bone in body.Partials.SelectMany(p => p.Bones).Where(b => b.Name != "n_root"))
            (bone.Pos, bone.Rot) = (Vector3.Transform(bone.Pos, turn), Quaternion.Normalize(turn * bone.Rot));
        body.ResetPose();
    }

    /// <summary> One that turns slowly right round and sways as it goes is seen from another side each quarter once, not to and fro with every sway. </summary>
    private static void NoToAndFro(T t)
    {
        using var body = FakeCharacter.Soft(Vector3.Zero, 0f);
        var editor = new PoseEditor(0, 1);
        var (changes, was, at, most) = (0, 0f, 0f, 0f);
        for (var k = 0; k <= 3600; k++)
        {
            var to = k * 0.1f + 4f * MathF.Sin(k * 0.13f);
            Inside(body, to - at);
            at = to;
            editor.Begin(body.Skel);
            editor.FaceAsBody(1f);
            var now = editor.RootRotation;
            editor.End();
            var turned = 2f * MathF.Atan2(now.Y, now.W) / DeformMath.RadiansPerDegree;
            if (MathF.Abs(MathF.IEEERemainder(turned - was, 360f)) > 1f)
                changes++;
            was = turned;
            most = MathF.Max(most, MathF.Abs(MathF.IEEERemainder(turned - to, 360f)));
        }

        t.Check($"turning slowly right round inside the character, swaying 4 degrees to and fro: seen from another side {changes} times, four quarters, and never further than {most:F0} degrees from how it faces", changes == 4 && most < 75f);
    }

    /// <summary> The game goes from one animation to the next in a moment, and the next may have the body the other way round: the bodies then look as with a character that itself turns round so fast, and
    /// nothing that lets go or takes hold anew jumps by more than it does there, though it is seen from another side now. </summary>
    private static void TurnsOnItsPlace(T t)
    {
        foreach (var scene in Scenes)
        {
            var (inside, whole) = (Fastest(scene, inside: true), Fastest(scene, inside: false));
            t.Check($"turning round on its place, {scene.What}: no bone goes faster by Entwine ({inside.Step * 100f:F1} cm a frame at the most, {inside.Name}) or more suddenly ({inside.Kick * 100f:F1}, {inside.Kicks}) than with a character that turns so ({whole.Step * 100f:F1}, {whole.Name}, and {whole.Kick * 100f:F1}, {whole.Kicks})",
                inside.Step < 1.25f * whole.Step + 0.01f && inside.Kick < 1.25f * whole.Kick + 0.01f);
        }
    }

    /// <summary> How far a bone goes in a frame by Entwine's work and beyond its animation, and how much that changes from one frame to the next, at the most, while the last body of a scene turns half round in 0.3 seconds: inside its character or with it. </summary>
    private static (float Step, string Name, float Kick, string Kicks) Fastest(Scene scene, bool inside)
    {
        var world = new World { Turned = _ => null };
        var (each, _) = scene.Make(world);
        var body = world.Characters[^1];
        var rest = body.Partials.SelectMany(p => p.Bones).Where(b => b.Name != "n_root").Select(b => (Bone: b, b.Pos, b.Rot)).ToArray();
        var jumps = world.Characters.Select(c => new SceneKit.Jumps(c, c.Partials[0].Bones.Where(b => b.Name != "n_root").Select(b => (b.Name, 0)).ToArray())).ToArray();
        for (var k = 0; k < scene.Frames + 100; k++)
        {
            each(k);
            var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI * DeformMath.SmoothStep(0f, 1f, (k - scene.Frames) / 18f));
            var stands = body.Skel->Transform;
            if (inside)
            {
                foreach (var (bone, pos, rot) in rest)
                    (bone.Pos, bone.Rot) = (Vector3.Transform(pos, turn), Quaternion.Normalize(turn * rot));
            }
            else
                body.Skel->Transform.Rotation = Quaternion.Normalize((Quaternion)stands.Rotation * turn);

            world.Frame();
            foreach (var jump in jumps)
            {
                if (k >= scene.Frames - 1)
                    jump.Sample();
            }

            body.Skel->Transform = stands;
        }

        foreach (var one in world.Characters)
            one.Dispose();
        var (step, kick) = (jumps.Select(j => j.MaxBeyond()).MaxBy(m => m.Most), jumps.Select(j => j.MaxKick()).MaxBy(m => m.Most));
        return (step.Most, $"{step.Name} at {step.Frame}", kick.Most, $"{kick.Name} at {kick.Frame}");
    }

    /// <summary> Of a body that stands still, sixty-nine degrees from its character and a good way beside it, only the character turns: two degrees, and the body counts as a quarter turned. What goes by its front goes
    /// round to that, softly, and nothing else stirs: not what the last step left there, as a hand that holds it or soft parts that swing, for the body has gone nowhere. </summary>
    private static void OnlyTheCharacterTurns(T t)
    {
        const float Seconds = 2.5f, Dt = 1f / 60f;
        foreach (var scene in Scenes)
        {
            var clock = 0f;
            var (plain, round) = (new World { Turned = _ => null }, new World());
            var (first, second) = (scene.Make(plain), scene.Make(round));
            var last = round.Characters.Count - 1;
            round.Turned = i => i == last ? (69f + 2f * MathF.Min(clock / 0.05f, 1f), 0.6f) : null;
            foreach (var member in plain.Members.Concat(round.Members))
                (member.Setup.Jiggles, member.Setup.Sway, member.Setup.SwayChest, member.Setup.SwayButt, member.Setup.SwayFeel) = (true, true, 1f, 1f, SwayFeel.Heavy);
            var bones = round.Characters.SelectMany((c, b) => c.Partials.SelectMany((part, p) => part.Bones.Where(x => x.Name != "n_root").Select(x => (Body: b, x.Name, Partial: p)))).ToArray();
            Vector3[] Off() => bones.Select(b => round.Characters[b.Body].WorldNow(b.Name, b.Partial) - plain.Characters[b.Body].WorldNow(b.Name, b.Partial)).ToArray();

            for (var k = 0; k < scene.Frames; k++)
            {
                first.Each(k);
                plain.Frame();
                second.Each(k);
                round.Frame();
            }

            var (began, was, step) = (Off(), Off(), new Vector3[bones.Length]);
            var went = new float[bones.Length];
            var (kick, kicked) = (0f, 0);
            for (var k = scene.Frames; clock < Seconds; k++)
            {
                clock += Dt;
                first.Each(k);
                plain.Frame(Dt);
                second.Each(k);
                round.Frame(Dt);
                var now = Off();
                for (var i = 0; i < bones.Length; i++)
                {
                    var goes = now[i] - was[i];
                    went[i] += goes.Length();
                    if (Vector3.Distance(goes, step[i]) is var more && more > kick)
                        (kick, kicked) = (more, i);
                    (was[i], step[i]) = (now[i], goes);
                }
            }

            foreach (var body in plain.Characters.Concat(round.Characters))
                body.Dispose();

            var most = Enumerable.Range(0, bones.Length).MaxBy(i => went[i] - Vector3.Distance(was[i], began[i]));
            var beyond = went[most] - Vector3.Distance(was[most], began[most]);
            t.Check($"only the character turns, {scene.What}: no bone starts or stops going at once ({kick * 100f:F1} cm more a frame than the frame before, {bones[kicked].Name} of {plain.Members[bones[kicked].Body].Label})"
                    + $"{(scene.Round ? string.Empty : $", and none swings to and fro ({beyond * 100f:F1} cm beyond where it ends up, {bones[most].Name} of {plain.Members[bones[most].Body].Label})")}",
                kick < KickMost && (scene.Round || beyond < 0.12f));
        }
    }

    /// <summary> A scene saved for the offline checks has the character and its bones as the game has them, not as the engine sees them: or a scene of such a body would come back as one of another. </summary>
    private static void SavedAsItIs(T t)
    {
        using var body = FakeCharacter.Soft(new Vector3(1f, 0f, 2f), 30f);
        Inside(body, 180f);
        var world = new World { Turned = _ => null };
        One(world, body);
        var recorder = new SceneRecorder();
        world.BeforeStep = () => recorder.Before(world.Members, 0.1f);
        world.AfterStep = () => recorder.After(_ => null, () => []);
        var folder = Path.Combine(Path.GetTempPath(), $"entwine-turned-{Environment.ProcessId}");
        recorder.Start(folder);
        for (var k = 0; k < 200 && recorder.Busy; k++)
            world.Frame(0.1f);
        for (var wait = 0; wait < 100 && recorder.Busy; wait++)
            System.Threading.Thread.Sleep(20);
        var (root, off, frames) = (Quaternion.Identity, float.MaxValue, 0);
        if (File.Exists(Path.Combine(folder, "poses.bin")))
        {
            using var file = new BinaryReader(File.OpenRead(Path.Combine(folder, "poses.bin")));
            _ = (file.ReadInt32(), file.ReadInt32(), file.ReadInt32());
            for (var p = file.ReadInt32(); p > 0; p--)
                file.ReadInt32();
            Xform Next() => new(new Vector3(file.ReadSingle(), file.ReadSingle(), file.ReadSingle()), new Quaternion(file.ReadSingle(), file.ReadSingle(), file.ReadSingle(), file.ReadSingle()),
                new Vector3(file.ReadSingle(), file.ReadSingle(), file.ReadSingle()));
            off = 0f;
            for (; file.BaseStream.Position < file.BaseStream.Length; frames++)
            {
                _ = (file.ReadSingle(), file.ReadBoolean());
                root = Next().Rot;
                for (var pass = 0; pass < 2; pass++)
                {
                    foreach (var bone in body.Partials.SelectMany(p => p.Bones))
                        off = MathF.Max(off, Vector3.Distance(Next().Pos, bone.Pos));
                }
            }
        }

        try
        {
            Directory.Delete(folder, true);
        }
        catch (IOException)
        {
        }

        t.Check($"turned round inside the character: a saved scene has the character and every bone, before and after the engine's work, as the game has them ({off * 1000f:F2} mm off at the most, {frames} frames)",
            frames > 10 && off < 1e-5f && root == (Quaternion)body.Skel->Transform.Rotation);
    }

    /// <summary> A body that takes no part in anything for adults is as near as it stands itself, where an animation has it, and not only as its character: nothing begins with it that close. </summary>
    private static void StandsWhereItStands(T t)
    {
        foreach (var (character, body, near) in new[] { (1.7f, 0f, false), (1.7f, -0.7f, true), (1.2f, 0.9f, true), (1.7f, 0.6f, false) })
        {
            using var one = FakeCharacter.Soft(Vector3.Zero, 0f);
            using var small = FakeCharacter.Soft(new Vector3(0f, 0f, character), 0f, 0.6f);
            foreach (var bone in small.Partials.SelectMany(p => p.Bones).Where(b => b.Name != "n_root"))
                bone.Pos.Z += body / 0.6f;
            var world = new World { Turned = _ => null };
            var (a, b) = Two(world, one, small);
            b.NoAdult = true;
            var seen = KeptOut.No;
            world.AfterStep = () => seen = LinkEngine.KeptOutBy(b, a);
            world.Run(2);
            t.Check($"where a body stands: one that takes no part, its character {character:F1} m off and itself {character + body:F1}, is {(near ? "near" : "not near")} ({seen})", seen == (near ? KeptOut.Near : KeptOut.No));
        }
    }
}
