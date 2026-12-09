using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Deform;
using Entwine.Intimate;
using Entwine.Windows;

namespace Entwine.Tests;

/// <summary>
/// The socket picked in intimate mode's menu and the face round a plug in the mouth, together, with the real engine,
/// the real state and the real bridge, the host's part done as the plugin does it. Aria picks Brio's anus while Brio is
/// bent over; the plug goes over to it, comes out, and goes into Brio's mouth: the mouth face shows exactly as it does
/// with no pick at all, the menu has no row of sockets meanwhile, and the pick still holds once the plug is back at the
/// hips. And a climax with the plug in the mouth: the lips stay round the plug as it swells, the climax face takes none
/// of the mouth, and nothing jumps at any frame rate. With intimate mode's own switch off the mouth is as before, and
/// the mouth face goes to pairs as off, so no screen shows it on that body. Part of the checks run with the word "sockets".
/// </summary>
internal static partial class EnteringTests
{
    public static void RunJoin(T t)
    {
        PickThenMouth(t);
        MouthClimax(t);
        MouthNeedsTheMode(t);
    }

    // ---- intimate mode's own switch ----

    private static void MouthNeedsTheMode(T t)
    {
        // Brio's face, every frame, with the plug gliding into the mouth, stroking and out again.
        (List<(Vector3[] Bones, float Jaw)> Face, float Shown) Play(bool modeOn, bool mouthFace)
        {
            var (world, _, b, plugBody, face) = MouthScene(1f, s => s.MouthFace = mouthFace);
            using var keepPlug = plugBody;
            using var keepFace = face;
            world.Engine.MouthFaces = modeOn;
            var frames = new List<(Vector3[] Bones, float Jaw)>();
            var shown = 0f;
            var bones = face.Partials[1].Bones.Select(bone => bone.Name).Where(n => n.StartsWith("j_f_", StringComparison.Ordinal)).ToArray();
            void Each()
            {
                frames.Add((bones.Select(n => FaceMoved(face, n)).ToArray(), Jaw(face)));
                shown = MathF.Max(shown, MouthOf(b).Enter.Mouth);
            }

            MouthGlide(world, face, 0.40f, 0.09f, 1.5f, 60f, Each);
            MouthGlide(world, face, 0.09f, 0.13f, 0.5f, 60f, Each);
            MouthGlide(world, face, 0.13f, 0.09f, 0.5f, 60f, Each);
            MouthGlide(world, face, 0.09f, 0.40f, 1.0f, 60f, Each);
            return (frames, shown);
        }

        var off = Play(modeOn: false, mouthFace: true);
        var before = Play(modeOn: true, mouthFace: false);
        var on = Play(modeOn: true, mouthFace: true);
        static float Apart(List<(Vector3[] Bones, float Jaw)> x, List<(Vector3[] Bones, float Jaw)> y) => x.Zip(y).Max(p => p.First.Bones.Zip(p.Second.Bones).Max(q => Vector3.Distance(q.First, q.Second)));
        static float JawApart(List<(Vector3[] Bones, float Jaw)> x, List<(Vector3[] Bones, float Jaw)> y) => x.Zip(y).Max(p => MathF.Abs(p.First.Jaw - p.Second.Jaw));
        t.Check($"mouth, intimate mode off: no mouth face ({off.Shown:F2}), and every face bone and the jaw as with the mouth face switched off, over {off.Face.Count} frames "
                + $"({Apart(off.Face, before.Face) * 1e6f:F2} um and {JawApart(off.Face, before.Face):F4} deg apart; with the mode on, up to {Apart(off.Face, on.Face) * 1000f:F1} mm and {JawApart(off.Face, on.Face):F1} deg)",
            off.Shown == 0f && off.Face.Count == before.Face.Count && Apart(off.Face, before.Face) < 1e-6f && JawApart(off.Face, before.Face) < 1e-4f
            && on.Shown > 0.99f && Apart(off.Face, on.Face) > 0.005f);

        // To pairs: with the mode off the mouth face goes out as off, whatever the setting; on, as set; with adult content
        // off it stays out of the code.
        var said = new List<string>();
        var codesOk = true;
        foreach (var setting in new[] { true, false })
        {
            var mine = CharacterSetup.CreateDefault("Me");
            mine.MouthFace = setting;
            foreach (var (adult, mode) in new[] { (true, true), (true, false), (false, true), (false, false) })
            {
                var code = ShareCode.EncodeForPairs(mine, adult, mode);
                var read = ShareCode.TryDecode(code, out var sent, out _);
                var want = !adult || (mode && setting);
                var json = System.Text.Encoding.UTF8.GetString(JsonOf(code));
                codesOk &= read && sent.MouthFace == want && json.Contains("MouthFace", StringComparison.Ordinal) == !want;
                said.Add($"{(setting ? "on" : "off")}/{(adult ? "adult" : "no adult")}/{(mode ? "mode" : "no mode")}: {sent?.MouthFace}");
            }
        }

        t.Check($"mouth, intimate mode off: the mouth face goes to pairs as off, whatever it is set to; with adult content off it is not in the code at all ({string.Join(", ", said)})", codesOk);

        // A pair whose mode is off, on this screen with the mode on: its body makes no mouth face, the jaw opens as before.
        var theirs = CharacterSetup.CreateDefault("Mira Sol");
        ShareCode.TryDecode(ShareCode.EncodeForPairs(theirs, adult: true, intimate: false), out var arrived, out _);
        var (world, _, b, plugBody, face) = MouthScene(1f);
        using (plugBody)
        using (face)
        {
            PartTemplates.Set(arrived, PartTemplates.Mouth, true);
            arrived.Reacts = false;
            b.Setup = arrived;
            b.Kin = Kin.Pair;
            MouthGlide(world, face, 0.40f, 0.09f, 1.5f, 60f);
            world.Run(90);
            t.Check($"mouth, intimate mode off: a pair's body sent with its mode off makes no mouth face on a screen with the mode on (shown {MouthOf(b).Enter.Mouth:F2}, upper lip {FaceMoved(face, "j_f_ulip_01_l").Length() * 1000f:F2} mm), the jaw opens as before ({Jaw(face):F1} deg)",
                MouthOf(b).Enter.Mouth == 0f && FaceMoved(face, "j_f_ulip_01_l").Length() < 1e-7f && Jaw(face) > 8f);
        }
    }

    // ---- a pick, then the mouth ----

    /// <summary> What the plugin's host does each frame after the engine's step: the menu is told what the plug reaches, and the pick goes to the body whose plug is in. </summary>
    private static void JoinHost(Couple c)
    {
        c.State.Sockets = IntimateBridge.SocketsOf(c.State, c.Own);
        foreach (var member in c.World.Members)
            (member.Pick, member.PickIn) = IntimateBridge.PickFor(c.State, member, c.Own);
    }

    /// <summary> Every bone of a body as it is now, in model space. </summary>
    private static (Vector3 Pos, Quaternion Rot)[] JoinPose(FakeCharacter body)
        => body.Partials.SelectMany((partial, p) => partial.Bones.Select(bone => body.Now(bone.Name, p)).Select(x => (x.Pos, x.Rot))).ToArray();

    private static float JoinApart((Vector3 Pos, Quaternion Rot)[] x, (Vector3 Pos, Quaternion Rot)[] y)
        => x.Zip(y).Max(p => MathF.Max(Vector3.Distance(p.First.Pos, p.Second.Pos), 1f - MathF.Abs(Quaternion.Dot(p.First.Rot, p.Second.Rot))));

    /// <summary> What one run of the pick and the mouth came to. </summary>
    private sealed class JoinRun
    {
        public bool InVagina, PickTaken, InAnus, OutStillPicked, InMouth, ModeStayedOn, InAnusAgain, InVaginaAgain, Noted;
        public float Shows, Jaw, MouthAtHips = 0f, MouthAfterHips = 0f, GoneAfter = float.NaN, FaceLeft = float.NaN;
        public PickSockets AtMouth;
        public IntimateView View = new();
        public PickResult PressInMouth = PickResult.Taken;
        public SocketPick PickInMouth;
        public readonly List<(Vector3 Pos, Quaternion Rot)[]> Poses = new();
        public float FaceSpeed, FaceKick;
        public string FaceWhere = string.Empty;
    }

    /// <summary>
    /// Brio bent over before Aria's plug; Aria picks the anus, the plug goes over, comes out; Brio stands up, turns round
    /// and takes it in the mouth, with a few strokes; it comes out again, and Brio bends over again. <paramref name="dropAtMouth"/>:
    /// the pick is taken away as Brio turns round, so the mouth runs as it would with no pick at all.
    /// </summary>
    private static JoinRun PlayPickThenMouth(float fps, bool dropAtMouth)
    {
        var dt = 1f / fps;
        var run = new JoinRun();
        using var c = new Couple(ownGives: true, taker: Bent(FaceBody(BehindAt(0.40f), 0f), 80f));
        PartTemplates.Set(c.B.Setup, PartTemplates.Mouth, true);
        c.B.Setup.Expression = string.Empty;
        c.Frame(dt);
        var plug = c.A.Plugs[0];
        var (vagina, anus) = (c.B.Sockets.First(s => s.Setup.Template == PartTemplates.Vagina), c.B.Sockets.First(s => s.Setup.Template == PartTemplates.Anus));
        var mouth = MouthOf(c.B);
        var everOn = false;
        var offAfterOn = false;
        var recording = false;
        var last = new Dictionary<string, (Vector3 Off, Vector3 Velocity, bool Has)>();

        void Sample()
        {
            if (c.State.Active)
                everOn = true;
            else if (everOn)
                offAfterOn = true;

            if (recording)
                run.Poses.Add([.. JoinPose(c.Taker), .. JoinPose(c.Giver)]);

            foreach (var name in MouthWatched)
            {
                var off = FaceMoved(c.Taker, name);
                if (last.TryGetValue(name, out var was))
                {
                    var velocity = (off - was.Off) / dt;
                    if (velocity.Length() > run.FaceSpeed)
                        (run.FaceSpeed, run.FaceWhere) = (velocity.Length(), $"{name} at {c.Seconds:F2} s");
                    if (was.Has)
                        run.FaceKick = MathF.Max(run.FaceKick, (velocity - was.Velocity).Length() / dt);
                    last[name] = (off, velocity, true);
                }
                else
                {
                    last[name] = (off, Vector3.Zero, false);
                }
            }
        }

        void Step(Vector3? at, float yaw)
        {
            if (at is { } where)
                c.Taker.Place(where, yaw, 1f);
            c.Frame(dt);
            JoinHost(c);
            Sample();
        }

        void Glide(Func<float, Vector3> where, float yaw, float from, float to, float seconds)
        {
            var frames = Math.Max(1, (int)MathF.Round(seconds * fps));
            for (var k = 1; k <= frames; k++)
                Step(where(from + (to - from) * DeformMath.SmoothStep(0f, 1f, k / (float)frames)), yaw);
        }

        void Hold(float seconds)
        {
            for (var k = 0; k < (int)MathF.Round(seconds * fps); k++)
                Step(null, 0f);
        }

        bool HoldUntil(Func<bool> so, float most)
        {
            for (var k = 0; k < (int)MathF.Round(most * fps); k++)
            {
                Step(null, 0f);
                if (so())
                    return true;
            }

            return false;
        }

        // At the hips: in by itself, into the vagina, and intimate mode on.
        Glide(BehindAt, 0f, 0.40f, 0.04f, 1.5f);
        Hold(2.5f);
        run.InVagina = c.State.Active && ReferenceEquals(plug.Target, vagina) && plug.Weight > 0.98f;

        // The anus picked in the menu.
        run.PickTaken = c.State.Pick(SocketPick.Anus, c.Micros) == PickResult.Taken;
        Hold(2.5f);
        run.InAnus = ReferenceEquals(plug.Target, anus) && plug.Weight > 0.98f;
        run.MouthAtHips = mouth.Enter.Mouth;

        // Out, and the pick holds.
        Glide(BehindAt, 0f, 0.04f, 0.40f, 0.6f);
        HoldUntil(() => plug.Target == null, 1.5f);
        run.OutStillPicked = plug.Target == null && c.State.Active && c.State.Socket.Pick == SocketPick.Anus && c.A.Pick == SocketPick.Anus;

        // Brio stands up and turns round: the animation changes while nothing is in.
        Bent(c.Taker, -80f);
        c.Taker.Place(FaceMouthAt(0.40f), 180f, 1f);
        if (dropAtMouth)
            c.State.Socket.Reset();
        recording = true;

        // Into the mouth, a few strokes, and still.
        Glide(FaceMouthAt, 180f, 0.40f, 0.09f, 1.5f);
        Hold(1f);
        var strokes = (int)(2f * fps);
        for (var k = 1; k <= strokes; k++)
            Step(FaceMouthAt(0.09f + 0.04f * 0.5f * (1f - MathF.Cos(2f * MathF.PI * k * dt))), 180f);
        Hold(1f);
        run.InMouth = ReferenceEquals(plug.Target, mouth) && plug.Weight > 0.98f && c.State.Active;
        run.Shows = mouth.Enter.Mouth;
        run.Jaw = Jaw(c.Taker);
        run.Noted = c.World.Notes.Any(n => n.Contains("Brio \"Mouth\": the mouth goes round the plug", StringComparison.Ordinal));
        run.AtMouth = c.State.Sockets;
        IntimateBridge.Fill(run.View, c.State, "Brio Two", c.State.InStep(c.Micros), c.Micros);
        run.PressInMouth = c.State.Pick(SocketPick.Vagina, c.Micros);
        run.PickInMouth = c.State.Socket.Pick;

        // Out of the mouth: the face lets go of everything again.
        Glide(FaceMouthAt, 180f, 0.09f, 0.40f, 1.0f);
        var outAt = c.Seconds;
        if (HoldUntil(() => mouth.Enter.Mouth <= 0f && mouth.Enter.Open <= 0f && mouth.Enter.Hollow <= 0f, 2.5f))
            run.GoneAfter = (float)(c.Seconds - outAt);
        Hold(0.1f);
        run.FaceLeft = FaceMost(c.Taker);
        recording = false;

        // Brio bends over again: the plug goes back into the socket picked, or with no pick into the nearer one.
        Bent(c.Taker, 80f);
        c.Taker.Place(BehindAt(0.40f), 0f, 1f);
        Glide(BehindAt, 0f, 0.40f, 0.04f, 0.8f);
        for (var k = 0; k < (int)(2.5f * fps); k++)
        {
            Step(null, 0f);
            run.MouthAfterHips = MathF.Max(run.MouthAfterHips, mouth.Enter.Mouth);
        }

        run.InAnusAgain = ReferenceEquals(plug.Target, anus) && plug.Weight > 0.98f;
        run.InVaginaAgain = ReferenceEquals(plug.Target, vagina) && plug.Weight > 0.98f;
        run.ModeStayedOn = everOn && !offAfterOn;
        return run;
    }

    private static void PickThenMouth(T t)
    {
        foreach (var fps in new[] { 60f, 144f })
        {
            var picked = PlayPickThenMouth(fps, dropAtMouth: false);
            var plain = PlayPickThenMouth(fps, dropAtMouth: true);
            var at = $"pick then mouth at {fps:F0} fps";
            t.Check($"{at}: bent over, the plug goes into the vagina by itself; the anus picked in the menu, it goes over to it",
                picked.InVagina && picked.PickTaken && picked.InAnus && picked.MouthAtHips == 0f);
            t.Check($"{at}: it comes out and the pick holds", picked.OutStillPicked);
            t.Check($"{at}: Brio turns round and takes it in the mouth: the mouth face shows ({picked.Shows:F2}, jaw {picked.Jaw:F1} deg) and the log says so",
                picked.InMouth && picked.Shows > 0.99f && picked.Jaw > 10f && picked.Noted);

            // Bone by bone, both bodies, every frame from Brio turning round to the mouth face gone: the same as with no pick.
            var frames = Math.Min(picked.Poses.Count, plain.Poses.Count);
            var apart = 0f;
            for (var i = 0; i < frames; i++)
                apart = MathF.Max(apart, JoinApart(picked.Poses[i], plain.Poses[i]));
            t.Check($"{at}: in the mouth the pick changes nothing: every bone of both bodies is as with no pick, over {frames} frames ({apart * 1e6f:F2} um apart at the most)",
                frames > (int)(6f * fps) && picked.Poses.Count == plain.Poses.Count && apart < 1e-6f);
            t.Check($"{at}: meanwhile the menu has no row of sockets and no line about them, and a press does nothing ({picked.PressInMouth}); the pick stays ({picked.PickInMouth})",
                picked.AtMouth is { Both: true, Elsewhere: true, Shows: false, In: SocketPick.None } && picked.View is { ShowSockets: false, MayPickSocket: false, SocketNote.Length: 0, SocketUsed.Length: 0 }
                && picked.PressInMouth == PickResult.NotNow && picked.PickInMouth == SocketPick.Anus);
            t.Check($"{at}: out of the mouth, the face lets go of all of it within {picked.GoneAfter:F2} s ({picked.FaceLeft * 1000f:F4} mm left)",
                picked.GoneAfter < 2.5f && picked.FaceLeft < 1e-6f);
            t.Check($"{at}: the face never jumps on the way: fastest {picked.FaceSpeed * 100f:F1} cm/s ({picked.FaceWhere}), quickest change {picked.FaceKick:F1} m/s2",
                picked.FaceSpeed < 0.3f && picked.FaceKick < 6f);
            t.Check($"{at}: bent over again, it goes back into the anus picked (with no pick, into the vagina), and the mouth face stays away ({picked.MouthAfterHips:F2})",
                picked.InAnusAgain && plain.InVaginaAgain && picked.MouthAfterHips == 0f);
            t.Check($"{at}: intimate mode stays on the whole time, socket to socket to mouth and back", picked.ModeStayedOn && plain.ModeStayedOn);
        }
    }

    // ---- a climax with the plug in the mouth ----

    /// <summary> What one climax in the mouth came to. </summary>
    private sealed record MouthClimaxRun(
        bool On, bool Climaxed, float LeastShown, float GapBefore, float GapMost, float WideMost, float ClearBefore, float WorstClear, string WorstWhere, float LagMost,
        float Speed, float Kick, float JawSpeed, string Where, float EyeMost, List<Vector3[]> Mouth, List<float> Jaws, bool Row, List<bool> Full, float ClimaxOverAt);

    private static readonly string[] MouthClimaxWatched = ["j_f_ulip_01_l", "j_f_ulip_02_l", "j_f_uslip_l", "j_f_dlip_01_l", "j_f_dlip_02_l", "j_f_dslip_l", "j_f_lip_l", "j_f_dhoho_l", "j_f_hoho_l"];

    /// <summary>
    /// Aria's plug in Brio's mouth with intimate mode on, then Climax pressed and run through to "Again": Brio reacts, has
    /// a chosen face and trembles, as the plugin's defaults have it. <paramref name="girth"/>: how thick Aria's plug is.
    /// </summary>
    private static MouthClimaxRun PlayMouthClimax(float fps, bool climaxFace = true, bool opensUp = true, float girth = 1f, bool mouthFace = true)
    {
        var dt = 1f / fps;
        var face = FaceBody(FaceMouthAt(0.40f), 180f);
        var giver = PlugBodyWithFace(Vector3.Zero, 0f);
        foreach (var bone in giver.Partials[0].Bones.Where(x => x.Name.StartsWith("iv_ochinko_", StringComparison.Ordinal)))
            bone.Scale = new Vector3(girth, girth, 1f);
        giver.ResetPose();
        using var c = new Couple(giver: giver, taker: face) { Where = FaceMouthAt };
        PartTemplates.Set(c.B.Setup, PartTemplates.Mouth, true);
        c.B.Setup.ClimaxFace = climaxFace;
        c.B.Setup.MouthFace = mouthFace;
        MouthSetup(c.B.Setup).AutoOpen = opensUp;
        c.GlideTo(0.40f, 0.05f, 1.5f, dt);
        c.Run(1f, dt);
        var mouth = MouthOf(c.B);
        var plug = c.A.Plugs[0];

        // How far the lips are from the plug's own skin where it passes them, as swollen as its bones are right now: in the
        // face's own frame, whatever the head does. Below 0: into the skin. Also how swollen it is there, and how wide the
        // lips take it to be, in metres.
        (float Clear, bool Upper, float Swell, float Real, float Shown) Lips()
        {
            var faceNow = face.Now("j_f_face", 1);
            Vector3 Local(Vector3 model) => Vector3.Transform(model - faceNow.Pos, Quaternion.Conjugate(faceNow.Rot));
            var upper = Local(face.Now("j_f_ulip_01_l", 1).Pos);
            var e = mouth.Enter;
            for (var i = 0; i + 1 < 6 && i < plug.Count; i++)
            {
                var (p, q) = (Local(ModelOf(face, plug.ChainWorld[i])), Local(ModelOf(face, plug.ChainWorld[i + 1])));
                if ((p.Z - upper.Z) * (q.Z - upper.Z) > 0f || MathF.Abs(q.Z - p.Z) <= 1e-6f)
                    continue;

                // Every lip, the sides as well, against the plug as it is bent and as swollen as it is where it passes them.
                var share = (upper.Z - p.Z) / (q.Z - p.Z);
                var swell = c.Girth(i) + (c.Girth(i + 1) - c.Girth(i)) * share;
                var real = LinkEngine.RadiusAtEntrance(plug, e.Outside, e.GirthOwn) * swell;
                var (inner, _, where, _) = LipsInto(c.A, face, real);
                return (-inner, where.StartsWith("j_f_u", StringComparison.Ordinal), swell, real, e.MouthWide * LinkEngine.ShaftRadiusUsual);
            }

            return (float.NaN, false, 1f, 0f, 0f);
        }

        var clearBefore = float.MaxValue;
        c.Run(1.5f, dt, () =>
        {
            var lips = Lips();
            if (!float.IsNaN(lips.Clear))
                clearBefore = MathF.Min(clearBefore, lips.Clear);
        });

        var on = c.State.Active && ReferenceEquals(plug.Target, mouth) && mouth.Enter.Mouth > 0.99f;
        float Gap() => face.Now("j_f_ulip_01_l", 1).Pos.Y - face.Now("j_f_dlip_01_l", 1).Pos.Y;
        var gapBefore = Gap();
        var wideBefore = mouth.Enter.MouthWide;
        c.Press(IntimateButton.Climax);

        float leastShown = 1f, gapMost = 0f, wideMost = 0f, worstClear = float.MaxValue, lagMost = 0f, speed = 0f, kick = 0f, jawSpeed = 0f, eyeMost = 0f;
        var (worstWhere, where) = (string.Empty, string.Empty);
        var climaxed = false;
        var row = false;
        var last = new Dictionary<string, (Vector3 Off, Vector3 Velocity, bool Has)>();
        var lastJaw = Jaw(face);
        var mouthBones = new List<Vector3[]>();
        var jaws = new List<float>();
        var full = new List<bool>();
        var overAt = -1;
        c.Run(ToAgain + 0.5f, dt, () =>
        {
            var times = c.State.Times(c.Micros);
            var e = mouth.Enter;
            climaxed |= times.Phase == IntimatePhase.Climax;
            if (climaxed && overAt < 0 && times.Phase != IntimatePhase.Climax)
                overAt = full.Count;
            full.Add(LinkEngine.MouthShown(c.B) >= 1f);
            if (times.Phase is IntimatePhase.Climax or IntimatePhase.Build)
                leastShown = MathF.Min(leastShown, e.Mouth);
            gapMost = MathF.Max(gapMost, Gap());
            wideMost = MathF.Max(wideMost, e.MouthWide / wideBefore);
            eyeMost = MathF.Max(eyeMost, TurnedAgainst(face, "j_f_eye_l", "j_f_face", 1));
            row |= IntimateBridge.SocketsOf(c.State, c.Own).Shows;

            var lips = Lips();
            if (!float.IsNaN(lips.Clear) && e.Depth > 0f)
            {
                lagMost = MathF.Max(lagMost, lips.Real - lips.Shown);
                if (lips.Clear < worstClear)
                    (worstClear, worstWhere) = (lips.Clear, $"{(lips.Upper ? "upper" : "lower")} lip, {times.Phase} at {times.StageTime:F2} s, {lips.Swell:F2}x as thick there");
            }

            foreach (var name in MouthClimaxWatched)
            {
                var off = FaceMoved(face, name);
                if (last.TryGetValue(name, out var was))
                {
                    var velocity = (off - was.Off) / dt;
                    if (velocity.Length() > speed)
                        (speed, where) = (velocity.Length(), $"{name}, {times.Phase} at {times.StageTime:F2} s");
                    if (was.Has)
                        kick = MathF.Max(kick, (velocity - was.Velocity).Length() / dt);
                    last[name] = (off, velocity, true);
                }
                else
                {
                    last[name] = (off, Vector3.Zero, false);
                }
            }

            var jaw = Jaw(face);
            jawSpeed = MathF.Max(jawSpeed, MathF.Abs(jaw - lastJaw) / dt);
            lastJaw = jaw;
            mouthBones.Add(MouthClimaxWatched.Select(n => FaceMoved(face, n)).ToArray());
            jaws.Add(jaw);
        });

        return new MouthClimaxRun(on, climaxed, leastShown, gapBefore, gapMost, wideMost, clearBefore, worstClear, worstWhere, lagMost, speed, kick, jawSpeed, where, eyeMost, mouthBones, jaws, row, full, overAt * dt);
    }

    /// <summary> How far the lips may be behind a plug swelling in its climax, in metres: as far as they may press into its skin. </summary>
    private const float SwellLagMost = 0.002f;

    private static void MouthClimax(T t)
    {
        var runs = new[] { 30f, 60f, 144f }.Select(fps => (Fps: fps, Run: PlayMouthClimax(fps))).ToList();
        foreach (var (fps, run) in runs)
        {
            var at = $"climax in the mouth at {fps:F0} fps";
            t.Check($"{at}: the plug in the mouth begins intimate mode, the climax runs through, and the mouth face stays on all through it (at least {run.LeastShown:F2})",
                run.On && run.Climaxed && run.LeastShown > 0.95f);
            t.Check($"{at}: the lips go wider round the swelling plug ({run.GapBefore * 1000f:F1} mm apart before, up to {run.GapMost * 1000f:F1}; the plug {run.WideMost:F2}x as thick at the most), "
                    + $"following the swelling at most {run.LagMost * 1000f:F2} mm behind (under {SwellLagMost * 1000f:F1} mm)",
                run.GapMost > run.GapBefore + 0.002f && run.WideMost > 1.15f && run.LagMost < SwellLagMost);

            // Every lip, the sides as well, against the plug as swollen as it is where it passes them: resting on its skin
            // before, and through every pulse at most as far behind the swelling as the lips may be.
            t.Check($"{at}: the lips rest on the plug's skin before the climax, from 0.5 mm clear of it to 2 mm into it ({-run.ClearBefore * 1000f:F1} mm in), and through every pulse "
                    + $"no lip goes more than {SwellLagMost * 1000f:F0} mm further into it ({-run.WorstClear * 1000f:F1} at worst: {run.WorstWhere})",
                run.ClearBefore is <= 0.0005f and >= -0.002f && run.WorstClear >= run.ClearBefore - SwellLagMost);
            t.Check($"{at}: the climax face's eyes roll up over it ({run.EyeMost:F1} deg) and the menu has no row of sockets", run.EyeMost > 9f && !run.Row);
        }

        var text = string.Join("; ", runs.Select(r => $"{r.Fps:F0} fps: fastest {r.Run.Speed * 100f:F1} cm/s ({r.Run.Where}), quickest change {r.Run.Kick:F1} m/s2, jaw {r.Run.JawSpeed:F0} deg/s"));
        t.Check($"climax in the mouth: no lip, corner or cheek jumps, at any frame rate ({text})",
            runs.All(r => r.Run.Speed < 0.3f && r.Run.Kick < 6f && r.Run.JawSpeed < 160f) && runs.Max(r => r.Run.Speed) < 1.35f * runs.Min(r => r.Run.Speed) + 0.01f);

        // The climax face takes none of the mouth: with it off, the jaw, the lips and the cheeks are the same on every frame
        // while the mouth face is all there. (In this scene the head drawing back after the climax all but lets the plug out
        // at the very end: the mouth face then gives the chosen face part of the mouth back, and the climax face dims the
        // chosen face.) A mouth that does not open by itself stays shut: there the mouth face changes nothing on any frame.
        var with = runs.First(r => r.Fps == 60f).Run;
        var without = PlayMouthClimax(60f, climaxFace: false);
        var shut = PlayMouthClimax(60f, opensUp: false);
        var shutOff = PlayMouthClimax(60f, opensUp: false, mouthFace: false);
        static int Shown(MouthClimaxRun x, MouthClimaxRun y)
        {
            var n = 0;
            while (n < x.Full.Count && n < y.Full.Count && x.Full[n] && y.Full[n])
                n++;
            return n;
        }

        float Apart(MouthClimaxRun x, MouthClimaxRun y) => x.Mouth.Zip(y.Mouth).Take(Shown(x, y)).Max(p => p.First.Zip(p.Second).Max(q => Vector3.Distance(q.First, q.Second)));
        float JawApart(MouthClimaxRun x, MouthClimaxRun y) => x.Jaws.Zip(y.Jaws).Take(Shown(x, y)).Max(p => MathF.Abs(p.First - p.Second));
        var frames = Shown(with, without);
        var shutApart = shut.Mouth.Zip(shutOff.Mouth).Max(p => p.First.Zip(p.Second).Max(q => Vector3.Distance(q.First, q.Second)));
        var shutJaw = shut.Jaws.Zip(shutOff.Jaws).Max(p => MathF.Abs(p.First - p.Second));
        t.Check($"climax in the mouth: the climax face takes none of the mouth: with it off, the lips and cheeks are {Apart(with, without) * 1e6f:F2} um apart and the jaw {JawApart(with, without):F4} deg on any frame "
                + $"(eyes {with.EyeMost:F1} and {without.EyeMost:F1} deg up), over the first {frames / 60f:F1} s, while the mouth face is all there, past the end of the climax at {with.ClimaxOverAt:F1} s",
            with.Mouth.Count == without.Mouth.Count && Apart(with, without) < 1e-6f && JawApart(with, without) < 0.001f
            && with.EyeMost > 9f && without.EyeMost < 0.5f && with.ClimaxOverAt > 0f && frames / 60f > with.ClimaxOverAt);
        t.Check($"climax in the mouth: with \"Opens up\" off the mouth face never shows, and the jaw, lips and cheeks are as with it off on every frame of the climax "
                + $"({shutApart * 1e6f:F2} um and {shutJaw:F4} deg apart over {shut.Mouth.Count / 60f:F1} s)",
            shut.Mouth.Count == shutOff.Mouth.Count && shut.Mouth.Count > 0 && !shut.Full.Any(x => x) && shutApart < 1e-6f && shutJaw < 0.001f && shut.Climaxed);

        // A thick plug through its climax: the lips rest on it before; at the top of a pulse it is as thick as a 1.7 one,
        // wider than the mouth opens, and the lips go only a little way into it.
        var thick = PlayMouthClimax(60f, girth: 1.4f);
        var thickOff = PlayMouthClimax(60f, girth: 1.4f, mouthFace: false);
        t.Check($"climax in the mouth, 1.4 thick: on its skin before the climax ({-thick.ClearBefore * 1000f:F1} mm in); at the top of a pulse the lips go {-thick.WorstClear * 1000f:F1} mm into it ({thick.WorstWhere}), "
                + $"at most {SwellLagMost * 1000f:F0} mm further, against {-thickOff.ClearBefore * 1000f:F1} and {-thickOff.WorstClear * 1000f:F1} mm with the mouth face off",
            thick.On && thick.Climaxed && thick.ClearBefore is <= 0.0005f and >= -0.002f && thick.WorstClear >= thick.ClearBefore - SwellLagMost
            && -thick.WorstClear < 0.4f * -thickOff.WorstClear);
    }
}
