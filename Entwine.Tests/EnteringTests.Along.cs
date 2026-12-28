using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> The body answers every stroke. The hit lands where the stroke turns, butt first and on up the back, as much of it as the two skins came near. The hips of the one who
/// takes it go along and spring back, while feet, knees and hands stay where they are: most of it up on the legs, hardly lying. And all of it by the pose alone. </summary>
internal static partial class EnteringTests
{
    public static void RunAlong(T t)
    {
        HitsLandInTurn(t);
        HitsByHowNear(t);
        PastTheEntrance(t);
        RocksPastTheEntrance(t);
        TheRestThrustsALittle(t);
        LooseIsNoSkin(t);
        HipsGoAlong(t);
        BackAndHeadComeAfter(t);
        WhatCarriesStays(t);
        LegsAsTheyStand(t);
        KneesAndArmsAsTheyAre(t);
        PlacedHandStays(t);
        ByHowTheBodyIs(t);
        SlowRocksFastGoesLess(t);
        ByThePoseAlone(t);
        AlongSwitches(t);
        TwoPlugsAddUp(t);
        WayTurnsWithThePair(t);
        NeverOutOfReach(t);
        NotInAKiss(t);
        AlongOverRedraw(t);
        AlongAtAnyFrameRate(t);
        AlongPartFails(t);
        DrawsBack(t);
        RunAlongMore(t);
    }

    // ---- bodies in a pose ----------------------------------------------------------------------------------------------------------------------------------

    /// <summary> How far the two bodies are pressed into each other where these checks press them, in metres, as the animation has them: deep enough for the hips to go a
    /// good part of the way they may. They go no further than they are pushed. </summary>
    private const float In = 0.04f;

    /// <summary> How a body is, as its animation has it. </summary>
    private enum Stance { Standing, BentOver, AllFours, AllFoursUneven, AllFoursStraight, OnBack, Prone, HeldUp, Stride, StrideLocked }

    private static Quaternion Yawed(float degrees) => Quaternion.CreateFromAxisAngle(Vector3.UnitY, degrees * DeformMath.RadiansPerDegree);

    private static bool OfLeg(string bone)
        => bone.StartsWith("j_asi_", StringComparison.Ordinal) || bone.StartsWith("iv_asi_", StringComparison.Ordinal) || bone.StartsWith("iv_daitai_", StringComparison.Ordinal);

    private static bool BelowKnee(string bone)
        => OfLeg(bone) && !bone.StartsWith("j_asi_a_", StringComparison.Ordinal) && !bone.StartsWith("j_asi_b_", StringComparison.Ordinal) && !bone.StartsWith("iv_daitai_", StringComparison.Ordinal);

    /// <summary> Turns bones about a point and the body's own side, forward for more than zero, as an animation has a part of a body: where they are and how they are turned. </summary>
    private static void Pitch(FakeCharacter body, Vector3 about, float degrees, Func<string, bool> which)
        => Turn(body, about, Quaternion.CreateFromAxisAngle(Vector3.UnitX, degrees * DeformMath.RadiansPerDegree), which);

    /// <summary> Bends an elbow to so many degrees, in the plane it bends in already, as an animation has an arm: the forearm and the hand turn about the elbow. </summary>
    private static void BendElbow(FakeCharacter body, string side, float degrees)
    {
        var (shoulder, elbow, wrist) = (body.Rest($"j_ude_a_{side}").Pos, body.Rest($"j_ude_b_{side}").Pos, body.Rest($"j_te_{side}").Pos);
        var (upper, fore) = (Vector3.Normalize(elbow - shoulder), Vector3.Normalize(wrist - elbow));
        var bent = MathF.Acos(Math.Clamp(Vector3.Dot(upper, fore), -1f, 1f));
        var below = WithAllOn(body, $"j_ude_b_{side}");
        below.Remove($"j_ude_b_{side}");
        Turn(body, elbow, Quaternion.CreateFromAxisAngle(Vector3.Normalize(Vector3.Cross(upper, fore)), degrees * DeformMath.RadiansPerDegree - bent), below.Contains);
    }

    /// <summary> Turns bones about a point, as an animation has a part of a body: where they are and how they are turned. </summary>
    private static void Turn(FakeCharacter body, Vector3 about, Quaternion turn, Func<string, bool> which)
    {
        foreach (var partial in body.Partials)
        {
            foreach (var bone in partial.Bones)
            {
                if (!which(bone.Name))
                    continue;

                bone.Pos = about + Vector3.Transform(bone.Pos - about, turn);
                bone.Rot = Quaternion.Normalize(turn * bone.Rot);
            }
        }
    }

    /// <summary> A bone of the main skeleton and all that hangs on it, by name. </summary>
    private static HashSet<string> WithAllOn(FakeCharacter body, string root)
    {
        var bones = body.Partials[0].Bones;
        var names = new HashSet<string> { root };
        for (var i = 0; i < bones.Count; i++)
        {
            if (bones[i].Parent >= 0 && names.Contains(bones[bones[i].Parent].Name))
                names.Add(bones[i].Name);
        }

        return names;
    }

    /// <summary> A body as <see cref="Body"/> makes one, with arms and a tail, in a pose. The animation has it so: the pose its rig has at rest stays the standing one, as in the game. </summary>
    private static FakeCharacter Posed(Stance stance, Vector3 position, float yaw, Action<FakeCharacter>? more = null)
    {
        var body = Body(position, yaw, more: main =>
        {
            FakeCharacter.AddArms(main, "j_sebo_c");
            main.Add("n_sippo_a", main.IndexOf("j_kosi"), 0, 0.88f, -0.08f);
            for (var k = 1; k < 5; k++)
                main.Add($"n_sippo_{(char)('a' + k)}", main.Bones.Count - 1, 0, 0.88f - 0.03f * k, -0.08f - 0.09f * k);
        });
        var hip = new Vector3(0f, 0.86f, 0f);
        static bool Trunk(string bone) => bone != "n_root" && !OfLeg(bone);
        void Arms(float degrees)
        {
            foreach (var side in new[] { "l", "r" })
                Pitch(body, body.Rest($"j_ude_a_{side}").Pos, degrees, WithAllOn(body, $"j_ude_a_{side}").Contains);
        }

        switch (stance)
        {
            case Stance.BentOver:
                // Bent over at the hips, the legs as they stand, the arms forward and down as to a table before it.
                Pitch(body, hip, 60f, Trunk);
                Arms(-90f);
                break;
            case Stance.AllFours:
            case Stance.AllFoursUneven:
            case Stance.AllFoursStraight:
                // On its knees and its hands: the shins back along the ground, the trunk level, the arms down.
                Pitch(body, body.Rest("j_asi_b_l").Pos, 90f, BelowKnee);
                Pitch(body, hip, 77f, Trunk);
                Arms(-77f);
                if (stance == Stance.AllFoursUneven)
                {
                    // As nobody kneels quite evenly: the left knee before the hips and out to its side, the right behind them, both shins still along the ground.
                    foreach (var (side, swung, out_) in new[] { ("l", -12f, 10f), ("r", 12f, 0f) })
                    {
                        bool Leg(string bone) => OfLeg(bone) && bone.EndsWith($"_{side}", StringComparison.Ordinal);
                        Pitch(body, body.Rest($"j_asi_a_{side}").Pos, swung, Leg);
                        Pitch(body, body.Rest($"j_asi_b_{side}").Pos, -swung, bone => Leg(bone) && BelowKnee(bone));
                        Turn(body, body.Rest($"j_asi_a_{side}").Pos, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, out_ * DeformMath.RadiansPerDegree), Leg);
                    }
                }

                // Arms stretched out all but straight, as arms are that prop a body up.
                if (stance == Stance.AllFoursStraight)
                {
                    foreach (var side in new[] { "l", "r" })
                        BendElbow(body, side, 1.5f);
                }

                break;
            case Stance.OnBack:
                // On its back, the legs up.
                Pitch(body, hip, -90f, bone => bone != "n_root");
                Pitch(body, hip, -70f, OfLeg);
                break;
            case Stance.Prone:
                // On its belly, the legs out behind.
                Pitch(body, hip, 90f, bone => bone != "n_root");
                break;
            case Stance.HeldUp:
                // Held up as one who is carried, the legs out before it and high: nothing is under the feet.
                Pitch(body, hip, -60f, OfLeg);
                break;
            case Stance.Stride:
            case Stance.StrideLocked:
                // Standing in a stride along the way it faces: the left foot before it, the right behind. The knees a little bent, as legs are that stand; or locked.
                foreach (var (side, swung) in new[] { ("l", -20f), ("r", 20f) })
                {
                    bool Leg(string bone) => OfLeg(bone) && bone.EndsWith($"_{side}", StringComparison.Ordinal);
                    Pitch(body, body.Rest($"j_asi_a_{side}").Pos, swung, Leg);
                    if (stance == Stance.Stride)
                        Pitch(body, body.Rest($"j_asi_b_{side}").Pos, 12f, bone => Leg(bone) && BelowKnee(bone));
                }

                break;
        }

        more?.Invoke(body);
        body.ResetPose();
        return body;
    }

    /// <summary> Two bodies for strokes: the one whose plug it is, standing, and one in a pose that takes it. The first is moved along the way its plug points; the second stays as its
    /// animation has it, so all that moves on it is the engine's doing. </summary>
    private sealed class AlongScene : IDisposable
    {
        public required FakeCharacter Giver, Taker;
        public required World World;
        public required Member A, B;
        public required float GiverYaw;

        /// <summary> How big the body whose plug it is stands in the world, against how its rig has it. </summary>
        public float GiverSize = 1f;

        /// <summary> Where the entrance is and the way the plug points, in the world; and how far the skin stands out before the entrance toward whoever comes, as the scene itself has it. </summary>
        public required Vector3 Entrance, Way;
        public float Skin;

        /// <summary> Run before every frame, as a hold that is asked anew each frame. </summary>
        public Action? Before;

        public SocketState Socket => B.Sockets[0];
        public EnterState E => Socket.Enter;

        public void Dispose()
        {
            Giver.Dispose();
            Taker.Dispose();
        }

        /// <summary> How far short of the entrance the plug's base was put last. </summary>
        public float Gap { get; private set; } = float.NaN;

        /// <summary> Puts the body whose plug it is so that the plug's base is this far short of the entrance on its own line; below zero, past it. </summary>
        public void Put(float gap, Vector3 aside = default)
        {
            Gap = gap;
            Giver.Place(Entrance - Way * gap + aside - Vector3.Transform(new Vector3(0f, 0.85f, 0.05f) * GiverSize, Yawed(GiverYaw)), GiverYaw, GiverSize);
        }

        private void Step(float fps, Action<int>? each, int k)
        {
            Before?.Invoke();
            World.Frame(1f / fps);
            each?.Invoke(k);
        }

        public void Hold(float gap, int frames, float fps = 60f, Action<int>? each = null)
        {
            for (var k = 0; k < frames; k++)
            {
                Put(gap);
                Step(fps, each, k);
            }
        }

        /// <summary> From one gap to another, setting off and stopping softly. </summary>
        public void Glide(float from, float to, int frames, float fps = 60f, Action<int>? each = null)
        {
            for (var k = 1; k <= frames; k++)
            {
                Put(from + (to - from) * DeformMath.SmoothStep(0f, 1f, k / (float)frames));
                Step(fps, each, k - 1);
            }
        }

        /// <summary> To a gap so slowly that it is no stroke: nothing lands for it. </summary>
        public void Ease(float to, float fps = 60f)
        {
            if (MathF.Abs(to - Gap) > 1e-5f)
                Glide(Gap, to, Math.Max(2, (int)MathF.Ceiling(1.5f * MathF.Abs(to - Gap) / 0.02f * fps)), fps);
        }

        /// <summary> So many strokes, each from drawn out to its deepest and out again; eased to where they begin first. <paramref name="each"/> is told of the strokes alone. </summary>
        public void Stroke(float deep, float shallow, float seconds, int count, float fps = 60f, Action<int>? each = null)
        {
            Ease(shallow, fps);
            var frames = Math.Max(2, (int)MathF.Round(seconds * fps));
            for (var k = 0; k < count * frames; k++)
            {
                Put(deep + (shallow - deep) * 0.5f * (1f + MathF.Cos(2f * MathF.PI * (k + 1) / frames)));
                Step(fps, each, k);
            }
        }

        /// <summary> How far a bone of the body that takes it is from where its animation has it, along the way the strokes go, in metres. </summary>
        public float Went(string bone, int partial = 0) => Vector3.Dot(SceneKit.Off(Taker, bone, partial), Way);
    }

    /// <summary> How far a point of a leg is from where it is with the hips still, in metres: where the animation has it, with the thighs opened as "Body reacts" has always
    /// done. That turns a whole leg about its hip joint, the foot with it, so how far is told by how the foot is turned; and a leg that stands opens about its hip as the
    /// animation has that, wherever the hips have gone. </summary>
    private static float LegOff(FakeCharacter body, string bone, string side)
    {
        var opened = Quaternion.Normalize(body.Now($"j_asi_d_{side}").Rot * Quaternion.Conjugate(body.Rest($"j_asi_d_{side}").Rot));
        var hip = body.Rest($"j_asi_a_{side}").Pos;
        var still = hip + Vector3.Transform(body.Rest($"{bone}_{side}").Pos - hip, opened);
        return Vector3.Distance(body.World(body.Now($"{bone}_{side}").Pos), body.World(still));
    }

    /// <summary> How far a knee is bent, in degrees, its shin against its thigh: as the body is now, or as its animation has it. </summary>
    private static float KneeBend(FakeCharacter body, string side, bool animated = false)
    {
        Vector3 At(string bone) => animated ? SceneKit.Animated(body, $"{bone}_{side}") : body.WorldNow($"{bone}_{side}");
        var (thigh, shin) = (At("j_asi_b") - At("j_asi_a"), At("j_asi_d") - At("j_asi_c"));
        return MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(thigh), Vector3.Normalize(shin)), -1f, 1f)) * 180f / MathF.PI;
    }

    /// <summary> How far an elbow is bent, in degrees, its forearm against its upper arm: none for an arm stretched out. As the body is now, or as its animation has it. </summary>
    private static float ElbowBend(FakeCharacter body, string side, bool animated = false)
    {
        Vector3 At(string bone) => animated ? SceneKit.Animated(body, $"{bone}_{side}") : body.WorldNow($"{bone}_{side}");
        var (upper, fore) = (At("j_ude_b") - At("j_ude_a"), At("j_te") - At("j_ude_b"));
        return MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(upper), Vector3.Normalize(fore)), -1f, 1f)) * 180f / MathF.PI;
    }

    /// <summary> How far a bone is turned about the body's own side against another it hangs below, from how the animation has the two, in degrees, with its sign. </summary>
    private static float Nodded(FakeCharacter body, string bone, string against)
    {
        var bones = body.Partials[0].Bones;
        var now = Quaternion.Conjugate(body.Now(against).Rot) * body.Now(bone).Rot;
        var rest = Quaternion.Conjugate(bones[body.Partials[0].IndexOf(against)].Rot) * bones[body.Partials[0].IndexOf(bone)].Rot;
        var turn = Quaternion.Normalize(now * Quaternion.Conjugate(rest));
        if (turn.W < 0f)
            turn = Quaternion.Negate(turn);
        return 2f * MathF.Atan2(turn.X, turn.W) * 180f / MathF.PI;
    }

    /// <summary> How much further one bone is from another than the animation has the two, in metres: above zero drawn apart, below it pushed together. </summary>
    private static float Gave(FakeCharacter body, string bone, string from)
        => Vector3.Distance(body.WorldNow(bone), body.WorldNow(from)) - Vector3.Distance(SceneKit.Animated(body, bone), SceneKit.Animated(body, from));

    /// <summary> The two bodies with the plug in a little and all settled: of a size other than their rigs have them, or with more done to the pose of the one who takes it. </summary>
    private static AlongScene Taken(Stance stance, Action<Member, Member>? setUp = null, bool hands = false, float size = 1f, Action<FakeCharacter>? pose = null)
    {
        var (takerYaw, giverYaw, template) = stance switch
        {
            Stance.Standing => (180f, 0f, PartTemplates.Vagina),
            Stance.OnBack => (0f, 180f, PartTemplates.Vagina),
            _ => (0f, 0f, PartTemplates.Anus),
        };
        var giver = PlugBody(new Vector3(0f, 0f, -3f), giverYaw);
        var taker = Posed(stance, Vector3.Zero, takerYaw, pose);
        if (size != 1f)
        {
            giver.Place(new Vector3(0f, 0f, -3f), giverYaw, size);
            taker.Place(Vector3.Zero, takerYaw, size);
        }

        var world = new World { Reactions = true, HandsEnabled = hands };
        var (a, b) = (world.Add(giver, "Aria"), world.Add(taker, "Brio"));
        b.Setup.Sockets = [PartTemplates.NewSocket(template)];
        (a.Setup.Holding, b.Setup.Holding, a.Setup.Hugs, b.Setup.Hugs, a.Setup.Kiss, b.Setup.Kiss) = (false, false, false, false, false, false);
        foreach (var hand in (a.Setup.Hands ?? []).Concat(b.Setup.Hands ?? []))
            hand.Touch = false;
        setUp?.Invoke(a, b);
        world.Run(3);

        var scene = new AlongScene
        {
            Giver = giver, Taker = taker, World = world, A = a, B = b, GiverYaw = giverYaw, GiverSize = size,
            Entrance = b.Sockets[0].WorldPos, Way = Vector3.Transform(Vector3.UnitZ, Yawed(giverYaw)),
        };
        scene.Hold(0.10f, 150);
        scene.Skin = scene.E.SkinOut;
        return scene;
    }

    // ---- every hit lands --------------------------------------------------------------------------------------------------------------------------------------

    /// <summary> One hard stroke: the butt at once, then the thighs, the chest, and a small wave up the back. A back that is hit across leans; one that is hit along its own length,
    /// as bent over or on all fours, is shoved along it. And hands on the ground stay there. </summary>
    private static void HitsLandInTurn(T t)
    {
        foreach (var stance in new[] { Stance.BentOver, Stance.AllFours, Stance.Standing })
        {
            using var s = Taken(stance, (_, b) => b.Setup.Reacts = false);
            var taker = s.Taker;
            var how = stance switch { Stance.BentOver => "bent over", Stance.AllFours => "on all fours", _ => "standing" };
            var (hit, hard, frame) = (-1, 0f, 0);
            var first = new[] { -1, -1, -1, -1, -1 };
            var (butt, thigh, lean, shove, nod, shoveHigh) = (0f, 0f, 0f, 0f, 0f, 0f);
            var (wrists, shoulders, toward) = (0f, 0f, 0f);
            var spine = Vector3.Normalize(SceneKit.Animated(taker, "j_sebo_c") - SceneKit.Animated(taker, "j_kosi"));
            var watch = new Steps(taker, ("j_kao", 0), ("j_sebo_c", 0), ("j_sebo_a", 0));
            void Look(int _)
            {
                if (hit < 0 && s.World.Engine.Impacts.Count > 0)
                    (hit, hard) = (frame, s.World.Engine.Impacts[0].Strength);

                // The butt and a thigh by how far they are from where the animation has them, in millimetres; the chest by how far it is turned, in degrees; the back low and high
                // by how far it leans, in degrees, and by how far it is shoved along its own length, in millimetres.
                var (buttNow, thighNow) = (SceneKit.Off(taker, "iv_shiri_l").Length() * 1000f, SceneKit.Off(taker, "iv_daitai_phys_l").Length() * 1000f);
                var (leanNow, shoveNow) = (MathF.Abs(Nodded(taker, "j_sebo_a", "n_hara")), MathF.Abs(Gave(taker, "j_sebo_b", "j_sebo_a")) * 1000f);
                var (nodNow, shoveHighNow) = (MathF.Abs(Nodded(taker, "j_sebo_c", "j_sebo_b")), MathF.Abs(Gave(taker, "j_sebo_c", "j_sebo_b")) * 1000f);
                var moved = new[] { buttNow > 0.02f, thighNow > 0.02f, TurnedAgainst(taker, "j_mune_l", "j_sebo_b", 0) > 0.01f, leanNow > 0.004f || shoveNow > 0.02f, nodNow > 0.004f || shoveHighNow > 0.02f };
                for (var i = 0; i < moved.Length; i++)
                {
                    if (first[i] < 0 && moved[i])
                        first[i] = frame;
                }

                (butt, thigh) = (MathF.Max(butt, buttNow), MathF.Max(thigh, thighNow));
                (lean, shove, nod, shoveHigh) = (MathF.Max(lean, leanNow), MathF.Max(shove, shoveNow), MathF.Max(nod, nodNow), MathF.Max(shoveHigh, shoveHighNow));
                toward = MathF.Max(toward, Vector3.Dot(SceneKit.Off(taker, "j_sebo_c"), spine));
                foreach (var side in new[] { "l", "r" })
                    (wrists, shoulders) = (MathF.Max(wrists, SceneKit.Off(taker, $"j_te_{side}").Length()), MathF.Max(shoulders, SceneKit.Off(taker, $"j_ude_a_{side}").Length()));
                watch.Sample();
                frame++;
            }

            s.Glide(0.10f, s.Skin, 10, each: Look);
            s.Hold(s.Skin, 60, each: Look);
            string After(int i) => first[i] < 0 ? "never" : $"{first[i] - hit}";
            t.Check($"hits in turn, {how}: one hard stroke to where the skins meet lands once, {hard * 100f:F0} % of a full one, and goes up the body from there: the butt {After(0)} frames after it, the thighs {After(1)}, the chest {After(2)}, "
                    + $"the back low {After(3)}, the back high {After(4)}",
                hit >= 0 && hard > 0.9f && first[0] >= hit && first[0] <= hit + 1 && first[1] > first[0] && first[1] <= hit + 5 && first[2] > first[1] && first[2] <= hit + 8
                && first[3] >= first[2] && first[3] <= hit + 12 && first[4] > first[3] && first[4] <= hit + 18);
            t.Check($"hits in turn, {how}: the butt swings {butt:F1} mm and the thigh {thigh:F1} mm; the wave up the back is a small one: low in it the back leans {lean:F2} degrees and is shoved {shove:F1} mm along its length, "
                    + $"high in it {nod:F2} degrees and {shoveHigh:F1} mm more; the shoulders go {toward * 1000f:F1} mm toward the head for it",
                butt > 3f && thigh > 1f && (lean > 0.05f || shove > 0.3f) && lean < 2f && shove < 6f && (nod > 0.02f || shoveHigh > 0.1f) && nod < 1.5f && shoveHigh < 4f
                && (stance == Stance.Standing ? shove < 0.2f && lean > 0.2f : shove > 0.5f && toward > 0.0005f));
            t.Check($"hits in turn, {how}: and nothing of the body's own frame jolts for it: the head and the back change their pace by {watch.MostKick * 1000f:F2} mm a frame at the most ({watch.KickWhere})", watch.MostKick < 0.0015f);
            if (stance == Stance.AllFours)
                t.Check($"hits in turn, {how}: the hands stay on the ground ({Mm(wrists)} mm) while the shoulders are shoved {Mm(shoulders)} mm over them", wrists < 0.0015f && shoulders > 0.001f);
        }

        using var light = Taken(Stance.BentOver, (_, b) => b.Setup.Reacts = false);
        var (count, hardest, swung, carried) = (0, 0f, 0f, 0f);
        light.Stroke(light.Skin, light.Skin + 0.04f, 1.6f, 2, each: _ =>
        {
            foreach (var impact in light.World.Engine.Impacts)
                (count, hardest) = (count + 1, MathF.Max(hardest, impact.Strength));
            swung = MathF.Max(swung, SceneKit.Off(light.Taker, "iv_shiri_l").Length());
            carried = MathF.Max(carried, MathF.Max(TurnedAgainst(light.Taker, "j_sebo_a", "n_hara", 0), MathF.Abs(Gave(light.Taker, "j_sebo_c", "j_sebo_a")) * 1000f));
        });
        t.Check($"hits in turn: two slow strokes land as two light hits ({count}, {hardest * 100f:F0} %): the butt swings a little ({swung * 1000f:F2} mm) and a little of it goes up the back too, as light as the hit is ({carried:F3} degrees or mm)",
            count == 2 && hardest is > 0.1f and < 0.3f && swung > 0.0003f && carried > 0.05f && carried < 2f);
    }

    /// <summary> How near the two skins come decides how much of the hit lands: all of it where they meet, the stroke's own share where they stay well apart. </summary>
    private static void HitsByHowNear(T t)
    {
        var shares = new List<float>();
        var swings = new List<float>();
        var said = new List<string>();
        var apart = new[] { 0f, 0.025f, LinkEngine.SkinsFar };
        foreach (var gap in apart)
        {
            using var s = Taken(Stance.BentOver, (_, b) => b.Setup.Reacts = false);
            var (share, hits, swing) = (0f, 0, 0f);
            s.Stroke(s.Skin + gap, s.Skin + gap + 0.03f, 0.4f, 5, each: _ =>
            {
                if (s.World.Engine.Impacts.Count > 0 && s.E.Hit > 0f)
                    (share, hits) = (share + s.World.Engine.Impacts[0].Strength / s.E.Hit, hits + 1);
                swing = MathF.Max(swing, SceneKit.Off(s.Taker, "iv_shiri_l").Length());
            });
            shares.Add(hits == 5 ? share / hits : float.NaN);
            swings.Add(swing);
            said.Add(s.World.Notes.FirstOrDefault(n => n.Contains("lands in") && n.Contains("with its strokes")) ?? string.Empty);
        }

        var midway = LinkEngine.ThrustLeast + (1f - LinkEngine.ThrustLeast) * 0.5f;
        t.Check($"hits by how near: with the skins meeting at the turn all of the stroke lands ({shares[0] * 100f:F0} %), 2.5 cm apart {shares[1] * 100f:F0} %, and {apart[2] * 100f:F0} cm apart or more the stroke's own share ({shares[2] * 100f:F0} %); a hit with every stroke each time",
            MathF.Abs(shares[0] - 1f) < 0.03f && MathF.Abs(shares[1] - midway) < 0.05f && MathF.Abs(shares[2] - LinkEngine.ThrustLeast) < 0.03f);
        t.Check($"hits by how near: and the butt swings by that: {swings[0] * 1000f:F1}, {swings[1] * 1000f:F1} and {swings[2] * 1000f:F1} mm",
            swings[0] > swings[1] * 1.2f && swings[1] > swings[2] * 1.2f && swings[2] > 0.0005f);
        t.Check($"hits by how near: the log says how near they came: \"{said[0]}\" / \"{said[2]}\"",
            said[0].Contains("the skins came together") && said[0].Contains("guessed from the bones") && said[2].Contains("the skins came within "));
    }

    /// <summary> A base that goes past the entrance is past it, and not on its way out again: the depth the pose has never falls while the base still comes in, and it goes
    /// on rising for as long as it does, so such a stroke turns once, where the base turns, and lands once. In line with the entrance and with its way leading under it,
    /// near and far; with frames that land just short of its level; with a plug that points up from its travel, toward the entrance; on small bodies; at another pace
    /// of frames. </summary>
    private static void PastTheEntrance(T t)
    {
        var cases = new (string What, float Under, float Shallow, float Deep, float Tilt, float Fps, float Size)[]
        {
            ("in line with it, to 5 cm past", 0f, 0.05f, -0.05f, 0f, 60f, 1f),
            ("its way 5 cm under it, to 3 cm past", 0.05f, 0.05f, -0.03f, 0f, 60f, 1f),
            ("its way 5 cm under it, to 2.9 cm past", 0.05f, 0.05f, -0.029f, 0f, 60f, 1f),
            ("its way 6.5 cm under it, to 3 cm past", 0.065f, 0.05f, -0.03f, 0f, 60f, 1f),
            ("its way 5 cm under it, to 3 cm past, at 144 frames a second", 0.05f, 0.05f, -0.03f, 0f, 144f, 1f),
            ("its way 5 cm under it, to 3 cm past, the plug pointing 10 degrees up from its travel", 0.05f, 0.05f, -0.03f, 10f, 60f, 1f),
            ("its way 8 cm under it, from 2 cm short to 5 cm past", 0.08f, 0.02f, -0.05f, 0f, 60f, 1f),
            ("its way 4.5 cm under it, from 1.5 cm short to 4 cm past, on bodies drawn at 0.7 of the usual size", 0.045f, 0.015f, -0.04f, 0f, 60f, 0.7f),
        };

        foreach (var (what, under, shallow, deep, tilt, fps, size) in cases)
        {
            const int strokes = 5;
            var (told, landed, fell, soonest, latest) = StrokesPastLevel(under, shallow, deep, tilt, fps, size, strokes);
            var when = told > 0 ? $"{soonest * 1000f:F0} to {latest * 1000f:F0} ms after the base turns" : "never";
            t.Check($"past the entrance, {what}: while the base comes in the depth the pose has never falls ({fell * 1000f:F1} mm at the most), and {strokes} strokes are told as {told}, {when}, and land as {landed} hits",
                fell < 0.001f && told == strokes && landed == strokes && soonest >= 0f && latest < 0.1f);
        }
    }

    /// <summary> Strokes that go past the entrance's level: the base is brought to where they begin, this far under the entrance, too slowly to be a stroke or to count as
    /// the way the two go, and then goes in and out, with the plug pointing so many degrees up from its travel. What is told of them: how many strokes and hits, how far
    /// the depth the pose has fell while the base still came in, in metres, and when the strokes were told, counted from where the base turns, in seconds. </summary>
    private static (int Told, int Landed, float Fell, float Soonest, float Latest) StrokesPastLevel(float under, float shallow, float deep, float tilt, float fps, float size, int strokes, float seconds = 0.8f)
    {
        using var s = Taken(Stance.BentOver, (_, b) => b.Setup.Reacts = false, size: size);
        var (cos, sin) = (MathF.Cos(tilt * MathF.PI / 180f), MathF.Sin(tilt * MathF.PI / 180f));
        void Put(float gap, float beside) => s.Put(gap * cos, Vector3.UnitY * (gap * sin - under * beside));

        var slowly = (int)MathF.Round(6f * fps);
        for (var k = 1; k <= slowly; k++)
        {
            Put(0.10f + (shallow - 0.10f) * k / slowly, k / (float)slowly);
            s.World.Frame(1f / fps);
        }

        // The base is at its deepest between two frames, or on one: "turn" is where in a stroke, counted in frames.
        var frames = (int)MathF.Round(seconds * fps);
        var turn = frames / 2f - 1f;
        var (told, landed, fell, top, gapWas, soonest, latest) = (0, 0, 0f, float.MinValue, shallow, float.MaxValue, float.MinValue);
        for (var k = 0; k < strokes * frames; k++)
        {
            var gap = deep + (shallow - deep) * 0.5f * (1f + MathF.Cos(2f * MathF.PI * (k + 1) / frames));
            Put(gap, 1f);
            s.World.Frame(1f / fps);
            if (s.E.Hit > 0f)
            {
                told++;
                var after = (k % frames - turn) / fps;
                (soonest, latest) = (MathF.Min(soonest, after), MathF.Max(latest, after));
            }

            landed += s.World.Engine.Impacts.Count;

            // While the base comes in: how far the depth is below the deepest it was on this way in.
            top = gap < gapWas ? MathF.Max(top, s.E.PoseDepth) : float.MinValue;
            if (gap < gapWas)
                fell = MathF.Max(fell, top - s.E.PoseDepth);
            gapWas = gap;
        }

        return (told, landed, fell, soonest, latest);
    }

    /// <summary> "strokes-past [list]": strokes that come by the entrance's level in many ways: in line with it and up to 10 cm under it, turning before it and up to 8 cm
    /// past it, with the plug pointing up to 20 degrees off its travel, on bodies of three sizes, at three paces of frames and two of strokes. Says of how many each
    /// stroke is told once, a moment after the base turns, and what is wrong with the others; with "list", every one of those. </summary>
    public static int StrokesPast(string[] args)
    {
        const int strokes = 5;
        var list = args.Contains("list");
        var ends = new (float Shallow, float Deep)[] { (0.05f, 0.005f), (0.05f, -0.01f), (0.05f, -0.03f), (0.05f, -0.05f), (0.02f, -0.03f), (0.02f, -0.05f), (0f, -0.05f), (-0.01f, -0.08f) };
        var paces = new (float Fps, float Size, float Seconds)[] { (60f, 1f, 0.8f), (30f, 1f, 0.8f), (144f, 1f, 0.8f), (60f, 0.7f, 0.8f), (60f, 1.3f, 0.8f), (60f, 1f, 0.4f) };
        var (runs, right, twice, fewer, early, late, falls) = (0, 0, 0, 0, 0, 0, 0);
        var byTilt = new SortedDictionary<float, (int Right, int Of)>();
        var byUnder = new SortedDictionary<float, (int Right, int Of)>();
        foreach (var (fps, size, seconds) in paces)
        foreach (var under in new[] { 0f, 0.02f, 0.03f, 0.04f, 0.05f, 0.065f, 0.08f, 0.10f })
        foreach (var (shallow, deep) in ends)
        foreach (var tilt in new[] { -20f, -10f, 0f, 10f, 20f })
        {
            var (told, _, fell, soonest, latest) = StrokesPastLevel(under * size, shallow * size, deep * size, tilt, fps, size, strokes, seconds);
            var (isTwice, isFewer, isEarly, isLate, isFall) = (told > strokes, told < strokes, told > 0 && soonest < 0f, told > 0 && latest >= 0.1f, fell >= 0.001f * size);
            var good = !(isTwice || isFewer || isEarly || isLate || isFall);
            runs++;
            (right, twice, fewer, early, late, falls) = (right + (good ? 1 : 0), twice + (isTwice ? 1 : 0), fewer + (isFewer ? 1 : 0), early + (isEarly ? 1 : 0), late + (isLate ? 1 : 0), falls + (isFall ? 1 : 0));
            var (wasTilt, wasUnder) = (byTilt.GetValueOrDefault(tilt), byUnder.GetValueOrDefault(under));
            (byTilt[tilt], byUnder[under]) = ((wasTilt.Right + (good ? 1 : 0), wasTilt.Of + 1), (wasUnder.Right + (good ? 1 : 0), wasUnder.Of + 1));
            if (list && !good)
            {
                Console.WriteLine(FormattableString.Invariant($"  {under * 100f,4:F1} cm under, {shallow * 100f,4:F1} cm short to {-deep * 100f,4:F1} cm past, plug {tilt,3:F0} degrees up, {fps,3:F0} fps, size {size:F1}, strokes of {seconds:F1} s: told {told} of {strokes}")
                                  + (told > 0 ? FormattableString.Invariant($", {soonest * 1000f:F0} to {latest * 1000f:F0} ms after the turn") : string.Empty) + FormattableString.Invariant($", fell {fell * 1000f:F1} mm"));
            }
        }

        Console.WriteLine(FormattableString.Invariant($"strokes by the entrance's level: {right} of {runs} runs tell each stroke once, within 100 ms after the base turns, and never fall 1 mm while it comes in"));
        Console.WriteLine(FormattableString.Invariant($"  of the others: {twice} tell more than there are, {fewer} fewer, {early} one before the base turns, {late} one 100 ms or more after, {falls} fall 1 mm or more (one run may be several of these)"));
        Console.WriteLine("  right by how far the plug points up from its travel: " + string.Join(", ", byTilt.Select(p => FormattableString.Invariant($"{p.Key:F0} degrees {p.Value.Right} of {p.Value.Of}"))));
        Console.WriteLine("  right by how far under the entrance the way leads: " + string.Join(", ", byUnder.Select(p => FormattableString.Invariant($"{p.Key * 100f:F1} cm {p.Value.Right} of {p.Value.Of}"))));
        return right == runs ? 0 : 1;
    }

    /// <summary> The hips' own rocking is a stroke as any other, also where it takes the base past the entrance: the pose stands still, the depth never falls while the
    /// hips still push in, and each rock is told and lands once. With the way leading under the entrance, and in line with it on small bodies, where "close to the
    /// entrance" is less far. What this guards is that the push is no part of the line, nor of what counts as past: with the push in either, each rock is told twice. </summary>
    private static void RocksPastTheEntrance(T t)
    {
        foreach (var (what, under, gap, size) in new[] { ("its way 3 cm under the entrance, the base 5 mm past it", 0.03f, -0.005f, 1f), ("in line with it and level, on bodies drawn at 0.7 of the usual size", 0f, 0f, 0.7f) })
        {
            using var s = Taken(Stance.BentOver, (_, b) => b.Setup.Reacts = false, size: size);
            const float fps = 60f;
            const int rocks = 6;
            var aside = -Vector3.UnitY * under;

            // To where the pose stands still, too slowly to be a stroke or to count as the way the two go.
            for (var k = 1; k <= 360; k++)
            {
                s.Put(0.10f + (gap - 0.10f) * k / 360f, aside * (k / 360f));
                s.World.Frame(1f / fps);
            }

            var frames = (int)MathF.Round(1.6f * fps);
            var (told, landed, fell, top, pushWas, most) = (0, 0, 0f, float.MinValue, 0f, 0f);
            for (var k = 0; k < rocks * frames; k++)
            {
                var push = IntimateState.RockDepth * (0.5f - 0.5f * MathF.Cos(2f * MathF.PI * (k + 1) / frames));
                s.A.Climax = new ClimaxBody { Gives = true, Shown = 1f, Rock = push };
                s.Put(gap, aside);
                s.World.Frame(1f / fps);
                if (s.E.Hit > 0f)
                    told++;
                landed += s.World.Engine.Impacts.Count;

                // While the hips push in: how far the depth is below the deepest it was on this way in.
                top = push > pushWas ? MathF.Max(top, s.E.PoseDepth) : float.MinValue;
                if (push > pushWas)
                    fell = MathF.Max(fell, top - s.E.PoseDepth);
                (pushWas, most) = (push, MathF.Max(most, -s.E.PoseShort));
            }

            t.Check($"past the entrance, the hips' own rocking on a still pose, {what}: the push takes the base {most * 100f:F1} cm past, while the hips push in the depth never falls "
                    + $"({fell * 1000f:F1} mm at the most), and {rocks} rocks are told as {told} and land as {landed} hits",
                most > 0.02f && fell < 0.001f && told == rocks && landed == rocks);
        }
    }

    /// <summary> While the two rest after a climax the hips of the one whose plug is in draw back a little and come in again, every couple of seconds, by the round's own time. What
    /// is in slides out by it and in again: the other one does not go along with it, and it is no stroke, so nothing lands for it. Never in one frame, at any frame rate; nothing of
    /// it for a plug kept out, with no rest told, or through a one-off emote; and gone softly once the two go on. </summary>
    private static void TheRestThrustsALittle(T t)
    {
        foreach (var (stance, how) in new[] { (Stance.BentOver, "bent over"), (Stance.OnBack, "on the back") })
        {
            foreach (var fps in new[] { 30f, 60f, 144f })
            {
                // "Body reacts" is on for both: pressed into each other like this the hips of the one who takes it go along with every stroke.
                using var s = Taken(stance);
                var plug = s.A.Plugs[0];
                s.Hold(s.Skin - 0.01f, (int)(2.5f * fps), fps);
                var (still, hipsStill) = (plug.Depth, s.Went("j_kosi"));
                float Base() => Vector3.Dot(s.Giver.WorldNow(plug.Names[0]) - s.Entrance, s.Way);
                var baseStill = Base();

                // Each turn of it: how far the plug's own depth and the base as it is drawn go, from where to where.
                const int Turns = 6;
                var (depths, shows) = (new (float Low, float High)[Turns], new (float Low, float High)[Turns]);
                Array.Fill(depths, (float.MaxValue, float.MinValue));
                Array.Fill(shows, (float.MaxValue, float.MinValue));
                var (told, went, fastest, was, deepest) = (0, 0f, 0f, baseStill, float.MinValue);
                void Rest(float seconds, float from, bool spent, bool counts)
                {
                    for (var k = 0; k < (int)(seconds * fps); k++)
                    {
                        var rested = from + (k + 1) / fps;
                        foreach (var member in new[] { s.A, s.B })
                            (member.Spent, member.SpentTime, member.Climax) = (spent, 1f, new ClimaxBody { Gives = ReferenceEquals(member, s.A), Shown = 1f, RestFor = spent ? rested : 0f });
                        s.Hold(s.Skin - 0.01f, 1, fps);
                        var shown = Base();
                        (fastest, was) = (MathF.Max(fastest, MathF.Abs(shown - was) * fps), shown);
                        told += s.E.Hit > 0f ? 1 : 0;
                        told += s.World.Engine.Impacts.Count;
                        went = MathF.Max(went, MathF.Abs(s.Went("j_kosi") - hipsStill));
                        deepest = MathF.Max(deepest, shown);
                        if (!counts)
                            continue;
                        var turn = Math.Min((int)((rested - 0.5f / fps) / 2.4f), Turns - 1);
                        (depths[turn], shows[turn]) = ((MathF.Min(depths[turn].Low, plug.Depth), MathF.Max(depths[turn].High, plug.Depth)), (MathF.Min(shows[turn].Low, shown), MathF.Max(shows[turn].High, shown)));
                    }
                }

                // The first of the turns is the one it comes in over. A plug that is in all the way is no deeper for a base pressed on past that, so by its own depth it
                // goes less far than its base does by what the two are pressed into each other.
                Rest(Turns * 2.4f, 0f, true, true);
                var (byBase, byDepth) = (shows.Skip(1).Select(v => v.High - v.Low).ToArray(), depths.Skip(1).Select(v => v.High - v.Low).ToArray());
                t.Check($"rest, {how} at {fps:F0} fps: pressed 1 cm into each other and resting, the base goes back and in again by {byBase.Min() * 1000f:F1} to {byBase.Max() * 1000f:F1} mm each 2.4 s "
                        + $"(of {LinkEngine.RestThrust * 1000f:F0} at the most; {byDepth.Min() * 1000f:F1} to {byDepth.Max() * 1000f:F1} by the plug's own depth, {(shows[0].High - shows[0].Low) * 1000f:F1} as it comes in), "
                        + $"never deeper than it rests ({(deepest - baseStill) * 1000f:F2} mm), the other one's hips stay ({went * 1000f:F2} mm), nothing lands for it ({told}), and the base never goes faster than {fastest * 100f:F1} cm/s",
                    byBase.Min() > 0.012f && byBase.Max() <= LinkEngine.RestThrust + 0.001f && byDepth.Min() > 0.004f && deepest - baseStill < 0.0015f && went < 0.0015f && told == 0 && fastest < 0.06f);

                // Going on from it: back to where it was, softly.
                (fastest, was) = (0f, Base());
                Rest(1.5f, Turns * 2.4f, false, false);
                t.Check($"rest, {how} at {fps:F0} fps: once the two go on it is back where it was ({(Base() - baseStill) * 1000f:F2} mm off, {(plug.Depth - still) * 1000f:F2} mm by its depth), at {fastest * 100f:F1} cm/s at the most",
                    MathF.Abs(Base() - baseStill) < 0.0008f && MathF.Abs(plug.Depth - still) < 0.0015f && fastest < 0.085f && s.A.React.RestBack == 0f);
            }
        }

        // Only just in, it is drawn back by less: it stays in through every turn, and counts as in all the while, so nothing is told of a coming out and a going in.
        // At 1.8 cm the drawing back takes it under what counts as in by itself (1.5 cm, or a tenth of its length): the hips' own small movement is not counted there.
        foreach (var aim in new[] { 0.03f, 0.018f })
        {
            using var s = Taken(Stance.BentOver);
            var plug = s.A.Plugs[0];
            s.Hold(0.10f, 150);
            var gap = 0.10f + plug.Depth - aim;
            s.Ease(gap);
            s.Hold(gap, 150);
            var (deep, least, most, kept, counts, under) = (s.E.PoseDepth, float.MaxValue, 0f, true, true, false);
            for (var k = 0; k < 720; k++)
            {
                foreach (var member in new[] { s.A, s.B })
                    (member.Spent, member.SpentTime, member.Climax) = (true, 1f, new ClimaxBody { Gives = ReferenceEquals(member, s.A), Shown = 1f, RestFor = (k + 1) / 60f });
                s.Hold(gap, 1);
                (least, most) = (MathF.Min(least, plug.Depth), MathF.Max(most, s.A.React.RestBack));
                kept &= ReferenceEquals(plug.Target, s.Socket) && plug.Weight > 0.98f;
                counts &= LinkEngine.IntimateLinkOf(s.A) is { In: true, Gives: true, Outside: false } && LinkEngine.IntimateLinkOf(s.B) is { In: true, Gives: false } && LinkEngine.GivesInto(s.A, s.B);
                under |= !IntimateWatch.CountsAsIn(s.E.Depth, s.E.Length, s.E.Strength);
            }

            t.Check($"rest, only {aim * 100f:F1} cm in: {deep * 100f:F1} cm deep by the pose, the hips draw back by {most * 1000f:F1} mm at the most, no more than {LinkEngine.RestThrustOfDepth:F2} of that, "
                    + $"it stays in through every turn ({least * 100f:F1} cm at the least, in all the while: {kept}) and counts as in all the while ({counts}"
                    + $"{(under ? ", though by its depth alone it would not at the far end of each turn" : string.Empty)})",
                MathF.Abs(deep - aim) < 0.012f && most > 0.003f && most <= LinkEngine.RestThrustOfDepth * deep + 5e-4f && least > deep * (1f - LinkEngine.RestThrustOfDepth) - 0.004f && least > 0.004f
                && kept && counts && (aim > 0.02f || under));
        }

        // Each in the other: who gives is the deeper one, and stays so while that one's hips draw back, though its own plug is then the less deep of the two for a moment.
        {
            using var s = Taken(Stance.BentOver);
            s.Hold(s.Skin - 0.01f, 150);
            var theirs = new PlugState(s.B, new PlugSetup());
            var own = new SocketState(s.A, new SocketSetup());
            s.B.Plugs.Add(theirs);
            s.A.Sockets.Add(own);
            (theirs.Solved, theirs.Weight, theirs.Target) = (true, 1f, own);
            (own.Enter.Plug, own.Enter.Depth, own.Enter.Length, own.Enter.Strength, own.Enter.Light) = (theirs, 0.075f, 0.15f, 1f, false);
            bool Leads() => LinkEngine.IntimateLinkOf(s.A) is { In: true, Gives: true } && LinkEngine.IntimateLinkOf(s.B) is { In: true, Gives: false };
            (s.E.Depth, s.E.Length, s.E.Strength) = (0.080f, 0.15f, 1f);
            var before = Leads();
            // Its hips have drawn back by 8 mm: its own plug is 7.2 cm deep now, the other one's 7.5.
            (s.E.Depth, s.A.React.RestBack) = (0.072f, 0.008f);
            var (during, record) = (Leads(), LinkEngine.IntimateLinkOf(s.A).Depth);
            // The same depths without any drawing back: there the other one is the deeper, and gives.
            s.A.React.RestBack = 0f;
            var plain = LinkEngine.IntimateLinkOf(s.A) is { In: true, Gives: false } && LinkEngine.IntimateLinkOf(s.B) is { In: true, Gives: true };
            // What is out stays out, however far the hips are back.
            (s.E.Depth, own.Enter.Depth, s.A.React.RestBack) = (0f, 0f, 0.02f);
            var outStays = !LinkEngine.IntimateLinkOf(s.A).In && !LinkEngine.GivesInto(s.A, s.B);
            s.A.React.RestBack = 0f;
            s.B.Plugs.Remove(theirs);
            s.A.Sockets.Remove(own);
            t.Check($"rest, each in the other: the deeper one gives ({before}) and still does while its hips are back by 8 mm and its own plug is the less deep one for that ({during}, told as {record * 100f:F1} cm deep, "
                    + $"as it is); with no drawing back the same depths have the other one give ({plain}); and what is out stays out however far the hips are back ({outStays})",
                before && during && MathF.Abs(record - 0.072f) < 1e-5f && plain && outStays);
        }

        // Nothing of it where no rest is told (a round from before this), for a plug that is kept out, or through a one-off emote.
        foreach (var (what, set) in new (string, Action<AlongScene>)[]
                 {
                     ("with no rest told by the round", s => s.A.Climax = new ClimaxBody { Gives = true, Shown = 1f }),
                     ("for the one who takes it", s => (s.A.Climax, s.B.Climax) = (new ClimaxBody { Shown = 1f, RestFor = 5f }, new ClimaxBody { Gives = true, Shown = 1f, RestFor = 5f })),
                     ("for a plug kept out", s => s.A.KeepOut = s.B),
                     ("through a one-off emote", s => s.A.Emoting = true),
                     ("on a body that takes no part in adult content", s => s.A.NoAdult = true),
                 })
        {
            using var s = Taken(Stance.BentOver);
            s.Hold(s.Skin - 0.01f, 150);
            var most = 0f;
            for (var k = 0; k < 480; k++)
            {
                foreach (var member in new[] { s.A, s.B })
                    (member.Spent, member.SpentTime, member.Climax) = (true, 1f, new ClimaxBody { Gives = ReferenceEquals(member, s.A), Shown = 1f, RestFor = (k + 1) / 60f });
                set(s);
                s.Hold(s.Skin - 0.01f, 1);

                // The first second is what it takes to come out, or for the emote to take the body over.
                if (k >= 60)
                    most = MathF.Max(most, s.A.React.RestBack);
            }

            t.Check($"rest, {what}: the hips draw back by nothing ({most * 1000f:F2} mm)", most < 1e-4f);
        }
    }

    /// <summary> A skin of two flat pieces behind a body bent over: its buttocks, so far before the entrance toward whoever stands behind it, and something further out still, carried by the bone named. </summary>
    private static WholeSkin SkinBehind(PoseEditor editor, Vector3 entrance, float butt, float further, string carriedBy)
    {
        var points = new List<(string Bone, Vector3 At, Vector3 Out)>();
        for (var x = -6; x <= 6; x++)
        {
            for (var y = -4; y <= 4; y++)
                points.Add(("j_kosi", entrance + new Vector3(0.012f * x, 0.012f * y, -butt), -Vector3.UnitZ));
        }

        for (var x = -2; x <= 2; x++)
        {
            for (var y = -2; y <= 2; y++)
                points.Add((carriedBy, entrance + new Vector3(0.012f * x, 0.012f * y, -further), -Vector3.UnitZ));
        }

        return RealSkinTests.Make(editor, points);
    }

    /// <summary> With the real skin read, how near goes by that skin; and a tail hanging before the entrance is none of it. </summary>
    private static void LooseIsNoSkin(T t)
    {
        (float Out, bool Real, string Said) Stands(string carriedBy)
        {
            using var s = Taken(Stance.BentOver, (_, b) => b.Setup.Reacts = false);
            s.World.Engine.KeepToRealSkin = true;
            WholeSkin? skin = null;
            s.World.BeforeStep = () =>
            {
                if (skin == null && s.World.Editors[1].Ready)
                    s.B.Surface = new BodySurface { WholeSkin = skin = SkinBehind(s.World.Editors[1], s.Entrance, 0.03f, 0.12f, carriedBy) };
            };
            s.Hold(0.10f, 90);
            var stands = s.E.SkinOut;
            s.Stroke(stands, stands + 0.03f, 0.4f, 3);
            return (stands, s.E.SkinReal, s.World.Notes.LastOrDefault(n => n.Contains("lands in") && n.Contains("with its strokes")) ?? string.Empty);
        }

        var tail = Stands("n_sippo_b");
        var flesh = Stands("j_kosi");
        t.Check($"hits by the real skin: the buttocks stand 3 cm out before the entrance and that is where the skins meet ({tail.Out * 100f:F1} cm, by the real skin: {tail.Real}); a tail hanging 12 cm out is none of it, "
                + $"while the same carried by the hips is ({flesh.Out * 100f:F1} cm)",
            tail.Real && MathF.Abs(tail.Out - 0.03f) < 0.004f && flesh.Real && MathF.Abs(flesh.Out - 0.12f) < 0.004f);
        t.Check($"hits by the real skin: and the log says it goes by that: \"{tail.Said}\"", tail.Said.Contains("by the real skin") && tail.Said.Contains("the skins came together"));
    }

    // ---- it goes along --------------------------------------------------------------------------------------------------------------------------------------

    /// <summary> The hips of the one who takes it go with the stroke: a little by how much of the plug is in, most of it from where the two bodies press, never further than they may,
    /// and back a bit past where they were as the plug draws out. </summary>
    private static void HipsGoAlong(T t)
    {
        using var s = Taken(Stance.BentOver, (_, b) => b.Setup.Jiggles = false);
        var (taker, b) = (s.Taker, s.B);
        s.Hold(s.Skin + 0.04f, 150);
        var (entry, byEntry) = (s.E.PoseEntry, s.Went("j_kosi"));

        s.Glide(s.Skin + 0.04f, s.Skin - In, 60);
        s.Hold(s.Skin - In, 150);
        var pressed = s.Went("j_kosi");
        var off = SceneKit.Off(taker, "j_kosi");
        t.Check($"goes along: held with the skins 4 cm apart and {entry * 100f:F0} % of the plug in, the hips are {Mm(byEntry)} mm along; pressed {Cm(In)} cm into each other they are {Mm(pressed)} mm along, {LinkEngine.AlongMost * 1000f:F0} at the most",
            byEntry > 0.0005f && byEntry < LinkEngine.AlongByEntry * LinkEngine.AlongMost + 0.0005f && pressed > byEntry * 3f && pressed > 0.015f && pressed <= LinkEngine.AlongMost + 1e-4f);
        t.Check($"goes along: along the way the stroke comes and no other ({Mm((off - s.Way * pressed).Length())} mm beside it), as far as the engine means them to ({Mm(b.Along.Length())} mm)",
            (off - s.Way * pressed).Length() < 0.001f && MathF.Abs(b.Along.Length() - pressed) < 0.0005f);

        // Held still, nothing chases anything: the strokes are told by where the animation has the two, and the hips stand.
        var (steady, was) = (0f, off);
        s.Hold(s.Skin - In, 120, each: _ =>
        {
            var now = SceneKit.Off(taker, "j_kosi");
            (steady, was) = (MathF.Max(steady, (now - was).Length()), now);
        });
        t.Check($"goes along: held there the hips stand still ({steady * 1e6f:F1} thousandths of a mm a frame at the most), and the plug's base counts as {Cm(-s.E.SkinsApart)} cm into the skin, as the animation has it, not {Cm(-s.E.SkinsApart - pressed)}",
            steady < 2e-5f && MathF.Abs(s.E.SkinsApart + In) < 0.001f && MathF.Abs(s.E.PoseShort - (s.Skin - In)) < 0.001f);

        // Drawn out fast, they come back a bit past where they then come to rest, and settle there.
        var (least, last) = (float.MaxValue, 0f);
        s.Glide(s.Skin - In, 0.11f, 12, each: _ => least = MathF.Min(least, s.Went("j_kosi")));
        s.Hold(0.11f, 120, each: _ => (least, last) = (MathF.Min(least, s.Went("j_kosi")), s.Went("j_kosi")));
        t.Check($"goes along: as the plug draws out fast the hips come back and spring {Mm(last - least)} mm past where they then come to rest, {Mm(last)} mm along with what is left of it in ({Mm(least)} mm at the furthest back)",
            last - least > 0.001f && last - least < 0.012f && last > 0.0005f && last < 0.004f);

        s.Glide(0.11f, 0.50f, 45);
        s.Hold(0.50f, 150);
        var untouched = taker.PoseIsUntouched(out var what);
        t.Check($"goes along: with the plug gone all is as the animation has it again ({(untouched ? "untouched" : what)}), and the log said that the hips went and that they are still",
            untouched && b.Along == Vector3.Zero && s.World.Notes.Any(n => n.Contains("Brio: the hips go along with the strokes")) && s.World.Notes.Any(n => n.Contains("Brio: the hips are still again")));

        using var far = Taken(Stance.BentOver, (_, b) => (b.Setup.Jiggles, b.Setup.ReactStrength) = (false, CharacterSetup.MaxReactStrength));
        far.Glide(0.10f, far.Skin - 0.08f, 60);
        far.Hold(far.Skin - 0.08f, 150);
        var furthest = far.Went("j_kosi");
        t.Check($"goes along: with \"Body reacts\" as strong as it goes and the two pressed 8 cm into each other, {Mm(furthest)} mm and never further than {LinkEngine.AlongMostEver * 1000f:F0}",
            furthest > LinkEngine.AlongMost && furthest <= LinkEngine.AlongMostEver + 1e-4f);
    }

    /// <summary> Back and shoulders follow the hips a moment later, and the head a moment after them; held still, all are where the hips are. A back pushed across leans for being
    /// behind; one pushed along its own length, as bent over or on all fours, gives in its length; the head nods either way. </summary>
    private static void BackAndHeadComeAfter(T t)
    {
        foreach (var stance in new[] { Stance.BentOver, Stance.AllFours, Stance.Standing })
        {
            using var s = Taken(stance, (_, b) => b.Setup.Jiggles = false);
            var taker = s.Taker;
            var frames = 48;
            var (lean, gave, neck) = (new float[frames], new float[frames], new float[frames]);
            var watch = new Steps(taker, ("j_kao", 0), ("j_sebo_c", 0), ("j_kosi", 0));

            // The back against the belly and the neck against the shoulders, about the body's own side: so what "Body reacts" does with the hips besides is none of it.
            s.Stroke(s.Skin - In, s.Skin + 0.04f, 0.8f, 5, each: k =>
            {
                watch.Sample();
                if (k >= 4 * frames)
                    (lean[k - 4 * frames], gave[k - 4 * frames], neck[k - 4 * frames]) = (Nodded(taker, "j_sebo_a", "n_hara"), Gave(taker, "j_sebo_c", "j_sebo_a") * 1000f, Nodded(taker, "j_kubi", "j_sebo_c"));
            });

            // One way while the hips go in, the other while they come out: at each of the two the head is furthest behind a moment after the back is.
            int After(int later, int sooner) => ((later - sooner) % frames + frames) % frames;
            var back = lean.Max() - lean.Min() > (gave.Max() - gave.Min()) * 0.1f ? lean : gave;
            var (backLow, backHigh) = (Array.IndexOf(back, back.Min()), Array.IndexOf(back, back.Max()));
            var (neckLow, neckHigh) = (Array.IndexOf(neck, neck.Min()), Array.IndexOf(neck, neck.Max()));
            var later = (After(neckLow, backLow), After(neckHigh, backHigh));
            if (later.Item1 > frames / 4 || later.Item2 > frames / 4)
                later = (After(neckLow, backHigh), After(neckHigh, backLow));

            s.Hold(s.Skin + 0.04f, 150);
            var (stillLean, stillGave, stillNeck) = (Nodded(taker, "j_sebo_a", "n_hara"), Gave(taker, "j_sebo_c", "j_sebo_a") * 1000f, Nodded(taker, "j_kubi", "j_sebo_c"));
            var how = stance switch { Stance.BentOver => "bent over", Stance.AllFours => "on all fours, pushed along its spine", _ => "standing, pushed across it" };
            var leans = lean.Min() < -0.2f && lean.Max() > 0.2f;
            var gives = gave.Min() < -1f && gave.Max() > 1f;
            t.Check($"comes after, {how}: over a stroke the back leans {lean.Min():F2} to {lean.Max():F2} degrees for being behind the hips and gives {gave.Min():F1} to {gave.Max():F1} mm in its length, the neck nods {neck.Min():F2} to {neck.Max():F2} degrees; "
                    + $"the head is furthest behind {later.Item1} and {later.Item2} frames after the back is; held still all are as the animation has them ({stillLean:F3} degrees, {stillGave:F2} mm, {stillNeck:F3} degrees)",
                (stance == Stance.Standing ? leans && !gives : stance == Stance.AllFours ? gives : leans && gives)
                && lean.Min() >= -4.01f && lean.Max() <= 4.01f && gave.Min() >= -12.01f && gave.Max() <= 12.01f && neck.Min() < -0.1f && neck.Max() > 0.1f && neck.Min() >= -2.51f && neck.Max() <= 2.51f
                && later.Item1 is >= 1 and <= 10 && later.Item2 is >= 1 and <= 10 && MathF.Abs(stillLean) < 0.01f && MathF.Abs(stillGave) < 0.05f && MathF.Abs(stillNeck) < 0.01f);
            t.Check($"comes after, {how}: no jolt in it: the hips, the shoulders and the head move {watch.Most * 1000f:F2} mm a frame at the most, their pace changing by {watch.MostKick * 1000f:F2} mm ({watch.KickWhere})",
                watch.Most < 0.004f && watch.MostKick < 0.0015f);
        }
    }

    /// <summary> Feet stay; knees that carry the body stay on the ground; hands on the ground stay. So the knees of a body on its feet give, and its elbows where its hands are down. </summary>
    private static void WhatCarriesStays(T t)
    {
        foreach (var stance in new[] { Stance.Standing, Stance.BentOver, Stance.AllFours })
        {
            using var s = Taken(stance, (_, b) => b.Setup.Jiggles = false);
            var taker = s.Taker;
            var (hips, ankles, toes, knees, wrists, shoulders, elbows) = (0f, 0f, 0f, 0f, 0f, 0f, 0f);
            s.Stroke(s.Skin - In, s.Skin + 0.04f, 0.8f, 4, each: _ =>
            {
                hips = MathF.Max(hips, SceneKit.Off(taker, "j_kosi").Length());
                foreach (var side in new[] { "l", "r" })
                {
                    ankles = MathF.Max(ankles, LegOff(taker, "j_asi_d", side));
                    toes = MathF.Max(toes, LegOff(taker, "j_asi_e", side));
                    knees = MathF.Max(knees, LegOff(taker, "j_asi_b", side));
                    wrists = MathF.Max(wrists, SceneKit.Off(taker, $"j_te_{side}").Length());
                    shoulders = MathF.Max(shoulders, SceneKit.Off(taker, $"j_ude_a_{side}").Length());
                    elbows = MathF.Max(elbows, SceneKit.Off(taker, $"j_ude_b_{side}").Length());
                }
            });

            var feet = $"the hips go {Mm(hips)} mm while the ankles stay within {Mm(ankles)} mm and the toes within {Mm(toes)}";
            if (stance == Stance.AllFours)
            {
                t.Check($"what carries stays, on all fours: {feet}; the knees stay on the ground ({Mm(knees)} mm) and so do the hands ({Mm(wrists)} mm) while the shoulders go {Mm(shoulders)} mm, so the elbows give ({Mm(elbows)} mm)",
                    hips > 0.012f && ankles < 0.0015f && toes < 0.003f && knees < 0.003f && wrists < 0.003f && shoulders > 0.008f && elbows > 0.001f);
            }
            else
            {
                t.Check($"what carries stays, {(stance == Stance.Standing ? "standing" : "bent over")}: {feet}; the knees give ({Mm(knees)} mm), and hands that are on nothing go with the body ({Mm(wrists)} mm, the shoulders {Mm(shoulders)})",
                    hips > 0.012f && ankles < 0.0015f && toes < 0.003f && knees > 0.002f && knees < hips && wrists > shoulders * 0.5f);
            }
        }
    }

    /// <summary> Legs as they stand. A body that is held up, its feet in the air, takes its legs along: nothing is under them to stay on. One that stands in a stride leans into the
    /// foot before it, the knee there giving, and the knee behind is never pulled straight for it. With both knees locked nothing gives, so the hips stay rather than a knee
    /// snapping out. </summary>
    private static void LegsAsTheyStand(T t)
    {
        using (var held = Taken(Stance.HeldUp, (_, b) => b.Setup.Jiggles = false))
        {
            var (hips, behind, bends) = (0f, 0f, 0f);
            held.Stroke(held.Skin - In, held.Skin + 0.04f, 0.8f, 4, each: _ =>
            {
                hips = MathF.Max(hips, held.Went("j_kosi"));
                foreach (var side in new[] { "l", "r" })
                {
                    behind = MathF.Max(behind, MathF.Abs(held.Went("j_kosi") - held.Went($"j_asi_d_{side}")));
                    bends = MathF.Max(bends, MathF.Abs(KneeBend(held.Taker, side) - KneeBend(held.Taker, side, animated: true)));
                }
            });
            t.Check($"legs as they stand, held up with the feet in the air: the hips go {Mm(hips)} mm along and the feet with them, within {Mm(behind)} mm, and no knee bends for it ({bends:F2} degrees)",
                hips > 0.012f && behind < 0.004f && bends < 0.5f);
        }

        foreach (var locked in new[] { false, true })
        {
            using var s = Taken(locked ? Stance.StrideLocked : Stance.Stride, (_, b) => b.Setup.Jiggles = false);
            var taker = s.Taker;
            var (hips, sank, ankles, gave, straightest) = (0f, 0f, 0f, 0f, float.MaxValue);
            var (front, behind) = (KneeBend(taker, "l", animated: true), KneeBend(taker, "r", animated: true));
            var watch = new Steps(taker, ("j_kosi", 0), ("j_asi_b_l", 0), ("j_asi_b_r", 0));
            s.Stroke(s.Skin - In, s.Skin + 0.04f, 0.8f, 4, each: _ =>
            {
                hips = MathF.Max(hips, s.Went("j_kosi"));
                sank = MathF.Max(sank, -SceneKit.Off(taker, "j_kosi").Y);
                foreach (var side in new[] { "l", "r" })
                    ankles = MathF.Max(ankles, LegOff(taker, "j_asi_d", side));
                gave = MathF.Max(gave, KneeBend(taker, "l") - front);
                straightest = MathF.Min(straightest, KneeBend(taker, "r"));
                watch.Sample();
            });

            var smooth = $"the hips and the knees change their pace by {watch.MostKick * 1000f:F2} mm a frame at the most ({watch.KickWhere})";
            if (locked)
            {
                t.Check($"legs as they stand, in a stride with both knees locked ({front:F1} and {behind:F1} degrees): nothing can give, so the hips stay ({Mm(hips)} mm along) rather than a knee snapping out: "
                        + $"the knee before bends {gave:F2} degrees more, the one behind is no straighter than {straightest:F1}, the ankles stay within {Mm(ankles)} mm; {smooth}",
                    hips < 0.006f && gave < 2f && straightest > behind - 0.5f && ankles < 0.0015f && watch.MostKick < 0.0015f);
            }
            else
            {
                t.Check($"legs as they stand, in a stride with the knees a little bent ({front:F1} and {behind:F1} degrees): the hips go {Mm(hips)} mm along and sink {Mm(sank)} mm into the foot before them, "
                        + $"the knee there bending {gave:F1} degrees more; the knee behind straightens to {straightest:F1} degrees and no further; the ankles stay within {Mm(ankles)} mm; {smooth}",
                    hips > 0.015f && sank > 0.001f && sank < hips && gave > 1f && straightest > 7.5f && straightest < behind - 1f && ankles < 0.0015f && watch.MostKick < 0.0025f);
            }
        }
    }

    /// <summary> Knees and arms as they are. Nobody kneels quite evenly: with one knee before the other and out to its side the hips still go along, and straight on, where
    /// two knees that each held their hip fast would turn them aside between them. Arms that are stretched out stay so and turn about their hands, where bent ones give in
    /// the elbow: no elbow flies out for a hand to stay. </summary>
    private static void KneesAndArmsAsTheyAre(T t)
    {
        var even = 0f;
        foreach (var stance in new[] { Stance.AllFours, Stance.AllFoursUneven })
        {
            using var s = Taken(stance, (_, b) => b.Setup.Jiggles = false);
            var taker = s.Taker;
            var (hips, aside, knees, ankles) = (0f, 0f, 0f, 0f);
            var watch = new Steps(taker, ("j_kosi", 0), ("j_asi_b_l", 0), ("j_asi_b_r", 0));
            s.Stroke(s.Skin - In, s.Skin + 0.04f, 0.8f, 4, each: _ =>
            {
                var off = SceneKit.Off(taker, "j_kosi");
                hips = MathF.Max(hips, Vector3.Dot(off, s.Way));
                aside = MathF.Max(aside, MathF.Abs(Vector3.Dot(off, Vector3.UnitX)));
                foreach (var side in new[] { "l", "r" })
                {
                    knees = MathF.Max(knees, LegOff(taker, "j_asi_b", side));
                    ankles = MathF.Max(ankles, LegOff(taker, "j_asi_d", side));
                }

                watch.Sample();
            });

            if (stance == Stance.AllFours)
            {
                even = hips;
                continue;
            }

            t.Check($"knees as they are: kneeling with one knee 12 degrees before the hips and out to its side and the other 12 behind, the hips go {Mm(hips)} mm along ({Mm(even)} with the knees even) and {Mm(aside)} mm to a side; "
                    + $"the knees stay within {Mm(knees)} mm and the ankles within {Mm(ankles)}; the hips and the knees change their pace by {watch.MostKick * 1000f:F2} mm a frame at the most ({watch.KickWhere})",
                even > 0.015f && hips > even * 0.55f && aside < 0.005f && knees < 0.008f && ankles < 0.0015f && watch.MostKick < 0.0015f);
        }

        foreach (var straight in new[] { false, true })
        {
            using var s = Taken(straight ? Stance.AllFoursStraight : Stance.AllFours, (_, b) => b.Setup.Jiggles = false);
            var taker = s.Taker;
            var was = ElbowBend(taker, "l", animated: true);
            var (shoulders, wrists, elbows, least, most) = (0f, 0f, 0f, was, was);
            var watch = new Steps(taker, ("j_ude_b_l", 0), ("j_ude_b_r", 0), ("j_te_l", 0), ("j_te_r", 0));
            s.Stroke(s.Skin - In, s.Skin + 0.04f, 0.8f, 4, each: _ =>
            {
                foreach (var side in new[] { "l", "r" })
                {
                    shoulders = MathF.Max(shoulders, SceneKit.Off(taker, $"j_ude_a_{side}").Length());
                    wrists = MathF.Max(wrists, SceneKit.Off(taker, $"j_te_{side}").Length());
                    elbows = MathF.Max(elbows, SceneKit.Off(taker, $"j_ude_b_{side}").Length());
                    (least, most) = (MathF.Min(least, ElbowBend(taker, side)), MathF.Max(most, ElbowBend(taker, side)));
                }

                watch.Sample();
            });

            var smooth = $"the elbows and the wrists change their pace by {watch.MostKick * 1000f:F2} mm a frame at the most ({watch.KickWhere})";
            if (straight)
            {
                t.Check($"arms as they are, on all fours with the arms stretched out ({was:F1} degrees in the elbow): the shoulders go {Mm(shoulders)} mm over the hands and the arms stay as they are for it ({least:F1} to {most:F1} degrees), "
                        + $"turning about the hands, which stay within {Mm(wrists)} mm as the shoulders sink a little; no elbow flies out for that ({Mm(elbows)} mm, about half the shoulders' way); {smooth}",
                    was < 3f && shoulders > 0.008f && most - least < 1f && wrists < 0.004f && elbows < shoulders * 0.75f && watch.MostKick < 0.0015f);
            }
            else
            {
                t.Check($"arms as they are, on all fours with the elbows bent ({was:F1} degrees): the shoulders go {Mm(shoulders)} mm over the hands, which stay within {Mm(wrists)} mm, and the elbows give for it, bent {least:F1} to {most:F1} degrees; {smooth}",
                    was > 10f && shoulders > 0.008f && wrists < 0.0015f && most - least > 0.5f && watch.MostKick < 0.0015f);
            }
        }
    }

    /// <summary> Hold on: a hand the user has put on a table stays there while the hips go, and its arm gives with the pace. </summary>
    private static void PlacedHandStays(T t)
    {
        using var s = Taken(Stance.BentOver, (_, b) => (b.Setup.Jiggles, b.IsLocal) = (false, true), hands: true);
        s.World.Engine.AllowActs = true;
        var (taker, b) = (s.Taker, s.B);
        var hand = StrokeTests.HandOf(b, right: true);
        var table = taker.WorldNow("j_te_r") + new Vector3(0f, -0.04f, 0.03f);
        var ask = new ActAsk { Serial = 771001, Kind = ActKind.Hold, Target = s.World.Engine.Things, Spot = s.World.Engine.Thing, World = new WorldPlace(table, Vector3.UnitY, Vector3.Zero), Strength = 1f };
        hand.Asked = ask;
        s.Before = () => ask.Quiet = 0f;
        s.Hold(s.Skin + 0.06f, 150);
        var held = hand.Act is { Phase: ActPhase.Held };

        float Elbow(string side)
        {
            var (shoulder, elbow, wrist) = (taker.WorldNow($"j_ude_a_{side}"), taker.WorldNow($"j_ude_b_{side}"), taker.WorldNow($"j_te_{side}"));
            return DeformMath.AngleDegrees(shoulder - elbow, wrist - elbow);
        }

        var (wristWas, shoulderWas, otherWas) = (taker.WorldNow("j_te_r"), taker.WorldNow("j_ude_a_r"), taker.WorldNow("j_te_l"));
        var (wrist, shoulder, other, lost) = (0f, 0f, 0f, 0);
        var (least, most) = (Elbow("r"), Elbow("r"));
        s.Stroke(s.Skin - In, s.Skin + 0.06f, 0.8f, 4, each: _ =>
        {
            wrist = MathF.Max(wrist, Vector3.Distance(taker.WorldNow("j_te_r"), wristWas));
            shoulder = MathF.Max(shoulder, Vector3.Distance(taker.WorldNow("j_ude_a_r"), shoulderWas));
            other = MathF.Max(other, Vector3.Distance(taker.WorldNow("j_te_l"), otherWas));
            (least, most) = (MathF.Min(least, Elbow("r")), MathF.Max(most, Elbow("r")));
            lost += hand.Act is { Phase: ActPhase.Held } ? 0 : 1;
        });
        t.Check($"hold on: a hand put on a table (held: {held}) stays on it through four strokes ({Mm(wrist)} mm, never let go: {lost == 0}) while its shoulder goes {Mm(shoulder)} mm, so the arm gives with the pace: the elbow opens and closes by {most - least:F1} degrees; "
                + $"the other hand, on nothing, goes {Mm(other)} mm with the body",
            held && lost == 0 && wrist < 0.004f && shoulder > 0.01f && most - least > 1f && other > 0.008f);
    }

    // ---- by how one is ----------------------------------------------------------------------------------------------------------------------------------------

    /// <summary> Up on its legs, standing or bent over, a body goes along all the way; on all fours nearly; lying, hardly at all. </summary>
    private static void ByHowTheBodyIs(T t)
    {
        float Stands(Stance stance)
        {
            using var body = Posed(stance, Vector3.Zero, 0f);
            var world = new World();
            var me = world.Add(body, "Brio");
            var stands = float.NaN;
            world.AfterStep = () => stands = LinkEngine.StandsFor(me, world.Editors[0]);
            world.Run(2);
            return stands;
        }

        var (standing, bent, fours, back, prone) = (Stands(Stance.Standing), Stands(Stance.BentOver), Stands(Stance.AllFours), Stands(Stance.OnBack), Stands(Stance.Prone));
        t.Check($"by how one is: standing a body takes {standing * 100f:F0} % of it, bent over {bent * 100f:F0} %, on all fours {fours * 100f:F0} %, on its back with the legs up {back * 100f:F0} %, on its belly {prone * 100f:F0} %",
            standing > 0.99f && bent > 0.99f && fours is > 0.85f and <= 1f && MathF.Abs(back - LinkEngine.AlongLying) < 0.01f && MathF.Abs(prone - LinkEngine.AlongLying) < 0.01f);

        var went = new Dictionary<Stance, float>();
        foreach (var stance in new[] { Stance.Standing, Stance.BentOver, Stance.AllFours, Stance.OnBack })
        {
            using var s = Taken(stance, (_, b) => b.Setup.Jiggles = false);
            var most = 0f;
            s.Stroke(s.Skin - In, s.Skin + 0.04f, 0.8f, 4, each: _ => most = MathF.Max(most, s.Went("j_kosi")));
            went[stance] = most;
        }

        t.Check($"by how one is: the same strokes take the hips {Mm(went[Stance.Standing])} mm standing, {Mm(went[Stance.BentOver])} bent over, {Mm(went[Stance.AllFours])} on all fours and {Mm(went[Stance.OnBack])} lying on the back",
            went[Stance.Standing] > 0.015f && went[Stance.BentOver] > went[Stance.Standing] * 0.85f && went[Stance.AllFours] > went[Stance.Standing] * 0.75f
            && went[Stance.OnBack] > 0.0005f && went[Stance.OnBack] < went[Stance.Standing] * 0.3f);
    }

    /// <summary> Slow rocks, fast goes less far: the hips follow a slow stroke all the way, and a fast one is over before they get as far. </summary>
    private static void SlowRocksFastGoesLess(T t)
    {
        float Travel(float seconds, out float full)
        {
            using var s = Taken(Stance.BentOver, (_, b) => b.Setup.Jiggles = false);
            s.Glide(0.10f, s.Skin - In, 60);
            s.Hold(s.Skin - In, 120);
            var deep = s.Went("j_kosi");
            s.Glide(s.Skin - In, s.Skin + 0.04f, 60);
            s.Hold(s.Skin + 0.04f, 120);
            full = deep - s.Went("j_kosi");

            var frames = Math.Max(2, (int)MathF.Round(seconds * 60f));
            var (least, most) = (float.MaxValue, float.MinValue);
            s.Stroke(s.Skin - In, s.Skin + 0.04f, seconds, 5, each: k =>
            {
                if (k >= 3 * frames)
                    (least, most) = (MathF.Min(least, s.Went("j_kosi")), MathF.Max(most, s.Went("j_kosi")));
            });
            return most - least;
        }

        var (slow, usual, fast) = (Travel(2.4f, out var full), Travel(0.8f, out _), Travel(0.3f, out _));
        t.Check($"slow rocks, fast goes less far: between drawn out and pressed in the hips have {Mm(full)} mm to go; a stroke of 2.4 s takes them {Mm(slow)} mm, one of 0.8 s {Mm(usual)} mm, one of 0.3 s {Mm(fast)} mm",
            full > 0.012f && slow > full * 0.9f && slow < full * 1.12f && usual > full * 0.8f && fast < slow * 0.8f && fast > 0.002f);
    }

    // ---- the rules -------------------------------------------------------------------------------------------------------------------------------------------

    /// <summary> It goes by the depth the animation has, never by where the hips were moved to: with them going along and with nobody moving, the strokes are told the same. </summary>
    private static void ByThePoseAlone(T t)
    {
        (List<float> Depth, List<float> Hits, float Hips) Told(bool reacts)
        {
            using var s = Taken(Stance.BentOver, (a, b) => (a.Setup.Reacts, b.Setup.Reacts) = (reacts, reacts));
            var (depth, hits, hips) = (new List<float>(), new List<float>(), 0f);
            s.Stroke(s.Skin - In, s.Skin + 0.04f, 0.8f, 4, each: _ =>
            {
                depth.Add(s.E.PoseDepth);
                if (s.E.Hit > 0f)
                    hits.Add(s.E.Hit);
                hips = MathF.Max(hips, s.Went("j_kosi"));
            });
            return (depth, hits, hips);
        }

        var (along, still) = (Told(true), Told(false));
        var differs = along.Depth.Zip(still.Depth, (x, y) => MathF.Abs(x - y)).Max();
        var hitsDiffer = along.Hits.Count == still.Hits.Count ? along.Hits.Zip(still.Hits, (x, y) => MathF.Abs(x - y)).DefaultIfEmpty(0f).Max() : float.MaxValue;
        t.Check($"by the pose alone: with the hips going {Mm(along.Hips)} mm along and with nobody moving ({Mm(still.Hips)} mm), the depth the strokes are told by is the same ({differs * 1e6f:F1} thousandths of a mm apart at the most), "
                + $"and so is every hit ({along.Hits.Count} and {still.Hits.Count})",
            along.Hips > 0.012f && still.Hips == 0f && differs < 1e-5f && along.Hits.Count == 4 && hitsDiffer < 1e-4f);
    }

    /// <summary> No new switches: "Body reacts" is the push, "On thrusts" and the Jiggle card the jiggle; an emote of its own puts the hips back; the one who gives gets a small push back. </summary>
    private static void AlongSwitches(T t)
    {
        (int Hits, float Butt, float Hips, float Own, float OwnWay, int Late, float OwnButt) Run(Action<Member, Member>? setUp, float deep = -In)
        {
            using var s = Taken(Stance.BentOver, setUp);
            var (hits, butt, hips, own, ownWay, late, ownButt) = (0, 0f, 0f, 0f, 0f, 0, 0f);
            s.Stroke(s.Skin + deep, s.Skin + deep + 0.06f, 0.8f, 4, each: _ =>
            {
                hits += s.World.Engine.Impacts.Count;
                butt = MathF.Max(butt, (SceneKit.Off(s.Taker, "iv_shiri_l") - SceneKit.Off(s.Taker, "j_kosi")).Length());
                ownButt = MathF.Max(ownButt, (SceneKit.Off(s.Giver, "iv_shiri_l") - SceneKit.Off(s.Giver, "j_kosi")).Length());
                hips = MathF.Max(hips, s.Went("j_kosi"));
                own = MathF.Max(own, s.A.Along.Length());
                ownWay = MathF.Max(ownWay, Vector3.Dot(s.A.Along, s.Way));
                late = Math.Max(late, s.B.LateKicks.Count);
            });
            return (hits, butt, hips, own, ownWay, late, ownButt);
        }

        var usual = Run(null);
        var still = Run((_, b) => b.Setup.Reacts = false);
        t.Check($"switches: with \"Body reacts\" off the hips stay as the animation has them ({Mm(still.Hips)} mm, {Mm(usual.Hips)} with it on) and every stroke still lands ({still.Hits} hits, the butt {Mm(still.Butt)} mm)",
            usual.Hips > 0.012f && still.Hips == 0f && still.Hits == 4 && still.Butt > 0.001f);

        var noHits = Run((_, b) => b.Setup.Sockets![0].Impacts = false);
        var noJiggle = Run((_, b) => b.Setup.Jiggles = false);
        t.Check($"switches: with \"On thrusts\" off nothing lands ({noHits.Hits} hits, {noHits.Late} parts of hits waiting) and the hips still go ({Mm(noHits.Hips)} mm); the same with the Jiggle card off ({noJiggle.Hits} hits, {Mm(noJiggle.Hips)} mm)",
            noHits.Hits == 0 && noHits.Late == 0 && noHits.Hips > 0.012f && noJiggle.Hits == 0 && noJiggle.Late == 0 && noJiggle.Hips > 0.012f && usual.Hits == 4);

        // The one who gives takes a small jiggle of its own with every stroke that lands: its own Jiggle card switches that off, and the card goes to the others as it
        // is set. Where nothing lands (the other has "On thrusts" or the Jiggle card off) it takes none either, as it always was.
        var ownCardOff = Run((a, _) => a.Setup.Jiggles = false);
        var cardOff = new CharacterSetup { Jiggles = false };
        var sentOff = !ShareCode.Trimmed(cardOff, adult: true).Jiggles && ShareCode.TryDecode(ShareCode.EncodeForPairs(cardOff), out var gotOff, out _) && !gotOff.Jiggles;
        var sentOn = ShareCode.Trimmed(new CharacterSetup(), adult: true).Jiggles && ShareCode.TryDecode(ShareCode.EncodeForPairs(new CharacterSetup()), out var gotOn, out _) && gotOn.Jiggles;
        t.Check($"switches: the one who gives takes a small jiggle of its own with every stroke that lands (its butt {Mm(usual.OwnButt)} mm, the other's {Mm(usual.Butt)}); with its own Jiggle card off none ({Mm(ownCardOff.OwnButt)} mm) while the other still takes every hit ({ownCardOff.Hits}); "
                + $"where nothing lands on the other it takes none either ({Mm(noHits.OwnButt)} and {Mm(noJiggle.OwnButt)} mm); and that card goes to the others as it is set (off as off: {sentOff}, on as on: {sentOn})",
            usual.OwnButt > 0.0003f && usual.OwnButt < usual.Butt && ownCardOff.OwnButt < 1e-5f && ownCardOff.Hits == 4 && noHits.OwnButt < 1e-5f && noJiggle.OwnButt < 1e-5f && sentOff && sentOn);

        var ownOff = Run((a, _) => a.Setup.Reacts = false);
        var apart = Run(null, deep: 0.02f);
        t.Check($"switches: the one who gives is pushed back a little, {Mm(usual.Own)} mm, {LinkEngine.AlongBackMost * 1000f:F0} mm at the most, and springs {Mm(usual.OwnWay)} mm past as the two part; not at all with its own \"Body reacts\" off ({Mm(ownOff.Own)} mm), "
                + $"nor while the two skins never meet ({Mm(apart.Own)} mm, the other's hips still {Mm(apart.Hips)} mm along)",
            usual.Own > 0.0005f && usual.Own <= LinkEngine.AlongBackMost + 1e-4f && usual.OwnWay > 0.0002f && usual.OwnWay < usual.Own * 0.25f && ownOff.Own == 0f && apart.Own == 0f && apart.Hips > 0.0005f);

        // An emote of its own: the hips go back to where it has them, softly, and come again after it.
        using var e = Taken(Stance.BentOver, (_, b) => b.Setup.Jiggles = false);
        e.Glide(0.10f, e.Skin - In, 60);
        e.Hold(e.Skin - In, 120);
        var before = e.Went("j_kosi");
        var watch = new Steps(e.Taker, ("j_kosi", 0), ("j_kao", 0));
        e.B.Emoting = true;
        e.Hold(e.Skin - In, 120, each: _ => watch.Sample());
        var during = e.Went("j_kosi");
        e.B.Emoting = false;
        e.Hold(e.Skin - In, 180, each: _ => watch.Sample());
        t.Check($"switches: in an emote of its own the hips go back to where it has them ({Mm(before)} mm before, {Mm(during)} mm in it) and come again after it ({Mm(e.Went("j_kosi"))} mm), {watch.Most * 1000f:F2} mm a frame at the most",
            before > 0.015f && MathF.Abs(during) < 1e-5f && e.Went("j_kosi") > before * 0.9f && watch.Most < 0.005f);
    }

    /// <summary> Two plugs in one body at once, one from before it and one from behind: what they ask of its hips is added up. So two that press alike leave the hips where
    /// they are, and neither takes them from the other at a stroke. </summary>
    private static void TwoPlugsAddUp(T t)
    {
        using var front = PlugBody(new Vector3(0f, 0f, -3f), 0f);
        using var behind = PlugBody(new Vector3(0f, 0f, 3f), 180f);
        using var taker = Posed(Stance.Standing, Vector3.Zero, 180f);
        var world = new World { Reactions = true };
        var (a, c, b) = (world.Add(front, "Aria"), world.Add(behind, "Cleo"), world.Add(taker, "Brio"));
        b.Setup.Sockets = [PartTemplates.NewSocket(PartTemplates.Vagina), PartTemplates.NewSocket(PartTemplates.Anus)];
        b.Setup.Jiggles = false;
        foreach (var member in new[] { a, b, c })
        {
            (member.Setup.Holding, member.Setup.Hugs, member.Setup.Kiss) = (false, false, false);
            foreach (var hand in member.Setup.Hands ?? [])
                hand.Touch = false;
        }

        world.Run(3);
        var (vagina, anus) = (b.Sockets[0], b.Sockets[1]);
        var (inFront, inBehind) = (vagina.WorldPos, anus.WorldPos);
        static void Put(FakeCharacter giver, Vector3 entrance, float yaw, float gap)
            => giver.Place(entrance - Vector3.Transform(Vector3.UnitZ, Yawed(yaw)) * gap - Vector3.Transform(new Vector3(0f, 0.85f, 0.05f), Yawed(yaw)), yaw, 1f);

        // The one in front comes along +Z, the one behind along -Z: the hips by how far they are along +Z.
        float Hips() => SceneKit.Off(taker, "j_kosi").Z;
        var (gapFront, gapBehind) = (0.10f, 0.10f);
        void Glide(float toFront, float toBehind, int frames, Action? each = null)
        {
            var (fromFront, fromBehind) = (gapFront, gapBehind);
            for (var k = 1; k <= frames; k++)
            {
                var share = DeformMath.SmoothStep(0f, 1f, k / (float)frames);
                (gapFront, gapBehind) = (fromFront + (toFront - fromFront) * share, fromBehind + (toBehind - fromBehind) * share);
                Put(front, inFront, 0f, gapFront);
                Put(behind, inBehind, 180f, gapBehind);
                world.Frame();
                each?.Invoke();
            }
        }

        Glide(0.10f, 0.10f, 150);
        var (skinFront, skinBehind) = (vagina.Enter.SkinOut, anus.Enter.SkinOut);
        var both = vagina.Enter.Plug is { } one && anus.Enter.Plug is { } other && ReferenceEquals(one.Owner, a) && ReferenceEquals(other.Owner, c);
        Glide(skinFront - In, 0.10f, 60);
        Glide(skinFront - In, 0.10f, 150);
        var byFront = Hips();
        Glide(skinFront - In, skinBehind - In, 60);
        Glide(skinFront - In, skinBehind - In, 150);
        var byBoth = Hips();
        Glide(0.10f, skinBehind - In, 60);
        Glide(0.10f, skinBehind - In, 150);
        var byBehind = Hips();
        t.Check($"two plugs in one body (both in: {both}): pressed {Cm(In)} cm in from before it alone the hips go {Mm(byFront)} mm that way, from behind alone {Mm(-byBehind)} mm the other; "
                + $"pressed alike from both, what the two ask is added up and the hips are {Mm(byBoth)} mm from where the animation has them",
            both && byFront > 0.012f && byBehind < -0.012f && MathF.Abs(byBoth) < 0.004f);

        // The one in front holds pressed in while the one behind strokes: the hips go between the two by what both ask, with no jump as one outweighs the other.
        Glide(skinFront - In, skinBehind + 0.04f, 60);
        Glide(skinFront - In, skinBehind + 0.04f, 60);
        var watch = new Steps(taker, ("j_kosi", 0));
        var (least, most) = (float.MaxValue, float.MinValue);
        const int frames = 48;
        for (var k = 0; k < 4 * frames; k++)
        {
            gapBehind = skinBehind - In + (In + 0.04f) * 0.5f * (1f + MathF.Cos(2f * MathF.PI * (k + 1) / frames));
            Put(front, inFront, 0f, gapFront);
            Put(behind, inBehind, 180f, gapBehind);
            world.Frame();
            watch.Sample();
            if (k >= 2 * frames)
                (least, most) = (MathF.Min(least, Hips()), MathF.Max(most, Hips()));
        }

        t.Check($"two plugs in one body: with the one before it held pressed in and the one behind stroking, the hips go between {Mm(least)} and {Mm(most)} mm, by what both ask together, "
                + $"and never jump as one outweighs the other: their pace changes by {watch.MostKick * 1000f:F2} mm a frame at the most",
            most > 0.008f && least < most - 0.008f && least > -0.012f && watch.MostKick < 0.0015f);
    }

    /// <summary> The way the strokes go is kept as the body that takes them has it. Two who turn together where they stand, or are turned, have it at once as it was, turned
    /// with them: kept in the world it would point where they no longer are, until strokes enough had told it anew. </summary>
    private static void WayTurnsWithThePair(T t)
    {
        using var s = Taken(Stance.BentOver, (_, b) => b.Setup.Jiggles = false);
        var deep = s.Skin - In;

        // Strokes that come in from a little above, as with two of different heights: the way is told by how the two travel, not by where the plug points.
        const int frames = 48;
        void Strokes(int count, Action? each = null)
        {
            for (var k = 0; k < count * frames; k++)
            {
                var gap = deep + (In + 0.04f) * 0.5f * (1f + MathF.Cos(2f * MathF.PI * (k + 1) / frames));
                s.Put(gap, Vector3.UnitY * ((gap - deep) * 0.4f));
                s.World.Frame();
                each?.Invoke();
            }
        }

        s.Ease(deep + In + 0.04f);
        Strokes(8);
        var wayWas = s.E.PoseWay;
        var told = DeformMath.AngleDegrees(wayWas, s.Way);

        // Both a quarter round where the one who takes it stands, between two frames.
        var turn = Yawed(90f);
        s.Taker.Place(Vector3.Zero, 90f, 1f);
        (s.Entrance, s.Way, s.GiverYaw) = (Vector3.Transform(s.Entrance, turn), Vector3.Transform(s.Way, turn), s.GiverYaw + 90f);
        s.Put(deep + In + 0.04f, Vector3.UnitY * ((In + 0.04f) * 0.4f));
        s.World.Frame();
        var kept = s.E.Plug != null && s.E.PoseSeen;
        var first = DeformMath.AngleDegrees(s.E.PoseWay, Vector3.Transform(wayWas, turn));

        var (hips, aside) = (0f, 0f);
        Strokes(1);
        Strokes(2, () =>
        {
            var off = SceneKit.Off(s.Taker, "j_kosi");
            hips = MathF.Max(hips, Vector3.Dot(off, s.Way));
            aside = MathF.Max(aside, MathF.Abs(Vector3.Dot(off, Vector3.Transform(Vector3.UnitX, turn))));
        });
        t.Check($"the way turns with the pair: strokes that come in from above have their way told {told:F1} degrees off where the plug points; with both turned a quarter round where they stand, between two frames, "
                + $"the way is at once the same, turned with them ({first:F2} degrees off that; the plug still in: {kept}), and the hips go on along it ({Mm(hips)} mm, {Mm(aside)} mm to a side)",
            told > 8f && kept && first < 1f && hips > 0.012f && aside < 0.004f);
    }

    /// <summary> A plug near the end of its reach. Where its hold on the body it is in lets go by how far its base is from the entrance, the hips never go so far along that
    /// the plug comes there by their going: or the hold would ease, the hips come back for that, and go again. </summary>
    private static void NeverOutOfReach(T t)
    {
        // Pressed in only so far that the base is still 8 cm from the entrance: a reach of 11 cm is near its end there.
        const float into = 0.02f;
        (float Hips, float Holds, float Steady, float Far, float Reach) Held(float reach)
        {
            using var s = Taken(Stance.BentOver, (a, b) => (b.Setup.Jiggles, a.Setup.Plugs![0].Reach) = (false, reach));
            s.World.Engine.KeepToRealSkin = true;
            WholeSkin? skin = null;
            s.World.BeforeStep = () =>
            {
                if (skin == null && s.World.Editors[1].Ready)
                    s.B.Surface = new BodySurface { WholeSkin = skin = SkinBehind(s.World.Editors[1], s.Entrance, 0.10f, 0.10f, "j_kosi") };
            };
            s.Hold(0.14f, 90);
            var stands = s.E.SkinOut;
            s.Glide(0.14f, stands - into, 60);
            var (holds, steady, was) = (float.MaxValue, 0f, float.NaN);
            s.Hold(stands - into, 300, each: k =>
            {
                if (k < 150)
                    return;

                holds = MathF.Min(holds, s.E.Strength);
                var now = s.Went("j_kosi");
                if (!float.IsNaN(was))
                    steady = MathF.Max(steady, MathF.Abs(now - was));
                was = now;
            });
            return (s.Went("j_kosi"), holds, steady, stands - into, s.A.Plugs.FirstOrDefault()?.ReachWorld ?? 0f);
        }

        var (usual, near) = (Held(1.6f), Held(0.75f));
        t.Check($"never out of reach: a body whose skin stands 10 cm out, pressed {Cm(into)} cm into: with the plug's base {Cm(usual.Far)} cm from the entrance and its reach {Cm(usual.Reach)} cm the hips go {Mm(usual.Hips)} mm along; "
                + $"with a reach of {Cm(near.Reach)} cm only {Mm(near.Hips)} mm, so the plug's hold stays whole ({near.Holds:F2} at its least) and the hips stand still ({near.Steady * 1e6f:F1} thousandths of a mm a frame at the most)",
            usual.Hips > 0.012f && usual.Holds > 0.99f && MathF.Abs(near.Far - usual.Far) < 0.001f && near.Reach > near.Far && near.Hips > 0.002f && near.Hips < usual.Hips * 0.8f && near.Holds > 0.99f && near.Steady < 2e-5f
            && near.Far + near.Hips * 1.25f < 0.85f * near.Reach);
    }

    /// <summary> Off in a kiss: the legs and the back have the two heads to keep together there. </summary>
    private static void NotInAKiss(T t)
    {
        // The rule itself, on the bodies above: while one of the two counts as kissing, its hips are back where the animation has them, and after it they go again.
        using var s = Taken(Stance.BentOver, (_, b) => b.Setup.Jiggles = false);
        s.Glide(0.10f, s.Skin - In, 60);
        s.Hold(s.Skin - In, 120);
        var (before, own) = (s.Went("j_kosi"), s.A.Along.Length());
        s.World.BeforeStep = () => (s.A.KissWeight, s.B.KissWeight) = (0.6f, 0.6f);
        s.Hold(s.Skin - In, 120);
        var (during, ownDuring) = (s.Went("j_kosi"), s.A.Along.Length());
        s.World.BeforeStep = null;
        s.Hold(s.Skin - In, 150);
        t.Check($"off in a kiss: pressed into each other the hips are {Mm(before)} mm along and the other's {Mm(own)} mm back; while the two count as kissing they are where the animation has them ({Mm(during)} and {Mm(ownDuring)} mm), and after it they go again ({Mm(s.Went("j_kosi"))} mm)",
            before > 0.015f && own > 0.0005f && MathF.Abs(during) < 1e-5f && ownDuring == 0f && s.Went("j_kosi") > before * 0.9f);

        // A hit in a kiss is none of the back's: what is soft swings as ever, and nothing of it goes up the spine to the head.
        (float Butt, float Back, int Hits) Hit(bool kissing)
        {
            using var k = Taken(Stance.BentOver, (_, b) => b.Setup.Reacts = false);
            if (kissing)
                k.World.BeforeStep = () => (k.A.KissWeight, k.B.KissWeight) = (0.6f, 0.6f);

            var (butt, back, hits) = (0f, 0f, 0);
            void Look(int _)
            {
                hits += k.World.Engine.Impacts.Count;
                butt = MathF.Max(butt, SceneKit.Off(k.Taker, "iv_shiri_l").Length());
                back = MathF.Max(back, MathF.Max(MathF.Abs(Nodded(k.Taker, "j_sebo_a", "n_hara")), MathF.Abs(Gave(k.Taker, "j_sebo_c", "j_sebo_a")) * 1000f));
            }

            k.Glide(0.10f, k.Skin, 10, each: Look);
            k.Hold(k.Skin, 60, each: Look);
            return (butt, back, hits);
        }

        var (plain, kissed) = (Hit(false), Hit(true));
        t.Check($"off in a kiss: one hard stroke swings the butt {Mm(plain.Butt)} mm and goes up the back ({plain.Back:F2} degrees or mm); in a kiss it lands as well ({kissed.Hits} hit, the butt {Mm(kissed.Butt)} mm) and nothing of it goes up the back ({kissed.Back:F3})",
            plain.Hits == 1 && plain.Butt > 0.003f && plain.Back > 0.3f && kissed.Hits == 1 && kissed.Butt > 0.003f && kissed.Back < 1e-3f);

        // And two who really kiss with the plug in: a longer plug than usual, so the faces have room.
        (float Kiss, float In, float Hips, float Own) Stood(bool kiss)
        {
            using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f, feet: true);
            for (var i = 1; i < 6; i++)
                one.Rest($"iv_ochinko_{(char)('a' + i)}").Pos = new Vector3(0f, 0.85f, 0.05f + 0.05f * i);
            one.TakeReference();
            one.ResetPose();
            using var two = Posed(Stance.Standing, new Vector3(0f, 0.05f, 0.22f), 180f);
            var (world, a, b) = SceneKit.FieldScene(one, two);
            world.Reactions = true;
            a.Setup.Plugs = [PartTemplates.NewPlug(PartTemplates.Plug)];
            b.Setup.Sockets = [PartTemplates.NewSocket(PartTemplates.Vagina)];
            (a.Setup.Kiss, b.Setup.Kiss, a.Setup.Hugs, b.Setup.Hugs, a.Setup.Holding, b.Setup.Holding) = (kiss, kiss, false, false, false, false);
            foreach (var hand in (a.Setup.Hands ?? []).Concat(b.Setup.Hands ?? []))
                hand.Touch = false;
            world.Run(360);
            return (a.KissWeight, a.Plugs.FirstOrDefault(p => !p.IsTongue)?.Depth ?? 0f, b.Along.Length(), a.Along.Length());
        }

        var (kissing, apart) = (Stood(true), Stood(false));
        t.Check($"off in a kiss: two who stand joined ({Cm(apart.In)} cm in) and do not kiss: the hips go {Mm(apart.Hips)} mm along; the same two kissing ({kissing.Kiss:F2}, {Cm(kissing.In)} cm in): {Mm(kissing.Hips)} and {Mm(kissing.Own)} mm",
            apart.In > 0.03f && apart.Hips > 0.001f && kissing.Kiss > 0.9f && kissing.In > 0.03f && kissing.Hips == 0f && kissing.Own == 0f);
    }

    /// <summary> While the game makes one of the two anew the hips stay where the strokes had them; gone for longer, the body comes back as its animation has it. </summary>
    private static void AlongOverRedraw(T t)
    {
        foreach (var who in new[] { "the one who takes it", "the one whose plug it is" })
        {
            using var s = Taken(Stance.BentOver, (_, b) => b.Setup.Jiggles = false);
            var gone = who == "the one who takes it" ? s.Taker : s.Giver;
            s.Glide(0.10f, s.Skin - In, 60);
            s.Hold(s.Skin - In, 120);
            var were = s.Went("j_kosi");

            s.World.Away.Add(gone);
            s.Hold(s.Skin - In, 20);
            var kept = s.B.Along.Length();
            s.World.Away.Remove(gone);
            var (back, jump, was) = (float.NaN, 0f, were);
            s.Hold(s.Skin - In, 60, each: k =>
            {
                var now = s.Went("j_kosi");
                if (k == 0)
                    back = now;
                (jump, was) = (MathF.Max(jump, MathF.Abs(now - was)), now);
            });
            t.Check($"over a redraw: with {who} not drawn for a third of a second the hips stay where the strokes had them ({Mm(were)} mm before, {Mm(kept)} kept, {Mm(back)} in the first frame back) and nothing jumps after ({Mm(jump)} mm a frame at the most)",
                were > 0.015f && MathF.Abs(kept - were) < 0.001f && MathF.Abs(back - were) < 0.0015f && jump < 0.0015f);

            s.World.Away.Add(gone);
            s.Hold(s.Skin - In, 150);
            var forgot = s.B.Along.Length();
            s.World.Away.Remove(gone);
            var (first, most, last) = (float.NaN, 0f, 0f);
            s.Hold(s.Skin - In, 240, each: k =>
            {
                var now = s.Went("j_kosi");
                if (k == 0)
                    first = now;
                (most, last) = (MathF.Max(most, MathF.Abs(now - last)), now);
            });
            t.Check($"over a redraw: with {who} gone two and a half seconds the hips are let go of ({Mm(forgot)} mm); back again they set off anew from where the animation has them ({Mm(first)} mm in the first frame, {Mm(most)} mm a frame at the most) and come to {Mm(last)} mm",
                forgot < 0.0002f && MathF.Abs(first) < 0.003f && most < 0.006f && last > were * 0.9f);
        }
    }

    /// <summary> The same at any frame rate. </summary>
    private static void AlongAtAnyFrameRate(T t)
    {
        (float Travel, float Most, int Hits) At(float fps)
        {
            using var s = Taken(Stance.BentOver);
            var frames = Math.Max(2, (int)MathF.Round(0.8f * fps));
            var (least, most, hits) = (float.MaxValue, float.MinValue, 0);
            s.Stroke(s.Skin - In, s.Skin + 0.04f, 0.8f, 5, fps, k =>
            {
                hits += s.World.Engine.Impacts.Count;
                if (k >= 3 * frames)
                    (least, most) = (MathF.Min(least, s.Went("j_kosi")), MathF.Max(most, s.Went("j_kosi")));
            });
            return (most - least, most, hits);
        }

        var (slow, usual, quick) = (At(30f), At(60f), At(144f));
        t.Check($"any frame rate: the hips travel {Mm(slow.Travel)} mm a stroke at 30 frames a second, {Mm(usual.Travel)} at 60 and {Mm(quick.Travel)} at 144, to {Mm(slow.Most)}, {Mm(usual.Most)} and {Mm(quick.Most)} mm; a hit with every stroke ({slow.Hits}, {usual.Hits}, {quick.Hits})",
            usual.Travel > 0.012f && MathF.Abs(slow.Travel - usual.Travel) < usual.Travel * 0.08f && MathF.Abs(quick.Travel - usual.Travel) < usual.Travel * 0.08f
            && MathF.Abs(slow.Most - usual.Most) < 0.002f && MathF.Abs(quick.Most - usual.Most) < 0.002f && slow.Hits == 5 && usual.Hits == 5 && quick.Hits == 5);
    }

    /// <summary> An error in it switches off this part alone: nothing of it is left on the bodies, and the rest of what they do goes on. </summary>
    private static void AlongPartFails(T t)
    {
        using var s = Taken(Stance.BentOver);
        var hipsWere = 0f;
        s.Stroke(s.Skin - In, s.Skin + 0.04f, 0.8f, 2, each: _ => hipsWere = MathF.Max(hipsWere, s.Went("j_kosi")));
        s.World.Engine.FailsIn = EnginePart.Thrusts;
        var off = EnginePart.None;
        try
        {
            s.Hold(s.Skin - In, 1);
        }
        catch (InvalidOperationException)
        {
            // As the plugin does after an error: the part is off, and every body begins anew.
            off = s.World.Engine.SwitchOff();
            s.World.Engine.Reset();
            foreach (var member in s.World.Members)
            {
                member.Editor = null;
                member.Plugs.Clear();
                member.Sockets.Clear();
                member.Hands.Clear();
                member.Spots.Clear();
                member.Give.Clear();
                member.ResetKiss();
                member.ResetStance();
                member.ResetAlong();
            }
        }

        var (hits, hips, late, failed) = (0, 0f, 0, false);
        try
        {
            s.Stroke(s.Skin - In, s.Skin + 0.04f, 0.8f, 3, each: _ =>
            {
                hits += s.World.Engine.Impacts.Count;
                hips = MathF.Max(hips, MathF.Abs(s.Went("j_kosi")) + s.B.Along.Length() + s.A.Along.Length());
                late = Math.Max(late, s.B.LateKicks.Count + s.A.LateKicks.Count);
            });
        }
        catch (InvalidOperationException)
        {
            failed = true;
        }

        var plug = s.A.Plugs.FirstOrDefault();
        t.Check($"parts: an error in it (the hips {Mm(hipsWere)} mm along before) switches off the {off} alone and no error follows ({!failed}): no hit lands ({hits}), nothing waits ({late}), the hips stay as the animation has them ({Mm(hips)} mm); "
                + $"the plug is in as before ({Cm(plug?.Depth ?? 0f)} cm) and the body it is in still reacts ({s.B.React.Level:F2})",
            hipsWere > 0.012f && off == EnginePart.Thrusts && !failed && hits == 0 && late == 0 && hips < 2e-4f && plug is { Depth: > 0.03f } && s.B.React.Level > 0.1f);
    }
}
