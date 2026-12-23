using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

internal static partial class EnteringTests
{
    /// <summary> A whole saved scene on a stage, everybody where they stood, in the animations they were saved in, there and back again. </summary>
    private sealed class SavedTogether : IDisposable
    {
        public readonly SavedScene Scene;
        public readonly World World = new() { HandsEnabled = true, Reactions = true };
        public readonly List<(SavedBody Body, FakeCharacter Fake, Member Member)> All = [];
        public float Clock;
        private readonly float length;

        /// <summary> How far each body stands from where it was saved, in the world, in metres: to bring two closer than they were. </summary>
        public readonly Vector3[] Shift;

        /// <summary> The hands the scene shows on a thing in the world (see <see cref="ThingsSeen"/>), asked for again every step as the mouse does: so the body leans to them and
        /// holds on as it did in the game. A scene keeps no word of them, only the poses they left. </summary>
        public readonly List<SeenOnThing> OnThings = [];

        /// <summary> The two saved frames this step lies between, and how far from the first to the second. </summary>
        public (SavedFrame From, SavedFrame To, float Share) Now;

        /// <summary> Where a bone of a body was seen in the game at this step's moment, in the world: as the plugin left it when the scene was saved. </summary>
        public Vector3 SeenAt(int b, string bone)
        {
            // A body the scene does not show at this moment was seen nowhere: where it is here.
            if (Now.From == null || Now.To == null || !Now.From.Present[b] || !Now.To.Present[b] || !All[b].Body.At.TryGetValue(bone, out var i))
                return All[b].Fake.WorldNow(bone, 0);

            var root = Mix(Now.From.Root[b], Now.To.Root[b], Now.Share);
            return Vector3.Transform(Mix(Now.From.After[b][i], Now.To.After[b][i], Now.Share).Pos, MatrixOf(new Xform(root.Pos + Shift[b], root.Rot, root.Scale)));
        }

        /// <summary> The hand of a body that the scene shows on a thing, once the body has hands. </summary>
        public HandState? LimbOf(SeenOnThing on) => All[on.Body].Member.Hands.FirstOrDefault(h => h.Standard && !h.Foot && h.IsRight == on.Right);

        public SavedTogether(string folder)
        {
            Scene = ReadScene(folder);
            (World.Engine.AllowAdult, World.Engine.AllowActs) = (true, true);
            foreach (var body in Scene.Bodies)
            {
                var fake = FakeOf(body);
                // By number, never by the name the scene was saved with: what this prints is shown to others.
                var member = World.Add(fake, $"Body{All.Count + 1}", body.Setup);
                (member.IsLocal, member.Kin, member.NoAdult) = (body.Local, body.Local ? Kin.Other : Kin.Pair, body.NoAdult);
                All.Add((body, fake, member));
            }

            if (Scene.Frames.Count < 2)
                throw new InvalidOperationException("the scene has fewer than two frames: there is nothing to replay");

            // The time from the first frame to the last: the first frame's own step is before the scene.
            length = Scene.Frames.Skip(1).Sum(f => Math.Clamp(f.Dt, 1f / 240f, 0.1f));
            Shift = new Vector3[All.Count];
        }

        /// <summary> One frame on. </summary>
        public void Step(float dt)
        {
            Clock += dt;
            var t = Clock % (2f * length);
            t = t > length ? 2f * length - t : t;
            var k = 0;
            for (; k + 2 < Scene.Frames.Count && t > Math.Clamp(Scene.Frames[k + 1].Dt, 1f / 240f, 0.1f); k++)
                t -= Math.Clamp(Scene.Frames[k + 1].Dt, 1f / 240f, 0.1f);
            var (from, to) = (Scene.Frames[k], Scene.Frames[k + 1]);
            var share = Math.Clamp(t / Math.Clamp(to.Dt, 1f / 240f, 0.1f), 0f, 1f);
            Now = (from, to, share);
            for (var b = 0; b < All.Count; b++)
            {
                if (!from.Present[b] || !to.Present[b])
                    continue;

                var mixed = new Xform[from.Before[b].Length];
                for (var i = 0; i < mixed.Length; i++)
                    mixed[i] = Mix(from.Before[b][i], to.Before[b][i], share);
                var root = Mix(from.Root[b], to.Root[b], share);
                Pose(All[b].Fake, All[b].Body, new Xform(root.Pos + Shift[b], root.Rot, root.Scale), mixed);
            }

            foreach (var on in OnThings)
            {
                if (LimbOf(on) is not { } limb)
                    continue;

                (limb.Asked, on.Ask.Quiet) = (on.Ask, 0f);
            }

            World.Frame(dt);
        }

        /// <summary> Puts the hands the scene shows on a thing back on it, from the next step on. </summary>
        public void PutOnThings(IEnumerable<(int Body, bool Right, WorldPlace Place, Vector3 Seen, float Off, float Still)> seen)
        {
            var serial = 990100;
            foreach (var one in seen)
                OnThings.Add(new SeenOnThing(one.Body, one.Right, new ActAsk { Serial = ++serial, Kind = ActKind.Hold, Target = World.Engine.Things, Spot = World.Engine.Thing, World = one.Place, Strength = 1f }, one.Seen, one.Off, one.Still));
        }

        /// <summary> Everybody's real skin, measured from the models the scene was saved with, as the plugin does in the game. Call after the first step. </summary>
        public void ReadSkins()
        {
            foreach (var (body, _, member) in All)
                member.Surface = SkinOf(Scene, body, member);
        }

        public void Dispose()
        {
            foreach (var one in All)
                one.Fake.Dispose();
        }
    }

    /// <summary> A hand a saved scene shows on a thing: whose, which, what asks for it here, where its wrist was seen in the world, how far that was from where the animation
    /// had it and within how much of one place it stayed, in metres. </summary>
    private sealed record SeenOnThing(int Body, bool Right, ActAsk Ask, Vector3 Seen, float Off, float Still);

    /// <summary> A hand counts as put on a thing when the plugin had it this far from where the animation has it, in metres, it stayed within this much of one place in the world
    /// all through the scene, and no body's own frame is nearer it than this: a hand on somebody, or on oneself, is none. </summary>
    private const float ThingOff = 0.06f, ThingStill = 0.025f, ThingNobody = 0.15f;

    /// <summary> The hands a saved scene shows on a thing in the world, told from its poses alone: far from where the animation has them, still in one place, nobody there. And the
    /// place each was on, as the engine keeps one: read by the engine itself from the body posed as it was seen, the palm's own point and facing, and the surface that much
    /// behind the palm. </summary>
    private static unsafe List<(int Body, bool Right, WorldPlace Place, Vector3 Seen, float Off, float Still)> ThingsSeen(string folder, List<string>? looked = null)
    {
        // Its own reading of the scene: the setups are changed below.
        var scene = ReadScene(folder);
        var found = new List<(int Body, bool Right, WorldPlace Place, Vector3 Seen, float Off, float Still)>();
        string[] trunk = ["j_kosi", "j_sebo_a", "j_sebo_b", "j_sebo_c", "j_kubi", "j_kao", "j_mune_l", "j_mune_r", "j_asi_a_l", "j_asi_a_r", "j_asi_b_l", "j_asi_b_r", "j_asi_c_l", "j_asi_c_r"];
        for (var b = 0; b < scene.Bodies.Count; b++)
        {
            var body = scene.Bodies[b];
            var frames = scene.Frames.Where(f => f.Present[b]).ToList();
            if (frames.Count < 2)
                continue;

            Vector3 Where(int c, SavedFrame f, Xform[] bones, int i) => Vector3.Transform(bones[i].Pos, MatrixOf(f.Root[c]));
            var first = frames[0];
            foreach (var right in new[] { false, true })
            {
                if (!body.At.TryGetValue(right ? "j_te_r" : "j_te_l", out var wrist))
                    continue;

                var seen = frames.Select(f => Where(b, f, f.After[b], wrist)).ToArray();
                var mean = seen.Aggregate(Vector3.Zero, (sum, v) => sum + v) / seen.Length;
                var off = frames.Average(f => Vector3.Distance(Where(b, f, f.After[b], wrist), Where(b, f, f.Before[b], wrist)));
                var still = seen.Max(v => Vector3.Distance(v, mean));
                var whose = FormattableString.Invariant($"Body{b + 1}'s {(right ? "right" : "left")} hand: {off * 100f:F1} cm from where the animation has it on average, within {still * 100f:F1} cm of one place in the world");
                if (off < ThingOff || still > ThingStill)
                {
                    looked?.Add($"{whose}: not on a thing ({(off < ThingOff ? $"nearer the animation than {ThingOff * 100f:F0} cm" : $"it moves more than {ThingStill * 100f:F1} cm")})");
                    continue;
                }

                var nobody = float.MaxValue;
                for (var c = 0; c < scene.Bodies.Count; c++)
                {
                    if (!first.Present[c])
                        continue;

                    var other = scene.Bodies[c];
                    var bones = c == b ? trunk.Where(other.At.ContainsKey).Select(name => other.At[name]) : Enumerable.Range(0, other.Skeletons[0].Names.Length);
                    foreach (var i in bones)
                        nobody = MathF.Min(nobody, Vector3.Distance(Where(c, first, first.After[c], i), seen[0]));
                }

                if (nobody < ThingNobody)
                {
                    looked?.Add(FormattableString.Invariant($"{whose}: not on a thing (a body is {nobody * 100f:F0} cm from it, nearer than {ThingNobody * 100f:F0}: it is on somebody)"));
                    continue;
                }

                // The body by itself, posed as it was seen, with nothing of its own going on: the engine reads the palm.
                using var fake = FakeOf(body);
                Pose(fake, body, first.Root[b], first.After[b]);
                var world = new World { HandsEnabled = true };
                var me = world.Add(fake, "seen", body.Setup);
                (me.IsLocal, me.Setup.Plugs, me.Setup.Sockets, me.Setup.LeanOver, me.Setup.Hugs, me.Setup.Kiss, me.Setup.Holding, me.Setup.Reacts, me.Setup.Jiggles, me.Setup.Sway)
                    = (true, [], [], false, false, false, false, false, false, false);
                foreach (var hand in me.Setup.Hands ?? [])
                    (hand.Enabled, hand.Touch, hand.PinTo) = (true, false, string.Empty);

                WorldPlace? place = null;
                world.AfterStep = () =>
                {
                    if (me.Editor is not { } editor || me.Hands.FirstOrDefault(h => h.Standard && !h.Foot && h.IsRight == right) is not { Found: true, HasPalm: true } limb)
                        return;

                    var normal = -limb.PalmWorld;
                    var along = editor.DirectionToWorld(limb.FingersModel);
                    place = new WorldPlace(limb.GripWorld - normal * (HandShape.HalfThickness * limb.PalmLength), normal, along - normal * Vector3.Dot(along, normal));
                };
                world.Frame();
                looked?.Add(FormattableString.Invariant($"{whose}, nobody within {nobody * 100f:F0} cm: {(place is { IsFinite: true } ? "taken as on a thing" : "its palm could not be read")}{(body.Local ? string.Empty : "; it is a pair's hand, which is asked here as the user's own would be")}"));
                if (place is { IsFinite: true })
                    found.Add((b, right, place, seen[0], off, still));
            }
        }

        return found;
    }

    /// <summary> One opening's strokes as the pose has them, over a run: how far, which way, how near the skins come, and the hits that land. </summary>
    private sealed class StrokesSeen
    {
        private readonly List<(float Hit, float Landed, float Near, float Apart)> hits = [];
        private readonly List<Vector3> ways = [];
        private float outLow = float.MaxValue, outHigh = float.MinValue, apartLow = float.MaxValue, apartHigh = float.MinValue, skinLow = float.MaxValue, skinHigh = float.MinValue;
        private float asideLow = float.MaxValue, asideHigh = float.MinValue;
        private int frames, real;

        // Measured here, not by the engine: the line between base and entrance at its longest and its shortest, and the real skin nearest the base.
        private Vector3 toFar, toNear = new(float.MaxValue, 0f, 0f);
        private float baseToSkin = float.MaxValue;
        private TouchSkin? measure;
        private long stamp = 1L << 40;

        /// <summary> The real skins about the plug, measured here and not by the engine. Call while the bodies' bones are open: after the engine's step, before the frame ends. </summary>
        public void Skins(SocketState socket)
        {
            var e = socket.Enter;
            if (e.Plug is { } seenPlug && seenPlug.Owner.Editor is { } seenOwn)
            {
                if (measure == null && socket.Owner.Surface?.WholeSkin is { } whole)
                    measure = new TouchSkin(whole);
                if (measure != null && socket.Owner.Editor is { Ready: true } ownerEditor && measure.Begin(ownerEditor, ++stamp))
                {
                    var basePoint = seenOwn.ToWorld(seenPlug.Rest[0].Pos);
                    measure.Prepare(basePoint, 0.5f);
                    var d = measure.Distance(basePoint, out _, TouchSkin.SkipArms);
                    if (float.IsFinite(d))
                        baseToSkin = MathF.Min(baseToSkin, d);
                }
            }
        }

        public void Take(SocketState socket, float landed, float clock)
        {
            var e = socket.Enter;
            frames++;
            real += e.SkinReal ? 1 : 0;
            if (e.Plug is { } seenPlug && seenPlug.Owner.Editor is { } seenOwn)
            {
                var line = socket.WorldPos - seenOwn.ToWorld(seenPlug.Rest[0].Pos);
                if (line.Length() > toFar.Length())
                    toFar = line;
                if (line.Length() < toNear.Length())
                    toNear = line;
            }

            (outLow, outHigh) = (MathF.Min(outLow, e.PoseOutside), MathF.Max(outHigh, e.PoseOutside));
            (apartLow, apartHigh) = (MathF.Min(apartLow, e.SkinsApart), MathF.Max(apartHigh, e.SkinsApart));
            (skinLow, skinHigh) = (MathF.Min(skinLow, e.SkinOut), MathF.Max(skinHigh, e.SkinOut));

            // The way is a first guess until the base has travelled a little: its swing is that of the strokes, not of the guess being put right.
            if (clock > 1.5f)
                ways.Add(e.PoseWay);
            if (e.Plug is { } plug && plug.Owner.Editor is { } own)
            {
                var to = socket.WorldPos - own.ToWorld(plug.Rest[0].Pos);
                var aside = (to - e.PoseWay * Vector3.Dot(to, e.PoseWay)).Length();
                (asideLow, asideHigh) = (MathF.Min(asideLow, aside), MathF.Max(asideHigh, aside));
            }

            if (e.Hit > 0f)
                hits.Add((e.Hit, landed, e.NearLately, MathF.Min(e.ApartLately, e.SkinsApart)));
        }

        public string Story
        {
            get
            {
                var mean = ways.Aggregate(Vector3.Zero, (sum, w) => sum + w);
                mean = mean.LengthSquared() > 1e-8f ? Vector3.Normalize(mean) : Vector3.UnitZ;
                var swing = ways.Count > 0 ? ways.Max(w => MathF.Acos(Math.Clamp(Vector3.Dot(w, mean), -1f, 1f)) * 57.29578f) : 0f;
                var text = $"{frames} frames ({real} by the real skin), base {outLow * 100f:F1} to {outHigh * 100f:F1} cm before the entrance, the entrance {asideLow * 100f:F1} to {asideHigh * 100f:F1} cm beside the way the base goes, "
                           + $"that way within {swing:F0} degrees of its mean once it is known, skin stands out {skinLow * 100f:F1} to {skinHigh * 100f:F1} cm, skins apart {apartLow * 100f:F1} to {apartHigh * 100f:F1} cm; {hits.Count} strokes";
                var travel = toFar - toNear;
                if (toNear.X < float.MaxValue && travel.Length() > 1e-4f)
                {
                    var axis = Vector3.Normalize(travel);
                    var short_ = Vector3.Dot(toNear, axis);
                    text += $" [measured: the line goes from {toFar.Length() * 100f:F1} to {toNear.Length() * 100f:F1} cm, turning {MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(toFar), Vector3.Normalize(toNear)), -1f, 1f)) * 57.29578f:F0} degrees; "
                            + $"along the way the base really goes (up by {axis.Y:F2}) it stops {short_ * 100f:F1} cm short of the entrance and {(toNear - axis * short_).Length() * 100f:F1} cm beside it (the entrance {(toNear - axis * short_).Y * 100f:F1} cm higher); "
                            + $"the real skin comes as near as {(baseToSkin < float.MaxValue ? $"{baseToSkin * 100f:F1} cm" : "?")} to the base]";
                }

                if (hits.Count > 0)
                {
                    text += $", as hard as {hits.Min(h => h.Hit) * 100f:F0} to {hits.Max(h => h.Hit) * 100f:F0} % ({hits.Average(h => h.Hit) * 100f:F0} % on average), {hits.Count(h => h.Landed > 0f)} landed on the body with "
                            + $"{hits.Min(h => h.Landed) * 100f:F0} to {hits.Max(h => h.Landed) * 100f:F0} %, the skins as near as {hits.Min(h => h.Near) * 100f:F0} to {hits.Max(h => h.Near) * 100f:F0} % "
                            + $"({hits.Min(h => h.Apart) * 100f:F1} to {hits.Max(h => h.Apart) * 100f:F1} cm apart at their nearest)";
                }

                return text;
            }
        }
    }

    /// <summary> What the body's answer to strokes changes on one body over a run: the same scene is played twice, once with that part of the engine off, and every bone here is
    /// measured against its twin there. So what "Body reacts" did before this (thighs opening, the hips tilting) is none of it. </summary>
    private sealed class BodyMoved(FakeCharacter fake, FakeCharacter plain, Member member, Member twin)
    {
        private static readonly (string Bone, string Called)[] Watched =
        [
            ("j_kosi", "hips"), ("j_sebo_c", "shoulders"), ("j_kao", "head"), ("j_asi_b_l", "knee l"), ("j_asi_b_r", "knee r"), ("j_asi_d_l", "foot l"), ("j_asi_d_r", "foot r"),
            ("j_asi_e_l", "toes l"), ("j_asi_e_r", "toes r"), ("j_ude_b_l", "elbow l"), ("j_ude_b_r", "elbow r"), ("j_te_l", "hand l"), ("j_te_r", "hand r"), ("iv_shiri_l", "buttock l"), ("j_mune_l", "breast l"),
        ];

        /// <summary> What is soft on a body and swings by itself once kicked: none of its own frame. </summary>
        private static bool Soft(string bone) => bone is "iv_shiri_l" or "j_mune_l";

        private readonly Dictionary<string, (Vector3 Add, Vector3 Step, int Seen, float Most, float Pace, float Jolt)> bones = new();

        /// <summary> Each bone as it moves in each of the two runs by itself, in the world: where it was, its pace, and the hardest change of that pace from one frame to the next. </summary>
        private readonly Dictionary<string, (Vector3 At, Vector3 Step, Vector3 TwinAt, Vector3 TwinStep, int Seen, float Jolt, float TwinJolt, float More, int MoreAt, int JoltAt, int TwinJoltAt)> own = new();
        private int frame;
        private readonly float[] heldFor = new float[2], addHeld = new float[2];
        private float along, alongWanted, standsLow = float.MaxValue, standsHigh = float.MinValue, bends, legsLeast = float.MaxValue;
        private readonly float[] placedFor = new float[2], addPlaced = new float[2], addFree = new float[2];
        private int kneeling;

        /// <summary> How far each ankle is from where the animation has it, at the most, in metres: in the run with the answer to strokes, and in the one without. </summary>
        private readonly float[] ankleOff = new float[2], ankleOffPlain = new float[2];

        public void Take(float fps)
        {
            frame++;
            along = MathF.Max(along, member.Along.Length());
            alongWanted = MathF.Max(alongWanted, member.AlongWanted.Length());
            if (member.AlongWanted != Vector3.Zero)
                (standsLow, standsHigh) = (MathF.Min(standsLow, member.AlongStands), MathF.Max(standsHigh, member.AlongStands));

            // How far the body is bent over, as the animation has it: its spine against straight up.
            if (fake.Partials[0].IndexOf("j_kosi") >= 0 && fake.Partials[0].IndexOf("j_sebo_c") >= 0)
            {
                var spine = SceneKit.Animated(fake, "j_sebo_c") - SceneKit.Animated(fake, "j_kosi");
                if (spine.LengthSquared() > 1e-8f)
                    bends = MathF.Max(bends, MathF.Acos(Math.Clamp(Vector3.Normalize(spine).Y, -1f, 1f)) * 57.29578f);
            }

            foreach (var (name, _) in Watched)
            {
                if (fake.Partials[0].IndexOf(name) < 0)
                    continue;

                var (here, there) = (fake.WorldNow(name, 0), plain.WorldNow(name, 0));
                if (own.TryGetValue(name, out var before))
                {
                    var (pace, twinPace) = ((here - before.At) * fps, (there - before.TwinAt) * fps);
                    var (kick, twinKick) = before.Seen > 0 ? ((pace - before.Step).Length(), (twinPace - before.TwinStep).Length()) : (0f, 0f);
                    own[name] = (here, pace, there, twinPace, before.Seen + 1, MathF.Max(before.Jolt, kick), MathF.Max(before.TwinJolt, twinKick), MathF.Max(before.More, kick - twinKick),
                        kick - twinKick > before.More ? frame : before.MoreAt, kick > before.Jolt ? frame : before.JoltAt, twinKick > before.TwinJolt ? frame : before.TwinJoltAt);
                }
                else
                {
                    own[name] = (here, Vector3.Zero, there, Vector3.Zero, 0, 0f, 0f, 0f, 0, 0, 0);
                }

                var add = here - there;
                if (!bones.TryGetValue(name, out var was))
                {
                    bones[name] = (add, Vector3.Zero, 0, add.Length(), 0f, 0f);
                    continue;
                }

                // The pace in metres a second, and how much it changes from one frame to the next: the same at any rate for a kick, less at a higher rate for what moves smoothly.
                var step = (add - was.Add) * fps;
                var jolt = was.Seen > 0 ? (step - was.Step).Length() : 0f;
                bones[name] = (add, step, was.Seen + 1, MathF.Max(was.Most, add.Length()), MathF.Max(was.Pace, step.Length()), MathF.Max(was.Jolt, jolt));
            }

            for (var side = 0; side < 2; side++)
            {
                var ankle = side == 1 ? "j_asi_d_r" : "j_asi_d_l";
                if (fake.Partials[0].IndexOf(ankle) < 0)
                    continue;

                ankleOff[side] = MathF.Max(ankleOff[side], Vector3.Distance(fake.WorldNow(ankle, 0), SceneKit.Animated(fake, ankle)));
                ankleOffPlain[side] = MathF.Max(ankleOffPlain[side], Vector3.Distance(plain.WorldNow(ankle, 0), SceneKit.Animated(plain, ankle)));
            }

            // How much of the way they were asked to go the legs let the hips go.
            if (member.Along.Length() > 0.003f && bones.TryGetValue("j_kosi", out var hips))
                legsLeast = MathF.Min(legsLeast, hips.Add.Length() / member.Along.Length());

            // A hand that is placed, on a body or on a thing, against one that is on nothing.
            foreach (var hand in member.Hands)
            {
                var name = hand.IsRight ? "j_te_r" : "j_te_l";
                if (hand.Foot || !hand.Standard || !hand.Found || fake.Partials[0].IndexOf(name) < 0)
                    continue;

                var side = hand.IsRight ? 1 : 0;
                var add = (fake.WorldNow(name, 0) - plain.WorldNow(name, 0)).Length();
                var there = twin.Hands.FirstOrDefault(h => !h.Foot && h.Standard && h.IsRight == hand.IsRight);
                if (hand.Weight >= 0.99f && there is { Weight: >= 0.99f })
                    (heldFor[side], addHeld[side]) = (heldFor[side] + 1f / fps, MathF.Max(addHeld[side], add));
                else if (hand.Weight > 0.5f || hand.Act != null || hand.Partner != null || hand.Spot != null)
                    (placedFor[side], addPlaced[side]) = (placedFor[side] + 1f / fps, MathF.Max(addPlaced[side], add));
                else
                    addFree[side] = MathF.Max(addFree[side], add);
            }

            if (member.Feet.Count == 2 && member.Editor is { } editor)
            {
                var up = editor.DirectionToModel(Vector3.UnitY);
                foreach (var foot in member.Feet)
                    kneeling += foot.Found && foot.HasLeg && Vector3.Dot(foot.RestLower.Pos - foot.RestEnd.Pos, up) < 0.15f * (foot.Leg.Piece + foot.Leg.Shin) ? 1 : 0;
            }
        }

        public string Story
        {
            get
            {
                string One((string Bone, string Called) w) => bones.TryGetValue(w.Bone, out var b) ? $"{w.Called} {b.Most * 1000f:F1}" : string.Empty;
                var worst = bones.Where(b => !Soft(b.Key)).OrderByDescending(b => b.Value.Jolt).FirstOrDefault();
                var fastest = bones.Where(b => !Soft(b.Key)).OrderByDescending(b => b.Value.Pace).FirstOrDefault();
                var softest = bones.Where(b => Soft(b.Key)).OrderByDescending(b => b.Value.Jolt).FirstOrDefault();
                string Hand(int side) => $"{(side == 1 ? "right" : "left")} hand held all the way in both runs for {heldFor[side]:F1} s{(heldFor[side] > 0f ? $", {addHeld[side] * 1000f:F1} mm apart then" : string.Empty)}; on its way there or back for {placedFor[side]:F1} s{(placedFor[side] > 0f ? $", {addPlaced[side] * 1000f:F1} mm apart then" : string.Empty)}; {addFree[side] * 1000f:F1} mm while on nothing";
                // Where one frame is much harder with the answer, the frames of the hardest change in each run tell whether it is the same one a frame apart.
                string Own((string Bone, string Called) w) => own.TryGetValue(w.Bone, out var o)
                    ? $"{w.Called} {o.Jolt * 1000f:F0}/{o.TwinJolt * 1000f:F0} (+{MathF.Max(o.More, 0f) * 1000f:F0} at {o.MoreAt}{(o.More > 0.05f ? $", the hardest at {o.JoltAt}/{o.TwinJoltAt}" : string.Empty)})"
                    : string.Empty;
                return $"{member.Label}: bent {bends:F0} degrees at the most; hips asked {alongWanted * 1000f:F1} mm along at the most and gone {along * 1000f:F1}, taking "
                       + $"{(standsLow <= standsHigh ? $"{standsLow * 100f:F0} to {standsHigh * 100f:F0} %" : "nothing")} for how it is"
                       + (legsLeast < float.MaxValue ? $", the legs letting them go {legsLeast * 100f:F0} % of it at the least" : string.Empty)
                       + (kneeling > 0 ? " (on its knees at times)" : string.Empty)
                       + $"\n      moved by the answer to strokes, in mm at the most: {string.Join(", ", Watched.Select(One).Where(t => t.Length > 0))}"
                       + $"\n      the ankles from where the animation has them, in mm at the most: left {ankleOff[0] * 1000f:F1} with the answer to strokes and {ankleOffPlain[0] * 1000f:F1} without, right {ankleOff[1] * 1000f:F1} and {ankleOffPlain[1] * 1000f:F1}"
                       + $"\n      {Hand(0)}; {Hand(1)}"
                       + $"\n      each as it moves by itself, the hardest change of its pace from one frame to the next in mm a second, with the answer/without (and the most it is harder on one frame): {string.Join(", ", Watched.Where(w => !Soft(w.Bone)).Select(Own).Where(t => t.Length > 0))}"
                       + (worst.Key != null ? $"\n      of the body's own frame the quickest is {fastest.Key} at {fastest.Value.Pace * 1000f:F0} mm a second, and the hardest change of pace from one frame to the next {worst.Value.Jolt * 1000f:F0} mm a second ({worst.Key})" : string.Empty)
                       + (softest.Key != null ? $"; what is soft is kicked, {softest.Value.Jolt * 1000f:F0} mm a second at the hardest ({softest.Key})" : string.Empty);
            }
        }
    }

    /// <summary> "strokes-saved FOLDER [fps=60] [seconds=12] [reacts] [lined] [closer=CM]": a saved scene played as it was saved, and what the body's answer to strokes makes of it:
    /// each stroke the pose has, what lands of it, how far the hips of the two go along, and what stays where it is. With "reacts" everybody's "Body reacts" and jiggles are on,
    /// whatever was saved, and a "Body reacts" that was off is at its usual strength. With "lined" the body whose plug it is stands so that its base travels through the entrance,
    /// where the scene has it pass beside; with "closer" it stands so many centimetres nearer along the way its base travels. So the two skins meet where they did not.
    /// With "draw=INTO" a stretch of the run is drawn as well, see <see cref="StrokesDrawn"/>. A hand the scene shows on a thing in the world is put back on it, so the body
    /// leans and holds on as it did in the game, unless "nothings" is said: a scene keeps only the poses such a hand left. </summary>
    public static void StrokesOnSaved(string folder, float seconds, float fps = 60f, bool reacts = false, float closer = 0f, bool lined = false,
        string? draw = null, float drawFrom = 6f, float drawFor = 2.4f, int drawEvery = 2, bool things = true, bool trace = false)
    {
        var looked = new List<string>();
        var onThings = things ? ThingsSeen(folder, looked) : [];
        void SetUp(SavedTogether stage)
        {
            if (!reacts)
                return;

            foreach (var (_, _, member) in stage.All)
            {
                // A "Body reacts" dragged down to nothing is off, and keeps the last little it had: switched on here it is as it comes.
                if (!member.Setup.Reacts)
                    member.Setup.ReactStrength = 1f;
                (member.Setup.Reacts, member.Setup.Jiggles) = (true, true);
                foreach (var socket in member.Setup.Sockets ?? [])
                    socket.Impacts = true;
            }
        }

        // Whose plug is in whom, and the way its base really travels against the entrance: a look at the scene as it was saved, measured here and not by the engine.
        var nearer = new Dictionary<int, Vector3>();
        var nearerHow = string.Empty;
        if (closer != 0f || lined)
        {
            using var look = new SavedTogether(folder);
            SetUp(look);
            look.PutOnThings(onThings);
            var lines = new Dictionary<SocketState, (Vector3 Far, Vector3 Near, PlugState Plug)>();
            for (var k = 0; k < (int)(seconds * 60f); k++)
            {
                look.Step(1f / 60f);
                foreach (var (_, _, member) in look.All)
                {
                    foreach (var socket in member.Sockets)
                    {
                        if (socket.Enter is not { PoseSeen: true, Plug: { } plug } || plug.Owner.Editor is not { } own)
                            continue;

                        var to = socket.WorldPos - own.ToWorld(plug.Rest[0].Pos);
                        if (!lines.TryGetValue(socket, out var line))
                            line = (to, to, plug);
                        lines[socket] = (to.Length() > line.Far.Length() ? to : line.Far, to.Length() < line.Near.Length() ? to : line.Near, plug);
                    }
                }
            }

            foreach (var (_, line) in lines)
            {
                var travel = line.Far - line.Near;
                if (travel.Length() < 0.01f)
                    continue;

                var axis = Vector3.Normalize(travel);
                var beside = line.Near - axis * Vector3.Dot(line.Near, axis);
                nearer[look.All.FindIndex(one => ReferenceEquals(one.Member, line.Plug.Owner))] = (lined ? beside : Vector3.Zero) + axis * closer;
                nearerHow = FormattableString.Invariant($", the body whose plug it is {(lined ? $"moved {beside.Length() * 100f:F1} cm ({beside.Y * 100f:F1} up) so its base travels through the entrance" : "left beside the entrance as it was")}{(closer != 0f ? $" and {closer * 100f:F1} cm nearer along that way" : string.Empty)}");
            }
        }

        using var stage = new SavedTogether(folder);
        using var plain = new SavedTogether(folder);
        plain.World.SwitchOff(EnginePart.Thrusts);
        foreach (var one in new[] { stage, plain })
        {
            SetUp(one);
            one.PutOnThings(onThings);
            foreach (var (body, by) in nearer)
                one.Shift[body] = by;
        }

        var nearerSaid = nearer.Count > 0 ? nearerHow : closer != 0f || lined ? ", nobody to bring nearer" : string.Empty;
        Console.WriteLine(FormattableString.Invariant($"== {Path.GetFileName(folder.TrimEnd('\\', '/'))}: {seconds:F0} s at {fps:F0} fps, {(reacts ? "everybody's \"Body reacts\" and jiggles on" : "settings as saved")}{nearerSaid} =="));
        var tracks = new Dictionary<SocketState, List<(float T, float Outside, float Depth, float Length, float Straight)>>();
        var knocks = new Dictionary<SocketState, int>();
        var seen = new Dictionary<SocketState, StrokesSeen>();

        // The skins are measured while the bodies' bones are open: after the engine's step, before the frame ends.
        stage.World.AfterStep = () =>
        {
            foreach (var (_, _, member) in stage.All)
            {
                foreach (var socket in member.Sockets)
                {
                    if (!socket.Enter.PoseSeen)
                        continue;
                    if (!seen.TryGetValue(socket, out var strokes))
                        seen[socket] = strokes = new StrokesSeen();
                    strokes.Skins(socket);
                }
            }
        };

        var beats = new Dictionary<SocketState, (Sound.StrokeBeat Before, int Told, int Same, int Other, int Old, float OldHardest, bool Own)>();
        var layers = new List<Sound.SoundLayer>();

        // The user's own body in the scene: the one the plugin makes the sounds for, by intimate mode's own link for it, with one director.
        var mineAt = stage.All.FindIndex(one => one.Body.Local);
        var ownEar = new Sound.SoundDirector();
        SocketState? ownWasIn = null;
        var moved = stage.All.Select((one, b) => new BodyMoved(one.Fake, plain.All[b].Fake, one.Member, plain.All[b].Member)).ToList();
        var drawnAs = $"strokes-{Path.GetFileName(folder.TrimEnd('\\', '/'))}{(reacts ? "-reacts" : string.Empty)}{(lined ? "-lined" : string.Empty)}{(closer != 0f ? FormattableString.Invariant($"-closer{closer * 100f:F0}") : string.Empty)}";
        var painter = draw != null ? new StrokesDrawn(stage, draw, drawnAs, (int)(drawFrom * fps), (int)((drawFrom + drawFor) * fps), drawEvery) : null;

        // The hands put back on things: for how long each is held there in the two runs, and how far from where it was seen. And each body as it is replayed without the answer
        // to strokes, which is how the game had it when the scene was saved, against how it was seen there.
        var held = stage.OnThings.Select(_ => (With: 0, Without: 0, Off: 0f, OffSum: 0f, Seen: 0, Why: (string?)null)).ToArray();
        string[] compared = ["j_kosi", "j_sebo_c", "j_kao"];
        var asSeen = stage.All.Select(_ => new float[compared.Length * 2]).ToArray();
        var asSeenFrames = 0;
        for (var k = 0; k < (int)(seconds * fps); k++)
        {
            stage.Step(1f / fps);
            plain.Step(1f / fps);
            for (var i = 0; i < stage.OnThings.Count; i++)
            {
                var on = stage.OnThings[i];
                var (limb, twin) = (stage.LimbOf(on), plain.LimbOf(plain.OnThings[i]));
                var bone = on.Right ? "j_te_r" : "j_te_l";
                var from = k >= (int)fps ? Vector3.Distance(plain.All[on.Body].Fake.WorldNow(bone, 0), plain.SeenAt(on.Body, bone)) : 0f;
                held[i] = (held[i].With + (limb != null && LinkEngine.AtThing(limb) ? 1 : 0), held[i].Without + (twin != null && LinkEngine.AtThing(twin) ? 1 : 0), MathF.Max(held[i].Off, from),
                    held[i].OffSum + from, held[i].Seen + (k >= (int)fps ? 1 : 0), limb?.Act is { Phase: ActPhase.Held } ? held[i].Why : limb?.Refused ?? limb?.Ended ?? held[i].Why);
            }

            // From the second second on: by then a hand has got to its thing and the body has leant to it.
            if (k >= (int)fps)
            {
                asSeenFrames++;
                for (var b = 0; b < plain.All.Count; b++)
                {
                    for (var i = 0; i < compared.Length; i++)
                    {
                        if (!plain.All[b].Body.At.ContainsKey(compared[i]) || !plain.Now.From.Present[b] || !plain.Now.To.Present[b])
                            continue;

                        var apart = Vector3.Distance(plain.All[b].Fake.WorldNow(compared[i], 0), plain.SeenAt(b, compared[i]));
                        (asSeen[b][2 * i], asSeen[b][2 * i + 1]) = (asSeen[b][2 * i] + apart, MathF.Max(asSeen[b][2 * i + 1], apart));
                    }
                }
            }
            if (k == 0)
            {
                stage.ReadSkins();
                plain.ReadSkins();
                foreach (var (_, _, member) in stage.All)
                {
                    var (reactsHow, jiggles) = (member.Setup.Reacts ? FormattableString.Invariant($"{member.Setup.ReactStrength:F2}") : "off", member.Setup.Jiggles ? FormattableString.Invariant($"{member.Setup.Give:F2}") : "off");
                    var how = (member.InEmote ? "in an emote, " : string.Empty) + (member.NoAdult ? "no adult content, " : string.Empty);
                    Console.WriteLine(FormattableString.Invariant($"  {member.Label}: body reacts {reactsHow}, jiggles {jiggles}, on thrusts {string.Join("/", member.Sockets.Select(s => s.Setup.Impacts ? "on" : "off"))}, skin {(member.Surface?.WholeSkin != null ? "read" : "not read")}, {how}size {member.Editor?.WorldPerModel ?? 0f:F2}"));
                }
            }

            foreach (var hit in stage.World.Engine.Impacts)
                knocks[hit.Socket] = knocks.GetValueOrDefault(hit.Socket) + 1;

            // What one hears, as the plugin asks it once a frame: the link of the user's own body, the engine's word on the stroke, the sounds' own director.
            var (heardAt, heardHard, linkSaid) = ((SocketState?)null, 0f, "no body of the user's own");
            if (mineAt >= 0)
            {
                var link = LinkEngine.IntimateLinkOf(stage.All[mineAt].Member);
                var said = LinkEngine.StrokeHeard(link, ref ownWasIn);
                layers.Clear();
                heardHard = ownEar.Step(said.Inside, said.Socket?.Setup.Template == PartTemplates.Mouth, said.Depth, said.Share, false, 1f / fps, layers, said.Told);
                heardAt = said.Socket;
                linkSaid = FormattableString.Invariant($"the link is {(link.In ? link.Outside ? "outside" : "in" : "none")}{(link.Socket != null ? $" at {link.Socket.Setup.Name}" : " with no socket")}, the sounds are told {(said.Inside ? "in" : "out")}{(said.Socket != null && !ReferenceEquals(said.Socket, link.Socket) ? $" at {said.Socket.Setup.Name}, where they were a step ago" : string.Empty)}");
            }

            for (var b = 0; b < stage.All.Count; b++)
            {
                var member = stage.All[b].Member;
                for (var i = 0; i < member.Sockets.Count; i++)
                {
                    var socket = member.Sockets[i];
                    if (socket.Enter.PoseSeen)
                    {
                        if (!seen.TryGetValue(socket, out var strokes))
                            seen[socket] = strokes = new StrokesSeen();
                        strokes.Take(socket, stage.World.Engine.Impacts.Where(hit => ReferenceEquals(hit.Socket, socket)).Select(hit => hit.Strength).DefaultIfEmpty(0f).Max(), stage.Clock);
                    }

                    // What is heard at this socket: what the plugin's sounds heard there this frame, where the plug or the socket is the user's own. Of two others the
                    // user's plugin makes no sound at all. And what was heard before this: a beat of the sound's own, from the depth as it was solved.
                    if (!beats.TryGetValue(socket, out var beat))
                        beat = (new Sound.StrokeBeat(), 0, 0, 0, 0, 0f, false);
                    var e = socket.Enter;
                    var mine = mineAt >= 0 && (b == mineAt || ReferenceEquals((e.StrokesOf ?? e.Plug)?.Owner, stage.All[mineAt].Member));
                    var heard = mine && ReferenceEquals(heardAt, socket) ? heardHard : 0f;
                    if (mine && (e.Hit > 0f) != (heard > 0f))
                        Console.WriteLine(FormattableString.Invariant($"  beat apart at frame {k} ({stage.Clock:F3} s), {member.Label} {socket.Setup.Name}: told {e.Hit * 100f:F0} %, heard {heard * 100f:F0} %; {linkSaid} (solved {e.Depth * 100f:F1} of {e.Length * 100f:F1} cm, strength {e.Strength:F2}, light {e.Light}), by the pose {e.PoseDepth * 100f:F1} cm in, followed: {e.PoseSeen}"));

                    var was = plain.All[b].Member.Sockets[i].Enter;
                    var before = 0f;
                    if (was.Plug != null && !was.Light && IntimateWatch.CountsAsIn(was.Depth, was.Length, was.Strength))
                        before = beat.Before.Step(was.Depth, 1f / fps);
                    else
                        beat.Before.Reset();

                    beats[socket] = (beat.Before, beat.Told + (e.Hit > 0f ? 1 : 0), beat.Same + (mine && e.Hit > 0f && MathF.Abs(heard - Math.Clamp(e.Hit, 0f, 1f)) < 1e-6f ? 1 : 0), beat.Other + (mine && (e.Hit > 0f) != (heard > 0f) ? 1 : 0),
                        beat.Old + (before > 0f ? 1 : 0), MathF.Max(beat.OldHardest, before), beat.Own || mine);

                    if (e is not { Plug: { } plug, Depth: > 0f } || plug.Weight < 0.9f)
                        continue;
                    if (!tracks.TryGetValue(socket, out var track))
                        tracks[socket] = track = [];
                    track.Add((stage.Clock, e.Outside, e.Depth, e.Length, Vector3.Distance(plug.ChainWorld[0], socket.WorldPos)));
                }
            }

            foreach (var one in moved)
                one.Take(fps);
            painter?.Frame(k, stage, plain);

            // With "trace": every frame of the stretch that is drawn, for each plug that strokes: how deep the pose has it, how far the skins are apart, a hit, and how far the
            // hips of the two are asked along and have gone.
            if (trace && k >= (int)(drawFrom * fps) && k < (int)((drawFrom + drawFor) * fps))
            {
                for (var b = 0; b < stage.All.Count; b++)
                {
                    var member = stage.All[b].Member;
                    foreach (var socket in member.Sockets)
                    {
                        if (socket.Enter is not { PoseSeen: true, Plug: { } plug } e)
                            continue;

                        var way = e.PoseWay;
                        string Off(string bone) => stage.All[b].Body.At.ContainsKey(bone)
                            ? FormattableString.Invariant($"{Vector3.Dot(stage.All[b].Fake.WorldNow(bone, 0) - plain.All[b].Fake.WorldNow(bone, 0), way) * 1000f,5:F1}/{(stage.All[b].Fake.WorldNow(bone, 0) - plain.All[b].Fake.WorldNow(bone, 0)).Length() * 1000f,4:F1}")
                            : "-";
                        string From(string bone)
                        {
                            if (!stage.All[b].Body.At.ContainsKey(bone))
                                return "-";

                            var off = stage.All[b].Fake.WorldNow(bone, 0) - SceneKit.Animated(stage.All[b].Fake, bone);
                            return FormattableString.Invariant($"{off.X * 1000f:F0}/{off.Y * 1000f:F0}/{off.Z * 1000f:F0}");
                        }

                        // Each hand put back on a thing: how far its wrist is off the thing from where it was seen there, out along the thing's own facing, and how far
                        // its arm is stretched out, in the run with the answer to strokes and in the one without.
                        var reach = new System.Text.StringBuilder();
                        for (var i = 0; i < stage.OnThings.Count; i++)
                        {
                            var on = stage.OnThings[i];
                            if (on.Body != b)
                                continue;

                            var side = on.Right ? "r" : "l";
                            var facing = on.Ask.World!.Normal;
                            float Out(FakeCharacter fake) => Vector3.Dot(fake.WorldNow($"j_te_{side}", 0) - on.Seen, facing) * 1000f;
                            float Stretched(FakeCharacter fake)
                            {
                                var (shoulder, elbow, wrist) = (fake.WorldNow($"j_ude_a_{side}", 0), fake.WorldNow($"j_ude_b_{side}", 0), fake.WorldNow($"j_te_{side}", 0));
                                return Vector3.Distance(shoulder, wrist) / MathF.Max(Vector3.Distance(shoulder, elbow) + Vector3.Distance(elbow, wrist), 1e-5f) * 100f;
                            }

                            var (with, without) = (stage.LimbOf(on), plain.LimbOf(plain.OnThings[i]));
                            reach.Append(FormattableString.Invariant($"; hand {side} out from the thing {Out(stage.All[b].Fake),5:F1} mm with/{Out(plain.All[b].Fake),5:F1} without, arm stretched {Stretched(stage.All[b].Fake):F1}/{Stretched(plain.All[b].Fake):F1} %, short of its place by the engine's own count {(with?.Gap ?? 0f) * 1000f:F1}/{(without?.Gap ?? 0f) * 1000f:F1} mm (the arm {(with?.Shortfall ?? 0f) * 1000f:F1}/{(without?.Shortfall ?? 0f) * 1000f:F1})"));
                        }

                        if (reach.Length > 0)
                            Console.WriteLine(FormattableString.Invariant($"  reach {k,4}{reach}"));

                        Console.WriteLine(FormattableString.Invariant($"  limbs {k,4}: along the way/in all, mm: hips {Off("j_kosi")}, ankle l {Off("j_asi_d_l")}, r {Off("j_asi_d_r")}, knee l {Off("j_asi_b_l")}, r {Off("j_asi_b_r")}, wrist l {Off("j_te_l")}, r {Off("j_te_r")}, elbow l {Off("j_ude_b_l")}, shoulders {Off("j_sebo_c")}, head {Off("j_kao")}; from where the animation has it: ankle l {From("j_asi_d_l")}, r {From("j_asi_d_r")}, knee l {From("j_asi_b_l")}, hips {From("j_kosi")}"));
                        Console.WriteLine(FormattableString.Invariant($"  trace {k,4} {stage.Clock,6:F3} s: in {e.PoseDepth * 100f,5:F1} cm ({e.PoseEntry * 100f,3:F0} %), skins {e.SkinsApart * 100f,5:F1} cm apart, hit {e.Hit * 100f,3:F0} %, taker asked {Vector3.Dot(member.AlongWanted, way) * 1000f,5:F1} mm gone {Vector3.Dot(member.AlongGone, way) * 1000f,5:F1} (pace {Vector3.Dot(member.AlongVelocity, way) * 1000f,6:F0} mm/s), giver asked {Vector3.Dot(plug.Owner.AlongWanted, way) * 1000f,5:F1} gone {Vector3.Dot(plug.Owner.AlongGone, way) * 1000f,5:F1}; the plug held {e.Strength:F2} with/{plain.All[b].Member.Sockets[member.Sockets.IndexOf(socket)].Enter.Strength:F2} without, the body reacts {member.React.Level:F3}/{plain.All[b].Member.React.Level:F3}, shivers {member.React.Shiver:F2}/{plain.All[b].Member.React.Shiver:F2}"));
                    }
                }
            }
        }

        if (painter != null)
            Console.WriteLine(FormattableString.Invariant($"  drawn: {painter.Written} pictures as {Path.Combine(draw!, drawnAs)}-000.png and on, one for every {drawEvery} frames from {drawFrom:F1} s"));

        foreach (var (socket, strokes) in seen)
        {
            Console.WriteLine(FormattableString.Invariant($"  by the pose, {socket.Owner.Label} {socket.Setup.Name}: {strokes.Story}"));
            if (beats.TryGetValue(socket, out var beat))
            {
                var heardHow = beat.Own
                    ? FormattableString.Invariant($"{beat.Same} of them heard as the plugin's sounds ask for them (the link of the user's own body, once a frame), on the same frame and as hard, {beat.Other} times one without the other")
                    : "between two others, so the user's own plugin makes no sound of them";
                Console.WriteLine(FormattableString.Invariant($"  the beat there: {beat.Told} strokes told to the body, {heardHow}; {knocks.GetValueOrDefault(socket)} landed as hits; before this the sound went by the plug's depth as solved, and had {beat.Old} beats (the hardest {beat.OldHardest * 100f:F0} %)"));
            }
        }

        foreach (var one in moved)
            Console.WriteLine(FormattableString.Invariant($"  {one.Story}"));

        var run = Math.Max((int)(seconds * fps), 1);
        // Every hand that was looked at for a thing, taken or not: the scene keeps no word of them, so what is put back is told from the poses, and this says how.
        foreach (var line in looked)
            Console.WriteLine($"  looked at for a thing: {line}");
        if (!things)
            Console.WriteLine("  no hand was looked at for a thing: asked to leave them all out");

        for (var i = 0; i < stage.OnThings.Count; i++)
        {
            var on = stage.OnThings[i];
            var place = on.Ask.World!;
            Console.WriteLine(FormattableString.Invariant($"  on a thing: {stage.All[on.Body].Member.Label}'s {(on.Right ? "right" : "left")} hand was seen {on.Off * 100f:F1} cm from where the animation has it and within {on.Still * 100f:F1} cm of one place, on a {new WorldSpot(place.Point, place.Normal, 0f, 0UL, false).Kind} {place.Point.Y - stage.All[on.Body].Fake.WorldNow("j_asi_d_l", 0).Y:F2} m above its ankles; put back there it is at its place on the thing for {held[i].With * 100f / run:F0} % of the run ({held[i].Without * 100f / run:F0} % without the answer to strokes){(held[i].Why != null ? $", last not for: {held[i].Why}" : string.Empty)}, its wrist {held[i].OffSum / Math.Max(held[i].Seen, 1) * 100f:F1} cm from where it was seen ({held[i].Off * 100f:F1} at the most)"));
        }

        for (var b = 0; b < stage.All.Count && asSeenFrames > 0; b++)
        {
            Console.WriteLine(FormattableString.Invariant($"  as it was seen: {stage.All[b].Member.Label} replayed without the answer to strokes is from where the game had it, in cm on average (at the most): {string.Join(", ", compared.Select((bone, i) => $"{bone} {asSeen[b][2 * i] / asSeenFrames * 100f:F1} ({asSeen[b][2 * i + 1] * 100f:F1})"))}"));
        }

        foreach (var (socket, track) in tracks)
        {
            var plug = socket.Enter.Plug;
            var (low, high) = (track.Min(x => x.Outside), track.Max(x => x.Outside));
            var speeds = track.Zip(track.Skip(1)).Where(p => p.Second.T - p.First.T < 1.5f / fps).Select(p => (p.First.Outside - p.Second.Outside) * fps).ToList();
            Console.WriteLine(FormattableString.Invariant($"  as solved: {plug?.Owner.Label} {plug?.Setup.Name} -> {socket.Owner.Label} {socket.Setup.Name}: in for {track.Count / fps:F1} s, length {track[0].Length * 100f:F1} cm, outside {low * 100f:F1} to {high * 100f:F1} cm, fastest in {(speeds.Count > 0 ? speeds.Max() : 0f):F2} m/s"));
        }
    }
}
