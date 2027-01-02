using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using Entwine.Anims;
using Entwine.Cum;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> Animations laid on made-up bodies: that the engine sees them as it sees the game's own, that nothing snaps, drifts or stays behind, and that bodies of other builds stand on the
/// floor and meet. Needs neither the mods nor the game; the real ones are tried by "anims-play saved". </summary>
internal static partial class AnimsPlayTests
{
    private static Vector3 V(in QsTransform t) => new(t.Translation.X, t.Translation.Y, t.Translation.Z);

    /// <summary> A made-up body, so many times as large as a usual one, with legs so much longer and the hips so far above them, in metres. </summary>
    private static ClipBody Person(float size = 1f, int model = 801, float legs = 1f, float waist = 0.08f)
    {
        var body = AnimsClipFiles.Person(0, model);
        for (var i = 0; i < body.Rest.Length; i++)
        {
            var leg = body.Names[i].StartsWith("j_asi_b") || body.Names[i].StartsWith("j_asi_c") || body.Names[i].StartsWith("j_asi_d");
            body.Rest[i] = body.Rest[i] with { Translation = body.Rest[i].Translation * size * (leg ? legs : 1f) };
        }

        // The hips as high as the legs are long: the thigh, the knee's helper, the shin and down to the sole.
        var hips = body.IndexOf("n_hara");
        body.Rest[hips] = AnimsClipFiles.At(new Vector3(0f, size * (waist + 0.81f * legs + 0.08f), 0f), Quaternion.Identity);
        foreach (var thigh in new[] { "j_asi_a_l", "j_asi_a_r" })
            body.Rest[body.IndexOf(thigh)] = AnimsClipFiles.At(V(body.Rest[body.IndexOf(thigh)]) with { Y = -waist * size }, Quaternion.Identity);
        return body;
    }

    private static FakeCharacter Fake(ClipBody body, float size = 1f, Vector3 at = default, float yaw = 0f, string? lock_ = null)
    {
        var main = new FakePartial();
        var places = new (Vector3 At, Quaternion Turn)[body.Names.Length];
        for (var i = 0; i < places.Length; i++)
        {
            var on = body.Parents[i] < 0 ? (At: Vector3.Zero, Turn: Quaternion.Identity) : places[body.Parents[i]];
            places[i] = (on.At + Vector3.Transform(V(body.Rest[i]), on.Turn), Quaternion.Normalize(on.Turn * body.Rest[i].Rotation));
            main.Bones.Add(new FakeBone { Name = body.Names[i], Parent = body.Parents[i], Pos = places[i].At, Rot = places[i].Turn });
        }

        var head = places[body.IndexOf("j_kao")].At - new Vector3(0f, 1.40f, 0f);
        FakePartial Hung(FakePartial partial)
        {
            foreach (var bone in partial.Bones)
                bone.Pos += head;
            return partial;
        }

        var hair = FakeCharacter.Hair(main);
        if (lock_ != null)
            hair.Add(lock_, 0, 0.03f, 1.36f, -0.12f);
        return new FakeCharacter(at, yaw, size, main, Hung(FakeCharacter.Face(main)), Hung(hair));
    }

    /// <summary> The bones of the trunk from the hips to the chest, for a body drawn this large. </summary>
    private static Vector3[] Trunk(Figure of, float size) => Enumerable.Range(8, 4).Select(i => of.Place(i) * size).ToArray();

    private static float Sin(float part) => MathF.Sin(MathF.Tau * part);

    /// <summary> Somebody who sits down as far as <paramref name="low"/> says and moves a little; <paramref name="ends"/> is how far the end is from the beginning, 0 for one that goes round. </summary>
    private static BoneMotion Sits(ClipBody body, float seconds = 2f, float low = 0.4f, float ends = 0f, float round = 0f, Vector3 off = default, float root = 0f, bool hang = false, float bow = 0f)
    {
        var bones = Enumerable.Range(0, body.Names.Length).Where(i => (body.Names[i] != "n_root" || root != 0f) && body.Names[i] != "n_throw" && !body.Names[i].StartsWith("n_h") | body.Names[i] == "n_hara" && !body.Names[i].StartsWith("j_kami")).ToArray();
        QsTransform At(int bone, float time)
        {
            var part = time / seconds;
            var rest = body.Rest[bone];
            var (place, turn) = (V(rest), Quaternion.Identity);
            // The legs bend as far as it takes for the soles to stay on the floor.
            var deep = MathF.Acos(Math.Clamp(1f - low / 0.81f, -1f, 1f));
            switch (body.Names[bone])
            {
                case "n_root": turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, root); break;
                case "n_hara":
                    var hips = V(body.Rest[body.IndexOf("n_hara")]).Y;
                    place = off + new Vector3(0.05f * Sin(part) + ends * part, hips - low + 0.02f * Sin(2f * part), 0.03f * Sin(part + 0.25f));
                    turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, round + 0.2f * Sin(part));
                    break;
                case "j_sebo_a" when bow != 0f: turn = Quaternion.CreateFromAxisAngle(Vector3.UnitX, bow); break;
                case "j_sebo_b" or "j_sebo_c": turn = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 0.15f * Sin(part + 0.1f)); break;
                case "j_kao": turn = Quaternion.CreateFromAxisAngle(Vector3.UnitX, 0.2f * Sin(2f * part) + ends * part); break;
                case "j_ude_a_l" or "j_ude_a_r" when hang: turn = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, body.Names[bone].EndsWith("_l") ? -MathF.PI / 2f : MathF.PI / 2f); break;
                case "j_ude_b_l" or "j_ude_b_r" when hang: break;
                case "j_ude_a_l" or "j_ude_a_r": turn = Quaternion.CreateFromAxisAngle(Vector3.Normalize(new Vector3(0.2f, 0.3f, 1f)), -0.9f + 0.3f * Sin(part)); break;
                case "j_ude_b_l" or "j_ude_b_r": turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.8f + 0.5f * Sin(part + 0.25f)); break;
                case "j_te_l" or "j_te_r": turn = Quaternion.CreateFromAxisAngle(Vector3.UnitX, 0.6f * Sin(part)); break;
                case "j_asi_a_l" or "j_asi_a_r": turn = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -deep); break;
                case "j_asi_b_l" or "j_asi_b_r": turn = Quaternion.CreateFromAxisAngle(Vector3.UnitX, 2f * deep); break;
                case "j_asi_d_l" or "j_asi_d_r": turn = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -deep); break;
            }

            return AnimsClipFiles.At(place, turn);
        }

        var file = ClipFile.Read(AnimsClipFiles.Pap(AnimsClipFiles.Havok(5, AnimsClipFiles.Interleaved(bones, seconds, (i, s) => At(bones[i], s))), ("cbem_test", 0, 0)));
        return BoneMotion.Make(file.Clips[0], ClipTracks.Open(file.Clips[0], body)!, body)!;
    }

    private static FittedMotion Fit(BoneMotion motion, ClipBody made, ClipBody? wearer = null) => FittedMotion.For([new AnimRole(motion, made, wearer ?? made)])![0];

    /// <summary> One made-up body, and an animation on it, frame by frame. </summary>
    private sealed class Stage : IDisposable
    {
        public readonly FakeCharacter Fake;
        public readonly PoseEditor Editor = new(0, 1);
        public readonly AnimPlay Play = new();
        public bool Laid;

        /// <summary> The furthest any bone went in the last frame, tail and skirt too, and the most that differed from the frame before: a leap stays as large in ever shorter frames. In metres. </summary>
        public float Step, Sudden;
        private Vector3[] last = [], before = [];

        public Stage(ClipBody body, float size = 1f) => Fake = AnimsPlayTests.Fake(body, size);

        public unsafe void Frame(float dt = 1f / 60f, float speed = 1f, bool anew = true)
        {
            if (anew)
                Fake.ResetPose();
            Editor.Begin(Fake.Skel);
            Play.Step(dt, speed);
            Laid = Play.Lay(0, Editor);
            Editor.End();
            var now = Fake.Partials[0].Bones.Select(b => Fake.Now(b.Name, 0).Pos).ToArray();
            Step = last.Length == 0 ? 0f : now.Zip(last, Vector3.Distance).Max();
            Sudden = before.Length == 0 ? 0f : now.Select((p, i) => (p - 2f * last[i] + before[i]).Length()).Max();
            (before, last) = (last, now);
        }

        public float Run(float seconds, float dt = 1f / 60f, float speed = 1f)
        {
            var most = 0f;
            for (var s = 0f; s < seconds; s += dt)
            {
                Frame(dt, speed);
                most = MathF.Max(most, Step);
            }

            return most;
        }

        public void Dispose() => Fake.Dispose();
    }

    public static void Run(T t)
    {
        Laying(t);
        AsTheGame(t);
        Ways(t);
        Clock(t);
        Leads(t);
        LastThrusts(t);
        Builds(t);
        Posed(t);
        Swung(t);
        SwungTail(t);
        Meets(t);
        Opens(t);
        Odd(t);
        Hanging(t);
        Lying(t);
        Fingers(t);
        Hands(t);
        Apart(t);
        Everyday(t);
        Bearing(t);
        Standing(t);
        OpensForOne(t);
        LetsGoOfOne(t);
        Walking(t);
        Costs(t);
    }

    /// <summary> The pose editor by itself: what is given is laid, all else goes along, and it counts as the animation. </summary>
    private static unsafe void Laying(T t)
    {
        var body = Person();
        using var fake = Fake(body);
        var editor = new PoseEditor(0, 1);
        var elbow = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 1.1f);
        LaidBone Bone(string name, Vector3 at, Quaternion turn) => new() { Index = body.IndexOf(name), At = at, Turn = turn, Size = Vector3.One };
        LaidBone[] given = [Bone("j_te_l", new Vector3(0.21f, 0f, 0f), Quaternion.CreateFromAxisAngle(Vector3.UnitX, 0.5f)), Bone("n_hara", new Vector3(0.3f, 0.5f, -0.2f), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 1.3f)),
            Bone("j_ude_b_l", new Vector3(0.25f, 0f, 0f), elbow)];
        fake.ResetPose();
        editor.Begin(fake.Skel);
        var laid = editor.Lay(given);
        var (off, along) = (0f, 0f);
        foreach (var bone in given)
        {
            editor.TryGetLocal(new BoneRef(0, bone.Index), out var now);
            off = MathF.Max(off, Vector3.Distance(now.Pos, bone.At) + 1f - MathF.Abs(Quaternion.Dot(now.Rot, bone.Turn)));
        }

        for (var i = 1; i < body.Names.Length; i++)
        {
            if (given.Any(g => g.Index == i) || body.Parents[i] == 0)
                continue;
            editor.TryGetLocal(new BoneRef(0, i), out var now);
            along = MathF.Max(along, Vector3.Distance(now.Pos, V(body.Rest[i])) + 1f - MathF.Abs(Quaternion.Dot(now.Rot, body.Rest[i].Rotation)));
        }

        var (head, face, hair) = (fake.Now("j_kao", 0), fake.Now("j_f_face", 1), fake.Now("j_kami_a", 2));
        var hung = MathF.Max(Vector3.Distance(Vector3.Transform(face.Pos - head.Pos, Quaternion.Conjugate(head.Rot)), fake.Rest("j_f_face").Pos - fake.Rest("j_kao").Pos),
            Vector3.Distance(Vector3.Transform(hair.Pos - head.Pos, Quaternion.Conjugate(head.Rot)), fake.Partials[2].Bones[1].Pos - fake.Rest("j_kao").Pos));
        t.Check($"laid: the bones given are where they were given ({off * 1000f:F4} mm), every other one, the face and the hair hang on them as they did ({along * 1000f:F4}, {hung * 1000f:F4} mm)", laid && editor.Laid && off < 1e-5f && along < 1e-5f && hung < 1e-5f);
        t.Check("laid: what the game has not turned stays where it is, given or not", fake.Now("n_root", 0).Pos == Vector3.Zero && fake.Now("n_throw", 0).Pos == fake.Rest("n_throw").Pos);

        var hand = editor.Find("j_te_l");
        editor.TryGet(hand, out var there);
        editor.MoveSubtree(editor.Find("j_ude_a_l"), there.Pos, there.Pos + Vector3.UnitY * 0.1f, Quaternion.CreateFromAxisAngle(Vector3.UnitX, 0.4f), true, BoneRef.None);
        editor.TryGetUnwritten(hand, out var before);
        editor.TryGetUnwritten(editor.Find("j_f_face"), out var faceBefore);
        t.Check("laid: to all that comes after, the laid pose is what the animation has", before.Pos == there.Pos && before.Rot == there.Rot && faceBefore.Pos == face.Pos);
        t.Check("laid: only before anything else is written, and only once", !editor.Lay(given));
        editor.End();

        // A posing tool holds the pose: the next frame begins with what was written still in it.
        editor.Begin(fake.Skel);
        var kept = fake.PoseIsUntouched(out var why);
        t.Check($"laid: where the pose is kept between frames the game's own is put back to the bit {why}", kept && !editor.Laid);
        editor.TryGetUnwritten(hand, out before);
        t.Check("laid: and counts as the animation again", before.Pos == fake.Rest("j_te_l").Pos);
        editor.End();
        t.Check("laid: nothing at all without a body or without bones", !editor.Lay(given) && editor.Begin(fake.Skel) && !editor.Lay([]) && !editor.HasLedger);
        editor.End();
    }

    /// <summary> Two worlds side by side: in one the animation is laid, in the other the game itself plays it. The engine must do the same with both. </summary>
    private static unsafe void AsTheGame(T t)
    {
        foreach (var drawn in new[] { false, true })
        {
            var body = Person();
            using var one = Fake(body, 1f, new Vector3(1f, 0f, 0f));
            using var two = Fake(body, 1.05f, new Vector3(1f, 0f, 0.45f), 180f);
            using var gameOne = Fake(body, 1f, new Vector3(1f, 0f, 0f));
            using var gameTwo = Fake(body, 1.05f, new Vector3(1f, 0f, 0.45f), 180f);
            var (laid, game) = (new World { HandsEnabled = true, Reactions = true }, new World { HandsEnabled = true, Reactions = true });
            foreach (var (world, a, b) in new[] { (laid, one, two), (game, gameOne, gameTwo) })
            {
                world.Engine.AllowActs = true;
                foreach (var member in new[] { world.Add(a, "One"), world.Add(b, "Two") })
                {
                    (member.Setup.Hugs, member.Setup.Holding, member.Kin) = (true, true, Kin.Pair);
                    member.IsLocal = member.Label == "One";
                }
            }

            var play = new AnimPlay();
            var cast = FittedMotion.For([new AnimRole(Sits(body, 2f, 0.2f), body, body), new AnimRole(Sits(body, 2f, 0.25f), body, body, 1.05f)])!;
            var fakes = new[] { one, two };
            var games = new[] { gameOne, gameTwo };
            var laidAll = 0;
            void DrawElsewhere(World world)
            {
                if (drawn)
                    world.Editors[1].DrawAt(new Vector3(1.02f, 0.01f, 0.40f), Quaternion.CreateFromAxisAngle(Vector3.UnitY, 3f));
            }

            laid.BeforeStep = () =>
            {
                play.Step(1f / 60f);
                for (var b = 0; b < 2; b++)
                {
                    laidAll += play.Lay(b, laid.Editors[b]) ? 1 : 0;
                    for (var p = 0; p < fakes[b].Partials.Length; p++)
                        foreach (var bone in games[b].Partials[p].Bones)
                        {
                            var now = fakes[b].Now(bone.Name, p);
                            (bone.Pos, bone.Rot, bone.Scale) = (now.Pos, now.Rot, now.Scale);
                        }
                }

                DrawElsewhere(laid);
            };
            game.BeforeStep = () => DrawElsewhere(game);
            laid.AfterStep = () => laid.Editors[1].BakeDrawnAt();
            game.AfterStep = () => game.Editors[1].BakeDrawnAt();
            var (off, moved, stood) = (0f, 0f, one.Skel->Transform.Position);
            for (var k = 0; k < 400; k++)
            {
                if (k == 30)
                    play.Start(cast);
                if (k == 200)
                    play.Swap([cast[1], cast[0]]);
                if (k == 330)
                    play.Stop();
                laid.Frame();
                game.Frame();
                for (var b = 0; b < 2; b++)
                    for (var p = 0; p < fakes[b].Partials.Length; p++)
                        foreach (var bone in fakes[b].Partials[p].Bones)
                        {
                            var (x, y) = (fakes[b].Now(bone.Name, p), games[b].Now(bone.Name, p));
                            off = MathF.Max(off, Vector3.Distance(x.Pos, y.Pos) + (x.Rot - y.Rot).Length() + Vector3.Distance(x.Scale, y.Scale));
                            moved = MathF.Max(moved, Vector3.Distance(x.Pos, games[b].Partials[p].Bones[games[b].Partials[p].IndexOf(bone.Name)].Pos));
                        }
            }

            t.Check($"as the game: the engine does the same with a laid pose as with the game's own{(drawn ? ", drawn elsewhere too" : "")} (off {off * 1000f:F3} mm, while it moved bones by {moved * 100f:F0} cm; {laidAll} times laid)", off < 2e-6f && moved > 0.02f && laidAll > 500);
            t.Check("as the game: nobody's place is written, and nobody is drawn elsewhere by it", one.Skel->Transform.Position.Equals(stood) && laid.Editors[0].DrawnAtCount == 0);
        }
    }

    /// <summary> Beginning, ending, and one thing after the other. </summary>
    private static unsafe void Ways(T t)
    {
        var body = Whole();
        using var stage = new Stage(body);
        var (sits, turned) = (Fit(Sits(body), body), Fit(Sits(body, 3f, 0.7f, round: 3.0f, off: new Vector3(0.3f, 0f, 0.2f)), body));
        stage.Run(0.2f);
        t.Check("ways: with nothing to play the game's own pose is not touched", !stage.Laid && stage.Fake.PoseIsUntouched(out _) && !stage.Play.Shows);
        stage.Play.Start([sits]);
        stage.Frame();
        t.Check($"ways: it begins where the body is ({stage.Step * 1000f:F2} mm off in the first frame)", stage.Laid && stage.Step < 0.001f);
        var into = stage.Run(0.5f);
        t.Check($"ways: and is all the way there after {AnimPose.BlendSeconds} s, by steps of {into * 1000f:F0} mm at the most", stage.Play.Come(0) == 1f && into < 0.05f && Off(stage, sits, body, hanging: false) < 0.002f);

        // Something else in the middle of the way to something else, turned by half a round.
        stage.Play.Start([turned]);
        var alone = stage.Run(0.6f);
        stage.Play.Start([sits]);
        alone = MathF.Max(alone, stage.Run(0.6f));
        stage.Play.Start([turned]);
        var most = stage.Run(0.2f);
        stage.Play.Start([sits]);
        most = MathF.Max(most, stage.Run(0.1f));
        stage.Play.Start([turned]);
        most = MathF.Max(most, stage.Run(0.25f));
        stage.Play.Stop();
        most = MathF.Max(most, stage.Run(0.1f));
        stage.Play.Start([turned]);
        most = MathF.Max(most, stage.Run(0.6f));
        t.Check($"ways: four changes, each in the middle of the one before, and no step beyond {most * 1000f:F0} mm in a sixtieth of a second ({alone * 1000f:F0} for one alone)", most < 1.25f * alone && alone < 0.16f && Off(stage, turned, body, hanging: false) < 0.003f);
        stage.Play.Stop();
        var back = stage.Run(0.39f);
        var last = stage.Laid;
        stage.Run(0.1f);
        t.Check($"ways: back by steps of {back * 1000f:F0} mm at the most, and then the pose is the game's own to the bit", last && back < 0.2f && !stage.Laid && !stage.Play.Shows && stage.Fake.PoseIsUntouched(out _));

        stage.Run(1f);
        stage.Play.Start([sits]);
        stage.Frame();
        var again = stage.Step;
        t.Check($"ways: begun again a while after it was stopped it starts from the game's pose too ({again * 1000f:F2} mm off, then steps of {stage.Run(0.5f) * 1000f:F0} mm)", again < 0.001f && stage.Play.Come(0) == 1f);

        // The feet, on the way down from standing to sitting on the floor with the legs out.
        using var deep = new Stage(body);
        deep.Run(0.1f);
        deep.Play.Start([Fit(Sits(body, 2f, 0.75f), body)]);
        var low = float.MaxValue;
        for (var k = 0; k < 40; k++)
        {
            deep.Frame();
            low = MathF.Min(low, MathF.Min(deep.Fake.Now("j_asi_e_l", 0).Pos.Y, deep.Fake.Now("j_asi_e_r", 0).Pos.Y));
        }

        var ends = deep.Fake.Now("j_asi_e_l", 0).Pos.Y;
        t.Check($"ways: no foot goes into the floor on the way (lowest {low * 100f:F1} cm, {MathF.Min(ends, deep.Fake.Rest("j_asi_e_l").Pos.Y) * 100f:F1} at its ends)", low > MathF.Min(ends, deep.Fake.Rest("j_asi_e_l").Pos.Y) - 0.012f);

        // One that does not end as it began.
        using var once = new Stage(body);
        var walks = Fit(Sits(body, 1.5f, 0.3f, ends: 0.8f), body);
        t.Check("ways: one that ends elsewhere is known not to go round", !walks.Motion.Loops && sits.Motion.Loops);
        once.Play.Start([walks]);
        once.Run(0.5f);
        var step = once.Run(4f);
        t.Check($"ways: it is done over softly: 80 cm back by steps of {step * 1000f:F0} mm at the most", step < 0.07f && once.Play.Come(0) >= 0f);
    }

    /// <summary> How far the bones are from where the clip has them, on the body it was made on, in metres. <paramref name="hanging"/>: the tail and the skirt too, which stay out of the floor
    /// where the clip has them in it. </summary>
    private static unsafe float Off(Stage stage, FittedMotion fitted, ClipBody body, bool hanging = true)
    {
        var turns = new BoneTurn[fitted.Motion.Count];
        fitted.Motion.Sample(AnimPlay.TimeOf(fitted.Motion, stage.Play.Seconds, stage.Play.Clock), turns);
        var places = new (Vector3 At, Quaternion Turn)[body.Names.Length];
        var off = 0f;
        for (var i = 0; i < places.Length; i++)
        {
            var (at, turn) = (V(body.Rest[i]), body.Rest[i].Rotation);
            for (var k = 0; k < turns.Length; k++)
                if (fitted.Motion.Bone(k) == body.Names[i])
                    (at, turn) = (at + turns[k].Move, turns[k].Unturned ? turn : turns[k].Turn);
            var on = body.Parents[i] < 0 ? (At: Vector3.Zero, Turn: Quaternion.Identity) : places[body.Parents[i]];
            places[i] = (on.At + Vector3.Transform(at, on.Turn), Quaternion.Normalize(on.Turn * turn));
            if (Array.IndexOf(BoneMotion.Known, body.Names[i]) is >= 0 and var known && (hanging || known < BoneMotion.FirstHanging))
                off = MathF.Max(off, Vector3.Distance(places[i].At, stage.Fake.Now(body.Names[i], 0).Pos));
        }

        return off;
    }

    /// <summary> One clock for all, whatever their lengths and however fast it runs. </summary>
    private static void Clock(T t)
    {
        var body = Person();
        var (two, near, half, other, once, still) = (Sits(body, 2f), Sits(body, 2.06f), Sits(body, 1.01f), Sits(body, 1.4f), Sits(body, 1.2f, ends: 0.5f), Sits(body, 0.1f, ends: 0.5f));
        var (worst, wild) = (0f, new Random(5));
        double clock = 0;
        for (var k = 0; k < 200_000; k++)
        {
            clock += wild.NextDouble() * 0.08;
            var (a, b, c) = (AnimPlay.TimeOf(two, 2.06f, clock) / 2f, AnimPlay.TimeOf(near, 2.06f, clock) / 2.06f, AnimPlay.TimeOf(half, 2.06f, clock) / 1.01f);
            static float Apart(float x, float y) => MathF.Abs(x - y - MathF.Round(x - y));
            worst = MathF.Max(worst, MathF.Max(Apart(a, b), Apart(2f * a, c)));
        }

        t.Check($"clock: lengths of 2.00, 2.06 and 1.01 s begin together again and again, also after {clock / 3600:F1} hours at any speed (at most {worst:E1} of a round apart)", worst < 1e-3f);
        t.Check("clock: one of 1.4 beside one of 2 seconds goes round at its own pace", MathF.Abs(AnimPlay.TimeOf(other, 2f, 3.0) - 0.2f) < 1e-4f && MathF.Abs(AnimPlay.TimeOf(two, 2f, 3.0) - 1f) < 1e-4f);
        t.Check("clock: one that is over waits at its end for the longest, then both begin again", AnimPlay.TimeOf(once, 2f, 1.7) == once.Duration && MathF.Abs(AnimPlay.TimeOf(once, 2f, 2.1) - 0.1f) < 1e-3f);
        t.Check("clock: what lasts a tenth of a second and goes nowhere is a pose", AnimPlay.TimeOf(still, 0.1f, 12.34) == 0f && AnimPlay.TimeOf(still, 2f, 1.5) == 0f);

        using var stage = new Stage(body);
        stage.Play.Start([Fit(two, body)]);
        stage.Run(1f);
        var at = stage.Play.Clock;
        stage.Run(1f, speed: 0f);
        var held = stage.Play.Clock;
        stage.Run(0.5f, speed: 2f);
        var quick = stage.Play.Clock - held;
        foreach (var bad in new[] { float.NaN, float.PositiveInfinity, -3f, 1e9f })
        {
            stage.Frame(bad, 1f);
            stage.Frame(1f / 60f, bad);
        }

        t.Check($"clock: it stands still at no speed, goes twice as far at double ({quick:F2} s in half a second), and nonsense does not break it", held == at && MathF.Abs((float)quick - 1f) < 0.05f && double.IsFinite(stage.Play.Clock) && stage.Laid && stage.Fake.Now("j_kao", 0).IsFinite);
    }

    /// <summary> Bodies of another build than the movement was made on. </summary>
    private static unsafe void Builds(T t)
    {
        var made = Person();
        var motion = Sits(made, 2f, 0.35f);
        var worst = string.Empty;
        var (most, bare) = (0f, 0f);
        foreach (var (size, legs, waist) in new[] { (1.25f, 1f, 0.08f), (0.8f, 1f, 0.08f), (1f, 1.15f, 0.08f), (1.1f, 0.88f, 0.2f), (0.9f, 1.05f, 0.03f) })
        {
            var body = Person(size, 101, legs, waist);
            using var stage = new Stage(body);
            var fitted = Fit(motion, made, body);
            stage.Play.Start([fitted]);
            stage.Run(0.6f);
            var turns = new BoneTurn[motion.Count];
            for (var k = 0; k < 100; k++)
            {
                stage.Frame();
                var theirs = new Figure(motion, made);
                theirs.At(AnimPlay.TimeOf(motion, 2f, stage.Play.Clock));
                // The toes stand flat on the floor in this one: as high as at rest.
                var (sole, floor) = (stage.Fake.Now("j_asi_e_l", 0).Pos.Y - stage.Fake.Rest("j_asi_e_l").Pos.Y, theirs.Under(2) * fitted.Grown);
                // Where the movement has them in the floor they need not be.
                var off = floor < 0f ? MathF.Max(floor - sole, 0f) : MathF.Abs(sole - floor);
                if (off > most)
                    (most, worst) = (off, $"{size} with legs x{legs}");
                bare = MathF.Max(bare, MathF.Abs(fitted.Highest));
            }
        }

        t.Check($"builds: smaller, larger, with long and short legs, the feet are where the movement has them (off {most * 1000f:F0} mm at the most: {worst}; up to {bare * 100f:F1} cm by the height of the hips alone)", most < 0.012f && bare > 0.02f);

        // A dance for a whole song, with the knees bent at every beat: how far the feet are from where it has them, a moment after each beat.
        float Feet(float seconds)
        {
            var bones = made.Names.Select((name, i) => (name, i)).Where(b => b.name is "n_hara" or "j_kosi" || b.name.StartsWith("j_asi_a") || b.name.StartsWith("j_asi_b") || b.name.StartsWith("j_asi_d")).Select(b => b.i).ToArray();
            var file = ClipFile.Read(AnimsClipFiles.Pap(AnimsClipFiles.Havok(5, AnimsClipFiles.Interleaved(bones, seconds, (i, time) =>
            {
                var low = 0.15f * (1f - Sin(time / 0.8f));
                var (rest, deep) = (V(made.Rest[bones[i]]), MathF.Acos(1f - low / 0.81f));
                return made.Names[bones[i]] switch
                {
                    "n_hara" => AnimsClipFiles.At(rest - low * Vector3.UnitY, Quaternion.Identity), "j_kosi" => AnimsClipFiles.At(rest, Quaternion.Identity),
                    var leg => AnimsClipFiles.At(rest, Quaternion.CreateFromAxisAngle(Vector3.UnitX, leg.StartsWith("j_asi_b") ? 2f * deep : -deep)),
                };
            })), ("cbem_test", 0, 0)));
            var dance = BoneMotion.Make(file.Clips[0], ClipTracks.Open(file.Clips[0], made)!, made, longest: BoneMotion.LongestHere)!;
            var fitted = Fit(dance, made, Person(1f, 101, 1.15f));
            var (theirs, own, off) = (new Figure(dance, made), new Figure(dance, Person(1f, 101, 1.15f), fitted), 0f);
            for (var time = 0.13f; time < seconds; time += 0.37f)
            {
                theirs.At(time);
                own.At(time, null, true);
                off = MathF.Max(off, MathF.Abs(own.Under(2) - MathF.Max(theirs.Under(2) * fitted.Grown, 0f)));
            }

            return off;
        }

        var (song, turn) = (Feet(240f), Feet(8f));
        t.Check($"builds: in the middle of a dance of four minutes the feet of another body are as true as in a short one ({song * 1000f:F1} and {turn * 1000f:F1} mm off at the most)", song < turn + 0.002f);

        // Somebody on the floor with the arms hanging, and a body with longer ones.
        var longer = Person();
        foreach (var bone in new[] { "j_ude_b_l", "j_ude_b_r", "j_te_l", "j_te_r" })
            longer.Rest[longer.IndexOf(bone)] = longer.Rest[longer.IndexOf(bone)] with { Translation = longer.Rest[longer.IndexOf(bone)].Translation * 1.4f };
        var hangs = Sits(made, 2f, 0.78f, hang: true);
        var reaches = new Figure(hangs, longer, Fit(hangs, made, longer));
        var theirsNow = new Figure(hangs, made);
        var under = float.MaxValue;
        for (var k = 0; k < 20; k++)
        {
            reaches.At(0.1f * k, null, true);
            theirsNow.At(0.1f * k);
            under = MathF.Min(under, Enumerable.Range(0, Figure.Points).Min(reaches.Under) - Enumerable.Range(0, Figure.Points).Min(theirsNow.Under));
        }

        t.Check($"builds: arms almost half as long again do not hang further into the floor ({under * 100f:F1} cm)", under > -0.012f);

        // A body whose hips and thighs are turned otherwise at rest: the skin goes by how far a bone is from its rest.
        var woman = Person();
        var (seat, thigh) = (woman.IndexOf("j_kosi"), woman.IndexOf("j_asi_a_l"));
        var tilt = Quaternion.CreateFromAxisAngle(Vector3.UnitX, 0.14f);
        woman.Rest[seat] = woman.Rest[seat] with { Rotation = tilt };
        foreach (var child in Enumerable.Range(0, woman.Names.Length).Where(i => woman.Parents[i] == seat))
            woman.Rest[child] = new QsTransform(new Vector4(Vector3.Transform(V(woman.Rest[child]), Quaternion.Conjugate(tilt)), 0f), Quaternion.Conjugate(tilt), Vector4.One);
        using (var stage = new Stage(woman))
        using (var plain = new Stage(made))
        {
            foreach (var one in new[] { stage, plain })
            {
                one.Play.Start([Fit(motion, made, one == stage ? woman : made)]);
                one.Run(0.8f);
            }

            float Turned(string bone)
            {
                static Quaternion Skin(Stage of, string bone) => of.Fake.Now(bone, 0).Rot * Quaternion.Conjugate(of.Fake.Rest(bone).Rot);
                return 2f * MathF.Acos(Math.Clamp(MathF.Abs(Quaternion.Dot(Skin(stage, bone), Skin(plain, bone))), 0f, 1f));
            }

            var far = new[] { "j_kosi", "j_asi_a_l", "j_asi_b_l", "j_asi_d_r", "j_sebo_c", "j_te_r" }.Max(Turned);
            var foot = Vector3.Distance(stage.Fake.Now("j_asi_d_l", 0).Pos, plain.Fake.Now("j_asi_d_l", 0).Pos);
            t.Check($"builds: on a body turned otherwise at rest the skin turns as on the one it was made on ({far * 57.3f:F2} degrees off), and the feet land on the same spot ({foot * 1000f:F1} mm)", far < 0.01f && foot < 0.003f);
        }

        // What Customize+ makes of a body stays: a longer thigh, and an elbow of another size.
        using (var stage = new Stage(made))
        {
            foreach (var bone in new[] { "j_asi_a_l", "j_asi_b_l", "j_asi_c_l", "j_asi_d_l", "j_asi_e_l" })
                stage.Fake.Rest(bone).Pos -= new Vector3(0f, 0.012f, 0f);
            stage.Fake.Rest("n_hhiji_l").Scale = new Vector3(1.2f);
            stage.Play.Start([Fit(motion, made)]);
            stage.Run(1f);
            var hip = stage.Fake.Now("j_kosi", 0);
            var own = Vector3.Transform(stage.Fake.Now("j_asi_a_l", 0).Pos - hip.Pos, Quaternion.Conjugate(hip.Rot)) - V(made.Rest[thigh]);
            t.Check($"builds: what Customize+ moves on a body stays moved ({own.Y * 100f:F1} of -1.2 cm)", Vector3.Distance(own, new Vector3(0f, -0.012f, 0f)) < 0.0005f);
        }

        // The root is not sent, so what a clip does with it is in the bone on it.
        using (var stage = new Stage(made))
        {
            stage.Play.Start([Fit(Sits(made, 2f, 0.35f, root: MathF.PI / 2f, off: new Vector3(0f, 0f, 0.4f)), made)]);
            stage.Run(1f);
            var hips = stage.Fake.Now("n_hara", 0);
            var ahead = Vector3.Transform(Vector3.UnitZ, hips.Rot);
            t.Check($"builds: a clip that turns the root turns the body, and its place round the spot ({hips.Pos.X:F2}, {hips.Pos.Z:F2})", ahead.X > 0.95f && hips.Pos.X > 0.3f && MathF.Abs(hips.Pos.Z) < 0.1f);
        }
    }

    /// <summary> Two of unlike size. </summary>
    private static void Meets(T t)
    {
        var body = Person();
        // The second sits on the first one's thighs, facing them, feet off the floor.
        var (below, lap) = (Sits(body, 2f, 0.45f), Sits(body, 2f, 0.6f, off: new Vector3(0f, 0.30f, 0.25f), round: MathF.PI));
        (float Up, float Near) Between(float sizeA, float sizeB, bool set, int still = 0)
        {
            AnimRole[] roles = [new(below, body, body, sizeA), new(lap, body, body, sizeB)];
            var cast = set ? FittedMotion.For(roles, still: still)! : [Fit(below, body), Fit(lap, body)];
            var (a, b) = (new Figure(below, body, cast[0]), new Figure(lap, body, cast[1]));
            a.At(0.5f, null, true);
            b.At(0.5f, null, true);
            var (hips, seat) = (Trunk(b, sizeB)[0], Trunk(a, sizeA)[0]);
            return ((hips.Y - seat.Y) / (0.5f * (sizeA + sizeB)), new Vector2(hips.X - seat.X, hips.Z - seat.Z).Length() / (0.5f * (sizeA + sizeB)));
        }

        var meant = Between(1f, 1f, false);
        var same = FittedMotion.For([new(below, body, body), new(lap, body, body)])!;
        t.Check($"meeting: two of the size it was made for stay where it has them ({same[1].Aside.Length() * 1000f:F2} mm)", same[1].Aside.Length() < 0.0005f && same[0].Aside == Vector3.Zero);
        var (set, bare) = (0f, 0f);
        foreach (var (one, two) in new[] { (1f, 1.2f), (1.2f, 1f), (0.9f, 1.4f), (1.5f, 0.95f) })
        {
            foreach (var still in new[] { 0, 1 })
            {
                var with = Between(one, two, true, still);
                set = MathF.Max(set, MathF.Max(MathF.Abs(with.Up - meant.Up), MathF.Abs(with.Near - meant.Near)));
            }

            var without = Between(one, two, false);
            bare = MathF.Max(bare, MathF.Max(MathF.Abs(without.Up - meant.Up), MathF.Abs(without.Near - meant.Near)));
        }

        t.Check($"meeting: with others one still sits on the other's lap, whoever is still: {set * 100f:F1} cm off at the most ({bare * 100f:F1} without)", set < 0.06f && bare > 0.15f);

        // Who stands beside somebody standing stays on the floor.
        var floor = FittedMotion.For([new(Sits(body, 2f, 0.05f), body, body, 0.9f), new(Sits(body, 2f, 0.05f, off: new Vector3(0f, 0f, 0.25f), round: MathF.PI), body, body, 1.3f)])!;
        t.Check($"meeting: two who stand stay on the floor and come as near as they should ({floor[1].Aside.Z * 100f:F1} cm aside)", MathF.Abs(floor[1].Aside.Y) < 0.001f && floor[0].Aside == Vector3.Zero && floor[1].Aside.Length() is > 0.001f and < 0.2f);

        // Chest to chest in all kinds of places and heights: a mean of all that touches would push one into the other.
        var random = new Random(11);
        var (nearer, unlucky) = (0f, 0);
        for (var k = 0; k < 40; k++)
        {
            float Any(float from, float to) => from + (to - from) * random.NextSingle();
            var way = Any(0f, MathF.Tau);
            AnimRole[] pair = [new(Sits(body, 1f, Any(0.05f, 0.6f)), body, body, Any(0.85f, 1.3f)),
                new(Sits(body, 1f, Any(0.05f, 0.6f), off: new Vector3(MathF.Sin(way), 0f, MathF.Cos(way)) * Any(0.16f, 0.3f), round: Any(-3f, 3f)), body, body, Any(0.85f, 1.3f))];
            var made = FittedMotion.For(pair)!;
            var laid = pair.Select((r, i) => new Figure(r.Motion, r.Wearer, made[i])).ToArray();
            var theirs = pair.Select(r => new Figure(r.Motion, r.MadeOn!)).ToArray();
            var (lacks, between) = (0f, 0.5f * (pair[0].Size + pair[1].Size));
            for (var s = 0; s < 8; s++)
            {
                foreach (var figure in laid)
                    figure.At(s / 8f, null, true);
                foreach (var figure in theirs)
                    figure.At(s / 8f);
                float Apart(Figure[] of, float one, float two) => Trunk(of[0], one).Min(p => Trunk(of[1], two).Min(q => Vector3.Distance(p, q)));
                lacks = MathF.Max(lacks, MathF.Min(Apart(theirs, 1f, 1f), 0.24f) * between - Apart(laid, pair[0].Size, pair[1].Size));
            }

            nearer = MathF.Max(nearer, lacks);
            unlucky += lacks > 0.03f ? 1 : 0;
        }

        t.Check($"meeting: in 40 pairs by lot no two trunks come much nearer than they should ({nearer * 100f:F1} cm at the most, more than 3 in {unlucky})", nearer < 0.075f && unlucky <= 6);

        var three = FittedMotion.For([new(below, body, body), new(lap, body, body, 1.2f), new(Sits(body, 2f, 0.45f, off: new Vector3(3f, 0f, 0f)), body, body, 1.2f)])!;
        t.Check("meeting: a third who touches nobody stays", three.Length == 3 && three[1].Aside != Vector3.Zero && three[2].Aside == Vector3.Zero);
        var own = FittedMotion.For([new(below, body, body), new(Sits(body, 2f, 0.45f), body, body)], 0.7f)!;
        var facing = new Figure(own[1].Motion, body, own[1]);
        facing.At(0f, null, true);
        t.Check($"meeting: one with a spot of its own stands opposite, turned round ({Trunk(facing, 1f)[0].Z:F2} m off)", MathF.Abs(Trunk(facing, 1f)[0].Z - 0.7f) < 0.05f);

        // Whichever of those two is the user stays as the movement has them, and the two are to each other the same way.
        AnimRole[] apart = [new(below, body, body, 1.1f), new(Sits(body, 2f, 0.45f, round: 0.3f), body, Person(1.1f), 0.95f)];
        (float[] Between, float Moved) Stand(int user)
        {
            var cast = FittedMotion.For(apart, 0.5f, user)!;
            var (put, bare) = (apart.Select((r, i) => new Figure(r.Motion, r.Wearer, cast[i])).ToArray(), new Figure(apart[user].Motion, apart[user].Wearer, cast[user]));
            foreach (var figure in put)
                figure.At(0.3f, null, true);
            bare.At(0.3f);
            var points = Enumerable.Range(0, Figure.Points).ToArray();
            return (points.SelectMany(i => points.Select(j => Vector3.Distance(put[0].Place(i) * apart[0].Size, put[1].Place(j) * apart[1].Size))).ToArray(), points.Max(i => ((put[user].Place(i) - bare.Place(i)) with { Y = 0f }).Length()));
        }

        var (first, second) = (Stand(0), Stand(1));
        var otherwise = first.Between.Zip(second.Between, (one, two) => MathF.Abs(one - two)).Max();
        t.Check($"meeting: made for two spots, the user keeps theirs as either of the two ({first.Moved * 100f:F1} and {second.Moved * 100f:F1} cm off it), and they meet the same way ({otherwise * 100f:F1} cm otherwise)",
            first.Moved < 0.001f && second.Moved < 0.001f && otherwise < 0.002f);
        t.Check("meeting: nobody gets anything when one is a Lalafell or a child", FittedMotion.For([new(below, body, body), new(lap, body, Person(0.6f, 1101))]) == null && FittedMotion.For([new(below, body, Person(0.7f, 804)), new(lap, body, body)]) == null);
        t.Check("meeting: without the bones it was made on it is laid by the hips alone", FittedMotion.For([new(below, null, Person(1.2f)), new(lap, null, body)]) is { } plain && MathF.Abs(plain[0].Grown - 1.2f) < 0.001f && plain[1].Aside == Vector3.Zero);
    }

    /// <summary> From the files of a made-up mod to what two bodies do. </summary>
    private static void Opens(T t) => AnimsLibraryTests.InFolder((mods, kept) =>
    {
        AnimsLibraryTests.Mod(mods, "hug", "Long Hug [Gsit 1 2]", ("j_pose01", AnimsLibraryTests.Left), ("j_pose02", AnimsLibraryTests.Right));
        using var library = AnimsLibraryTests.Open(mods, kept);
        ClipBody? Known(int model) => model == 101 ? AnimsLibraryTests.Body : null;
        var tile = library.Tiles.Single();
        AnimBody Body(int model, bool takes = true, float size = 1f) => new(AnimsClipFiles.Person(0, model), size, takes);
        var one = AnimCast.Open(library, tile, [Body(101), Body(801)], [0, 1], Known, out var why);
        var two = AnimCast.Open(library, tile, [Body(101), Body(801)], [1, 0], Known, out _);
        static Vector3 Hips(FittedMotion of)
        {
            var figure = new Figure(of.Motion, AnimsClipFiles.Person(), of);
            figure.At(0f, null, true);
            return Trunk(figure, 1f)[0];
        }

        t.Check($"opened: each body gets its part, and the other one's when they change ({why})", one is { Count: 2 } && two is { Count: 2 } && Hips(one[0]).Z < -0.1f && Hips(one[1]).Z > 0.1f && Hips(two[0]).Z > 0.1f && Hips(two[1]).Z < -0.1f);
        t.Check("opened: everybody in it knows whether it is an everyday one", !tile.Adult && one!.All(c => c.Everyday));
        t.Check("opened: the user stays where the movement has it, the other one comes", AnimCast.Open(library, tile, [Body(101), Body(801, size: 1.3f)], [1, 0], Known, out _) is [{ Aside: { X: 0f, Z: 0f } }, { Aside: not { X: 0f, Y: 0f, Z: 0f } }]);
        var none = new[]
        {
            AnimCast.Open(library, tile, [Body(101), Body(801, takes: false)], [0, 1], Known, out var small), AnimCast.Open(library, tile, [Body(1101), Body(801)], [0, 1], Known, out var lalafell),
            AnimCast.Open(library, tile, [Body(101)], [0], Known, out var few), AnimCast.Open(library, tile, [Body(101), Body(801)], [0, 0], Known, out var same), AnimCast.Open(library, tile, [Body(101), Body(801)], [0, 5], Known, out _),
            AnimCast.Open(library, tile, [Body(101), Body(801)], [0, 1], _ => null, out var unknown),
        };
        t.Check($"opened: nothing for a body that takes no part, for too few, for two in one part and for bones that are not known ({small}; {lalafell}; {few}; {same}; {unknown})", none.All(n => n == null) && new[] { small, lalafell, few, same, unknown }.All(w => w.Length > 5));
        System.IO.File.WriteAllBytes(System.IO.Path.Combine(mods, "hug", "j_pose02.pap"), AnimsLibraryTests.Right[..^900]);
        var damaged = AnimCast.Open(library, tile, [Body(101), Body(801)], [0, 1], Known, out var broken);
        System.IO.File.Delete(System.IO.Path.Combine(mods, "hug", "j_pose02.pap"));
        t.Check($"opened: a file that is damaged or gone is said, not thrown ({broken})", damaged == null && broken.Length > 5 && AnimCast.Open(library, tile, [Body(101), Body(801)], [0, 1], Known, out var gone) == null && gone.Length > 5);
    });

    /// <summary> Bodies that come, go and change, and ones that lack bones. </summary>
    private static unsafe void Odd(T t)
    {
        var body = Person();
        var sits = Fit(Sits(body), body);
        var other2 = Fit(Sits(body, 3f, 0.7f, round: 3f), body);
        using var stage = new Stage(body);
        stage.Play.Start([sits]);
        stage.Run(0.8f);

        // Away for a second, as when it is drawn anew: it comes back in the middle of it.
        for (var k = 0; k < 60; k++)
        {
            stage.Editor.Begin((FFXIVClientStructs.FFXIV.Client.Graphics.Render.Skeleton*)null);
            stage.Play.Step(1f / 60f);
            if (stage.Play.Lay(0, stage.Editor))
                t.Check("odd: nothing is laid on a body that is not there", false);
            stage.Editor.End();
            if (k == 55)
                stage.Play.Start([other2]);
        }

        stage.Frame();
        t.Check("odd: a body that comes back is in the middle of it at once, also of what began meanwhile", stage.Laid && Off(stage, other2, body) < 0.002f);
        stage.Play.Start([sits]);
        stage.Run(0.6f);

        // Another skeleton under the same editor, with its bones in other places.
        var more = Person();
        var names = more.Names.ToList();
        var order = Enumerable.Range(0, names.Count).ToArray();
        var added = new ClipBody { Model = 801, Names = [.. new[] { "n_root", "xx_1" }, .. names.Skip(1)], Parents = [-1, 0, .. more.Parents.Skip(1).Select(p => p <= 0 ? 0 : p + 1)], Rest = [more.Rest[0], QsTransform.Identity, .. more.Rest.Skip(1)] };
        using (var other = Fake(added))
        {
            other.ResetPose();
            stage.Editor.Begin(other.Skel);
            stage.Play.Step(1f / 60f);
            var laid = stage.Play.Lay(0, stage.Editor);
            stage.Editor.End();
            var hips = other.Now("n_hara", 0).Pos;
            t.Check("odd: another skeleton is taken up in the same frame", laid && order.Length > 0 && hips.Y < 0.7f && Vector3.Distance(other.Now("j_asi_d_l", 0).Pos, stage.Fake.Now("j_asi_d_l", 0).Pos) < 0.03f);
        }

        using (var bare = new FakeCharacter(Vector3.Zero, 0f, 1f, new FakePartial().Add("n_root", -1, 0, 0, 0).Add("j_kao", 0, 0, 1f, 0)))
        {
            stage.Editor.Begin(bare.Skel);
            t.Check("odd: a body without hips is left alone", !stage.Play.Lay(0, stage.Editor) && !stage.Editor.HasLedger);
            stage.Editor.End();
        }

        using (var lacking = Fake(body).WithoutReference())
        {
            stage.Editor.Begin(lacking.Skel);
            t.Check("odd: and so is one whose rest is not known", !stage.Play.Lay(0, stage.Editor) && !stage.Editor.HasLedger);
            stage.Editor.End();
        }

        stage.Play.Drop();
        stage.Frame();
        t.Check("odd: let go of at once there is nothing left of it", !stage.Laid && stage.Fake.PoseIsUntouched(out _) && !stage.Play.Shows);

        // While nothing plays no time goes by for it, so the next one may begin right after that.
        stage.Play.Start([sits]);
        stage.Run(0.8f);
        stage.Play.Drop();
        stage.Play.Start([other2]);
        stage.Frame();
        var leap = body.Names.Max(name => Vector3.Distance(stage.Fake.Now(name, 0).Pos, stage.Fake.Rest(name).Pos));
        t.Check($"odd: let go of at once, the next one begins from the game's own pose as the first did ({leap * 1000f:F0} mm in its first frame)", stage.Laid && leap < 0.01f);

        // A posing tool holds the pose while it plays, and stops.
        using var held = new Stage(body);
        held.Play.Start([sits]);
        held.Fake.ResetPose();
        for (var k = 0; k < 120; k++)
            held.Frame(anew: false);
        var on = held.Laid && Off(held, sits, body) < 0.002f;
        held.Play.Stop();
        for (var k = 0; k < 40; k++)
            held.Frame(anew: false);
        t.Check($"odd: on a pose that is kept between frames it plays as on any, and leaves the game's own to the bit", on && !held.Laid && held.Fake.PoseIsUntouched(out _));

        // It moves something in that pose meanwhile: a hand alone, or the chest or the hips with all that hangs on them. After the animation that is not left where the animation had it.
        var torn = new List<string>();
        foreach (var (moved, along) in new[] { ("j_te_l", false), ("j_sebo_a", true), ("n_hara", true) })
        {
            using var posed = new Stage(body);
            posed.Play.Start([sits]);
            posed.Fake.ResetPose();
            for (var k = 0; k < 160; k++)
            {
                if (k == 100)
                    posed.Play.Stop();
                posed.Frame(anew: false);
                if (k is < 50 or >= 80)
                    continue;

                var tool = new PoseEditor(0, 2);
                tool.Begin(posed.Fake.Skel);
                var bone = tool.Find(moved);
                tool.TryGet(bone, out var was);
                if (along)
                    tool.MoveSubtree(bone, was.Pos, was.Pos + Vector3.UnitY * 0.002f, Quaternion.CreateFromAxisAngle(Vector3.UnitX, 0.01f), true, BoneRef.None);
                else
                    tool.Set(bone, was with { Pos = was.Pos + Vector3.UnitY * 0.002f });
                tool.End();
            }

            if (posed.Laid || !posed.Fake.PoseIsUntouched(out _))
                torn.Add($"{moved} {Vector3.Distance(posed.Fake.Now(moved, 0).Pos, posed.Fake.Rest(moved).Pos) * 100f:F0} cm off");
        }

        t.Check($"odd: what a posing tool moves in a pose it keeps goes back with the rest when the animation is over ({(torn.Count == 0 ? "a hand, the chest, the hips" : string.Join(", ", torn))})", torn.Count == 0);
        t.Check("odd: more people than bodies, and none at all, do no harm", Try(() => held.Play.Start([])) && !held.Play.Playing && Try(() => held.Play.Start([.. Enumerable.Repeat(sits, 12)])) && held.Play.People == AnimPlay.Most);
    }

    private static bool Try(Action what)
    {
        what();
        return true;
    }

    /// <summary> "anims-play cold": what the very first frames of a laid pose cost in a fresh process, when the code is compiled as it is called. </summary>
    public static unsafe int Cold()
    {
        var body = Person();
        var cast = new[] { Fit(Sits(body), body, Person(1.1f, 101)) };
        using var fake = Fake(body);
        var (editor, play) = (new PoseEditor(0, 1), new AnimPlay());
        fake.ResetPose();
        editor.Begin(fake.Skel);
        editor.MoveSubtree(editor.Find("n_hara"), Vector3.Zero, Vector3.Zero, Quaternion.Identity, true, BoneRef.None);
        editor.End();
        play.Start(cast);
        var times = new double[400];
        for (var k = 0; k < times.Length; k++)
        {
            fake.ResetPose();
            editor.Begin(fake.Skel);
            var began = Stopwatch.GetTimestamp();
            play.Step(1f / 60f);
            play.Lay(0, editor);
            times[k] = Stopwatch.GetElapsedTime(began).TotalMilliseconds;
            editor.End();
        }

        Console.WriteLine($"first frame {times[0]:F2} ms, second {times[1]:F2}, the next 30 {times[2..32].Max():F2} at the most, the 100 after {times[32..132].Max():F2}, then {times[200..].Order().ElementAt(100):F3} in the middle");
        return 0;
    }

    private static unsafe void Costs(T t)
    {
        var body = Person();
        using var stage = new Stage(body);
        var (one, two) = (Fit(Sits(body), body), Fit(Sits(body, 1f, 0.3f, ends: 0.4f), body, Person(1.2f, 101)));
        void Once(int k)
        {
            if (k % 100 == 0)
                stage.Play.Start(k % 200 == 0 ? OnlyOne : OnlyTwo);
            stage.Fake.ResetPose();
            stage.Editor.Begin(stage.Fake.Skel);
            stage.Play.Step(1f / 60f);
            stage.Play.Lay(0, stage.Editor);
            stage.Editor.End();
        }

        OnlyOne[0] = one;
        OnlyTwo[0] = two;
        for (var k = 0; k < 400; k++)
            Once(k);
        var before = GC.GetAllocatedBytesForCurrentThread();
        var times = new long[1200];
        for (var k = 0; k < times.Length; k++)
        {
            var began = Stopwatch.GetTimestamp();
            Once(k);
            times[k] = Stopwatch.GetTimestamp() - began;
        }

        var made = GC.GetAllocatedBytesForCurrentThread() - before - 8 * times.Length - 24;
        Array.Sort(times);
        t.Check($"costs: a body of {body.Names.Length + 10} bones takes {times[times.Length / 2] * 1e6 / Stopwatch.Frequency:F0} us in the middle, and nothing new is made ({Math.Max(made, 0)} bytes in {times.Length} frames with {times.Length / 100} changes)", made <= 0 && times[times.Length / 2] * 1e3 / Stopwatch.Frequency < 0.1);
    }

    private static readonly FittedMotion[] OnlyOne = new FittedMotion[1], OnlyTwo = new FittedMotion[1];
}
