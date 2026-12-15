using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using Entwine.Deform;
using Entwine.Fluid;

namespace Entwine.Tests;

/// <summary>
/// Hands on the real skin (Deform.TouchSkin, from the whole skin the models show): a palm rests on it, an arm keeps out of it, the palm's edge keeps off
/// skin beside it (a neck by a shoulder). The switch off and a body without a skin change nothing. An arm by its own shoulder leans its body away, and a
/// petting hand does not flip over. The whole skin itself: thinned without gaps, every model kept, and the rough one sized once.
/// </summary>
internal static class RealSkinTests
{
    private static int serial = 880000;

    public static void Run(T t)
    {
        Distances(t);
        WholeSkinKept(t);
        RoughSized(t);
        Neck(t);
        Gaps(t);
        SameWithout(t);
        TooNearShoulder(t);
        PetHandSteady(t);
    }

    private static string Mm(float metres) => float.IsFinite(metres) ? (metres * 1000f).ToString("F0", CultureInfo.InvariantCulture) : "-";

    // ---- a made-up body's real skin --------------------------------------------------------------------------------------------------------------------

    /// <summary> How far apart the points of a made-up skin are, in metres. </summary>
    private const float Gap = 0.012f;

    private readonly record struct Piece(string Bone, Vector3 From, Vector3 To, float Round);

    /// <summary>
    /// The skin of <see cref="FakeCharacter.Soft"/> as capsules and balls round its bones, in its model space, each piece carried by its first bone: trunk,
    /// neck, head, arms and legs, as wide as <paramref name="trunk"/> says, with a big buttock on either side where <paramref name="butt"/> is above zero.
    /// Points inside another piece are left out, as a model has no skin inside itself.
    /// </summary>
    internal static FluidSkin BodySkin(PoseEditor editor, float trunk = 1f, float butt = 0f)
    {
        Vector3 At(string bone) => editor.TryGet(editor.Find(bone), out var x) ? x.Pos : new Vector3(float.NaN);
        var pieces = new List<Piece>
        {
            new("j_kosi", At("j_kosi"), At("j_sebo_a"), 0.13f * trunk),
            new("j_sebo_a", At("j_sebo_a"), At("j_sebo_b"), 0.12f * trunk),
            new("j_sebo_b", At("j_sebo_b"), At("j_sebo_c"), 0.12f * trunk),
            new("j_sebo_c", At("j_sebo_c"), At("j_kubi"), 0.09f * trunk),
            new("j_kubi", At("j_kubi"), At("j_kao"), 0.05f),
            new("j_kao", At("j_kao") + new Vector3(0f, 0.08f, 0.01f), At("j_kao") + new Vector3(0f, 0.08f, 0.01f), 0.095f),
        };

        foreach (var side in new[] { "l", "r" })
        {
            pieces.Add(new($"j_ude_a_{side}", At($"j_ude_a_{side}"), At($"j_ude_b_{side}"), 0.045f));
            pieces.Add(new($"j_ude_b_{side}", At($"j_ude_b_{side}"), At($"j_te_{side}"), 0.04f));
            pieces.Add(new($"j_asi_a_{side}", At($"j_asi_a_{side}"), At($"j_asi_b_{side}"), 0.075f));
            pieces.Add(new($"j_asi_b_{side}", At($"j_asi_b_{side}"), At($"j_asi_d_{side}"), 0.05f));
            if (butt > 0f)
            {
                var sign = side == "l" ? 1f : -1f;
                var middle = At("j_kosi") + new Vector3(sign * 0.075f, -0.09f, -0.12f + butt);
                pieces.Add(new("j_kosi", middle, middle, butt + 0.04f));
            }
        }

        pieces.RemoveAll(p => !float.IsFinite(p.From.X + p.To.X));
        var points = new List<(string Bone, Vector3 At, Vector3 Out)>();
        foreach (var piece in pieces)
        {
            foreach (var (at, way) in Surface(piece))
            {
                var inside = false;
                foreach (var other in pieces)
                    inside |= other != piece && Into(other, at) > 0.002f;
                if (!inside)
                    points.Add((piece.Bone, at, way));
            }
        }

        return Make(editor, points);
    }

    /// <summary> How far a point is inside a piece; below zero outside. </summary>
    private static float Into(in Piece piece, Vector3 at) => piece.Round - Vector3.Distance(at, Closest(at, piece.From, piece.To));

    /// <summary> Points all over a piece's surface about <see cref="Gap"/> apart, each with the way it faces. </summary>
    private static IEnumerable<(Vector3 At, Vector3 Out)> Surface(Piece piece)
    {
        var axis = piece.To - piece.From;
        var length = axis.Length();
        var r = piece.Round;
        if (length > 1e-4f)
        {
            var dir = axis / length;
            var one = Vector3.Normalize(MathF.Abs(dir.Y) < 0.9f ? Vector3.Cross(dir, Vector3.UnitY) : Vector3.Cross(dir, Vector3.UnitX));
            var two = Vector3.Cross(dir, one);
            var rings = Math.Max(1, (int)MathF.Ceiling(length / Gap));
            var around = Math.Max(6, (int)MathF.Ceiling(MathF.Tau * r / Gap));
            for (var i = 0; i <= rings; i++)
            {
                for (var k = 0; k < around; k++)
                {
                    var (sin, cos) = MathF.SinCos(MathF.Tau * (k + 0.5f * (i & 1)) / around);
                    var way = one * cos + two * sin;
                    yield return (piece.From + axis * (i / (float)rings) + way * r, way);
                }
            }
        }

        // The ends round: a ball's worth of points at each, those on the outer side of a capsule.
        var count = Math.Max(24, (int)(4f * MathF.PI * r * r / (Gap * Gap)));
        var golden = MathF.PI * (3f - MathF.Sqrt(5f));
        for (var i = 0; i < count; i++)
        {
            var y = 1f - 2f * (i + 0.5f) / count;
            var ring = MathF.Sqrt(MathF.Max(0f, 1f - y * y));
            var (sin, cos) = MathF.SinCos(golden * i);
            var way = new Vector3(ring * cos, y, ring * sin);
            if (length <= 1e-4f)
            {
                yield return (piece.From + way * r, way);
                continue;
            }

            var along = Vector3.Dot(way, axis / length);
            if (along < 0f)
                yield return (piece.From + way * r, way);
            else
                yield return (piece.To + way * r, way);
        }
    }

    private static Vector3 Closest(Vector3 point, Vector3 a, Vector3 b)
    {
        var line = b - a;
        var length = line.LengthSquared();
        return length < 1e-10f ? a : a + line * Math.Clamp(Vector3.Dot(point - a, line) / length, 0f, 1f);
    }

    /// <summary> A whole skin as the cum skin keeps one, from points in the body's model space, each carried by one bone. </summary>
    internal static FluidSkin Make(PoseEditor editor, List<(string Bone, Vector3 At, Vector3 Out)> points)
    {
        var bones = points.Select(p => p.Bone).Distinct().ToList();
        var rests = bones.Select(b => editor.TryGet(editor.Find(b), out var x) ? x : new Xform(Vector3.Zero, Quaternion.Identity, Vector3.One)).ToList();
        var n = points.Count;
        var (boneOf, weight, local, localNormal) = (new ushort[n * FluidSkin.Influences], new float[n * FluidSkin.Influences], new Vector3[n * FluidSkin.Influences], new Vector3[n * FluidSkin.Influences]);
        var rest = new Vector3[n];
        for (var v = 0; v < n; v++)
        {
            var b = bones.IndexOf(points[v].Bone);
            var bone = rests[b];
            var back = Quaternion.Conjugate(bone.Rot);
            var slot = v * FluidSkin.Influences;
            (boneOf[slot], weight[slot]) = ((ushort)b, 1f);
            local[slot] = Vector3.Transform(points[v].At - bone.Pos, back) / bone.Scale;
            localNormal[slot] = Vector3.Transform(points[v].Out, back) * bone.Scale;
            rest[v] = points[v].At;
        }

        return new FluidSkin
        {
            Bones = bones.ToArray(), RestAt = rest, BoneOf = boneOf, Weight = weight, Local = local, LocalNormal = localNormal, Around = FluidSkin.AroundOf(rest, Gap), Gap = Gap,
        };
    }

    // ---- scenes --------------------------------------------------------------------------------------------------------------------------------------------

    internal sealed class Scene : IDisposable
    {
        public required World World;
        public required FakeCharacter One, Two;
        public required Member A, B;
        public FluidSkin? Skin;
        public TouchSkin? Measure;
        public long Stamp = 1_000_000;

        public void Dispose()
        {
            One.Dispose();
            Two.Dispose();
        }

        /// <summary> The target's real skin as it stands in the frame just stepped (in <see cref="World.AfterStep"/>). </summary>
        public TouchSkin? Skinned() => Measure != null && World.Editors[1].Ready && Measure.Begin(World.Editors[1], ++Stamp) ? Measure : null;
    }

    /// <summary>
    /// One (the user's own, with a plug) and Two (a pair, every place open) standing as <paramref name="at"/> and <paramref name="yaw"/> say; Two's real
    /// skin made from its bones (<see cref="BodySkin"/>) and given to it where <paramref name="skin"/>, the engine keeping to it where <paramref name="keep"/>.
    /// </summary>
    internal static Scene Make(Vector3 at, float yaw, float scale, bool skin, bool keep, float trunk = 1f, float butt = 0f, bool surface = true)
    {
        var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        var two = FakeCharacter.Soft(at, yaw, scale);
        var world = new World { HandsEnabled = true };
        world.Engine.AllowActs = true;
        world.Engine.KeepToOuterSkin = true;
        world.Engine.KeepToRealSkin = keep;
        var a = world.Add(one, "One");
        var b = world.Add(two, "Two", CharacterSetup.CreateOpen("Two"));
        a.IsLocal = true;
        b.Kin = Kin.Pair;
        (a.Setup.Sockets, a.Setup.Plugs, b.Setup.Sockets, b.Setup.Plugs) = ([], [], [], []);
        a.Setup.Hugs = b.Setup.Hugs = false;
        a.Setup.Holding = b.Setup.Holding = false;
        foreach (var theirs in b.Setup.Hands!)
            theirs.Enabled = false;
        foreach (var mine in a.Setup.Hands!)
            mine.Touch = false;
        b.Setup.Give = 0.5f;
        foreach (var template in new[] { PartTemplates.Head, PartTemplates.Shoulders, PartTemplates.UpperArms, PartTemplates.Back, PartTemplates.Butt, PartTemplates.Chest })
            PartTemplates.Set(b.Setup, template, true);
        PartTemplates.AllowEverywhere(b.Setup);

        var scene = new Scene { World = world, One = one, Two = two, A = a, B = b };
        world.BeforeStep = () =>
        {
            if (scene.Skin == null && world.Editors[1].Ready)
            {
                scene.Skin = BodySkin(world.Editors[1], trunk, butt);
                scene.Measure = new TouchSkin(scene.Skin);
                if (surface)
                    b.Surface = new BodySurface { WholeSkin = skin ? scene.Skin : null };
            }
        };
        world.Run(60);
        return scene;
    }

    private static readonly string[] FingerBones = ["j_hito_a", "j_hito_b", "iv_hito_c", "j_naka_a", "j_naka_b", "iv_naka_c", "j_kusu_a", "j_kusu_b", "j_ko_a", "j_ko_b", "j_oya_a", "j_oya_b"];

    /// <summary> The fingers' joints past the knuckles: what pokes into skin where a hand clips. (The made-up hand's thumb root and wrist lie under its palm, so they say nothing.) </summary>
    private static readonly string[] Fingertips = ["j_hito_b", "iv_hito_c", "j_naka_b", "iv_naka_c", "j_kusu_b", "j_ko_b"];

    /// <summary> What one act came to: how deep the hand's joints and the arm went into the target's skin at the most, while on it and on the way. </summary>
    private sealed class Went
    {
        public float Hand = float.NegativeInfinity, Arm = float.NegativeInfinity, Travel = float.NegativeInfinity;
        public float GapSum, GapMost = float.NegativeInfinity, ContactMost, PalmIn = float.NegativeInfinity;
        public int GapFrames;
        public float TurnMost, StepMost, KickMost;
        public int Flips, SteadyFrames;
        public bool Began;
    }

    /// <summary> Plays one act of <paramref name="kind"/> by One's hand on Two's place and measures it against Two's real skin each frame. </summary>
    private static Went Play(Scene scene, int side, string place, ActKind kind, Vector2 on, int holdFor = 120)
    {
        var hand = scene.A.Hands[side];
        var letter = side == 0 ? "r" : "l";
        var spot = scene.B.Spots.First(s => s.Setup.Name == place);
        var ask = new ActAsk { Serial = ++serial, Kind = kind, Target = scene.B, Spot = spot, Strength = 0.6f, On = on };
        var went = new Went();
        var skip = spot.Setup.Template is PartTemplates.Shoulders or PartTemplates.UpperArms ? 0 : TouchSkin.SkipArms;
        var palmOut = HandShape.HalfThickness * hand.PalmLength;
        var (has, elbowWas, turnWas, moveWas) = (false, Vector3.Zero, Quaternion.Identity, Vector3.Zero);
        var frame = 0;
        scene.World.AfterStep = () =>
        {
            frame++;
            if (hand.Act == null)
                return;

            went.Began = true;
            var skin = scene.Skinned();
            var onSkin = hand.Act.Phase is ActPhase.Down or ActPhase.Stroke or ActPhase.Lift || (hand.Act.Phase == ActPhase.Held && hand.Act.FromShare <= 0f);
            var steady = hand.Act.Phase is ActPhase.Stroke || (hand.Act.Phase == ActPhase.Held && hand.Act.FromShare <= 0f);
            var (shoulder, elbow, wrist) = (scene.One.WorldNow($"j_ude_a_{letter}"), scene.One.WorldNow($"j_ude_b_{letter}"), scene.One.WorldNow($"j_te_{letter}"));
            var turn = scene.One.Now($"j_te_{letter}").Rot;
            var move = has ? elbow - elbowWas : Vector3.Zero;
            if (has && steady)
            {
                went.SteadyFrames++;
                went.StepMost = MathF.Max(went.StepMost, move.Length());
                went.TurnMost = MathF.Max(went.TurnMost, 2f * MathF.Acos(MathF.Min(1f, MathF.Abs(Quaternion.Dot(turn, turnWas)))) * 180f / MathF.PI);
                if (moveWas != Vector3.Zero)
                    went.KickMost = MathF.Max(went.KickMost, (move - moveWas).Length());
                if (move.Length() > 0.002f && moveWas.Length() > 0.002f && Vector3.Dot(move, moveWas) < 0f)
                    went.Flips++;
            }

            (has, elbowWas, turnWas, moveWas) = (true, elbow, turn, steady ? move : Vector3.Zero);
            if (skin == null)
                return;

            var handMost = float.NegativeInfinity;
            foreach (var bone in Fingertips)
                handMost = MathF.Max(handMost, -skin.Distance(scene.One.WorldNow($"{bone}_{letter}"), out _, skip));

            var armMost = float.NegativeInfinity;
            for (var s = 0; s <= 6; s++)
            {
                var k = s / 6f;
                armMost = MathF.Max(armMost, 0.03f - skin.Distance(Vector3.Lerp(elbow, wrist, 0.8f * k), out _, TouchSkin.SkipArms));
                armMost = MathF.Max(armMost, 0.035f - skin.Distance(Vector3.Lerp(shoulder, elbow, 0.3f + 0.7f * k), out _, TouchSkin.SkipArms));
            }

            if (onSkin)
            {
                (went.Hand, went.Arm) = (MathF.Max(went.Hand, handMost), MathF.Max(went.Arm, armMost));
                var gap = skin.Distance(hand.ShownGripWorld, out _, skip) - palmOut;
                var contact = skin.Distance(hand.Act.Point, out _, skip);
                if (float.IsFinite(gap) && float.IsFinite(contact) && steady)
                {
                    (went.GapSum, went.GapFrames) = (went.GapSum + gap, went.GapFrames + 1);
                    went.GapMost = MathF.Max(went.GapMost, MathF.Abs(gap));
                    went.ContactMost = MathF.Max(went.ContactMost, MathF.Abs(contact));
                    went.PalmIn = MathF.Max(went.PalmIn, -(gap + palmOut));
                }
            }
            else
            {
                went.Travel = MathF.Max(went.Travel, handMost);
            }
        };

        hand.Refused = null;
        hand.Asked = ask;
        for (var k = 0; k < 480; k++)
        {
            if (kind == ActKind.Hold)
                ask.Quiet = k < holdFor ? 0f : 9f;
            scene.World.Frame();
            if (went.Began && hand.Act == null)
                break;
            if (!went.Began && k > 20)
                break;
        }

        hand.Asked = null;
        for (var k = 0; k < 200 && hand.Act != null; k++)
            scene.World.Frame();
        scene.World.AfterStep = null;
        return went;
    }

    // ---- checks ----------------------------------------------------------------------------------------------------------------------------------------------

    private static void Distances(T t)
    {
        using var body = FakeCharacter.Soft(Vector3.Zero, 0f);
        var world = new World { HandsEnabled = true };
        world.Add(body, "One");
        FluidSkin? skin = null;
        var (top, inTop, far, onBack, arm, armSkipped, lift, liftIn, liftNone) = (0f, 0f, 0f, 0f, 0f, 0f, float.NaN, float.NaN, true);
        world.BeforeStep = () =>
        {
            var editor = world.Editors[0];
            skin ??= BodySkin(editor);
            var touch = new TouchSkin(skin);
            if (!touch.Begin(editor, 1))
                return;

            var head = editor.ToWorld(editor.TryGet(editor.Find("j_kao"), out var x) ? x.Pos + new Vector3(0f, 0.08f, 0.01f) : Vector3.Zero);
            var crown = head + Vector3.UnitY * 0.095f;
            top = touch.Distance(crown + Vector3.UnitY * 0.01f, out var up);
            inTop = touch.Distance(crown - Vector3.UnitY * 0.01f, out _);
            far = touch.Distance(crown + Vector3.UnitY * 0.25f, out _);
            onBack = Vector3.Dot(up, Vector3.UnitY);
            var elbow = editor.ToWorld(editor.TryGet(editor.Find("j_ude_b_l"), out var e) ? e.Pos : Vector3.Zero);
            arm = touch.Distance(elbow, out _);
            armSkipped = touch.Distance(elbow, out _, TouchSkin.SkipLeft);
            if (touch.Onto(crown + Vector3.UnitY * 0.03f, Vector3.UnitY, 0.12f, 0.08f, 0, out var l, out _))
                lift = l;
            if (touch.Onto(crown - Vector3.UnitY * 0.02f, Vector3.UnitY, 0.12f, 0.08f, 0, out var l2, out _))
                liftIn = l2;
            liftNone = !touch.Onto(crown + Vector3.UnitY * 0.2f, Vector3.UnitY, 0.05f, 0.05f, 0, out _, out _);
        };
        world.Run(1);

        t.Check($"real skin: a centimetre over the crown is a centimetre out ({Mm(top)} mm), a centimetre under it a centimetre in ({Mm(inTop)} mm), and the skin faces up there ({onBack:F2})",
            MathF.Abs(top - 0.01f) < 0.004f && MathF.Abs(inTop + 0.01f) < 0.004f && onBack > 0.9f);
        t.Check($"real skin: far from any skin is outside, as far as it can tell ({far})", float.IsPositiveInfinity(far));
        t.Check($"real skin: in the arm's own middle is inside ({Mm(arm)} mm); with the arm's skin left out, it is not ({Mm(armSkipped)} mm)",
            arm < -0.02f && (float.IsPositiveInfinity(armSkipped) || armSkipped > 0f));
        t.Check($"real skin: from 3 cm over the crown the skin is found 3 cm in ({Mm(lift)} mm), from 2 cm under it 2 cm out ({Mm(liftIn)} mm), and none where there is none",
            MathF.Abs(lift + 0.03f) < 0.005f && MathF.Abs(liftIn - 0.02f) < 0.005f && liftNone);
    }

    private static void WholeSkinKept(T t)
    {
        var bind = new BindPose();
        bind.Add("n_root", -1, Vector3.Zero);
        bind.Add("j_kosi", 0, new Vector3(0f, 1f, 0f));
        bind.Add("j_kao", 0, new Vector3(0f, 1.6f, 0f));

        // Two big sheets close behind each other (more cells than are kept) on one bone, and a little one far off on another, given last.
        MdlGeometry Sheet(string bone, Vector3 corner, float size, float step)
        {
            var n = (int)(size / step) + 1;
            var mesh = new MdlGeometry.Mesh { Influences = 4, Positions = new Vector3[n * n], BoneOf = new ushort[n * n * 4], Weights = new byte[n * n * 4] };
            for (var i = 0; i < n; i++)
            {
                for (var j = 0; j < n; j++)
                {
                    var v = i * n + j;
                    mesh.Positions[v] = corner + new Vector3(i * step, j * step, 0f);
                    (mesh.BoneOf[v * 4], mesh.Weights[v * 4]) = (0, 255);
                    for (var k = 1; k < 4; k++)
                        mesh.BoneOf[v * 4 + k] = MdlGeometry.NoBone;
                }
            }

            var indices = new List<ushort>();
            for (var i = 0; i + 1 < n; i++)
            {
                for (var j = 0; j + 1 < n; j++)
                {
                    var a = (ushort)(i * n + j);
                    var b = (ushort)(a + 1);
                    var c = (ushort)(a + n);
                    var d = (ushort)(c + 1);
                    indices.AddRange([a, c, b, b, c, d]);
                }
            }

            mesh.Indices = indices.ToArray();
            return new MdlGeometry { Bones = [bone], Meshes = [mesh] };
        }

        var builder = new FluidSkinBuilder();
        builder.Add(Sheet("j_kosi", new Vector3(-0.9f, 0.1f, 0f), 1.8f, 0.012f), 0, null, bind);
        builder.Add(Sheet("j_kosi", new Vector3(-0.9f, 0.1f, 0.03f), 1.8f, 0.012f), 0, null, bind);
        builder.Add(Sheet("j_kao", new Vector3(3f, 1.6f, 0f), 0.1f, 0.01f), 0, null, bind);
        var gathered = builder.Count;
        var skin = builder.Build(bind);
        var little = skin?.RestAt.Count(p => p.X > 2.9f) ?? 0;
        var stripes = 0f;
        if (skin != null)
        {
            // How far a point of the big sheet can be from the nearest kept point: an even spread leaves no wide stripes.
            for (var x = -0.8f; x < 0.8f; x += 0.037f)
            {
                for (var y = 0.2f; y < 1.8f; y += 0.041f)
                {
                    var p = new Vector3(x, y, 0f);
                    var nearest = skin.RestAt.Where(q => q.X < 2.9f).Min(q => Vector3.DistanceSquared(new Vector3(q.X, q.Y, 0f), p));
                    stripes = MathF.Max(stripes, MathF.Sqrt(nearest));
                }
            }
        }

        t.Check($"whole skin: with more skin than is kept ({gathered} cells), it is thinned to at most {FluidSkin.Most} ({skin?.Count}), the gap it keeps said ({Mm(skin?.Gap ?? 0f)} mm)",
            skin != null && skin.Count <= FluidSkin.Most && skin.Count > FluidSkin.Most / 2 && skin.Gap > FluidSkin.Spacing);
        t.Check($"whole skin: the model given last is kept too ({little} of its points), not left out once there was enough", little > 20);
        t.Check($"whole skin: thinned evenly, no stripe wider than about the gap ({Mm(stripes)} mm to the nearest point at most)", skin != null && stripes < skin.Gap * 1.3f);
    }

    private static void RoughSized(T t)
    {
        using var body = FakeCharacter.Soft(Vector3.Zero, 0f, 2f);
        var world = new World { HandsEnabled = true };
        world.Add(body, "One");
        var round = 0f;
        world.BeforeStep = () =>
        {
            var editor = world.Editors[0];
            if (FluidSkin.FromCapsules(editor) is not { } skin || !skin.Begin(editor))
                return;

            skin.PoseAll();
            var (low, high) = (body.WorldNow("j_kubi"), body.WorldNow("j_kao"));
            var neck = Array.IndexOf(skin.Bones, "j_kubi");
            var (sum, count) = (0f, 0);
            for (var v = 0; v < skin.Count; v++)
            {
                if (skin.BoneOf[v * FluidSkin.Influences] != neck)
                    continue;
                sum += Vector3.Distance(skin.Now[v], Closest(skin.Now[v], low, high));
                count++;
            }

            round = count > 0 ? sum / count : 0f;
        };
        world.Run(1);
        t.Check($"rough skin of a body twice the usual size: its neck is twice as thick, not four times ({Mm(round)} mm round, 100 expected)", MathF.Abs(round - 0.10f) < 0.004f);
    }

    /// <summary> Where the two stand for the scans: face to face, One behind Two, and side by side (Two on One's left). </summary>
    private static readonly (string Name, Vector3 At, float Yaw)[] Stances =
    [
        ("face to face", new Vector3(0f, 0f, 0.45f), 180f),
        ("from behind", new Vector3(0f, 0f, 0.40f), 0f),
        ("side by side", new Vector3(0.40f, 0f, 0f), 0f),
    ];

    private static void Neck(T t)
    {
        var (handInOff, armDeepOff) = (0, 0);
        foreach (var keep in new[] { false, true })
        {
            var (runs, handIn, armDeep, handMost, armMost, travelMost) = (0, 0, 0, float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity);
            var worst = string.Empty;
            foreach (var (stance, at, yaw) in Stances)
            {
                foreach (var scale in new[] { 1f, 0.85f })
                {
                    using var scene = Make(at, yaw, scale, skin: true, keep: keep);
                    foreach (var side in new[] { 0, 1 })
                    {
                        foreach (var (place, on) in new (string, Vector2)[]
                                 {
                                     ("Left shoulder", Vector2.Zero), ("Left shoulder", new Vector2(0.05f, 0f)), ("Left shoulder", new Vector2(-0.05f, 0f)),
                                     ("Right shoulder", Vector2.Zero), ("Right shoulder", new Vector2(0.05f, 0f)), ("Right shoulder", new Vector2(-0.05f, 0f)),
                                     ("Head", Vector2.Zero), ("Head", new Vector2(0.06f, 0f)), ("Head", new Vector2(0f, -0.06f)),
                                 })
                        {
                            var went = Play(scene, side, place, ActKind.Tap, on);
                            if (!went.Began)
                                continue;

                            runs++;
                            if (went.Hand > FingerIn)
                                handIn++;
                            if (went.Arm > 0.03f)
                                armDeep++;
                            if (went.Hand > handMost)
                                (handMost, worst) = (went.Hand, $"{stance}, {scale:F2}, {(side == 0 ? "right" : "left")} hand, {place} ({on.X:F2},{on.Y:F2})");
                            armMost = MathF.Max(armMost, went.Arm);
                            travelMost = MathF.Max(travelMost, went.Travel);
                        }
                    }
                }
            }

            Console.WriteLine($"  real skin {(keep ? "on " : "off")}: {runs} pets on shoulders and head; fingers over {Mm(FingerIn)} mm in the skin in {handIn} (deepest {Mm(handMost)} mm, {worst}), arm over 30 mm in {armDeep} (deepest {Mm(armMost)} mm), on the way {Mm(travelMost)} mm");
            if (!keep)
            {
                (handInOff, armDeepOff) = (handIn, armDeep);
                continue;
            }

            // Standing shoulder to shoulder there is no room for a hand at the near shoulder: there the fingers still go in a little.
            t.Check($"real skin: pets on shoulders and heads from three sides at two heights ({runs} runs): fingers in the skin, a neck's included, in fewer than half as many as without it ({handIn} against {handInOff} runs; deepest now {Mm(handMost)} mm: {worst})",
                runs >= 60 && handIn * 2 <= handInOff && handMost < 0.04f);
            t.Check($"real skin: and the arm less deep in the other body than without it ({armDeep} against {armDeepOff} runs over 30 mm)", armDeep < armDeepOff);
        }
    }

    /// <summary> How deep a finger's joint may go into the skin before it counts as in it, in metres: about the finger's own thickness. </summary>
    private const float FingerIn = 0.012f;

    private static void Gaps(T t)
    {
        foreach (var keep in new[] { false, true })
        {
            // A big buttock, far out past where the place has it; and a thin back, well in from where the place has it.
            using var big = Make(new Vector3(0f, 0f, 0.42f), 0f, 1f, skin: true, keep: keep, butt: 0.07f);
            var butt = Play(big, 1, "Left buttock", ActKind.Hold, Vector2.Zero);
            using var thin = Make(new Vector3(0f, 0f, 0.40f), 0f, 1f, skin: true, keep: keep, trunk: 0.7f);
            var back = Play(thin, 1, "Back, left side", ActKind.Hold, Vector2.Zero);
            Console.WriteLine($"  real skin {(keep ? "on " : "off")}: big buttock: the hand's point {Mm(butt.ContactMost)} mm off the skin at most, the palm {Mm(butt.PalmIn)} mm in it at most; "
                              + $"thin back: point {Mm(back.ContactMost)} mm off, palm {Mm(back.PalmIn)} mm in");
            if (keep)
            {
                t.Check($"real skin: a holding hand's point is on the skin of a big buttock ({Mm(butt.ContactMost)} mm off at most) and its palm not in it ({Mm(butt.PalmIn)} mm in at most)",
                    butt.GapFrames > 30 && butt.ContactMost < 0.004f && butt.PalmIn < 0.004f);
                t.Check($"real skin: and on the skin of a thin back ({Mm(back.ContactMost)} mm off at most), not in front of it, the palm not in it ({Mm(back.PalmIn)} mm)",
                    back.GapFrames > 30 && back.ContactMost < 0.004f && back.PalmIn < 0.004f);
            }
            else
            {
                t.Check($"real skin, its switch off: the hand goes by the place's guess, its point deep in the big buttock and off the thin back ({Mm(butt.ContactMost)} and {Mm(back.ContactMost)} mm)",
                    butt.ContactMost > 0.03f && back.ContactMost > 0.02f);
            }
        }
    }

    /// <summary> A pet and a hold, every bone of both bodies summed up frame by frame. </summary>
    private static ulong Sum(bool skin, bool keep, bool surface)
    {
        using var scene = Make(new Vector3(0f, 0f, 0.45f), 180f, 1f, skin, keep, surface: surface);
        var sum = 14695981039346656037UL;
        var bones = new[] { "j_kosi", "j_sebo_a", "j_kubi", "j_kao" }
            .Concat(new[] { "r", "l" }.SelectMany(s => new[] { "j_ude_a", "j_ude_b", "j_te" }.Concat(FingerBones).Select(b => $"{b}_{s}"))).ToArray();
        scene.World.AfterStep = null;
        void Add(FakeCharacter body)
        {
            foreach (var bone in bones)
            {
                var x = body.Now(bone);
                foreach (var f in new[] { x.Pos.X, x.Pos.Y, x.Pos.Z, x.Rot.X, x.Rot.Y, x.Rot.Z, x.Rot.W })
                    sum = (sum ^ BitConverter.SingleToUInt32Bits(f)) * 1099511628211UL;
            }
        }

        foreach (var (place, kind) in new[] { ("Left shoulder", ActKind.Tap), ("Right shoulder", ActKind.Hold), ("Head", ActKind.Tap) })
        {
            var hand = scene.A.Hands[place.StartsWith("Left", StringComparison.Ordinal) ? 0 : 1];
            var ask = new ActAsk { Serial = ++serial, Kind = kind, Target = scene.B, Spot = scene.B.Spots.First(s => s.Setup.Name == place), Strength = 0.6f };
            hand.Asked = ask;
            for (var k = 0; k < 200; k++)
            {
                if (kind == ActKind.Hold)
                    ask.Quiet = k < 120 ? 0f : 9f;
                scene.World.Frame();
                Add(scene.One);
                Add(scene.Two);
            }

            hand.Asked = null;
        }

        return sum;
    }

    private static void SameWithout(T t)
    {
        var none = Sum(skin: false, keep: true, surface: false);
        var empty = Sum(skin: false, keep: true, surface: true);
        var off = Sum(skin: true, keep: false, surface: true);
        t.Check($"real skin: a body with no whole skin is touched as before, whether it has a measured surface or none ({none:x16}, {empty:x16})", none == empty);
        t.Check($"real skin: with the switch off, a body's whole skin changes nothing at all ({off:x16})", off == none);
    }

    private static void TooNearShoulder(T t)
    {
        using var scene = Make(new Vector3(0.40f, 0f, 0f), 0f, 1f, skin: true, keep: true);
        var left = scene.A.Hands[1];
        var right = scene.A.Hands[0];
        var spot = scene.B.Spots.First(s => s.Setup.Name == "Right shoulder");
        var near = LinkEngine.TooNear(left, spot.WorldPos);
        var other = LinkEngine.TooNear(right, spot.WorldPos);

        var (leanMost, leanLeast, gained, foldMost, flips, kick, measured) = (0f, float.MaxValue, float.MaxValue, 0f, 0, 0f, 0);
        var ask = new ActAsk { Serial = ++serial, Kind = ActKind.Hold, Target = scene.B, Spot = spot, Strength = 0.6f };
        left.Asked = ask;
        var (has, elbowWas, moveWas) = (false, Vector3.Zero, Vector3.Zero);
        for (var k = 0; k < 200; k++)
        {
            ask.Quiet = 0f;
            scene.World.Frame();
            if (k < 90 || left.Act is not { } act)
                continue;

            measured++;
            var lean = scene.A.Lean.Length() / DeformMath.RadiansPerDegree;
            (leanMost, leanLeast) = (MathF.Max(leanMost, lean), MathF.Min(leanLeast, lean));
            gained = MathF.Min(gained, Vector3.Distance(left.ShoulderWorld, act.Middle) - Vector3.Distance(left.ShoulderPlain, act.Middle));
            var (shoulder, elbow, wrist) = (scene.One.WorldNow("j_ude_a_l"), scene.One.WorldNow("j_ude_b_l"), scene.One.WorldNow("j_te_l"));
            var bend = 180f - MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(shoulder - elbow), Vector3.Normalize(wrist - elbow)), -1f, 1f)) / DeformMath.RadiansPerDegree;
            foldMost = MathF.Max(foldMost, bend);
            var move = has ? elbow - elbowWas : Vector3.Zero;
            if (has && move.Length() > 0.002f && moveWas.Length() > 0.002f && Vector3.Dot(move, moveWas) < 0f)
                flips++;
            if (has && moveWas != Vector3.Zero)
                kick = MathF.Max(kick, (move - moveWas).Length());
            (has, elbowWas, moveWas) = (true, elbow, move);
        }

        left.Asked = null;
        scene.World.Run(120);
        t.Check($"too near: side by side, the other's near shoulder is too near the near hand's own shoulder ({near}), and not the other hand's ({other})", near && !other);
        t.Check($"too near: holding it with that hand, the body leans away and stays leaned ({leanLeast:F1} to {leanMost:F1} degrees, {LinkEngine.LeanAwayMost} at most), the shoulder {Mm(gained)} mm further from it at the least",
            measured > 100 && leanLeast > 5f && leanMost <= LinkEngine.LeanAwayMost + 0.5f && leanMost - leanLeast < 1f && gained > 0.02f);
        t.Check($"too near: the elbow folds no further than an elbow does ({foldMost:F0} degrees), does not go back and forth ({flips} turns back in 110 frames) and moves on smoothly ({Mm(kick)} mm change in a frame at the most)",
            measured > 100 && foldMost <= 145f && flips < 4 && kick < 0.008f);
    }

    private static void PetHandSteady(T t)
    {
        using var scene = Make(new Vector3(0.40f, 0f, 0f), 0f, 1f, skin: true, keep: true);
        var went = Play(scene, 1, "Right upper arm", ActKind.Tap, new Vector2(0f, 0.064f));
        var hold = Play(scene, 1, "Right shoulder", ActKind.Hold, new Vector2(-0.048f, 0f));
        t.Check($"steady: a hand petting the near upper arm of somebody beside it does not flip over ({went.TurnMost:F0} degrees in one frame at the most) nor jerk ({Mm(went.KickMost)} mm change in a frame)",
            went.Began && went.SteadyFrames > 30 && went.TurnMost < 12f && went.KickMost < 0.01f);
        t.Check($"steady: holding the near shoulder, the elbow does not go back and forth ({hold.Flips} turns back) nor jerk ({Mm(hold.KickMost)} mm change in a frame)",
            hold.Began && hold.SteadyFrames > 30 && hold.Flips < 4 && hold.KickMost < 0.01f);
    }
}
