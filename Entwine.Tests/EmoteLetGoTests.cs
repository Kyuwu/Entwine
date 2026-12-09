using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Deform;
using static Entwine.Tests.SceneKit;

namespace Entwine.Tests;

/// <summary>
/// A character plays an emote that is over by itself (a pet, a wave) while its hands hold something: they let go
/// smoothly so the emote plays as animated, and take hold of the same again right after it, without the wait a new
/// link has. Looping emotes (dances, sitting) leave hands holding. The host says which is which (Member.Emoting); the
/// sorting of the game's emote sheet that tells it is checked here too, on rows like the game's own.
/// </summary>
internal static class EmoteLetGoTests
{
    private const float Fps = 60f;

    public static void Run(T t)
    {
        Sorting(t);
        WhileHolding(t);
        OtherOneEmotes(t);
        ShorterThanTheFade(t);
        TwoInARow(t);
        WalksAwayMeanwhile(t);
        LoopKeepsHold(t);
        WhilePlaced(t);
        PlaceKeptMeanwhile(t);
        WhileTouching(t);
        WhileHugging(t);
        NothingHeld(t);
    }

    // ---- the game's emote sheet ----

    /// <summary> Rows as the game has them (patch 7.x): the animations, their keys and Pause flags, and the emote modes. </summary>
    private static readonly EmoteRow[] Sheet =
    [
        new(105, "Pet", 0, [(3177, "emote/stroke_top", false), (3179, "emote/u_stroke_top", false), (3174, "emote_ajust/u_stroke_side", false)]),
        new(16, "Wave", 0, [(706, "emote/goodbye_st", false), (663, "emote/j_goodbye_st", false), (652, "emote/s_goodbye_st", false), (681, "emote/u_goodbye_st", false)]),
        new(112, "Hug", 0, [(3753, "emote/hug", false), (3756, "emote/u_hug", false), (3759, "emote_ajust/u_hug", false)]),
        new(11, "Dance", 0, [(700, "emote/dance", false)]),
        new(13, "Doze", 0, [(703, "emote/doze", false), (657, "emote/j_doze", false), (646, "emote/s_doze", false), (679, "emote/u_doze", false)]),
        new(50, "Sit", 2, [(643, "emote/sit", true), (642, "event_base/event_base_chair_start", false)]),
        new(52, "Sit on Ground", 1, [(654, "emote/jmn", true), (653, "event_base/event_base_ground_start", false)]),
        new(173, "Box Step", 39, [(6258, "emote/dance09_loop", true), (6257, "emote/dance09_start", false)]),
        new(218, "Change Pose", 0, [(7405, "emote/pose05_loop", true), (7404, "emote/pose05_start", false)]),
        new(69, "Smile", 0, [(605, "facial/pose/smile", false)]),
        new(900, string.Empty, 0, [(9001, "emote_sp/made_up", false)]),

        // Made up: an emote that is over by itself sharing an animation with a loop. The loop wins.
        new(901, "Shared", 0, [(9002, "emote/made_up", false), (6257, "emote/dance09_start", false)]),
    ];

    private static void Sorting(T t)
    {
        var sorted = EmoteSorter.Sort(Sheet);
        t.Check("emote sheet: a pet, a wave and a hug are emotes that are over by themselves, every animation they play",
            new ushort[] { 3177, 3179, 3174, 706, 663, 652, 681, 3753, 3756, 3759 }.All(sorted.Once.ContainsKey) && sorted.Once[3179] == "Pet");
        t.Check("emote sheet: dancing, dozing, sitting, sitting on the ground, a bought dance with its start, and a changed pose loop",
            new ushort[] { 700, 703, 679, 643, 642, 654, 653, 6258, 6257, 7405, 7404 }.All(id => sorted.Loops.ContainsKey(id) && !sorted.Once.ContainsKey(id)));
        t.Check("emote sheet: a face is no emote at all", !sorted.Once.ContainsKey(605) && !sorted.Loops.ContainsKey(605));
        t.Check("emote sheet: an animation shared with a loop counts as a loop, the rest of that emote does not",
            sorted.Loops.ContainsKey(6257) && !sorted.Once.ContainsKey(6257) && sorted.Once.ContainsKey(9002));
        t.Check("emote sheet: an emote without a name is still one, under its row", sorted.Once.TryGetValue(9001, out var unnamed) && unnamed == "emote #900");

        // The slots of a character's timeline sequencer: fourteen of them, most of them empty or the idle.
        var slots = new ushort[14];
        slots[0] = 3; // idle, no emote
        t.Check("emote slots: just the idle is no emote", sorted.Read(slots).Kind == EmoteKind.None);
        slots[2] = 643;
        var sitting = sorted.Read(slots);
        t.Check("emote slots: sitting is a loop", sitting is { Kind: EmoteKind.Loop, Name: "Sit", Slot: 2 });
        slots[3] = 3179;
        var pet = sorted.Read(slots);
        t.Check($"emote slots: a pet while seated is an emote that is over by itself, before the loop ({pet})", pet is { Kind: EmoteKind.Once, Name: "Pet", Timeline: 3179, Slot: 3 });
        t.Check("emote slots: nothing in them at all is no emote", sorted.Read(new ushort[14]).Kind == EmoteKind.None && sorted.Read(ReadOnlySpan<ushort>.Empty).Kind == EmoteKind.None);
    }

    // ---- the scene ----

    /// <summary>
    /// Two side by side, facing the same way, the first one's right hand holding the second one's left: Aria Vale
    /// holds Brio Two's hand.
    /// </summary>
    private sealed class Scene : IDisposable
    {
        public readonly FakeCharacter One = FakeCharacter.WithSockets(Vector3.Zero, 0f);
        public readonly FakeCharacter Two = FakeCharacter.WithSockets(new Vector3(-0.60f, 0, 0), 0f);
        public readonly World World = new() { HandsEnabled = true };
        public readonly Member A, B;
        public readonly ArmMover MyArm, TheirArm;
        public readonly Steady Mine, Theirs;
        public readonly Owners Owners = new();
        public int Frame;

        public Scene(bool hold = true)
        {
            A = World.Add(One, "Aria Vale");
            B = World.Add(Two, "Brio Two");
            foreach (var hand in A.Setup.Hands!)
            {
                hand.GrabDistance = 0.6f;
                hand.Enabled = hand.End == "j_te_r";
            }

            foreach (var hand in B.Setup.Hands!)
                hand.Enabled = hold && hand.End == "j_te_l";

            MyArm = new ArmMover(One, "r");
            TheirArm = new ArmMover(Two, "l");
            Mine = new Steady(One, Arms);
            Theirs = new Steady(Two, Arms);
            World.Run(90);
        }

        public HandState MyHand => A.Hands.First(h => h.Setup.End == "j_te_r");
        public HandState TheirHand => B.Hands.First(h => h.Setup.End == "j_te_l");

        /// <summary> One frame: the emote's arm moves as given, then the engine runs and the arms are watched. </summary>
        public void Step()
        {
            World.Frame(1f / Fps);
            Mine.Sample();
            Theirs.Sample();
            Owners.Sample(A.Hands.Concat(B.Hands));
            Frame++;
        }

        public void Dispose()
        {
            One.Dispose();
            Two.Dispose();
        }
    }

    /// <summary> A pet: the arm comes up and forward to the other's head, strokes, and goes down again, over <paramref name="length"/> seconds. 0 to 1 how far it is in, as the game blends into it and out. </summary>
    private static void Pet(ArmMover arm, float s, float length)
    {
        if (s < 0f || s > length)
        {
            arm.Pose(0f, 0f, 0f, 0f, 0f);
            return;
        }

        var up = DeformMath.SmoothStep(0f, 0.35f, s) * (1f - DeformMath.SmoothStep(length - 0.35f, length, s));
        var stroke = 8f * MathF.Sin(s * 11f) * up;
        arm.Pose(105f * up + stroke, 25f * up, 60f * up - stroke, -30f * up, 10f * MathF.Sin(s * 9f) * up);
    }

    /// <summary>
    /// Watches the arms for jumps beyond what the emote's own animation does, which is fast: how much further a joint
    /// goes in a frame than the animation takes it, and how much more its step changes from one frame to the next than
    /// the animation's own does (a snap shows as such a kick, a smooth swing does not).
    /// </summary>
    internal sealed class Steady
    {
        private readonly FakeCharacter body;
        private readonly (string Name, int Partial)[] bones;
        private readonly Dictionary<string, (Vector3 Now, Vector3 Animated, Vector3 Step, Vector3 AnimatedStep, bool HasStep)> last = new();
        private readonly Dictionary<string, (Quaternion Rot, Quaternion Turn, float Angle)> turns = new();
        private int frame;
        public float Beyond, Kick;

        /// <summary> A bone that turns a real way one frame and most of the way back the next, as the emote checks count them. </summary>
        public int Flicks;
        public string Where = string.Empty, KickWhere = string.Empty;

        public Steady(FakeCharacter body, params (string, int)[] bones)
        {
            this.body = body;
            this.bones = bones;
        }

        public void Sample()
        {
            foreach (var (name, partial) in bones)
            {
                var rot = body.Now(name, partial).Rot;
                if (turns.TryGetValue(name, out var had))
                {
                    var turn = Quaternion.Normalize(rot * Quaternion.Conjugate(had.Rot));
                    var angle = 2f * MathF.Acos(MathF.Min(1f, MathF.Abs(turn.W))) * 180f / MathF.PI;
                    var both = Quaternion.Normalize(turn * had.Turn);
                    var over = 2f * MathF.Acos(MathF.Min(1f, MathF.Abs(both.W))) * 180f / MathF.PI;
                    if (angle > 6f && had.Angle > 6f && over < 0.4f * (angle + had.Angle))
                        Flicks++;
                    turns[name] = (rot, turn, angle);
                }
                else
                {
                    turns[name] = (rot, Quaternion.Identity, 0f);
                }

                var now = body.WorldNow(name, partial);
                var animated = Animated(body, name, partial);
                if (last.TryGetValue(name, out var was))
                {
                    var step = now - was.Now;
                    var animatedStep = animated - was.Animated;
                    var beyond = step.Length() - animatedStep.Length();
                    if (beyond > Beyond)
                        (Beyond, Where) = (beyond, $"{name} @{frame}");
                    if (was.HasStep)
                    {
                        var kick = (step - was.Step).Length() - (animatedStep - was.AnimatedStep).Length();
                        if (kick > Kick)
                            (Kick, KickWhere) = (kick, $"{name} @{frame}");
                    }

                    last[name] = (now, animated, step, animatedStep, true);
                }
                else
                {
                    last[name] = (now, animated, Vector3.Zero, Vector3.Zero, false);
                }
            }

            frame++;
        }

        public override string ToString() => $"beyond the animation {Beyond * 100f:F1} cm a frame at most ({Where}), kick {Kick * 100f:F1} cm ({KickWhere}), {Flicks} flicks";

        /// <summary> No joint goes more than 4 cm a frame further than the animation, nor kicks more than 1.5 cm beyond it, nor flicks. </summary>
        public bool Smooth => Beyond < 0.04f && Kick < 0.015f && Flicks == 0;
    }

    /// <summary> No rougher than the same hand taking hold in the first place, or than <see cref="Steady.Smooth"/> allows anyway. </summary>
    private static bool AsSmooth(Steady emote, Steady first)
        => emote.Smooth || (emote.Beyond <= MathF.Max(first.Beyond, 0.04f) + 0.002f && emote.Kick <= first.Kick + 0.002f && emote.Flicks == 0);

    private static (string Text, bool Ok) Smooth(Scene scene)
        => ($"{scene.Mine}; the other's {scene.Theirs}", scene.Mine.Smooth && scene.Theirs.Smooth);

    /// <summary> The log's line as an emote ends, in whatever way the computer writes numbers. </summary>
    private static bool Over(string note, string who, float seconds, bool again)
        => note == $"{who}'s emote is over after {seconds:F1} s{(again ? ": hands take hold again" : string.Empty)}";

    private static int Frames(float seconds) => (int)MathF.Round(seconds * Fps);

    // ---- holding hands ----

    /// <summary>
    /// She holds his hand and pets him. Her hands let go smoothly, her arm plays the pet as animated
    /// all the way to his head, and right after it she holds his hand again, without the usual wait.
    /// </summary>
    private static void WhileHolding(T t)
    {
        using var scene = new Scene();
        var (a, b) = (scene.MyHand, scene.TheirHand);
        var heldBefore = ReferenceEquals(a.Partner, b) && a.Weight > 0.99f;
        var start = scene.World.Notes.Count;
        var from = start;

        var length = 2.4f;
        var asAnimated = 0;
        var worstOff = 0f;
        var other = new List<string>();
        for (var k = 0; k < Frames(length); k++)
        {
            var s = k / Fps;
            scene.A.Emoting = true;
            scene.A.EmoteName = "Pet";
            Pet(scene.MyArm, s, length);
            scene.Step();

            // From 0.6 s into the emote the arm is wholly the animation's, and the hand it held hangs free.
            if (s >= 0.6f)
            {
                var off = MathF.Max(Off(scene.One, "j_te_r").Length(), Off(scene.One, "j_ude_b_r").Length());
                worstOff = MathF.Max(worstOff, MathF.Max(off, Off(scene.Two, "j_te_l").Length()));
                if (off < 0.001f)
                    asAnimated++;
            }

            other.AddRange(scene.World.Notes.Skip(from).Where(n => n.Contains(" takes ") || n.Contains(" touches ")));
            from = scene.World.Notes.Count;
        }

        var during = Frames(length) - Frames(0.6f);
        scene.A.Emoting = false;
        var endedAt = scene.Frame;
        var tookAt = -1;
        for (var k = 0; k < Frames(1.5f); k++)
        {
            Pet(scene.MyArm, length + k / Fps, length);
            scene.Step();
            if (tookAt < 0 && ReferenceEquals(a.Partner, b) && ReferenceEquals(b.Partner, a))
                tookAt = scene.Frame - endedAt;
        }

        var notes = scene.World.Notes.Skip(start).ToList();
        var smooth = Smooth(scene);
        t.Check($"emote while holding hands: held before ({a.Weight:F2})", heldBefore);
        t.Check($"emote while holding hands: the pet plays as animated once let go ({asAnimated} of {during} frames within 1 mm, the most off {worstOff * 1000f:F1} mm), and his hand hangs free",
            asAnimated == during && worstOff < 0.001f);
        t.Check($"emote while holding hands: nothing else takes a hand meanwhile ({string.Join(" | ", other)})", other.Count == 0);
        t.Check($"emote while holding hands: right after it they hold hands again, without the {LinkEngine.TakeAfter:F1} s wait ({tookAt} frames after it ended)",
            tookAt >= 0 && tookAt <= 2 && a.Weight > 0.99f && b.Weight > 0.99f);
        t.Check($"emote while holding hands: letting go and taking hold are smooth ({smooth.Text})", smooth.Ok);
        t.Check($"emote while holding hands: the log says so ({string.Join(" | ", notes)})",
            notes.Contains("Aria Vale plays an emote (Pet): hands let go") && notes.Any(n => Over(n, "Aria Vale", 2.4f, true))
            && notes.Count(n => n.Contains(" lets go of ")) == 2 && notes.Count(n => n.Contains(" takes ")) == 2 && scene.Owners.Fights().Count == 0);
    }

    /// <summary> He pets her instead: his hand lets go and comes back the same way, and hers, which held it, follows. </summary>
    private static void OtherOneEmotes(T t)
    {
        using var scene = new Scene();
        var (a, b) = (scene.MyHand, scene.TheirHand);
        var length = 1.8f;
        var free = 0;
        for (var k = 0; k < Frames(length); k++)
        {
            scene.B.Emoting = true;
            scene.B.EmoteName = "Wave";
            Pet(scene.TheirArm, k / Fps, length);
            scene.Step();
            if (k / Fps >= 0.6f && Off(scene.Two, "j_te_l").Length() < 0.001f && Off(scene.One, "j_te_r").Length() < 0.001f)
                free++;
        }

        scene.B.Emoting = false;
        var endedAt = scene.Frame;
        var tookAt = -1;
        for (var k = 0; k < Frames(1.5f); k++)
        {
            Pet(scene.TheirArm, length + k / Fps, length);
            scene.Step();
            if (tookAt < 0 && ReferenceEquals(a.Partner, b))
                tookAt = scene.Frame - endedAt;
        }

        var smooth = Smooth(scene);
        t.Check($"emote by the one held: both arms are the animation's once let go ({free} of {Frames(length) - Frames(0.6f)} frames)", free == Frames(length) - Frames(0.6f));
        t.Check($"emote by the one held: and hold hands again right after it ({tookAt} frames; {smooth.Text})",
            tookAt is >= 0 and <= 2 && a.Weight > 0.99f && smooth.Ok
            && scene.World.Notes.Contains("Brio Two plays an emote (Wave): hands let go"));
    }

    /// <summary>
    /// A blink of an emote, over before the hands have let go (a tenth of a second): the hold dips and comes back,
    /// never lets go, and moves no faster than it does anyway.
    /// </summary>
    private static void ShorterThanTheFade(T t)
    {
        using var scene = new Scene();
        var (a, b) = (scene.MyHand, scene.TheirHand);
        var least = 1f;
        var from = scene.World.Notes.Count;
        for (var k = 0; k < Frames(1.5f); k++)
        {
            scene.A.Emoting = k < 6;
            scene.A.EmoteName = "Pet";
            scene.Step();
            least = MathF.Min(least, a.Weight);
        }

        var notes = scene.World.Notes.Skip(from).ToList();
        var smooth = Smooth(scene);
        t.Check($"emote shorter than letting go: the hold dips to {least:F2} and comes back without letting go ({string.Join(" | ", notes)}; {smooth.Text})",
            least is > 0.02f and < 0.99f && ReferenceEquals(a.Partner, b) && a.Weight > 0.99f && b.Weight > 0.99f
            && !notes.Any(n => n.Contains(" lets go of ") || n.Contains(" takes ")) && smooth.Ok);
    }

    /// <summary> Two emotes with a moment between them, too short to take hold again: they hold hands again after the second. </summary>
    private static void TwoInARow(T t)
    {
        using var scene = new Scene();
        var (a, b) = (scene.MyHand, scene.TheirHand);
        var from = scene.World.Notes.Count;
        var length = 1.2f;
        var gap = Frames(0.1f);
        var total = 2 * Frames(length) + gap;
        for (var k = 0; k < total; k++)
        {
            var second = k >= Frames(length) + gap;
            var inGap = k >= Frames(length) && !second;
            scene.A.Emoting = !inGap;
            scene.A.EmoteName = second ? "Wave" : "Pet";
            Pet(scene.MyArm, second ? (k - Frames(length) - gap) / Fps : k / Fps, length);
            scene.Step();
        }

        scene.A.Emoting = false;
        var endedAt = scene.Frame;
        var tookAt = -1;
        for (var k = 0; k < Frames(1.5f); k++)
        {
            scene.Step();
            if (tookAt < 0 && ReferenceEquals(a.Partner, b) && a.Weight > 0f)
                tookAt = scene.Frame - endedAt;
        }

        var notes = scene.World.Notes.Skip(from).ToList();
        var smooth = Smooth(scene);
        t.Check($"two emotes in a row: they hold hands again after the second ({tookAt} frames after it; {smooth.Text}; {string.Join(" | ", notes)})",
            tookAt is >= 0 and <= 2 && a.Weight > 0.99f && notes.Count(n => n.Contains(" plays an emote ")) == 2
            && !notes.Any(n => n.Contains("does not take hold")) && smooth.Ok);
    }

    /// <summary> He walks off while she pets the air: once her emote is over nothing is taken again, and the log says why. </summary>
    private static void WalksAwayMeanwhile(T t)
    {
        using var scene = new Scene();
        var (a, b) = (scene.MyHand, scene.TheirHand);
        var from = scene.World.Notes.Count;
        var length = 2f;
        for (var k = 0; k < Frames(length); k++)
        {
            var s = k / Fps;
            scene.A.Emoting = true;
            scene.A.EmoteName = "Pet";
            Pet(scene.MyArm, s, length);
            scene.Two.Place(new Vector3(-0.60f - 1.5f * DeformMath.SmoothStep(0.5f, 1.5f, s), 0f, 0f), 0f, 1f);
            scene.Step();
        }

        scene.A.Emoting = false;
        scene.World.Run(Frames(2f));
        var notes = scene.World.Notes.Skip(from).ToList();
        t.Check($"walking away during the emote: nothing is taken again after it, and the log says so ({string.Join(" | ", notes)})",
            a.Partner == null && b.Partner == null && a.ResumeHand == null && b.ResumeHand == null && scene.One.PoseIsUntouched(out _)
            && notes.Contains("Aria Vale \"Right hand\" does not take hold of Brio Two \"Left hand\" again after the emote (out of reach, or taken)"));

        // And when he comes back, they take hold as two hands do that have only just come close: after the usual wait.
        scene.Two.Place(new Vector3(-0.60f, 0f, 0f), 0f, 1f);
        var frames = 0;
        while (frames < 120 && a.Partner == null)
        {
            scene.Step();
            frames++;
        }

        t.Check($"walking away during the emote: back again later, they take hold after the usual wait ({frames / Fps:F2} s)", a.Partner != null && frames >= Frames(LinkEngine.TakeAfter));
    }

    /// <summary> A dance, which loops: the host does not call it an emote, and the hands hold through it as before. </summary>
    private static void LoopKeepsHold(T t)
    {
        using var scene = new Scene();
        var (a, b) = (scene.MyHand, scene.TheirHand);
        var from = scene.World.Notes.Count;
        var held = 0;
        for (var k = 0; k < Frames(4f); k++)
        {
            var s = k / Fps;
            var into = DeformMath.SmoothStep(0f, 0.4f, s);
            scene.MyArm.Pose(into * (40f + 25f * MathF.Sin(s * 3.1f)), into * (20f + 15f * MathF.Sin(s * 2.3f)), into * (40f + 25f * MathF.Sin(s * 4.3f)), 0f, 0f);
            scene.Step();
            if (a.Holding)
                held++;
        }

        t.Check($"a looping emote (a dance): the hands hold through it ({held} of {Frames(4f)} frames; {string.Join(" | ", scene.World.Notes.Skip(from))})",
            held == Frames(4f) && ReferenceEquals(a.Partner, b) && !scene.World.Notes.Skip(from).Any(n => n.Contains(" emote ") || n.Contains(" lets go of ")));
    }

    // ---- a placed hand, a touch, a hug ----

    /// <summary>
    /// His right hand rests on her shoulder where he put it; he waves. The hand comes off for the emote and goes straight
    /// back to the place afterwards: it never stops belonging to it, so the log never says it came away.
    /// </summary>
    private static void WhilePlaced(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.40f), 180f, 0.94f);
        var (world, a, b) = FieldScene(one, two);
        a.Setup.Hugs = b.Setup.Hugs = false;
        foreach (var hand in a.Setup.Hands!)
            hand.Touch = false;
        (a.Setup.Hands[Right].PinTo, a.Setup.Hands[Right].PinSpot) = ("Brio Two", "Left shoulder");

        // Put there in the first place, for what going back to the place is to be as smooth as.
        var first = new Steady(one, Arms);
        for (var k = 0; k < 120; k++)
        {
            world.Frame();
            first.Sample();
        }

        var hand0 = a.Hands[Right];
        var on = hand0.Spot?.Setup.Name == "Left shoulder" && hand0.Weight > 0.99f;
        var arm = new ArmMover(one, "r");
        var jumps = new Steady(one, Arms);
        var from = world.Notes.Count;
        var length = 2f;
        var free = 0;
        var kept = true;
        for (var k = 0; k < Frames(length); k++)
        {
            a.Emoting = true;
            a.EmoteName = "Wave";
            Pet(arm, k / Fps, length);
            world.Frame();
            jumps.Sample();
            kept &= hand0.PinOwner != null;
            if (k / Fps >= 0.7f && Off(one, "j_te_r").Length() < 0.001f)
                free++;
        }

        a.Emoting = false;
        var endedAt = 0;
        var backAt = -1;
        for (var k = 0; k < Frames(1.5f); k++)
        {
            world.Frame();
            jumps.Sample();
            endedAt++;
            if (backAt < 0 && hand0.Spot != null)
                backAt = endedAt;
        }

        var notes = world.Notes.Skip(from).ToList();
        t.Check($"emote while a hand is placed: it comes off for the emote ({free} of {Frames(length) - Frames(0.7f)} frames as animated) and goes straight back after ({backAt} frames), still belonging to the place ({string.Join(" | ", notes)})",
            on && kept && free == Frames(length) - Frames(0.7f) && backAt is >= 1 and <= 2 && hand0.Spot?.Setup.Name == "Left shoulder" && hand0.Weight > 0.99f
            && !notes.Any(n => n.Contains("comes away")) && notes.Contains("Aria Vale plays an emote (Wave): hands let go"));
        t.Check($"emote while a hand is placed: as smoothly as it went there in the first place ({jumps}; put there: {first})", AsSmooth(jumps, first));
    }

    /// <summary>
    /// Two players have each put a hand on his head; hers is there, the other's waits. She cheers: her hand comes off
    /// for the emote, but the place stays hers, so the other hand does not take it, and hers goes back after.
    /// </summary>
    private static void PlaceKeptMeanwhile(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(0.12f, 0f, 0.32f), 180f, 1f);
        using var three = FakeCharacter.WithSockets(new Vector3(-0.12f, 0f, 0.32f), 180f, 1f);
        var world = new World { HandsEnabled = true, PlainHands = true };
        var a = world.Add(one, "Aria Vale");
        var b = world.Add(two, "Brio Two");
        var c = world.Add(three, "Third");
        PartTemplates.Set(a.Setup, PartTemplates.Head, true);
        var brioHand = b.Setup.Hands![Right];
        var thirdHand = c.Setup.Hands![Left];
        (brioHand.PinTo, brioHand.PinSpot) = ("Aria Vale", "Head");
        world.Run(120);
        (thirdHand.PinTo, thirdHand.PinSpot) = ("Aria Vale", "Head");
        world.Run(60);
        var brioOn = b.Hands[Right].Spot?.Setup.Name == "Head" && c.Hands[Left].Spot == null;
        var from = world.Notes.Count;
        var thirdTook = false;
        for (var k = 0; k < Frames(1.5f); k++)
        {
            b.Emoting = true;
            b.EmoteName = "Cheer";
            world.Frame();
            thirdTook |= c.Hands[Left].Spot != null;
        }

        b.Emoting = false;
        world.Run(Frames(1f));
        var notes = world.Notes.Skip(from).ToList();
        t.Check($"emote while a hand is placed: another hand put on the same place does not take it meanwhile, and hers goes back ({string.Join(" | ", notes)})",
            brioOn && !thirdTook && b.Hands[Right].Spot?.Setup.Name == "Head" && b.Hands[Right].Weight > 0.99f && c.Hands[Left].Spot == null && !notes.Any(n => n.Contains("comes away")));
    }

    /// <summary> His hand rests on her waist, having reached out to it; he pets her. Off for the emote, and on again right after, without the wait. </summary>
    private static void WhileTouching(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(-0.42f, 0, 0), 0f);
        var world = new World { HandsEnabled = true };
        var a = world.Add(one, "Aria Vale");
        var b = world.Add(two, "Brio Two");
        foreach (var hand in a.Setup.Hands!)
        {
            hand.Touch = true;
            hand.TouchDistance = 0.25f;
        }

        foreach (var hand in b.Setup.Hands!)
            hand.Enabled = false;
        PartTemplates.Set(b.Setup, PartTemplates.Waist, true);
        var first = new Steady(one, Arms);
        for (var k = 0; k < 120; k++)
        {
            world.Frame();
            first.Sample();
        }

        var hand0 = a.Hands[Right];
        var spot = hand0.Spot;
        var weight = hand0.Weight;
        var arm = new ArmMover(one, "r");
        var jumps = new Steady(one, Arms);
        var from = world.Notes.Count;
        var length = 1.6f;
        var free = 0;
        for (var k = 0; k < Frames(length); k++)
        {
            a.Emoting = true;
            a.EmoteName = "Pet";
            Pet(arm, k / Fps, length);
            world.Frame();
            jumps.Sample();
            if (k / Fps >= 0.7f && hand0.Spot == null && Off(one, "j_te_r").Length() < 0.001f)
                free++;
        }

        a.Emoting = false;
        var backAt = -1;
        for (var k = 0; k < Frames(1.5f); k++)
        {
            world.Frame();
            jumps.Sample();
            if (backAt < 0 && ReferenceEquals(hand0.Spot, spot))
                backAt = k + 1;
        }

        var notes = world.Notes.Skip(from).ToList();
        t.Check($"emote while touching: the hand reached out to her waist ({spot?.Setup.Name ?? "nothing"})", spot != null);
        t.Check($"emote while touching: off for the emote ({free} of {Frames(length) - Frames(0.7f)} frames) and on again right after, without the wait ({backAt} frames, as firmly as before: {hand0.Weight:F2} and {weight:F2}; {string.Join(" | ", notes)})",
            free == Frames(length) - Frames(0.7f) && backAt is >= 1 and <= 2 && MathF.Abs(hand0.Weight - weight) < 0.05f && weight > 0.3f);
        t.Check($"emote while touching: as smoothly as it reached out in the first place ({jumps}; reaching out: {first})", AsSmooth(jumps, first));
    }

    /// <summary>
    /// The two hug; he waves. His arms come out of the hug for the emote, hers stay round him, and his go round her
    /// again after it. The hug itself goes on.
    /// </summary>
    private static void WhileHugging(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.40f), 180f);
        var world = new World { HandsEnabled = true, PlainHands = true };
        var a = world.Add(one, "One");
        var b = world.Add(two, "Two");
        a.Setup.Hugs = b.Setup.Hugs = true;
        world.Run(240);
        var hugging = a.HugWeight > 0.99f && a.Hands.All(h => h.Hugging);
        var arm = new ArmMover(one, "r");
        var jumps = new Steady(one, Arms);
        var length = 2f;
        var out_ = 0;
        var hers = true;
        for (var k = 0; k < Frames(length); k++)
        {
            a.Emoting = true;
            a.EmoteName = "Wave";
            Pet(arm, k / Fps, length);
            world.Frame();
            jumps.Sample();
            hers &= b.Hands.All(h => h.Hugging && h.Weight > 0.99f);
            if (k / Fps >= 0.7f && a.Hands.All(h => !h.Hugging && h.Weight == 0f))
                out_++;
        }

        a.Emoting = false;
        for (var k = 0; k < Frames(1.5f); k++)
        {
            world.Frame();
            jumps.Sample();
        }
        t.Check($"emote while hugging: his arms come out of the hug for it ({out_} of {Frames(length) - Frames(0.7f)} frames), hers stay round him, and the hug goes on",
            hugging && out_ == Frames(length) - Frames(0.7f) && hers && ReferenceEquals(a.HugPartner, b));
        t.Check($"emote while hugging: and his go round her again after it, smoothly ({jumps})",
            a.Hands.All(h => h.Hugging && h.Weight > 0.99f) && jumps.Smooth);
    }

    /// <summary> An emote with nothing held changes nothing, and the log says there was nothing to let go of. </summary>
    private static void NothingHeld(T t)
    {
        using var scene = new Scene(hold: false);
        var from = scene.World.Notes.Count;
        for (var k = 0; k < Frames(1f); k++)
        {
            scene.A.Emoting = true;
            scene.A.EmoteName = "Cheer";
            Pet(scene.MyArm, k / Fps, 1f);
            scene.Step();
        }

        scene.A.Emoting = false;
        scene.Step();
        var notes = scene.World.Notes.Skip(from).ToList();
        t.Check($"emote with nothing held: nothing moves but the animation, and the log says so ({string.Join(" | ", notes)})",
            scene.One.PoseIsUntouched(out _) && notes.Count == 2 && notes[0] == "Aria Vale plays an emote (Cheer): nothing to let go of" && Over(notes[1], "Aria Vale", 1f, false));
    }
}
