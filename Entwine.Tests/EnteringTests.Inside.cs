using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> A plug that is in a body stays in it: past the opening no part of it shows through the head. </summary>
internal static partial class EnteringTests
{
    private enum InsideSocket { MouthMade, MouthGame, Vagina, Anus }

    private enum InsidePose { Standing, OnBack, FaceDown, HeadTurned, HeadBack, ChinDown }

    /// <summary> One scene of the sweep. </summary>
    private readonly record struct InsideCase(InsideSocket Socket, InsidePose Pose, float Size, float Length, int Bones, float Thick, float Angle, float Gap)
    {
        public override string ToString()
            => $"{SocketName(Socket)}, {PoseName(Pose)}, size {Size:0.0}, {Length * 100f:F0} cm x {Thick * 100f:F0} cm, {Bones} bones, {Angle:+0;-0;0} deg, base {(Gap > 0f ? $"{Gap * 100f:F0} cm away" : Gap < 0f ? $"{-Gap * 100f:F0} cm past" : "touching")}";
    }

    /// <summary> What one scene left: how far outside the body the plug's line and its skin got, in metres (0 or less: inside), settled and at the worst while it came in. </summary>
    private readonly record struct InsideResult(bool Linked, bool In, float Centre, float Skin, float MovingCentre, float MovingSkin, bool BendLimited, float Near, float AtOpening, float Short, float Thin)
    {
        /// <summary> The engine has it in, but the chain as written does not go in through the opening: it passes beside it. </summary>
        public bool Missed => In && Centre == float.MinValue;

        /// <summary> In, through the opening: measured. </summary>
        public bool Went => In && Centre != float.MinValue;
    }

    private static string SocketName(InsideSocket socket) => socket switch
    {
        InsideSocket.MouthMade => "mouth",
        InsideSocket.MouthGame => "mouth (game face)",
        InsideSocket.Vagina => "vagina",
        _ => "anus",
    };

    private static string PoseName(InsidePose pose) => pose switch
    {
        InsidePose.Standing => "standing",
        InsidePose.OnBack => "on the back",
        InsidePose.FaceDown => "face down",
        InsidePose.HeadTurned => "head turned 45",
        InsidePose.HeadBack => "head back 40",
        _ => "chin down 30",
    };

    private static readonly InsideSocket[] InsideSockets = [InsideSocket.MouthMade, InsideSocket.MouthGame, InsideSocket.Vagina, InsideSocket.Anus];
    private static readonly float[] InsideLengths = [0.10f, 0.15f, 0.20f, 0.28f];
    private static readonly int[] InsideBones = [3, 6];
    private static readonly float[] InsideThicks = [0.03f, 0.05f, 0.08f, 0.12f];
    private static readonly float[] InsideAngles = [0f, 30f, -30f, 60f, -60f, 85f, -85f];
    private static readonly float[] InsideGaps = [0.05f, 0f, -0.03f];
    private static readonly float[] InsideSizes = [0.6f, 1f, 1.2f];

    /// <summary> How a head lies only matters to a mouth: the other sockets are tried standing and lying. </summary>
    private static InsidePose[] PosesFor(InsideSocket socket) => socket is InsideSocket.MouthMade or InsideSocket.MouthGame
        ? [InsidePose.Standing, InsidePose.OnBack, InsidePose.FaceDown, InsidePose.HeadTurned, InsidePose.HeadBack, InsidePose.ChinDown]
        : [InsidePose.Standing, InsidePose.OnBack, InsidePose.FaceDown];

    /// <summary> Past the opening the plug's skin is only measured from the second bone that is this far in, in metres along the plug on a body of usual size. </summary>
    private const float InsideSkinFrom = 0.065f;

    /// <summary> In through the opening is through its plane no further than this from its middle, sideways, in metres on a body of usual size. </summary>
    private const float InsideOpeningReach = 0.04f;

    /// <summary> A plug whose first bone is past the opening already has this far, in metres along it on a body of usual size, to come into the body before its line is measured. </summary>
    private const float InsideBegunFrom = 0.04f;

    /// <summary> The plug's line is measured from this far past the opening, in metres along the plug: the opening itself lies on the body's surface. </summary>
    private const float InsideLineFrom = 0.005f;

    private static readonly string[] InsideChain = ["iv_ochinko_a", "iv_ochinko_b", "iv_ochinko_c", "iv_ochinko_d", "iv_ochinko_e", "iv_ochinko_f"];

    /// <summary> Turns bones about a point, in the body's own space: where they are and which way they face. </summary>
    internal static void TurnBones(FakeCharacter body, Func<int, FakeBone, bool> which, Vector3 pivot, Quaternion turn)
    {
        for (var p = 0; p < body.Partials.Length; p++)
        {
            foreach (var bone in body.Partials[p].Bones)
            {
                if (!which(p, bone))
                    continue;

                bone.Pos = pivot + Vector3.Transform(bone.Pos - pivot, turn);
                bone.Rot = Quaternion.Normalize(turn * bone.Rot);
            }
        }
    }

    /// <summary> The body that takes the plug: laid down or with its head turned as asked, of the size asked, a metre in front of the plug's own body. </summary>
    private static FakeCharacter InsideReceiver(InsideSocket socket, InsidePose pose, float size)
    {
        var body = socket switch
        {
            InsideSocket.MouthGame => GameFaceBody(Vector3.Zero, 180f),
            InsideSocket.MouthMade => FaceBody(Vector3.Zero, 180f),
            _ => Body(Vector3.Zero, 180f),
        };

        const float rad = MathF.PI / 180f;
        var hips = body.Rest("j_kosi").Pos;
        var neck = body.Rest("j_kubi").Pos;
        static bool All(int partial, FakeBone bone) => bone.Name != "n_root";
        static bool Head(int partial, FakeBone bone) => partial > 0 || bone.Name == "j_kao";
        switch (pose)
        {
            case InsidePose.OnBack: TurnBones(body, All, hips, Quaternion.CreateFromAxisAngle(Vector3.UnitX, -90f * rad)); break;
            case InsidePose.FaceDown: TurnBones(body, All, hips, Quaternion.CreateFromAxisAngle(Vector3.UnitX, 90f * rad)); break;
            case InsidePose.HeadTurned: TurnBones(body, Head, neck, Quaternion.CreateFromAxisAngle(Vector3.UnitY, 45f * rad)); break;
            case InsidePose.HeadBack: TurnBones(body, Head, neck, Quaternion.CreateFromAxisAngle(Vector3.UnitX, -40f * rad)); break;
            case InsidePose.ChinDown: TurnBones(body, Head, neck, Quaternion.CreateFromAxisAngle(Vector3.UnitX, 30f * rad)); break;
        }

        body.Place(new Vector3(0f, 0f, 1f), 180f, size);
        body.ResetPose();
        return body;
    }

    /// <summary> The plug's chain as its animation has it: its first bone at a point, the rest in a line from there, every bone facing along it and as thick as asked. </summary>
    private static void PoseInsidePlug(FakeCharacter plugBody, Vector3 first, Vector3 way, float spacing, float girth)
    {
        var turn = DeformMath.FromTo(Vector3.UnitZ, way);
        for (var i = 0; i < InsideChain.Length; i++)
        {
            var bone = plugBody.Rest(InsideChain[i]);
            bone.Pos = first + way * (spacing * i);
            bone.Rot = turn;
            bone.Scale = new Vector3(girth, girth, 1f);
        }
    }

    /// <summary> How thick an unmeasured plug of this length is taken to be at usual size, as a radius in metres (see Stroke.cs). </summary>
    private static float UsualRadius(float length) => MathF.Max(LinkEngine.ShaftRadiusUsual, LinkEngine.ShaftRadiusShare * length);

    /// <summary> A body as a few round shapes about its bones as they are posed now, in the world. </summary>
    private readonly struct InsideVolume
    {
        private readonly Vector3 hips, chest, neck, head, ball, mouth;
        private readonly float size;

        /// <summary> How thick each shape is on a body of usual size, as a radius in metres. </summary>
        public const float Trunk = 0.11f, Neck = 0.045f, HeadBall = 0.095f, Jaw = 0.035f;

        public InsideVolume(FakeCharacter body, float size)
        {
            this.size = size;
            hips = body.WorldNow("j_kosi", 0);
            chest = body.WorldNow("j_sebo_c", 0);
            neck = body.WorldNow("j_kubi", 0);
            head = body.WorldNow("j_kao", 0);

            mouth = body.World(body.Rest("j_f_bero_03").Pos);
            var up = head - neck;
            up = up.LengthSquared() > 1e-10f ? Vector3.Normalize(up) : Vector3.UnitY;
            var front = mouth - head;
            front -= up * Vector3.Dot(front, up);
            front = front.LengthSquared() > 1e-10f ? Vector3.Normalize(front) : Vector3.Zero;
            ball = head + (up * 0.075f + front * 0.015f) * size;
        }

        /// <summary> How far a point is outside the body, in metres; less than 0 inside it. </summary>
        public float Outside(Vector3 p)
        {
            var trunk = SceneKit.FromBar(p, hips, chest) - Trunk * size;
            var lower = SceneKit.FromBar(p, chest, neck) - Neck * size;
            var upper = SceneKit.FromBar(p, neck, head) - Neck * size;
            var skull = Vector3.Distance(p, ball) - HeadBall * size;
            var jaw = SceneKit.FromBar(p, head, mouth) - Jaw * size;
            return MathF.Min(MathF.Min(MathF.Min(trunk, lower), MathF.Min(upper, skull)), jaw);
        }
    }

    /// <summary> One scene set up and ready to play: the two bodies, the plug and the socket, and where the plug is to end up. </summary>
    private sealed class InsideScene : IDisposable
    {
        public readonly FakeCharacter PlugBody, Body;
        public readonly World World;
        public readonly PlugState Plug;
        public readonly SocketState Socket;
        public readonly InsideCase Case;
        public readonly string[] Names;
        public readonly float Spacing, Girth, Usual;

        /// <summary> Where the opening was before anything came near, the way the plug comes at it, and the way into the body. </summary>
        public readonly Vector3 Opening, Way, Into;

        public InsideScene(in InsideCase c, float maxBend = 0f)
        {
            Case = c;
            PlugBody = EnteringTests.PlugBody(Vector3.Zero, 0f);
            Body = InsideReceiver(c.Socket, c.Pose, c.Size);
            World = new World { Reactions = true };
            var a = World.Add(PlugBody, "Aria");
            var b = World.Add(Body, "Brio");
            var template = c.Socket switch { InsideSocket.Vagina => PartTemplates.Vagina, InsideSocket.Anus => PartTemplates.Anus, _ => PartTemplates.Mouth };
            if (template == PartTemplates.Mouth)
                PartTemplates.Set(b.Setup, PartTemplates.Mouth, true);
            b.Setup.Sockets = b.Setup.Sockets!.Where(x => x.Template == template).ToList();

            Names = InsideChain.Take(c.Bones).ToArray();
            a.Setup.Plugs![0].Bones = string.Join(", ", Names);
            if (maxBend > 0f)
                a.Setup.Plugs[0].MaxBend = maxBend;

            Spacing = c.Length / c.Bones;
            Usual = UsualRadius(c.Length);
            Girth = 0.5f * c.Thick / Usual;

            PoseInsidePlug(PlugBody, new Vector3(0f, 0.85f, -2f), -Vector3.UnitZ, Spacing, Girth);
            World.Frame(InsideDt);
            Plug = a.Plugs[0];
            Socket = b.Sockets[0];
            Opening = Socket.WorldPos;
            var into = Into = Socket.HasIntoBody ? Socket.WorldIntoBody : Vector3.UnitZ;

            var side = Vector3.UnitX - into * Vector3.Dot(Vector3.UnitX, into);
            side = side.LengthSquared() > 1e-8f ? Vector3.Normalize(side) : Vector3.UnitY;
            Way = Vector3.Normalize(Vector3.Transform(into, Quaternion.CreateFromAxisAngle(side, c.Angle * MathF.PI / 180f)));
        }

        /// <summary> Puts the animated chain with its first bone so far before the opening along its own line. </summary>
        public void Put(float gap) => PoseInsidePlug(PlugBody, Opening - Way * gap, Way, Spacing, Girth);

        public bool In => ReferenceEquals(Plug.Target, Socket) && Plug.Solved && Plug.Weight > 0.5f && Plug.Depth > 0.01f;

        /// <summary> How far outside the body the plug is now, past the opening: its line, and its skin from further in (see <see cref="InsideSkinFrom"/>). </summary>
        public (float Centre, float Skin, float AtOpening, float Crossed) Measure()
        {
            const int per = 8;
            var n = Names.Length;
            Span<Vector3> at = stackalloc Vector3[n + 1];
            Span<float> across = stackalloc float[n + 1];
            for (var i = 0; i < n; i++)
            {
                var now = PlugBody.Now(Names[i], 0);
                at[i] = PlugBody.World(now.Pos);
                across[i] = 0.5f * (MathF.Abs(now.Scale.X) + MathF.Abs(now.Scale.Y));
            }

            var last = PlugBody.Now(Names[n - 1], 0);
            var rest = PlugBody.Rest(Names[n - 1]);
            at[n] = PlugBody.World(last.Pos + Vector3.Transform(Way * Spacing, Quaternion.Normalize(last.Rot * Quaternion.Conjugate(rest.Rot))));
            across[n] = across[n - 1];

            var open = Socket.WorldPos;
            var into = Socket.HasIntoBody ? Socket.WorldIntoBody : Way;
            var size = Case.Size;
            var crossed = -1f;
            var through = at[0];
            var begun = Vector3.Dot(at[0] - open, into) >= 0f;
            if (begun)
                crossed = 0f;
            var before = Vector3.Dot(at[0] - open, into);
            var from = at[0];
            for (var s = 1; s <= n * per && crossed < 0f; s++)
            {
                var (i, f) = ((s - 1) / per, ((s - 1) % per + 1) / (float)per);
                var point = Vector3.Lerp(at[i], at[i + 1], f);
                var past = Vector3.Dot(point - open, into);
                if (past >= 0f)
                {
                    var part = past - before > 1e-9f ? -before / (past - before) : 1f;
                    crossed = (s - 1 + part) / per * Spacing;
                    through = Vector3.Lerp(from, point, part);
                }

                (before, from) = (past, point);
            }

            var beside = through - open;
            beside -= into * Vector3.Dot(beside, into);
            if (crossed < 0f || beside.Length() > InsideOpeningReach * size)
                return (float.MinValue, float.MinValue, 1f, -1f);

            var lineFrom = crossed + (begun ? InsideBegunFrom * size : InsideLineFrom);
            var skinFrom = crossed + InsideSkinFrom * size;
            var volume = new InsideVolume(Body, size);
            var (centre, skin) = (float.MinValue, float.MinValue);
            for (var s = 0; s <= n * per; s++)
            {
                var (i, f) = s == n * per ? (n - 1, 1f) : (s / per, s % per / (float)per);
                var along = s * Spacing / per;
                if (along < lineFrom)
                    continue;

                var outside = volume.Outside(Vector3.Lerp(at[i], at[i + 1], f));
                centre = MathF.Max(centre, outside);
                if ((i > 0 ? (i - 1) * Spacing : Vector3.Dot(at[0] - open, into)) >= (i > 0 ? skinFrom : InsideSkinFrom * size))
                    skin = MathF.Max(skin, outside + Usual * (across[i] + (across[i + 1] - across[i]) * f));
            }

            var share = Math.Clamp(crossed / Spacing, 0f, n);
            var bone = Math.Min((int)share, n - 1);
            var here = across[bone] + (across[bone + 1] - across[bone]) * (share - bone);
            return (centre, skin, here / Girth, crossed);
        }

        public void Dispose()
        {
            PlugBody.Dispose();
            Body.Dispose();
        }
    }

    private const float InsideDt = 1f / 30f;

    /// <summary> Plays one scene: the plug takes the socket from 10 cm further out, comes in to where it is to be within 0.4 s and settles there. </summary>
    private static InsideResult PlayInside(in InsideCase c, float maxBend = 0f, bool appear = false)
    {
        using var scene = new InsideScene(c, maxBend);
        var world = scene.World;
        var (centre, skin, moving, movingSkin, atOpening) = (float.MinValue, float.MinValue, float.MinValue, float.MinValue, 1f);

        void Sample(bool settled)
        {
            if (!scene.In)
                return;

            var now = scene.Measure();
            if (now.Crossed < 0f && !settled)
                return;

            (moving, movingSkin) = (MathF.Max(moving, now.Centre), MathF.Max(movingSkin, now.Skin));
            if (settled)
                (centre, skin, atOpening) = (now.Centre, now.Skin, now.AtOpening);
        }

        if (appear)
        {
            scene.Put(c.Gap);
            for (var k = 0; k < 45; k++)
            {
                world.Frame(InsideDt);
                Sample(k == 44);
            }
        }
        else
        {
            scene.Put(c.Gap + 0.10f);
            world.Run(20, InsideDt);
            for (var k = 1; k <= 12; k++)
            {
                scene.Put(c.Gap + 0.10f * (1f - DeformMath.SmoothStep(0f, 1f, k / 12f)));
                world.Frame(InsideDt);
                Sample(false);
            }

            for (var k = 0; k < 30; k++)
            {
                world.Frame(InsideDt);
                Sample(k == 29);
            }
        }

        var plug = scene.Plug;
        var linked = ReferenceEquals(plug.Target, scene.Socket) && plug.Weight > 0.5f;
        return new InsideResult(linked, scene.In, centre, skin, moving, movingSkin, plug.BendLimited, plug.Solver.Near, atOpening, plug.Short, plug.Thin);
    }

    /// <summary> One scene of the sweep spelled out: the tube, the chain as written, and how far outside the body each part of it is. </summary>
    private static void ShowInside(in InsideCase c, bool appear)
    {
        using var scene = new InsideScene(c);
        var world = scene.World;
        if (appear)
        {
            scene.Put(c.Gap);
            world.Run(45, InsideDt);
        }
        else
        {
            scene.Put(c.Gap + 0.10f);
            world.Run(20, InsideDt);
            for (var k = 1; k <= 12; k++)
            {
                scene.Put(c.Gap + 0.10f * (1f - DeformMath.SmoothStep(0f, 1f, k / 12f)));
                world.Frame(InsideDt);
            }

            world.Run(30, InsideDt);
        }

        var (plug, socket, solver) = (scene.Plug, scene.Socket, scene.Plug.Solver);
        Console.WriteLine(c);
        Console.WriteLine($"linked {ReferenceEquals(plug.Target, socket)}, weight {plug.Weight:F2}, depth {plug.Depth * 100f:F1} cm, in all the way {solver.Near:F2}, bend limited {plug.BendLimited}, room {plug.Room * 100f:F1} cm, placed {plug.Short:F2} as long, {plug.Thin:F2} as thick, outside the opening {solver.PathLength * 100f:F1} cm");
        Console.WriteLine($"opening {V(socket.WorldPos)} (at first {V(scene.Opening)}), into the body {V(socket.WorldIntoBody)}, the plug comes {V(scene.Way)}");
        foreach (var name in new[] { "j_kosi", "j_sebo_c", "j_kubi", "j_kao" })
            Console.WriteLine($"  {name}: {V(scene.Body.WorldNow(name, 0))} (its animation: {V(scene.Body.World(scene.Body.Rest(name).Pos))})");
        for (var i = 0; i < socket.ChannelCount; i++)
            Console.WriteLine($"  tube {i}: {V(socket.ChannelWorld[i])} wide {socket.ChannelWidth[i] * 100f:F1} cm");

        var volume = new InsideVolume(scene.Body, c.Size);
        var m = scene.Measure();
        var crossing = m.Crossed;
        for (var i = 0; i < scene.Names.Length; i++)
        {
            var now = scene.PlugBody.Now(scene.Names[i], 0);
            var at = scene.PlugBody.World(now.Pos);
            Console.WriteLine($"  bone {i}: {V(at)} scale {now.Scale.X:F2} {now.Scale.Y:F2} {now.Scale.Z:F2} (left {solver.Thinned[i]:F2} as thick), {(i * scene.Spacing - crossing) * 100f,5:F1} cm in, {volume.Outside(at) * 100f,5:F1} cm outside");
        }

        Console.WriteLine($"line {m.Centre * 100f:F1} cm outside, skin {m.Skin * 100f:F1}, at the opening {m.AtOpening:F2} as thick");
        static string V(Vector3 v) => $"({v.X * 100f:F1}, {v.Y * 100f:F1}, {v.Z * 100f:F1})";
    }

    /// <summary> Every scene of the sweep, or every <paramref name="every"/>th of them, in a fixed order. </summary>
    private static IEnumerable<InsideCase> InsideCases(int every = 1, int from = 0)
    {
        var index = 0;
        foreach (var socket in InsideSockets)
        foreach (var pose in PosesFor(socket))
        foreach (var size in InsideSizes)
        foreach (var length in InsideLengths)
        foreach (var bones in InsideBones)
        foreach (var thick in InsideThicks)
        foreach (var angle in InsideAngles)
        foreach (var gap in InsideGaps)
        {
            if (index++ % every == from % every)
                yield return new InsideCase(socket, pose, size, length, bones, thick, angle, gap);
        }
    }

    /// <summary> Of the sweep the checks play every so many scenes, to be done in a few seconds. </summary>
    private const int InsideEvery = 12;

    public static void RunInside(T t)
    {
        InsideSample(t);
        InsideThrusts(t);
        InsideOldPath(t);
        InsideSooner(t);
        InsideNeck(t);
        InsideLiveSkin(t);
        UnderSkin(t);
    }

    /// <summary> A tube of skin round a body's penis chain at rest, as a model would have it: so wide to the sides, and so far above and below the chain's line. </summary>
    private static ShaftSample? ShaftTube(FakeCharacter body, float half, float above, float below)
    {
        // The rest pose has each bone's turn, as a model's has: without it the skin would lie back from every joint.
        var bind = new BindPose();
        foreach (var bone in body.Partials[0].Bones)
            bind.Add(bone.Name, bone.Parent, bone.Pos, bone.Rot, Vector3.One);
        var joints = SurfaceRules.ShaftChain.Select(name => bind.TryGet(name, out var at) ? at : Vector3.Zero).ToArray();
        const int round = 16, rings = 4;
        var (skin, triangles) = (new List<SurfaceCloud.EdgeVertex>(), new List<int>());
        for (var i = 0; i < joints.Length; i++)
        {
            var onward = i + 1 < joints.Length ? joints[i + 1] - joints[i] : joints[i] - joints[i - 1];
            var side = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, onward));
            for (var r = 0; r < rings; r++)
            {
                for (var k = 0; k < round; k++)
                {
                    var (sin, cos) = MathF.SinCos(k * 2f * MathF.PI / round);
                    skin.Add(new SurfaceCloud.EdgeVertex(joints[i] + onward * (r / (float)rings) + side * (half * cos) + Vector3.UnitY * ((sin >= 0f ? above : below) * sin), [SurfaceRules.ShaftChain[i]], [1f]));
                    var ring = i * rings + r;
                    if (ring == 0)
                        continue;

                    var (a, b, c, d) = ((ring - 1) * round + k, (ring - 1) * round + (k + 1) % round, ring * round + k, ring * round + (k + 1) % round);
                    triangles.AddRange([a, b, c, b, d, c]);
                }
            }
        }

        return ShaftSample.From(skin, triangles, bind);
    }

    /// <summary> A plug stood 10 cm into a made-up mouth for a while: what the mouth goes by. With <paramref name="taller"/> its skin was kept, and is so much taller than wide. </summary>
    private static (float Skin, float By, float Wide, float Tall, Vector2 Off, float Jaw, bool Placed, bool In) PlayLiveSkin(float taller, bool live = true)
    {
        using var scene = new InsideScene(new InsideCase(InsideSocket.MouthMade, InsidePose.Standing, 1f, 0.20f, 6, 0.04f, 0f, 0f));
        scene.World.Engine.SkinLive = live;
        if (taller > 0f)
        {
            var half = scene.Usual;
            scene.Plug.Owner.Surface = new BodySurface { ShaftSample = ShaftTube(scene.PlugBody, half, half * (2f * taller - 1f), half) };
        }

        scene.Put(0.30f);
        scene.World.Run(20, InsideDt);
        for (var k = 1; k <= 30; k++)
        {
            scene.Put(0.30f - 0.20f * DeformMath.SmoothStep(0f, 1f, k / 30f));
            scene.World.Frame(InsideDt);
        }

        scene.World.Run(45, InsideDt);
        var e = scene.Socket.Enter;
        return (e.MouthSkin, e.MouthSkinBy, e.MouthSkinWide, e.MouthSkinTall, e.MouthSkinOff, e.MouthJawEased, scene.Plug.SkinPlaced, scene.In);
    }

    /// <summary> A plug whose skin was kept is fitted by the mouth as that skin lies this frame; one without, or with that switched off, as before. </summary>
    private static void InsideLiveSkin(T t)
    {
        var (none, round, tall, off) = (PlayLiveSkin(0f), PlayLiveSkin(1f), PlayLiveSkin(1.3f), PlayLiveSkin(1.3f, live: false));
        const float deg = MathF.PI / 180f;
        t.Check($"inside, a plug in a mouth with none of its skin kept: the mouth goes by what was measured of it at rest (trust in its skin {none.Skin:F2}), and so it does with the skin kept but not followed ({off.Skin:F2}; the jaw {off.Jaw / deg:F1} deg against {none.Jaw / deg:F1})",
            none.In && off.In && none.Skin == 0f && none.By == 0f && !none.Placed && off.Skin == 0f && off.By == 0f && MathF.Abs(off.Jaw - none.Jaw) < 0.01f * deg);
        t.Check($"inside, with its skin kept, a round tube as thick as it was taken to be: the mouth follows the skin (trust {round.Skin:F2}; this far in it counts for {round.By:F2}) and finds it as wide and as tall as taken (x{round.Wide:F2} wide, x{round.Tall:F2} tall, its middle {round.Off.X:+0.00;-0.00}/{round.Off.Y:+0.00;-0.00} off the line)",
            round.In && round.Placed && round.Skin > 0.99f && round.By > 0.5f && MathF.Abs(round.Wide - 1f) < 0.08f && MathF.Abs(round.Tall - 1f) < 0.05f && round.Off.Length() < 0.05f);
        t.Check($"inside, with skin that stands 1.6 times as far above the line as beside it: the mouth finds it x{tall.Tall:F2} as tall as wide with its middle {tall.Off.Y:+0.00;-0.00} of its half width above the line, and opens the jaw further for it ({tall.Jaw / deg:F1} deg against {round.Jaw / deg:F1})",
            tall.In && tall.Skin > 0.99f && MathF.Abs(tall.Tall - 1.3f) < 0.06f && MathF.Abs(tall.Off.Y - 0.3f) < 0.06f && MathF.Abs(tall.Off.X) < 0.05f && tall.Jaw > round.Jaw + 0.5f * deg);
    }

    /// <summary> How thick each bone of the scene's plug is shown now, of its own thickness. </summary>
    private static float[] InsideThick(InsideScene scene)
        => scene.Names.Select(name => { var scale = scene.PlugBody.Now(name, 0).Scale; return 0.5f * (MathF.Abs(scale.X) + MathF.Abs(scale.Y)) / scene.Girth; }).ToArray();

    /// <summary> In a mouth a bone well past the lips is made thin over a moment, sooner than the distance rule has it; at the lips nothing changes for it. </summary>
    private static void InsideSooner(T t)
    {
        using var scene = new InsideScene(new InsideCase(InsideSocket.MouthMade, InsidePose.Standing, 1f, 0.40f, 6, 0.08f, 0f, 0f));
        var (sooner, thicker, lips, depths) = (0f, 0f, 0f, 0);
        scene.Put(0.30f);
        scene.World.Run(30, InsideDt);
        for (var gap = 0.30f; gap >= 0.02f; gap -= 0.004f)
        {
            scene.Put(gap);
            scene.World.Run(12, InsideDt);
            if (!scene.In)
                continue;

            var (settled, settledLips) = (InsideThick(scene), scene.Measure().AtOpening);
            scene.Plug.Solver.EaseThin(false, 0f);
            scene.World.Frame(1e-4f);
            var (slow, slowLips) = (InsideThick(scene), scene.Measure().AtOpening);
            for (var i = 0; i < slow.Length; i++)
                (sooner, thicker) = (MathF.Max(sooner, slow[i] - settled[i]), MathF.Max(thicker, settled[i] - slow[i]));
            lips = MathF.Max(lips, MathF.Abs(settledLips - slowLips));
            depths++;
        }

        t.Check($"inside, a plug pushed into a mouth step by step ({depths} depths): a bone well past the lips is made thin sooner than by how far in it is alone, by up to {sooner:F2} of its thickness; none is thicker for it (at most {thicker:F3}), and where it passes the lips it is as thick either way (at most {lips:F3} apart)",
            depths > 20 && sooner > 0.02f && thicker < 0.005f && lips < 0.005f);
    }

    /// <summary> A ring of skin so far round the line of a body's neck, as a model would have it on the neck bone. </summary>
    private static NeckSample? NeckRing(FakeCharacter body, float radius)
    {
        var bind = BustKit.Bind(body);
        if (!bind.TryGet(NeckSample.Bone, out var neck) || !bind.TryGet("j_kao", out var head))
            return null;

        var along = Vector3.Normalize(head - neck);
        var side = Vector3.Normalize(Vector3.Cross(along, MathF.Abs(along.Z) < 0.9f ? Vector3.UnitZ : Vector3.UnitX));
        var front = Vector3.Cross(side, along);
        var skin = new List<SurfaceCloud.EdgeVertex>();
        for (var ring = -6; ring <= 8; ring++)
        {
            for (var k = 0; k < 32; k++)
            {
                var angle = k * MathF.PI / 16f;
                skin.Add(new SurfaceCloud.EdgeVertex(neck + along * (0.01f * ring) + (side * MathF.Cos(angle) + front * MathF.Sin(angle)) * radius, [NeckSample.Bone], [1f]));
            }
        }

        return NeckSample.From(skin, bind);
    }

    /// <summary> How far the neck scene's plug is pushed on from 30 cm before the lips. 24 cm until 1.7: the body leant back from it then,
    /// and without that the tube alone has the bones in the neck as thin as the skin would. </summary>
    private const float NeckIn = 0.21f;

    /// <summary> A long thick plug stood deep in a made-up mouth for a second, with a ring of skin so far round the neck kept for the body (0: none). </summary>
    private static (float[] Thick, float AtLips, float Crossed, float Near, bool In) PlayNeck(float ring)
    {
        using var scene = new InsideScene(new InsideCase(InsideSocket.MouthMade, InsidePose.Standing, 1f, 0.40f, 6, 0.08f, 0f, 0f));
        if (ring > 0f)
            scene.Socket.Owner.Surface = new BodySurface { NeckSample = NeckRing(scene.Body, ring) };

        scene.Put(0.30f);
        scene.World.Run(20, InsideDt);
        for (var k = 1; k <= 30; k++)
        {
            scene.Put(0.30f - NeckIn * DeformMath.SmoothStep(0f, 1f, k / 30f));
            scene.World.Frame(InsideDt);
        }

        scene.World.Run(30, InsideDt);
        var m = scene.Measure();
        var metres = scene.Plug.Owner.Editor is { } editor ? editor.WorldPerModel : 1f;
        var near = scene.Plug.Solver.SkinNear.Take(scene.Names.Length).Where(v => v > 0f).DefaultIfEmpty(0f).Min() * metres;
        return (InsideThick(scene), m.AtOpening, m.Crossed, near, scene.In);
    }

    /// <summary> The neck's own skin, where it was kept, is how much room a plug has in it: nearer skin makes the bones in the neck thinner, and none of that reaches the lips. </summary>
    private static void InsideNeck(T t)
    {
        var (none, wide, narrow) = (PlayNeck(0f), PlayNeck(0.20f), PlayNeck(0.03f));
        var n = none.Thick.Length;
        var same = Enumerable.Range(0, n).Max(i => MathF.Abs(wide.Thick[i] - none.Thick[i]));
        var thinner = Enumerable.Range(0, n).Max(i => wide.Thick[i] - narrow.Thick[i]);
        var thicker = Enumerable.Range(0, n).Max(i => narrow.Thick[i] - wide.Thick[i]);
        var atLips = (int)(none.Crossed / (0.40f / 6));
        var first = Enumerable.Range(0, n).Where(i => wide.Thick[i] - narrow.Thick[i] > 0.01f).DefaultIfEmpty(-1).First();
        t.Check($"inside, a plug deep in a mouth whose neck skin was kept: with that skin 20 cm from the neck's line it is shown as with none kept (at most {same:F3} apart); with it 3 cm from the line (found {narrow.Near * 100f:F1} cm from the plug's line at the nearest) the bones in the neck are thinner, by up to {thinner:F2}, and none is thicker",
            none.In && wide.In && narrow.In && same < 0.005f && thinner > 0.05f && thicker < 0.005f && narrow.Near is > 0.005f and < 0.035f && none.Near == 0f);
        t.Check($"inside: that reaches no bone at the lips: the first it makes thinner is bone {first + 1}, the lips are on bone {atLips + 1}, and there it is as thick as before ({narrow.AtLips:F3} against {wide.AtLips:F3})",
            first >= atLips + 2 && MathF.Abs(narrow.AtLips - wide.AtLips) < 0.005f);
    }

    /// <summary> A sample of the sweep: nothing more than 5 mm outside the body past the opening, and as thick as it is where it passes the opening. </summary>
    private static void InsideSample(T t)
    {
        var clock = Stopwatch.StartNew();
        var all = InsideCases().Count();
        var row = new InsideRow();
        var (thinnest, thickest, moving, lipsThinnest) = (1f, 1f, float.MinValue, 1f);
        var (thinCase, movingCase, lipsCase) = (default(InsideCase), default(InsideCase), default(InsideCase));
        foreach (var c in InsideCases(InsideEvery))
        {
            var r = PlayInside(c);
            row.Add(c, r);
            if (!r.Went)
                continue;

            if (c.Socket is InsideSocket.MouthMade or InsideSocket.MouthGame && r.AtOpening < 1f)
            {
                if (r.AtOpening < lipsThinnest)
                    (lipsThinnest, lipsCase) = (r.AtOpening, c);
            }
            else
            {
                if (MathF.Abs(r.AtOpening - 1f) > MathF.Max(MathF.Abs(thinnest - 1f), MathF.Abs(thickest - 1f)))
                    thinCase = c;
                (thinnest, thickest) = (MathF.Min(thinnest, r.AtOpening), MathF.Max(thickest, r.AtOpening));
            }
            if (r.MovingCentre > moving)
                (moving, movingCase) = (r.MovingCentre, c);
        }

        var sample = $"inside: {row.Cases} of {all} scenes (every {InsideEvery}th; the word \"inside\" plays them all), {clock.Elapsed.TotalSeconds:F0} s; {row.In} go in through the opening, {row.Missed} pass beside it, held off by their bend limit, and are not measured";
        t.Check($"{sample}: once settled no plug's middle is more than 5 mm outside the body past the opening (worst {row.Line * 100f:F1} cm: {row.LineCase})", row.In > row.Cases / 2 && row.LineOut == 0);
        t.Check($"inside: nor its skin, as thick as it was left (worst {row.Skin * 100f:F1} cm: {row.SkinCase})", row.SkinOut == 0);
        t.Check($"inside: where it passes the opening it is as thick as it is ({thinnest:F3} to {thickest:F3} of that{(thinnest == 1f && thickest == 1f ? string.Empty : $"; furthest off: {thinCase}")})", thinnest > 0.99f && thickest < 1.01f);
        t.Check($"inside: but for a mouth that does not open so wide: there it is shown thinner where it passes the lips, {LinkEngine.MouthFitLeast:F1} of its thickness at the least (thinnest {lipsThinnest:F3}: {lipsCase})",
            lipsThinnest > LinkEngine.MouthFitLeast - 0.01f);
        t.Check($"inside: and on the way in its middle is never more than 1.5 cm outside (worst {moving * 100f:F1} cm: {movingCase})", moving < 0.015f);
    }

    /// <summary> What a long, thick plug did while it was thrust in and out, so many frames a second. </summary>
    private readonly record struct InsideThrust(float Speed, float Kick, string Where, float ShortRate, float ThinRate, float ShortLeast, float ThinLeast, float Outside, int In, int Frames);

    /// <summary> How far the base swings in a thrust (from 12 cm before the opening to touching it) and how often a second. </summary>
    private const float ThrustSwing = 0.06f, ThrustHertz = 1.5f;

    private static InsideThrust PlayThrust(in InsideCase c, float fps)
    {
        using var scene = new InsideScene(c);
        var world = scene.World;
        var dt = 1f / fps;
        var far = 2f * ThrustSwing;
        scene.Put(far + 0.10f);
        world.Run((int)MathF.Round(0.7f * fps), dt);
        var glide = (int)MathF.Round(0.5f * fps);
        for (var k = 1; k <= glide; k++)
        {
            scene.Put(far + 0.10f * (1f - DeformMath.SmoothStep(0f, 1f, k / (float)glide)));
            world.Frame(dt);
        }

        world.Run((int)MathF.Round(fps), dt);
        var n = scene.Names.Length;
        Span<Vector3> last = stackalloc Vector3[n];
        Span<Vector3> lastStep = stackalloc Vector3[n];
        for (var i = 0; i < n; i++)
            last[i] = scene.PlugBody.World(scene.PlugBody.Now(scene.Names[i], 0).Pos);

        var plug = scene.Plug;
        var (speed, kick, where, shortRate, thinRate, shortLeast, thinLeast, outside, inFrames) = (0f, 0f, string.Empty, 0f, 0f, 1f, 1f, float.MinValue, 0);
        var lastShort = plug.Short;
        Span<float> lastThick = stackalloc float[n];
        for (var i = 0; i < n; i++)
            lastThick[i] = Across(scene.PlugBody.Now(scene.Names[i], 0).Scale) / scene.Girth;

        static float Across(Vector3 scale) => 0.5f * (MathF.Abs(scale.X) + MathF.Abs(scale.Y));
        var frames = (int)MathF.Round(3f / ThrustHertz * fps);
        for (var k = 1; k <= frames; k++)
        {
            scene.Put(far - ThrustSwing * (1f - MathF.Cos(2f * MathF.PI * ThrustHertz * k * dt)));
            world.Frame(dt);
            for (var i = 0; i < n; i++)
            {
                var now = scene.PlugBody.World(scene.PlugBody.Now(scene.Names[i], 0).Pos);
                var step = now - last[i];
                speed = MathF.Max(speed, step.Length() / dt);
                if (k > 1 && (step - lastStep[i]).Length() / (dt * dt) > kick)
                    (kick, where) = ((step - lastStep[i]).Length() / (dt * dt), $"{scene.Names[i]} at {k}");
                (last[i], lastStep[i]) = (now, step);
            }

            for (var i = 0; i < n; i++)
            {
                var thick = Across(scene.PlugBody.Now(scene.Names[i], 0).Scale) / scene.Girth;
                thinRate = MathF.Max(thinRate, MathF.Abs(thick - lastThick[i]) / dt);
                thinLeast = MathF.Min(thinLeast, thick);
                lastThick[i] = thick;
            }

            shortRate = MathF.Max(shortRate, MathF.Abs(plug.Short - lastShort) / dt);
            lastShort = plug.Short;
            shortLeast = MathF.Min(shortLeast, plug.Short);
            if (!scene.In)
                continue;

            inFrames++;
            var m = scene.Measure();
            if (m.Crossed >= 0f)
                outside = MathF.Max(outside, MathF.Max(m.Centre, m.Skin));
        }

        return new InsideThrust(speed, kick, where, shortRate, thinRate, shortLeast, thinLeast, outside, inFrames, frames);
    }

    /// <summary> A plug too long and too thick for the body, thrust in and out: it is placed closer together and made thinner as it goes in, and nothing of that comes in a jump. </summary>
    private static void InsideThrusts(T t)
    {
        var drive = ThrustSwing * 2f * MathF.PI * ThrustHertz;
        var driveKick = drive * 2f * MathF.PI * ThrustHertz;
        foreach (var (name, c, steady) in new[]
                 {
                     ("a mouth", new InsideCase(InsideSocket.MouthMade, InsidePose.Standing, 1f, 0.40f, 6, 0.08f, 0f, 0f), false),
                     ("a mouth with the game's face", new InsideCase(InsideSocket.MouthGame, InsidePose.Standing, 1f, 0.40f, 6, 0.08f, 0f, 0f), false),
                     ("a vagina", new InsideCase(InsideSocket.Vagina, InsidePose.Standing, 1f, 0.40f, 6, 0.16f, 0f, 0f), true),
                     ("an anus", new InsideCase(InsideSocket.Anus, InsidePose.Standing, 1f, 0.40f, 6, 0.16f, 0f, 0f), true),
                 })
        {
            var runs = new[] { 30f, 60f, 144f }.Select(fps => (Fps: fps, Run: PlayThrust(c, fps))).ToArray();
            var story = string.Join("; ", runs.Select(r => $"{r.Fps:F0} fps: bones up to {r.Run.Speed:F2} m/s and {r.Run.Kick:F1} m/s2, down to {r.Run.ShortLeast:F2} as long at up to {r.Run.ShortRate:F2} a second, down to {r.Run.ThinLeast:F2} as thick at up to {r.Run.ThinRate:F2} a second, at most {r.Run.Outside * 100f:F1} cm outside"));
            var (mid, fast) = (runs[1].Run, runs[2].Run);
            t.Check($"inside, a {c.Length * 100f:F0} cm x {c.Thick * 100f:F0} cm plug thrust into {name} at {ThrustHertz} Hz (its base at up to {drive:F2} m/s and {driveKick:F1} m/s2): it stays in, is placed closer together and made thinner, and nothing of it is more than 5 mm outside the body ({story})",
                runs.All(r => r.Run.In == r.Run.Frames && r.Run.ShortLeast < 0.9f && r.Run.ThinLeast < 0.9f && r.Run.Outside <= 0.005f));

            if (steady)
                t.Check($"inside, thrust into {name}: no bone jumps: at 30, 60 and 144 fps none is over a quarter faster than the base, and its speed changes no more than six times as fast",
                    runs.All(r => r.Run.Speed < 1.25f * drive && r.Run.Kick < 6f * driveKick));
            else
                t.Check($"inside, thrust into {name}: no bone is more than two and a half times as fast as the base at 30, 60 or 144 fps",
                    runs.All(r => r.Run.Speed < 2.5f * drive));

            // A mouth takes the plug in to its base since 1.7: the body no longer leans back from it. That deep a bone goes
            // from one thickness to the next within a frame or two, so there it is each frame's step that is held to.
            if (c.Socket is InsideSocket.MouthMade or InsideSocket.MouthGame)
            {
                var (thinStep, shortStep) = (runs.Max(r => r.Run.ThinRate / r.Fps), runs.Max(r => r.Run.ShortRate / r.Fps));
                t.Check($"inside, thrust into {name}: how close together it is placed and how thin it is made change a step at a time: in no frame at 30, 60 or 144 fps is a bone made more than 27 % thinner or thicker (most {thinStep:P0}), or the plug placed more than 10 % closer together or further apart (most {shortStep:P0})",
                    mid.ShortRate > 0f && mid.ThinRate > 0f && thinStep < 0.27f && shortStep < 0.10f);
                continue;
            }

            t.Check($"inside, thrust into {name}: how close together it is placed and how thin it is made change without a jump: at 144 fps no more than a quarter faster a second than at 60",
                mid.ShortRate > 0f && mid.ThinRate > 0f && fast.ShortRate < 1.25f * mid.ShortRate && fast.ThinRate < 1.25f * mid.ThinRate);
        }
    }

    /// <summary> A body with hips and two sockets and nothing above: no middle line to take a tube from. </summary>
    private static FakeCharacter HipsOnlyBody(Vector3 position, float yaw)
    {
        var main = new FakePartial()
            .Add("n_root", -1, 0, 0, 0)
            .Add("n_hara", 0, 0, 0.90f, 0)
            .Add("j_kosi", 1, 0, 0.90f, 0);
        main.Add("iv_omanko", main.IndexOf("j_kosi"), 0, 0.80f, 0.03f);
        main.Add("iv_koumon", main.IndexOf("j_kosi"), 0, 0.82f, -0.05f);
        return new FakeCharacter(position, yaw, 1f, main);
    }

    /// <summary> A plug thrust into a socket that has no tube, for a second: where its tip ended up and how deep it was. </summary>
    private static (Vector3 Tip, float Depth, bool Tube, ulong Sum) PlayOldPath(int kind)
    {
        using var plugBody = PlugBody(Vector3.Zero, 0f);
        using var body = kind == 2 ? HipsOnlyBody(At(0.06f), 180f) : Body(At(0.06f), 180f);
        var (world, a, b) = Scene(plugBody, body, setup =>
        {
            if (kind == 0)
                setup.Sockets![0].Kind = SocketKind.Ring;
            if (kind == 1)
                setup.Sockets![0].WayIn = WayIn.Straight;
        });

        // This is about where the solver puts the plug, measured before a body's hips went along with the strokes: that part is off here, so the socket is where it was then.
        world.SwitchOff(EnginePart.Thrusts);
        var move = new ThrustMove(0.03f, 0.04f, 0.01f, 5f, 5f, 1.5f);
        move.At(plugBody, 0f);
        world.Run(60);
        var plug = a.Plugs[0];
        var tube = false;
        var sum = 14695981039346656037UL;
        for (var k = 1; k <= 60; k++)
        {
            move.At(plugBody, k / 60f);
            world.Frame();
            tube |= plug.Solver.Tubed || plug.Short != 1f || plug.Thin != 1f || plug.ThinnedNow;
            foreach (var name in InsideChain)
            {
                var now = plugBody.Now(name, 0);
                foreach (var value in new[] { now.Pos.X, now.Pos.Y, now.Pos.Z, now.Rot.X, now.Rot.Y, now.Rot.Z, now.Rot.W, now.Scale.X, now.Scale.Y, now.Scale.Z })
                    sum = (sum ^ (uint)BitConverter.SingleToInt32Bits(value)) * 1099511628211UL;
            }
        }

        return (plugBody.World(plugBody.Now("iv_ochinko_f", 0).Pos), ReferenceEquals(plug.Target, b.Sockets[0]) ? plug.Depth : -1f, tube, sum);
    }

    /// <summary> Where the old path left the tip (metres) and how deep the plug (metres) in <see cref="PlayOldPath"/>, measured before there were tubes. </summary>
    private static readonly (string Name, Vector3 Tip, float Depth)[] OldPath =
    [
        ("a ring", new Vector3(1.5280954E-10f, 0.93694776f, 0.15154172f), 0.12557f),
        ("a socket set to go straight in", new Vector3(-7.479111E-09f, 0.87541056f, 0.1992622f), 0.12594788f),
        ("a body without a middle line", new Vector3(1.5280954E-10f, 0.93694776f, 0.15154172f), 0.12557f),
    ];

    /// <summary> Sockets without a tube are solved as they always were. </summary>
    private static void InsideOldPath(T t)
    {
        for (var kind = 0; kind < OldPath.Length; kind++)
        {
            var (name, tip, depth) = OldPath[kind];
            var now = PlayOldPath(kind);
            t.Check($"inside, {name}: no tube, and the plug ends up where it did before there were tubes (its tip {Vector3.Distance(now.Tip, tip) * 1000f:F3} mm from there, {now.Depth * 100f:F2} cm in against {depth * 100f:F2})",
                !now.Tube && Vector3.Distance(now.Tip, tip) < 1e-5f && MathF.Abs(now.Depth - depth) < 1e-5f);
        }
    }

    /// <summary> The worst of a group of scenes, for one line of the table. </summary>
    private sealed class InsideRow
    {
        public int Cases, In, Missed, LineOut, SkinOut;
        public float Line = float.MinValue, Skin = float.MinValue, MovingLine = float.MinValue;
        public InsideCase LineCase, SkinCase;

        public void Add(in InsideCase c, in InsideResult r)
        {
            Cases++;
            if (r.Missed)
                Missed++;
            if (!r.Went)
                return;

            In++;
            if (r.Centre > 0.005f)
                LineOut++;
            if (r.Skin > 0.005f)
                SkinOut++;
            if (r.Centre > Line)
                (Line, LineCase) = (r.Centre, c);
            if (r.Skin > Skin)
                (Skin, SkinCase) = (r.Skin, c);
            MovingLine = MathF.Max(MovingLine, r.MovingCentre);
        }

        private static string Cm(float metres) => metres == float.MinValue ? "   -  " : $"{metres * 100f,6:F1}";

        public string Line1(string name)
            => $"{name,-26} {Cases,6} {In,6} {Missed,6} {LineOut,6} {Cm(Line)} {Cm(MovingLine)} {SkinOut,6} {Cm(Skin)}";

        public const string Header = "                            scenes     in  beside  line>   worst  moving   skin>   worst   (in: through the opening; beside: in, but past the opening beside it; line: the plug's middle; skin: middle plus its thickness; cm outside the body, > counts more than 0.5 cm)";
    }

    /// <summary> "inside checks [all]" runs the checks alone; "inside old" prints what sockets without a tube leave, to compare two builds. </summary>
    public static int InsideWord(string[] args)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        if (args.FirstOrDefault(a => a.StartsWith("show=", StringComparison.Ordinal)) is { } show)
        {
            ShowInside(InsideCases().ElementAt(int.Parse(show[5..], CultureInfo.InvariantCulture)), args.Contains("appear"));
            return 0;
        }

        if (args.Contains("old"))
        {
            for (var kind = 0; kind < OldPath.Length; kind++)
            {
                var now = PlayOldPath(kind);
                Console.WriteLine($"{OldPath[kind].Name}: tip new Vector3({now.Tip.X:R}f, {now.Tip.Y:R}f, {now.Tip.Z:R}f), depth {now.Depth:R}f, tube {now.Tube}, sum {now.Sum:x16}");
            }

            return 0;
        }

        if (args.Contains("thrusts"))
        {
            foreach (var socket in new[] { InsideSocket.MouthMade, InsideSocket.MouthGame, InsideSocket.Vagina, InsideSocket.Anus })
            foreach (var (length, thick) in new[] { (0.15f, 0.03f), (0.20f, 0.05f), (0.28f, 0.05f), (0.28f, 0.08f), (0.40f, 0.08f), (0.40f, 0.16f) })
            foreach (var fps in new[] { 30f, 60f, 144f })
            {
                var r = PlayThrust(new InsideCase(socket, InsidePose.Standing, 1f, length, 6, thick, 0f, 0f), fps);
                Console.WriteLine($"{SocketName(socket),-18} {length * 100f:F0}x{thick * 100f:F0} {fps,3:F0} fps: speed {r.Speed:F2} kick {r.Kick,5:F1} ({r.Where}) short {r.ShortLeast:F2} rate {r.ShortRate:F2} thin {r.ThinLeast:F2} rate {r.ThinRate:F2} out {r.Outside * 100f:F1} in {r.In}/{r.Frames}");
            }

            return 0;
        }

        if (args.Contains("checks"))
        {
            var only = new T { ShowPasses = args.Contains("all") };
            RunInside(only);
            Console.WriteLine($"{only.Passed} passed, {only.Failed} failed");
            return only.Failed == 0 ? 0 : 1;
        }

        var every = args.FirstOrDefault(a => a.StartsWith("every=", StringComparison.Ordinal)) is { } e ? int.Parse(e[6..], CultureInfo.InvariantCulture) : 1;
        var appear = args.Contains("appear");
        var bend = args.Contains("bend");
        var clock = Stopwatch.StartNew();
        var text = new StringBuilder();
        var cases = InsideCases(every).ToList();
        var results = new InsideResult[cases.Count];
        var loose = bend ? new InsideResult[cases.Count] : null;
        for (var i = 0; i < cases.Count; i++)
        {
            results[i] = PlayInside(cases[i], appear: appear);
            if (loose != null)
                loose[i] = PlayInside(cases[i], maxBend: 180f, appear: appear);
        }

        text.AppendLine($"plugs inside a body: {cases.Count} scenes{(every > 1 ? $" (every {every}th of the sweep)" : string.Empty)}{(appear ? ", the plug in place from the first frame" : string.Empty)}, {clock.Elapsed.TotalSeconds:F0} s");
        text.AppendLine($"the body: trunk {InsideVolume.Trunk * 100f:F1} cm, neck {InsideVolume.Neck * 100f:F1}, head {InsideVolume.HeadBall * 100f:F1}, jaw {InsideVolume.Jaw * 100f:F1} (radius at size 1); the line counts from {InsideLineFrom * 1000f:F0} mm past the opening, the skin from the second bone that is {InsideSkinFrom * 100f:F1} cm in (at size 1)");
        text.AppendLine();

        void Table(string title, Func<InsideCase, string> key, InsideResult[] from)
        {
            var rows = new Dictionary<string, InsideRow>();
            var order = new List<string>();
            for (var i = 0; i < cases.Count; i++)
            {
                var name = key(cases[i]);
                if (!rows.TryGetValue(name, out var row))
                {
                    rows[name] = row = new InsideRow();
                    order.Add(name);
                }

                row.Add(cases[i], from[i]);
            }

            text.AppendLine(title);
            text.AppendLine(InsideRow.Header);
            foreach (var name in order)
                text.AppendLine(rows[name].Line1(name));
            text.AppendLine();
        }

        Table("by socket", c => SocketName(c.Socket), results);
        if (loose != null)
            Table("by socket, no limit on the bend of a joint", c => SocketName(c.Socket), loose);
        Table("by socket and how the body lies", c => $"{(c.Socket == InsideSocket.MouthGame ? "game mouth" : SocketName(c.Socket))}, {PoseName(c.Pose)}", results);
        foreach (var mouth in new[] { true, false })
        {
            var word = mouth ? "mouths" : "vagina and anus";
            var kept = cases.Select((c, i) => (c, i)).Where(x => (x.c.Socket is InsideSocket.MouthMade or InsideSocket.MouthGame) == mouth).ToList();
            void Part(string title, Func<InsideCase, string> key)
            {
                var rows = new Dictionary<string, InsideRow>();
                var order = new List<string>();
                foreach (var (c, i) in kept)
                {
                    var name = key(c);
                    if (!rows.TryGetValue(name, out var row))
                    {
                        rows[name] = row = new InsideRow();
                        order.Add(name);
                    }

                    row.Add(c, results[i]);
                }

                text.AppendLine($"{word}, {title}");
                text.AppendLine(InsideRow.Header);
                foreach (var name in order)
                    text.AppendLine(rows[name].Line1(name));
                text.AppendLine();
            }

            Part("by angle", c => $"{c.Angle:+0;-0;0} degrees");
            Part("by where the base is", c => c.Gap > 0f ? "5 cm away" : c.Gap < 0f ? "3 cm past" : "touching");
            Part("by length", c => $"{c.Length * 100f:F0} cm");
            Part("by bones", c => $"{c.Bones} bones");
            Part("by thickness", c => $"{c.Thick * 100f:F0} cm thick");
            Part("by size", c => $"size {c.Size:0.0}");
            Part("straight in (0 degrees, 5 cm away), by length", c => c.Angle == 0f && c.Gap > 0f ? $"{c.Length * 100f:F0} cm" : "(the rest)");
        }

        var inCount = results.Count(r => r.Went);
        var outCount = results.Count(r => r.Went && r.Centre > 0.005f);
        var limited = results.Count(r => r.Went && r.BendLimited);
        var limitedOut = results.Count(r => r.Went && r.BendLimited && r.Centre > 0.005f);
        var near = results.Count(r => r.Went && r.Near > 0.5f);
        var nearOut = results.Count(r => r.Went && r.Near > 0.5f && r.Centre > 0.005f);
        var missed = results.Count(r => r.Missed);
        text.AppendLine($"in through the opening {inCount} of {cases.Count}; the line more than 0.5 cm outside in {outCount}; the skin in {results.Count(r => r.Went && r.Skin > 0.005f)}");
        text.AppendLine($"in but past the opening beside it (not measured): {missed}, {results.Count(r => r.Missed && r.BendLimited)} of them held back by the bend limit");
        text.AppendLine($"held back by the bend limit: {limited} scenes, {limitedOut} of them outside; not held back: {inCount - limited}, {outCount - limitedOut} outside");
        text.AppendLine($"in all the way (the path runs on from the first bone): {near} scenes, {nearOut} of them outside; not: {inCount - near}, {outCount - nearOut} outside");
        var thinned = results.Where(r => r.Went).Select(r => MathF.Abs(r.AtOpening - 1f)).DefaultIfEmpty(0f).Max();
        text.AppendLine($"thickness at the opening against the animation's: off by {thinned * 100f:F1} % at the most");
        text.AppendLine();

        text.AppendLine("the worst scenes, by the line");
        foreach (var i in Enumerable.Range(0, cases.Count).Where(i => results[i].Went).OrderByDescending(i => results[i].Centre).Take(12))
            text.AppendLine($"  {results[i].Centre * 100f,5:F1} cm (skin {results[i].Skin * 100f,5:F1}, moving {results[i].MovingCentre * 100f,5:F1}){(results[i].BendLimited ? " bend limited" : string.Empty)}{(results[i].Near > 0.5f ? " in all the way" : string.Empty)}: {cases[i]} [show={i * every}]");

        text.AppendLine();
        text.AppendLine("the worst scenes, by the line on the way in");
        foreach (var i in Enumerable.Range(0, cases.Count).Where(i => results[i].Went).OrderByDescending(i => results[i].MovingCentre).Take(6))
            text.AppendLine($"  {results[i].MovingCentre * 100f,5:F1} cm (settled {results[i].Centre * 100f,5:F1}){(results[i].BendLimited ? " bend limited" : string.Empty)}{(results[i].Near > 0.5f ? " in all the way" : string.Empty)}: {cases[i]} [show={i * every}]");

        text.AppendLine();
        text.AppendLine("the worst scenes, by how thick at the opening");
        foreach (var i in Enumerable.Range(0, cases.Count).Where(i => results[i].Went).OrderByDescending(i => MathF.Abs(results[i].AtOpening - 1f)).Take(6))
            text.AppendLine($"  {results[i].AtOpening:F2} as thick{(results[i].BendLimited ? " bend limited" : string.Empty)}{(results[i].Near > 0.5f ? " in all the way" : string.Empty)}: {cases[i]} [show={i * every}]");

        text.AppendLine();
        text.AppendLine("the worst scenes, by the skin");
        foreach (var i in Enumerable.Range(0, cases.Count).Where(i => results[i].Went).OrderByDescending(i => results[i].Skin).Take(12))
            text.AppendLine($"  {results[i].Skin * 100f,5:F1} cm (line {results[i].Centre * 100f,5:F1}; placed {results[i].Short:F2} as long, {results[i].Thin:F2} as thick){(results[i].BendLimited ? " bend limited" : string.Empty)}: {cases[i]} [show={i * every}]");

        Console.Write(text.ToString());
        return 0;
    }
}
