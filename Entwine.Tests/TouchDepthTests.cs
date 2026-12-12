using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using Entwine.Deform;
using static Entwine.Tests.BustKit;

namespace Entwine.Tests;

/// <summary>
/// How deep hands and arms go into a large chest: palm, fingers, forearm and upper arm against made-up breasts whose
/// outer skin is known (see BustKit), on one's own body and on another's. Most checks run their scene twice, with the
/// hand kept to the outer skin and without (KeepToOuterSkin off), and say what it was without.
/// </summary>
internal static class TouchDepthTests
{
    private const int Right = 0, Left = 1;
    private static int serial = 70000;

    private static void Outer(World world, bool on) => world.Engine.KeepToOuterSkin = on;

    public static void Run(T t)
    {
        Measures(t);
        Frames(t);
        RealModels(t);
        OwnHands(t);
        PartnerHands(t);
        Glide(t);
        Placed(t);
        CurledHands(t);
        OwnArms(t);
        PartnerArms(t);
        Leaning(t);
        Steady(t);
        Controls(t);
        Identity(t);
    }

    private static string Mm(float metres) => metres <= float.MinValue / 2f || metres >= float.MaxValue / 2f ? "-" : (metres * 1000f).ToString("F1", CultureInfo.InvariantCulture);

    private static string N(float value, string format = "F0") => value.ToString(format, CultureInfo.InvariantCulture);

    /// <summary> What one scene came to: the deepest each part went, once the hand was on the skin and all along. </summary>
    private sealed class Play
    {
        public Depth Settled = Depth.None, All = Depth.None;

        /// <summary> The largest of each frame's nearest palm point above the skin, while on it. </summary>
        public float GapMost = float.MinValue;

        /// <summary> Each frame on the skin, its nearest point above it (not a number where that does not count), and how many frames a second were played. </summary>
        public readonly List<float> Gaps = new();
        public float Fps = 60f;

        /// <summary> How far the hand stood off the skin for a tenth of a second at the most: the mean of each run of frames that long over which it counts all along, the largest of those. </summary>
        public float GapHeld
        {
            get
            {
                var run = Math.Max(1, (int)MathF.Round(0.1f * Fps));
                var most = float.MinValue;
                for (var k = 0; k + run <= Gaps.Count; k++)
                {
                    var sum = 0f;
                    var all = true;
                    for (var j = k; j < k + run && all; j++)
                    {
                        all = !float.IsNaN(Gaps[j]);
                        sum += Gaps[j];
                    }

                    if (all)
                        most = MathF.Max(most, sum / run);
                }

                return most;
            }
        }

        /// <summary> How fast the hand's grip point moved from one frame to the next at the most while the act had it, in metres a second; and how far its push out round breasts on its way changed in a frame at the most, in metres. </summary>
        public float GripSpeed, PushStep;

        public bool Began, Settles;

        /// <summary> Each frame, a sum over the bones of both bodies, for telling two runs apart. </summary>
        public readonly List<ulong> Sums = new();

        /// <summary> The frame a pet landed on, -1 for never; and the hand's grip point the last frame it was settled. </summary>
        public int LandedAt = -1;
        public Vector3 SettledGrip;

        /// <summary> Each frame the act has the hand: its arm's and hand's bones in the world, for telling two runs apart. </summary>
        public readonly List<Xform[]> Arm = new();

        /// <summary> Elbow: the most it rose above the shoulder, the least it was on its own side of the middle, its fastest turn about the arm's line (degrees a second) and move (metres a second), and turn reversals in a phase at the most. </summary>
        public float ElbowUp = float.MinValue, ElbowSide = float.MaxValue, ElbowTurn, ElbowSpeed;
        public int Reversals;

        /// <summary> Palm into the head's ball and the hips' plane (for the controls). </summary>
        public float PalmInHead = float.MinValue;
    }

    private static ulong Sum(FakeCharacter body, ulong sum)
    {
        foreach (var partial in body.Partials)
        {
            foreach (var bone in partial.Bones)
            {
                var now = body.Now(bone.Name);
                foreach (var f in new[] { now.Pos.X, now.Pos.Y, now.Pos.Z, now.Rot.X, now.Rot.Y, now.Rot.Z, now.Rot.W, now.Scale.X, now.Scale.Y, now.Scale.Z })
                    sum = (sum ^ BitConverter.SingleToUInt32Bits(f)) * 1099511628211UL;
            }
        }

        return sum;
    }

    // ---- scenes ----

    /// <summary> One alone, the user's own character, a large chest measured on it (none for a null truth), every place made. </summary>
    private static (World World, Member Me) Alone(FakeCharacter body, Truth? truth, float fps, float give, bool outer)
    {
        var world = new World { HandsEnabled = true };
        world.Engine.AllowActs = true;
        world.Engine.AllowSelfActs = true;
        world.Engine.AllowAdult = true;
        Outer(world, outer);
        var me = world.Add(body, "One");
        me.IsLocal = true;
        foreach (var template in PartTemplates.Spots)
            PartTemplates.Set(me.Setup, template.Id, true);
        me.Setup.Give = give;
        var dt = 1f / fps;
        world.Run(2, dt);
        if (truth != null)
            Dress(me, body, truth);
        world.Run((int)(1.5f * fps), dt);
        return (world, me);
    }

    /// <summary> Two face to face, the user's own and a pair's, spines this far apart; each with a large chest where a truth is given. </summary>
    private static (World World, Member A, Member B) Facing(FakeCharacter one, FakeCharacter two, Truth? mine, Truth? theirs, float fps, float give, bool outer)
    {
        var world = new World { HandsEnabled = true };
        world.Engine.AllowActs = true;
        Outer(world, outer);
        var a = world.Add(one, "One");
        var b = world.Add(two, "Two", CharacterSetup.CreateOpen("Two"));
        a.IsLocal = true;
        b.Kin = Kin.Pair;
        a.Setup.Sockets = [];
        a.Setup.Plugs = [];
        b.Setup.Sockets = [];
        b.Setup.Plugs = [];
        a.Setup.Hugs = b.Setup.Hugs = false;
        a.Setup.Holding = b.Setup.Holding = false;
        foreach (var hand in b.Setup.Hands!)
            hand.Enabled = false;
        foreach (var hand in a.Setup.Hands!)
            hand.Touch = false;
        b.Setup.Give = give;
        if (mine != null)
            PartTemplates.Set(a.Setup, PartTemplates.Chest, true);
        var dt = 1f / fps;
        world.Run(2, dt);
        if (mine != null)
            Dress(a, one, mine);
        if (theirs != null)
            Dress(b, two, theirs);
        world.Run((int)(1.5f * fps), dt);
        return (world, a, b);
    }

    private static ActAsk Ask(Member target, string place, ActKind kind, Vector2 on = default)
        => new() { Serial = ++serial, Kind = kind, Target = target, Spot = target.Spots.First(s => s.Setup.Name == place), Strength = 0.6f, On = on };

    /// <summary>
    /// Plays acts to the end: a hold held for <paramref name="holdFor"/> seconds (with <paramref name="each"/> said
    /// before every frame of it) and let go, a pet as it goes. Every frame the hands of <paramref name="hands"/> are
    /// measured against <paramref name="truth"/>.
    /// </summary>
    private static Play Act(World world, FakeCharacter actorBody, FakeCharacter[] bodies, (HandState Hand, ActAsk Ask)[] hands, Posed? truth, float fps, float holdFor = 2.5f, Action<float>? each = null, bool sums = false, Func<Vector3, float>? head = null, bool armBones = false, Action<Play>? after = null)
    {
        var dt = 1f / fps;
        var play = new Play { Fps = fps };
        foreach (var (hand, ask) in hands)
        {
            hand.Refused = null;
            hand.Asked = ask;
        }

        // Where each hand was shown last, from before the act takes it: how fast it moves in the act's first frame counts too.
        var grips = hands.Select(h => (Vector3?)h.Hand.ShownGripWorld).ToArray();
        var pushes = hands.Select(h => h.Hand.WayPush).ToArray();

        var hold = hands[0].Ask.Kind == ActKind.Hold;
        var frames = (int)((hold ? holdFor + 2.5f : 6f) * fps);
        var tracks = new (Vector3 Side, Vector3 Elbow, float Turn, int Reversals, ActPhase Phase, bool Has)[hands.Length];
        for (var k = 0; k < frames; k++)
        {
            var s = k * dt;
            foreach (var (hand, ask) in hands)
            {
                if (ask.Kind != ActKind.Hold)
                    continue;
                if (s < holdFor)
                    ask.Quiet = 0f;
                else if (hand.Asked == ask)
                    hand.Asked = null;
            }

            if (s < holdFor)
                each?.Invoke(s);

            world.Frame(dt);
            if (sums)
            {
                var sum = 14695981039346656037UL;
                foreach (var body in bodies)
                    sum = Sum(body, sum);
                play.Sums.Add(sum);
            }

            truth?.Read();
            var any = false;
            for (var i = 0; i < hands.Length; i++)
            {
                var hand = hands[i].Hand;
                if (hand.Act is not { } act)
                {
                    tracks[i].Has = false;
                    (grips[i], pushes[i]) = (hand.ShownGripWorld, hand.WayPush);
                    continue;
                }

                any = true;
                play.Began = true;
                if (world.Engine.Landed.Count > 0 && play.LandedAt < 0)
                    play.LandedAt = k;
                if (grips[i] is { } gripWas)
                    play.GripSpeed = MathF.Max(play.GripSpeed, Vector3.Distance(gripWas, hand.ShownGripWorld) / dt);
                play.PushStep = MathF.Max(play.PushStep, Vector3.Distance(pushes[i], hand.WayPush));
                (grips[i], pushes[i]) = (hand.ShownGripWorld, hand.WayPush);
                var side = hand.IsRight ? "r" : "l";
                if (i == 0 && armBones)
                    play.Arm.Add(ArmBones.Select(b => { var x = actorBody.Now($"{b}_{side}"); return new Xform(actorBody.World(x.Pos), Quaternion.Normalize(x.Rot), x.Scale); }).ToArray());

                var shape = new HandBody(actorBody, side);
                if (truth != null)
                {
                    var depth = Into(truth, shape, fingertips: act.Kind == ActKind.Tap);
                    play.All = Depth.Most(play.All, depth);
                    var settled = act.Phase == ActPhase.Stroke || (act.Phase == ActPhase.Held && act.FromShare <= 0f && act.Time > 0.4f);
                    if (settled)
                    {
                        play.Settles = true;
                        play.SettledGrip = hand.ShownGripWorld;
                        play.Settled = Depth.Most(play.Settled, depth);
                        if (i == 0)
                            play.Gaps.Add(depth.Gap);
                        if (!float.IsNaN(depth.Gap))
                            play.GapMost = MathF.Max(play.GapMost, depth.Gap);
                    }
                }

                if (head != null && act.Phase is ActPhase.Stroke or ActPhase.Held)
                {
                    foreach (var q in PalmPoints(shape))
                        play.PalmInHead = MathF.Max(play.PalmInHead, shape.PalmRadius - head(q));
                }

                // The elbow, on its own body.
                var (shoulder, elbow, wrist) = (shape.Shoulder, shape.Elbow, shape.Wrist);
                var up = Vector3.Dot(elbow - shoulder, Vector3.UnitY);
                play.ElbowUp = MathF.Max(play.ElbowUp, up);
                var mid = actorBody.WorldNow("j_sebo_b");
                var sign = hand.IsRight ? -1f : 1f;
                var right = actorBody.World(Vector3.UnitX) - actorBody.World(Vector3.Zero);
                play.ElbowSide = MathF.Min(play.ElbowSide, Vector3.Dot(elbow - mid, right) * sign);
                var line = Vector3.Normalize(wrist - shoulder);
                var across = elbow - shoulder - line * Vector3.Dot(elbow - shoulder, line);
                if (across.LengthSquared() > 1e-8f)
                {
                    across = Vector3.Normalize(across);
                    ref var track = ref tracks[i];
                    if (track.Has)
                    {
                        var turn = MathF.Atan2(Vector3.Dot(Vector3.Cross(track.Side, across), line), Vector3.Dot(track.Side, across)) / DeformMath.RadiansPerDegree;
                        play.ElbowTurn = MathF.Max(play.ElbowTurn, MathF.Abs(turn) / dt);
                        play.ElbowSpeed = MathF.Max(play.ElbowSpeed, Vector3.Distance(track.Elbow, elbow) / dt);
                        if (track.Phase != act.Phase)
                            track.Reversals = 0;
                        if (MathF.Abs(turn) > 1f)
                        {
                            if (track.Turn != 0f && MathF.Sign(turn) != MathF.Sign(track.Turn))
                                track.Reversals++;
                            track.Turn = turn;
                        }

                        play.Reversals = Math.Max(play.Reversals, track.Reversals);
                    }

                    (track.Side, track.Elbow, track.Phase, track.Has) = (across, elbow, act.Phase, true);
                }
            }

            after?.Invoke(play);
            if (!any && play.Began && k > 10)
                break;
        }

        return play;
    }

    /// <summary> A scene with the hand kept to the outer skin and without (KeepToOuterSkin off). </summary>
    private static (Play Was, Play Now) Both(Func<bool, Play> scene)
    {
        var was = scene(false);
        var now = scene(true);
        return (was, now);
    }

    // ---- hands on one's own chest ----

    /// <summary> The five spots on a side of a chest a hand is asked to: the middle and 5 cm in, up, down and to the side. On the skin's own frame, across is to the body's own left. </summary>
    private static (string Name, Vector2 On)[] Spots(bool left)
    {
        var inward = left ? -0.05f : 0.05f;
        return [("middle", Vector2.Zero), ("5 cm in", new Vector2(inward, 0f)), ("5 cm up", new Vector2(0f, 0.05f)), ("5 cm down", new Vector2(0f, -0.05f)), ("5 cm out", new Vector2(-inward, 0f))];
    }

    private static Play OwnHand(Truth truth, bool right, ActKind kind, Vector2 on, float fps, float give, bool outer)
    {
        using var body = FakeCharacter.Busty(Vector3.Zero, 0f);
        var (world, me) = Alone(body, truth, fps, give, outer);
        var hand = me.Hands[right ? Right : Left];
        var place = right ? "Right side of the chest" : "Left side of the chest";
        return Act(world, body, [body], [(hand, Ask(me, place, kind, on))], new Posed(body, truth), fps);
    }

    /// <summary>
    /// A hand at rest on the middle of a chest (<paramref name="strict"/>: a hold there on a body that gives as usual or less, a placed hand): the palm at most
    /// 3 mm into the outer skin, the fingers at most 4 mm, the hand not standing off it. Anywhere else (a pet stroking
    /// on past the breast, a hold off its middle, one dragged round while the body gives far): never deeper than without,
    /// and within <see cref="PalmBound"/> and <see cref="FingersBound"/>; standing off the skin for a tenth of a second by no
    /// more than <see cref="HeldOffMost"/> or 3 mm more than without, and for a frame by no more than <see cref="HopMost"/> or
    /// 5 mm more than without. Either way the palm has to have been over a breast on the skin: nothing measured is no pass.
    /// </summary>
    private static void HandCheck(T t, string what, (Play Was, Play Now) both, bool strict = false, float gapMost = 0.012f)
    {
        var (was, now) = both;
        var (palm, fingers) = (now.Settled.Palm, now.Settled.Fingers);
        var (held, hop) = (now.GapHeld, now.GapMost);
        var measured = palm > float.MinValue / 2f && hop > float.MinValue / 2f;
        var ok = strict
            ? palm <= 0.003f && fingers <= 0.004f && hop <= gapMost
            : palm <= MathF.Max(was.Settled.Palm, 0.003f) + 0.001f && fingers <= MathF.Max(was.Settled.Fingers, 0.004f) + 0.001f && palm <= PalmBound && fingers <= FingersBound
              && held <= MathF.Max(was.GapHeld + 0.003f, HeldOffMost) && hop <= MathF.Max(was.GapMost + 0.005f, HopMost);
        t.Check($"touch depth: {what}: palm {Mm(palm)} mm into the outer skin at the most (was {Mm(was.Settled.Palm)} mm), fingers {Mm(fingers)} mm (was {Mm(was.Settled.Fingers)} mm), the hand at most {Mm(held)} mm above it for a tenth of a second (was {Mm(was.GapHeld)} mm), {Mm(hop)} mm for a frame (was {Mm(was.GapMost)} mm)",
            now.Settles && measured && ok);
    }

    /// <summary> How far a hand anywhere in these scenes may stand off the skin at the most, in metres: for a tenth of a second, and for a frame. </summary>
    private const float HeldOffMost = 0.0125f, HopMost = 0.025f;

    /// <summary> How deep a palm and fingers go at the most anywhere in these scenes, in metres. </summary>
    private const float PalmBound = 0.012f, FingersBound = 0.036f;

    private static void OwnHands(T t)
    {
        foreach (var truth in Truth.Both)
        {
            foreach (var right in new[] { false, true })
            {
                foreach (var kind in new[] { ActKind.Tap, ActKind.Hold })
                {
                    foreach (var (name, on) in Spots(!right))
                    {
                        var both = Both(outer => OwnHand(truth, right, kind, on, 60f, 1f, outer));
                        var word = kind == ActKind.Hold ? "hold" : "pet";
                        HandCheck(t, $"own {(right ? "right" : "left")} chest, {truth.Name}, {word} at the {name}", both, strict: kind == ActKind.Hold && name == "middle", gapMost: 0.008f);
                    }
                }
            }

            // At other frame rates, and softer or harder bodies.
            foreach (var kind in new[] { ActKind.Tap, ActKind.Hold })
            {
                foreach (var (name, on) in Spots(true).Take(2))
                {
                    foreach (var fps in new[] { 30f, 144f })
                        HandCheck(t, $"own left chest, {truth.Name}, {(kind == ActKind.Hold ? "hold" : "pet")} at the {name}, {N(fps)} frames a second", Both(outer => OwnHand(truth, false, kind, on, fps, 1f, outer)), strict: kind == ActKind.Hold && name == "middle");
                    foreach (var give in new[] { 0f, 1.5f })
                        HandCheck(t, $"own left chest, {truth.Name}, {(kind == ActKind.Hold ? "hold" : "pet")} at the {name}, give {N(give, "F1")}", Both(outer => OwnHand(truth, false, kind, on, 60f, give, outer)), strict: kind == ActKind.Hold && name == "middle" && give <= 1f);
                }
            }
        }
    }

    // ---- hands on another's chest ----

    private static Play PartnerHand(Truth truth, ActKind kind, Vector2 on, float fps, float give, bool outer, float apart = 0.55f, float yaw = 180f, float x = 0f)
    {
        using var one = FakeCharacter.Busty(Vector3.Zero, 0f, plain: true);
        using var two = FakeCharacter.Busty(new Vector3(x, 0f, apart), yaw);
        var (world, a, b) = Facing(one, two, null, truth, fps, give, outer);
        return Act(world, one, [one, two], [(a.Hands[Right], Ask(b, "Left side of the chest", kind, on))], new Posed(two, truth), fps);
    }

    private static void PartnerHands(T t)
    {
        foreach (var truth in Truth.Both)
        {
            foreach (var kind in new[] { ActKind.Tap, ActKind.Hold })
            {
                var word = kind == ActKind.Hold ? "hold" : "pet";
                foreach (var (name, on) in Spots(true))
                    HandCheck(t, $"their left chest, {truth.Name}, {word} at the {name}", Both(outer => PartnerHand(truth, kind, on, 60f, 1f, outer)), strict: kind == ActKind.Hold && name == "middle", gapMost: 0.008f);

                foreach (var fps in new[] { 30f, 144f })
                    HandCheck(t, $"their left chest, {truth.Name}, {word} at the middle, {N(fps)} frames a second", Both(outer => PartnerHand(truth, kind, Vector2.Zero, fps, 1f, outer)), strict: kind == ActKind.Hold);
                HandCheck(t, $"their left chest, {truth.Name}, {word} at the middle, give 1.5", Both(outer => PartnerHand(truth, kind, Vector2.Zero, 60f, 1.5f, outer)));
                HandCheck(t, $"their left chest, {truth.Name}, {word} at the middle, from beside them", Both(outer => PartnerHand(truth, kind, Vector2.Zero, 60f, 1f, outer, apart: 0.30f, yaw: 90f, x: -0.40f)));
            }
        }
    }

    // ---- a hold gliding on a chest ----

    private static Play GlideOn(Truth truth, bool own, float give, bool outer)
    {
        const float fps = 60f, radius = 0.03f, speed = 0.3f;
        using var one = FakeCharacter.Busty(Vector3.Zero, 0f, plain: !own);
        using var two = FakeCharacter.Busty(new Vector3(0f, 0f, 0.55f), 180f);
        World world;
        Member target;
        HandState hand;
        FakeCharacter body;
        if (own)
        {
            (world, target) = Alone(one, truth, fps, give, outer);
            hand = target.Hands[Left];
            body = one;
        }
        else
        {
            var (w, a, b) = Facing(one, two, null, truth, fps, give, outer);
            (world, target, hand, body) = (w, b, a.Hands[Right], two);
        }

        var ask = Ask(target, "Left side of the chest", ActKind.Hold);
        var spin = speed / radius;
        return Act(world, one, [one, two], [(hand, ask)], new Posed(body, truth), fps, holdFor: 3.5f, each: s =>
        {
            if (s > 0.8f)
                ask.On = new Vector2(MathF.Cos((s - 0.8f) * spin) - 1f, MathF.Sin((s - 0.8f) * spin)) * radius;
        });
    }

    private static void Glide(T t)
    {
        foreach (var truth in Truth.Both)
        {
            foreach (var own in new[] { true, false })
            {
                foreach (var give in new[] { 1f, 1.5f })
                {
                    var both = Both(outer => GlideOn(truth, own, give, outer));
                    HandCheck(t, $"a hold going round a 6 cm circle at 0.3 m/s on {(own ? "one's own" : "their")} left chest, {truth.Name}, give {N(give, "F1")}", both);
                }
            }
        }
    }

    // ---- a placed hand ----

    private static Play PlacedOn(Truth truth, bool outer)
    {
        const float fps = 60f;
        using var one = FakeCharacter.Busty(Vector3.Zero, 0f, plain: true);
        using var two = FakeCharacter.Busty(new Vector3(0f, 0f, 0.50f), 180f);
        var (world, a, b) = Facing(one, two, null, truth, fps, 1f, outer);
        var setup = a.Setup.Hands![Right];
        a.Setup.PlacedHands = true;
        (setup.PinTo, setup.PinSpot, setup.PinAdult) = ("Two", "Left side of the chest", true);
        var posed = new Posed(two, truth);
        var play = new Play();
        var hand = a.Hands[Right];
        for (var k = 0; k < 240; k++)
        {
            world.Frame(1f / fps);
            posed.Read();
            if (hand.Spot == null || hand.Weight < 0.99f || k < 120)
                continue;

            play.Began = play.Settles = true;
            var depth = Into(posed, new HandBody(one, "r"), arm: false);
            play.Settled = Depth.Most(play.Settled, depth);
            play.Gaps.Add(depth.Gap);
            if (!float.IsNaN(depth.Gap))
                play.GapMost = MathF.Max(play.GapMost, depth.Gap);
        }

        return play;
    }

    private static void Placed(T t)
    {
        foreach (var truth in Truth.Both)
        {
            var both = Both(outer => PlacedOn(truth, outer));
            HandCheck(t, $"a hand placed on their left chest, {truth.Name}", both, strict: true);
        }
    }

    // ---- arms round one's own chest ----

    /// <summary>
    /// An arm round a chest: once the hand is there at most <paramref name="settledMost"/> into a breast (or, where it was in
    /// deeper than that already without, no deeper than without; with <paramref name="mustClear"/> at most that in any case),
    /// and on the way at most <paramref name="allMost"/> (or well short of how deep it went without); on one's own body the
    /// elbow no higher, further round or faster than it went without. An arm that never came over a breast at all, with
    /// the hand kept to the outer skin and without, is only said: there is nothing to hold it to.
    /// </summary>
    private static void ArmCheck(T t, string what, (Play Was, Play Now) both, float settledMost = 0.005f, float allMost = 0.010f, bool own = true, bool mustClear = false)
    {
        var (was, now) = both;
        var text = $"touch depth: {what}: forearm and upper arm {Mm(now.Settled.Arm)} mm into a breast once there at the most (was {Mm(was.Settled.Arm)} mm), {Mm(now.All.Arm)} mm on the way (was {Mm(was.All.Arm)} mm)";
        static bool Measured(float depth) => depth > float.MinValue / 2f;
        if (now.Began && !Measured(now.All.Arm) && !Measured(was.All.Arm))
        {
            Console.WriteLine($"note  {text}: never over a breast");
        }
        else
        {
            var settled = now.Settled.Arm <= settledMost || (!mustClear && was.Settled.Arm > settledMost && now.Settled.Arm <= was.Settled.Arm + 0.001f);
            t.Check(text, now.Began && settled && (now.All.Arm <= allMost || now.All.Arm <= 0.65f * was.All.Arm));
        }

        if (own)
        {
            t.Check($"touch depth: {what}: the elbow at most {Mm(now.ElbowUp)} mm above the shoulder (was {Mm(was.ElbowUp)}), {Mm(now.ElbowSide)} mm on its own side of the middle at the least, turning at most {N(now.ElbowTurn)} degrees a second (was {N(was.ElbowTurn)}), {now.Reversals} turn reversals in a phase, moving at most {N(now.ElbowSpeed, "F2")} m/s (was {N(was.ElbowSpeed, "F2")})",
                // Never worse than without where the elbow already went higher or faster without (up to a face it does).
                now.ElbowUp <= MathF.Max(0.05f, was.ElbowUp + 0.01f) && now.ElbowSide >= 0f && now.ElbowTurn <= 720f && now.Reversals <= Math.Max(1, was.Reversals + 2) && now.ElbowSpeed <= MathF.Max(2.5f, was.ElbowSpeed * 1.4f));
        }
    }

    private static Play OwnArm(Truth truth, string scene, float fps, bool outer)
    {
        using var body = FakeCharacter.Busty(Vector3.Zero, 0f);
        var (world, me) = Alone(body, truth, fps, 1f, outer);
        var posed = new Posed(body, truth);
        var right = me.Hands[Right];
        var left = me.Hands[Left];
        switch (scene)
        {
            case "chest to cheek":
            case "chest to ear":
            {
                var ask = Ask(me, "Right side of the chest", ActKind.Hold);
                var to = scene == "chest to cheek" ? "Right cheek" : "Right ear";
                return Act(world, body, [body], [(right, ask)], posed, fps, holdFor: 3f, each: s =>
                {
                    if (s > 1f)
                        ask.Spot = me.Spots.First(p => p.Setup.Name == to);
                });
            }

            case "both chests to ears":
            {
                var (one, two) = (Ask(me, "Right side of the chest", ActKind.Hold), Ask(me, "Left side of the chest", ActKind.Hold));
                return Act(world, body, [body], [(right, one), (left, two)], posed, fps, holdFor: 3f, each: s =>
                {
                    if (s > 1f)
                        (one.Spot, two.Spot) = (me.Spots.First(p => p.Setup.Name == "Right ear"), me.Spots.First(p => p.Setup.Name == "Left ear"));
                });
            }

            case "chin, middle":
                return Act(world, body, [body], [(right, Ask(me, "Right cheek", ActKind.Hold, new Vector2(0.035f, -0.045f)))], posed, fps);
            case "neck, middle":
                return Act(world, body, [body], [(right, Ask(me, "Right side of the chest", ActKind.Hold, new Vector2(0.05f, 0.10f)))], posed, fps);
            case "cheeks, pets":
                return Act(world, body, [body], [(right, Ask(me, "Right cheek", ActKind.Tap)), (left, Ask(me, "Left cheek", ActKind.Tap))], posed, fps);
            case "cheeks, holds":
                return Act(world, body, [body], [(right, Ask(me, "Right cheek", ActKind.Hold)), (left, Ask(me, "Left cheek", ActKind.Hold))], posed, fps);
            case "chin":
                return Act(world, body, [body], [(right, Ask(me, "Right cheek", ActKind.Hold, new Vector2(0.02f, -0.035f)))], posed, fps);
            case "pet low on the inside of the chest":
                return Act(world, body, [body], [(right, Ask(me, "Right side of the chest", ActKind.Tap, new Vector2(0.04f, -0.05f)))], posed, fps);
            case "pet high on the inside of the chest":
                return Act(world, body, [body], [(right, Ask(me, "Right side of the chest", ActKind.Tap, new Vector2(0.07f, 0.03f)))], posed, fps);
            case "neck":
                return Act(world, body, [body], [(right, Ask(me, "Right side of the chest", ActKind.Hold, new Vector2(0.03f, 0.09f)))], posed, fps);
            default:
                throw new ArgumentException(scene);
        }
    }

    private static void OwnArms(T t)
    {
        foreach (var truth in Truth.Both)
        {
            foreach (var scene in new[] { "chest to cheek", "chest to ear", "both chests to ears", "cheeks, pets", "cheeks, holds", "chin", "chin, middle", "neck", "neck, middle" })
            {
                foreach (var fps in new[] { 30f, 60f, 144f })
                    ArmCheck(t, $"own body, {truth.Name}, {scene}, {N(fps)} frames a second", Both(outer => OwnArm(truth, scene, fps, outer)));
            }

            // A pet on the inside of one's own breast: without the outer skin the forearm lies in the breast once there. Its
            // strokes go back and forth, and the elbow with them.
            foreach (var scene in new[] { "pet low on the inside of the chest", "pet high on the inside of the chest" })
            {
                foreach (var fps in new[] { 30f, 60f, 144f })
                    ArmCheck(t, $"own body, {truth.Name}, {scene}, {N(fps)} frames a second", Both(outer => OwnArm(truth, scene, fps, outer)), own: false, mustClear: true);
            }
        }
    }

    // ---- a hand whose animation curls its fingers ----

    /// <summary> A pet on the left chest, one's own or another's, by a hand whose fingers the animation holds straight or curled as an idle hand does. </summary>
    private static Play CurledPet(Truth truth, bool own, bool curled)
    {
        using var one = curled ? FakeCharacter.CurledFingers(FakeCharacter.Busty(Vector3.Zero, 0f, plain: !own)) : FakeCharacter.Busty(Vector3.Zero, 0f, plain: !own);
        using var two = FakeCharacter.Busty(new Vector3(0f, 0f, 0.55f), 180f);
        if (own)
        {
            var (world, me) = Alone(one, truth, 60f, 1f, true);
            return Act(world, one, [one], [(me.Hands[Left], Ask(me, "Left side of the chest", ActKind.Tap))], new Posed(one, truth), 60f);
        }

        var (w, a, b) = Facing(one, two, null, truth, 60f, 1f, true);
        return Act(w, one, [one, two], [(a.Hands[Right], Ask(b, "Left side of the chest", ActKind.Tap))], new Posed(two, truth), 60f);
    }

    /// <summary> A pet shows its fingers in its own shape whatever the animation has, so a hand the animation curls rests on the skin as one it holds straight does, not lifted off it by fingers it does not show. </summary>
    private static void CurledHands(T t)
    {
        foreach (var truth in Truth.Both)
        {
            foreach (var own in new[] { true, false })
            {
                var (straight, curled) = (CurledPet(truth, own, false), CurledPet(truth, own, true));
                t.Check($"touch depth: a pet on {(own ? "one's own" : "their")} left chest, {truth.Name}, by a hand the animation curls: at most {Mm(curled.GapHeld)} mm above the skin for a tenth of a second (fingers held straight {Mm(straight.GapHeld)} mm), {Mm(curled.GapMost)} mm for a frame ({Mm(straight.GapMost)} mm), palm {Mm(curled.Settled.Palm)} mm in ({Mm(straight.Settled.Palm)} mm), fingers {Mm(curled.Settled.Fingers)} mm in ({Mm(straight.Settled.Fingers)} mm)",
                    curled.Settles && curled.GapMost > float.MinValue / 2f && curled.GapHeld <= MathF.Max(straight.GapHeld + 0.003f, 0.005f) && curled.GapMost <= MathF.Max(straight.GapMost + 0.005f, 0.008f)
                    && curled.Settled.Palm <= MathF.Max(straight.Settled.Palm, 0.003f) + 0.001f && curled.Settled.Fingers <= FingersBound);
            }
        }
    }

    // ---- arms on another's body ----

    private static Play PartnerArm(Truth truth, bool mine, string place, float apart, float fps, bool outer)
    {
        using var one = FakeCharacter.Busty(Vector3.Zero, 0f, plain: !mine);
        using var two = FakeCharacter.Busty(new Vector3(0f, 0f, apart), 180f);
        var (world, a, b) = Facing(one, two, mine ? truth : null, mine ? null : truth, fps, 1f, outer);
        var kind = place.Contains("cheek", StringComparison.Ordinal) ? ActKind.Tap : ActKind.Hold;
        return Act(world, one, [one, two], [(a.Hands[Right], Ask(b, place, kind))], new Posed(mine ? one : two, truth), fps);
    }

    private static void PartnerArms(T t)
    {
        foreach (var truth in Truth.Both)
        {
            foreach (var (mine, place, most) in new[]
                     {
                         (true, "Left cheek", 0.005f), (true, "Left side of the chest", 0.005f),
                         (false, "Left cheek", 0.005f), (false, "Left side of the chest", 0.005f), (false, "Right side of the chest", 0.015f),
                     })
            {
                foreach (var fps in new[] { 30f, 60f, 144f })
                {
                    var both = Both(outer => PartnerArm(truth, mine, place, 0.55f, fps, outer));
                    var who = mine ? "with a large chest myself" : "a large chest on them";
                    if (!both.Now.Began)
                    {
                        Console.WriteLine($"note  touch depth: {who}, {truth.Name}, reaching their {place.ToLowerInvariant()} at {N(fps)} frames a second: not allowed from there, nothing to measure");
                        continue;
                    }

                    ArmCheck(t, $"{who}, {truth.Name}, reaching their {place.ToLowerInvariant()}, 0.55 m apart, {N(fps)} frames a second", both, settledMost: most, allMost: MathF.Max(most, 0.010f), own: false);
                }

                var close = Both(outer => PartnerArm(truth, mine, place, 0.45f, 60f, outer));
                Console.WriteLine($"note  touch depth: {(mine ? "with a large chest myself" : "a large chest on them")}, {truth.Name}, reaching their {place.ToLowerInvariant()} 0.45 m apart: arms {Mm(close.Now.Settled.Arm)} mm once there (was {Mm(close.Was.Settled.Arm)}), {Mm(close.Now.All.Arm)} on the way (was {Mm(close.Was.All.Arm)})");
            }
        }
    }

    // ---- leaning over with a large chest ----

    /// <summary>
    /// With a large chest oneself, a hand reaching a place on another body far enough off that the upper body leans over
    /// for it: the arms against the made-up breasts, which lean with the body, how far it leaned at the most, in degrees,
    /// and how far the outer skin as the hand and arm go by it was off the breasts meanwhile, at the most: at its top and
    /// 4 cm round it.
    /// </summary>
    private static (Play Play, float Lean, float TopOff) LeaningReach(Truth truth, string place, float apart, bool outer)
    {
        using var one = FakeCharacter.Busty(Vector3.Zero, 0f);
        using var two = FakeCharacter.Busty(new Vector3(0f, 0f, apart), 180f);
        var (world, a, b) = Facing(one, two, truth, null, 60f, 1f, outer);
        var posed = new Posed(one, truth);
        var (lean, topOff) = (0f, 0f);
        var play = Act(world, one, [one, two], [(a.Hands[Right], Ask(b, place, ActKind.Hold))], posed, 60f, after: _ =>
        {
            var degrees = a.Lean.Length() / DeformMath.RadiansPerDegree;
            lean = MathF.Max(lean, degrees);
            if (degrees < 5f || a.Editor is not { } editor)
                return;

            foreach (var spot in a.Spots)
            {
                if (!(spot.ProfileShare > 0f) || !LinkEngine.ViewOf(spot, editor, out var view))
                    continue;

                for (var k = -1; k < 8; k++)
                {
                    var (x, y) = k < 0 ? (0f, 0f) : (0.04f * MathF.Cos(k * MathF.PI / 4f), 0.04f * MathF.Sin(k * MathF.PI / 4f));
                    var drop = view.Profile!.DropAt(x, y);
                    if (float.IsFinite(drop))
                        topOff = MathF.Max(topOff, MathF.Abs(posed.Distance(editor.ToWorld(view.Top - view.Out * drop + view.One * x + view.Two * y))));
                }
            }
        });
        return (play, lean, topOff);
    }

    private static void Leaning(T t)
    {
        foreach (var truth in Truth.Both)
        {
            foreach (var (place, apart) in new[] { ("Belly", 0.60f), ("Left side of the waist", 0.60f) })
            {
                var was = LeaningReach(truth, place, apart, false);
                var now = LeaningReach(truth, place, apart, true);
                t.Check($"touch depth: with a large chest myself, {truth.Name}, leaning over to their {place.ToLowerInvariant()} {N(apart, "F2")} m apart ({N(now.Lean)} degrees): the outer skin leans with the body, within {Mm(now.TopOff)} mm of the breasts at its top and round it while leaning",
                    now.Play.Began && now.Lean >= 8f && now.TopOff <= 0.004f);
                ArmCheck(t, $"with a large chest myself, {truth.Name}, leaning over to their {place.ToLowerInvariant()} {N(apart, "F2")} m apart", (was.Play, now.Play), own: false);
            }
        }
    }

    // ---- nothing jumps ----

    /// <summary> The bones of a hand's fingers and thumb, for how far they turn from one frame to the next. </summary>
    private static readonly string[] FingerBones = ["j_oya_a", "j_oya_b", "j_hito_a", "j_hito_b", "iv_hito_c", "j_naka_a", "j_naka_b", "iv_naka_c", "j_kusu_a", "j_kusu_b", "j_ko_a", "j_ko_b"];

    /// <summary> Each finger bone of a hand turned against the hand bone, as posed now. </summary>
    private static Quaternion[] FingersNow(FakeCharacter body, string side)
    {
        var hand = Quaternion.Normalize(body.Now($"j_te_{side}").Rot);
        return FingerBones.Select(b => Quaternion.Normalize(Quaternion.Conjugate(hand) * body.Now($"{b}_{side}").Rot)).ToArray();
    }

    /// <summary> How far any finger bone turned between two of those, in degrees, at the most. </summary>
    private static float FingersTurned(Quaternion[] one, Quaternion[] two)
    {
        var most = 0f;
        for (var i = 0; i < one.Length; i++)
            most = MathF.Max(most, 2f * MathF.Acos(MathF.Min(1f, MathF.Abs(Quaternion.Dot(one[i], two[i])))) / DeformMath.RadiansPerDegree);
        return most;
    }

    /// <summary> A hand placed on their left chest; then their body is not drawn for a quarter of a second. How far its fingers turned in a frame at the most while she was away, in degrees, and how far they were opened out of her skin before, at the most. </summary>
    private static (float Turn, float Opened) PlacedAway(Truth truth, bool outer)
    {
        using var one = FakeCharacter.Busty(Vector3.Zero, 0f, plain: true);
        using var two = FakeCharacter.Busty(new Vector3(0f, 0f, 0.50f), 180f);
        var (world, a, b) = Facing(one, two, null, truth, 60f, 1f, outer);
        var setup = a.Setup.Hands![Right];
        a.Setup.PlacedHands = true;
        (setup.PinTo, setup.PinSpot, setup.PinAdult) = ("Two", "Left side of the chest", true);
        world.Run(150);
        var hand = a.Hands[Right];
        var opened = hand.SkinWrapSet ? hand.SkinWrap.Min() / -DeformMath.RadiansPerDegree : 0f;
        var last = FingersNow(one, "r");
        var most = 0f;
        world.Away.Add(two);
        for (var k = 0; k < 15; k++)
        {
            world.Frame();
            var now = FingersNow(one, "r");
            most = MathF.Max(most, FingersTurned(last, now));
            last = now;
        }

        world.Away.Remove(two);
        return (most, opened);
    }

    /// <summary> One's own pet high on one's own left chest, the hand going back to where the animation has it after: how far its fingers turned in a frame at the most from when it lifts off until a moment after the act is over, in degrees. </summary>
    private static float PetBack(Truth truth, bool outer)
    {
        using var body = FakeCharacter.Busty(Vector3.Zero, 0f);
        var (world, me) = Alone(body, truth, 60f, 1f, outer);
        var hand = me.Hands[Left];
        Quaternion[]? last = null;
        var (most, after) = (0f, 0);
        var play = Act(world, body, [body], [(hand, Ask(me, "Left side of the chest", ActKind.Tap, new Vector2(0f, 0.05f)))], new Posed(body, truth), 60f, after: _ =>
        {
            var now = FingersNow(body, "l");
            if (hand.Act is { Phase: ActPhase.Lift or ActPhase.Return } || (hand.Act == null && last != null))
            {
                if (last != null)
                    most = MathF.Max(most, FingersTurned(last, now));
                last = now;
            }
        });
        for (; after < 10 && last != null; after++)
        {
            world.Frame();
            var now = FingersNow(body, "l");
            most = MathF.Max(most, FingersTurned(last, now));
            last = now;
        }

        return play.Began ? most : float.NaN;
    }

    /// <summary>
    /// A hold on their left chest, settled; then a measure of their outer skin comes in: their first one, or another (other
    /// clothes) over the one before. How fast the hand moved at the most meanwhile, in metres a second, and how far its
    /// fingers turned in a frame at the most, in degrees.
    /// </summary>
    private static (float Grip, float Turn) MeasureComes(bool first, bool outer)
    {
        const float fps = 60f;
        using var one = FakeCharacter.Busty(Vector3.Zero, 0f, plain: true);
        using var two = FakeCharacter.Busty(new Vector3(0f, 0f, 0.55f), 180f);
        var (world, a, b) = Facing(one, two, null, first ? null : Truth.Outfit, fps, 1f, outer);
        var hand = a.Hands[Right];
        var ask = Ask(b, "Left side of the chest", ActKind.Hold);
        (hand.Refused, hand.Asked) = (null, ask);
        var (grip, turn) = (0f, 0f);
        Vector3? gripWas = null;
        Quaternion[]? fingersWas = null;
        for (var k = 0; k < (int)(3.5f * fps); k++)
        {
            ask.Quiet = 0f;
            if (k == (int)(2f * fps))
                Dress(b, two, first ? Truth.Outfit : Truth.Rue);
            world.Frame(1f / fps);
            if (k < (int)(2f * fps) || hand.Act == null)
                continue;

            var fingers = FingersNow(one, "r");
            if (gripWas is { } was && fingersWas != null)
                (grip, turn) = (MathF.Max(grip, Vector3.Distance(was, hand.ShownGripWorld) * fps), MathF.Max(turn, FingersTurned(fingersWas, fingers)));
            (gripWas, fingersWas) = (hand.ShownGripWorld, fingers);
        }

        return (grip, turn);
    }

    /// <summary> A hand placed on their left chest, then a hold asked for on the same place: the act takes the hand from where it rests. How fast it moved at the most, in metres a second, while the act had it. </summary>
    private static Play PlacedThenHeld(Truth truth, bool outer)
    {
        using var one = FakeCharacter.Busty(Vector3.Zero, 0f, plain: true);
        using var two = FakeCharacter.Busty(new Vector3(0f, 0f, 0.50f), 180f);
        var (world, a, b) = Facing(one, two, null, truth, 144f, 1f, outer);
        var setup = a.Setup.Hands![Right];
        a.Setup.PlacedHands = true;
        (setup.PinTo, setup.PinSpot, setup.PinAdult) = ("Two", "Left side of the chest", true);
        world.Run(300, 1f / 144f);
        return Act(world, one, [one, two], [(a.Hands[Right], Ask(b, "Left side of the chest", ActKind.Hold, new Vector2(0.02f, 0.02f)))], new Posed(two, truth), 144f, holdFor: 1.5f);
    }

    /// <summary> How fast an act's push out round breasts may change, in metres a second, with a little to spare (see LinkEngine.PushFastest). </summary>
    private const float PushFrameMost = 0.65f;

    private static void Steady(T t)
    {
        foreach (var truth in Truth.Both)
        {
            // An act's hand pushed out round a breast it passes: never in a frame.
            var (was, now) = Both(outer => OwnArm(truth, "chest to cheek", 144f, outer));
            t.Check($"touch depth: own body, {truth.Name}, a hold moved from the chest to the cheek at 144 frames a second: the hand at most {N(now.GripSpeed, "F2")} m/s from one frame to the next (was {N(was.GripSpeed, "F2")}), pushed out round breasts by {Mm(now.PushStep)} mm more or less in a frame at the most",
                now.Began && now.GripSpeed <= MathF.Max(was.GripSpeed * 1.25f, was.GripSpeed + 0.25f) && now.PushStep <= PushFrameMost / 144f);
            (was, now) = Both(outer => PlacedThenHeld(truth, outer));
            t.Check($"touch depth: a hand placed on their left chest, {truth.Name}, then held there at 144 frames a second: the hand at most {N(now.GripSpeed, "F2")} m/s from one frame to the next (was {N(was.GripSpeed, "F2")}), pushed out round breasts by {Mm(now.PushStep)} mm more or less in a frame at the most",
                now.Began && now.GripSpeed <= MathF.Max(was.GripSpeed * 1.25f, was.GripSpeed + 0.25f) && now.PushStep <= PushFrameMost / 144f);

            // Fingers opened out of the skin close back softly where there is nothing to go by.
            var (awayWas, awayNow) = (PlacedAway(truth, false), PlacedAway(truth, true));
            t.Check($"touch depth: a hand placed on their left chest, {truth.Name}, opened {N(awayNow.Opened)} degrees out of the skin, then she is not drawn for a moment: its fingers turn at most {N(awayNow.Turn, "F1")} degrees in a frame (was {N(awayWas.Turn, "F1")}), closing back softly",
                awayNow.Opened > 3f && awayNow.Turn <= MathF.Max(awayWas.Turn + 2f, 0.5f * awayNow.Opened));
            var (backWas, backNow) = (PetBack(truth, false), PetBack(truth, true));
            t.Check($"touch depth: one's own pet high on one's own left chest, {truth.Name}: its fingers turn at most {N(backNow, "F1")} degrees in a frame as it lifts off and goes back, and as it is over (was {N(backWas, "F1")})",
                float.IsFinite(backNow) && backNow <= MathF.Max(backWas + 2f, 6f));
        }

        // A measure that comes in while a hand holds the place: palm and fingers go over to it softly.
        foreach (var first in new[] { true, false })
        {
            var (measureWas, measureNow) = (MeasureComes(first, false), MeasureComes(first, true));
            t.Check($"touch depth: a hold on their chest as {(first ? "their first measure" : "a measure of other clothes")} comes in: the hand at most {N(measureNow.Grip, "F2")} m/s (was {N(measureWas.Grip, "F2")}), its fingers at most {N(measureNow.Turn, "F1")} degrees in a frame (was {N(measureWas.Turn, "F1")})",
                measureNow.Grip <= MathF.Max(measureWas.Grip + 0.2f, 0.3f) && measureNow.Turn <= MathF.Max(measureWas.Turn + 2f, 5f));
        }
    }

    // ---- the measure's table of the outer skin ----

    /// <summary>
    /// Each cell middle of a side's table against the made-up breast it was measured from: how far the table's skin is
    /// out from the truth's there (above zero: outside it), for every cell with skin, and whether those past the middle
    /// of the body are empty. With the top's own lift against the truth's.
    /// </summary>
    private static (float Worst, string Where, int Cells, int Past, int PastEmpty, float Inward, float TopLift, float TopTruth) Table(Truth truth, int sign, float from = 0.01f, float to = 0.09f)
    {
        using var body = FakeCharacter.Busty(Vector3.Zero, 0f);
        var cloud = Cloud(body, truth, out var bind, out var l, out var r);
        var spot = PartTemplates.NewSpots(PartTemplates.Chest).First(s => s.Bone.EndsWith(sign > 0 ? "_l" : "_r", StringComparison.Ordinal));
        var measure = SurfaceMeasure.Measure(spot, cloud, bind, out _)!.Value;
        var profile = measure.Profile!;
        var frame = Frame.Of(truth, sign, sign > 0 ? l : r);
        var middle = (sign > 0 ? l : r) + spot.Shift + measure.Aside + profile.Out * measure.Depth;
        float TruthHeight(float x, float y)
        {
            var (_, tx, ty) = frame.Split(middle + profile.One * x + profile.Two * y);
            var beside = MathF.Sqrt(tx * tx + ty * ty);
            var skin = frame.At(-truth.DropAt(beside, MathF.Atan2(ty, tx)), tx, ty);
            return Vector3.Dot(skin - middle, profile.Out);
        }

        var (worst, where, cells, past, pastEmpty, inward) = (0f, string.Empty, 0, 0, 0, 0f);
        for (var d = 0; d < SkinProfile.Directions; d++)
        {
            var angle = -MathF.PI + (d + 0.5f) * MathF.Tau / SkinProfile.Directions;
            for (var ring = 1; ring < SkinProfile.Rings; ring++)
            {
                var beside = (ring + 0.5f) * SkinProfile.Step;
                var (x, y) = (beside * MathF.Cos(angle), beside * MathF.Sin(angle));
                var at = middle + profile.One * x + profile.Two * y;
                var drop = profile.DropAt(x, y);
                if (at.X * sign < -0.015f)
                {
                    past++;
                    if (!float.IsFinite(drop))
                        pastEmpty++;
                    continue;
                }

                var (_, tx, ty) = frame.Split(at);
                var onCap = MathF.Sqrt(tx * tx + ty * ty) < truth.BaseAt(MathF.Atan2(ty, tx));
                if (beside < from || beside > to || !float.IsFinite(drop) || !onCap || at.X * sign < 0f)
                    continue;

                cells++;

                // Apart along the skin's own way out: on a steep skin a little off in height is a little off.
                const float e = 0.002f;
                var (gx, gy) = ((TruthHeight(x + e, y) - TruthHeight(x - e, y)) / (2f * e), (TruthHeight(x, y + e) - TruthHeight(x, y - e)) / (2f * e));
                var off = (-drop - TruthHeight(x, y)) / MathF.Sqrt(1f + gx * gx + gy * gy);
                inward = MathF.Min(inward, off);
                if (MathF.Abs(off) > MathF.Abs(worst))
                    (worst, where) = (off, string.Create(CultureInfo.InvariantCulture, $"direction {d}, {beside * 100f:F1} cm"));
            }
        }

        return (worst, where, cells, past, pastEmpty, inward, profile.TopLift, TruthHeight(0f, 0f));
    }

    private static void Measures(T t)
    {
        foreach (var truth in Truth.Both)
        {
            foreach (var sign in new[] { 1, -1 })
            {
                var (worst, where, cells, past, pastEmpty, inward, top, topTruth) = Table(truth, sign);
                var side = sign > 0 ? "left" : "right";

                // Outside the truth is the safe way to be off: a hand there rests a little above the skin, never in it.
                t.Check($"touch depth: the measured outer skin of the {side} chest, {truth.Name}, is within {Mm(MathF.Abs(worst))} mm of the truth (along the skin's way out) from 1 to 9 cm out ({cells} cells, worst {where}), under it by {Mm(-inward)} mm at the most, every cell past the body's middle empty ({pastEmpty} of {past}), the top's lift {Mm(top)} mm (truth {Mm(topTruth)})",
                    cells > 60 && worst <= 0.004f && inward >= -0.003f && pastEmpty == past && MathF.Abs(top - topTruth) <= 0.002f);
            }
        }
    }

    /// <summary> Round as a ball of 8 cm all round but to the body's side, where it is much flatter: its outer skin stands well out of that ball there. </summary>
    private static readonly Truth SideRaised = new("flat to the side", 0.15f, 0.06f, [0.20f, 0.08f, 0.08f, 0.08f, 0.08f, 0.08f, 0.08f, 0.08f]);

    /// <summary>
    /// How far RaiseOntoSkin lifts a point on the place's ball 5 cm to the body's side and 5 cm toward its middle, of the
    /// left or right chest of a body turned <paramref name="yaw"/> at its root, the place nudged by <paramref name="nudge"/>.
    /// </summary>
    private static (float Side, float Middle) Lifts(int sign, float yaw, Vector3 nudge)
    {
        using var body = FakeCharacter.Busty(new Vector3(0.3f, 0f, -0.2f), yaw);
        var (world, me) = Alone(body, SideRaised, 60f, 1f, true);
        var spot = me.Spots.First(s => s.Setup.Name == (sign > 0 ? "Left side of the chest" : "Right side of the chest"));
        var (out0, top0) = (spot.WorldOut, spot.WorldPos);
        spot.Setup.Offset = nudge;
        world.Run(5);
        var right = body.World(Vector3.UnitX * sign) - body.World(Vector3.Zero);
        var side = Vector3.Normalize(right - out0 * Vector3.Dot(right, out0));
        var drop = spot.Round - MathF.Sqrt(spot.Round * spot.Round - 0.05f * 0.05f);
        float Lift(Vector3 way)
        {
            var point = top0 + way * 0.05f - out0 * drop;
            var normal = out0;
            return Vector3.Dot(LinkEngine.RaiseOntoSkin(me, point, ref normal) - point, out0);
        }

        return (Lift(side), Lift(-side));
    }

    private static void Frames(T t)
    {
        foreach (var sign in new[] { 1, -1 })
        {
            var word = sign > 0 ? "left" : "right";
            var (side, middle) = Lifts(sign, 0f, Vector3.Zero);
            var (turnedSide, turnedMiddle) = Lifts(sign, 90f, Vector3.Zero);
            var (nudgedSide, nudgedMiddle) = Lifts(sign, 90f, new Vector3(0f, 0.02f, 0.01f));
            t.Check($"touch depth: a {word} chest flatter to the body's side lifts a hand there and not toward the middle ({Mm(side)} and {Mm(middle)} mm), the same on a body turned 90 degrees ({Mm(turnedSide)}, {Mm(turnedMiddle)}) and with the place nudged by its owner ({Mm(nudgedSide)}, {Mm(nudgedMiddle)})",
                side > 0.004f && middle < 0.001f && MathF.Abs(turnedSide - side) < 0.001f && turnedMiddle < 0.001f && MathF.Abs(nudgedSide - side) < 0.001f && nudgedMiddle < 0.001f);
        }
    }

    /// <summary> The real models, where they are on this computer (ENTWINE_SKIN_FILES, as for the skin checks): the outer skin measured against their own highest skin. </summary>
    private static void RealModels(T t)
    {
        if (SkinTests.RealModels.Length == 0)
        {
            Console.WriteLine("note  touch depth: no real models to hold the outer skin against (ENTWINE_SKIN_FILES is not set)");
            return;
        }

        var bind = SkinTests.TexToolsBind(Path.Combine(SkinTests.TexToolsSkeletons, "c0201b0001.skel"));
        if (bind == null)
        {
            Console.WriteLine("note  touch depth: no TexTools skeleton to measure the real models on");
            return;
        }

        foreach (var path in SkinTests.RealModels)
        {
            if (!File.Exists(path) || MdlGeometry.Parse(File.ReadAllBytes(path), out _) is not { } model)
                continue;

            var cloud = new SurfaceCloud();
            cloud.Add(model, uint.MaxValue, null, bind, 0);
            var spot = PartTemplates.NewSpots(PartTemplates.Chest).First(s => s.Bone.EndsWith("_l", StringComparison.Ordinal));
            if (SurfaceMeasure.Measure(spot, cloud, bind, out _) is not { Profile: { } profile } measure || !bind.TryGet(spot.Bone, out var bone))
                continue;

            // The outermost skin in 5 mm bins round the middle (the second highest vertex of each), against the table there.
            var middle = bone + spot.Shift + measure.Aside + profile.Out * measure.Depth;
            var bins = new Dictionary<(int, int), (float First, float Second, float X, float Y)>();
            foreach (var at in cloud.At)
            {
                var d = at - middle;
                var (x, y, h) = (Vector3.Dot(d, profile.One), Vector3.Dot(d, profile.Two), Vector3.Dot(d, profile.Out));
                if (at.X < 0f || x * x + y * y > 0.09f * 0.09f || h < -0.12f)
                    continue;
                var key = ((int)MathF.Floor(x / 0.005f), (int)MathF.Floor(y / 0.005f));
                var had = bins.TryGetValue(key, out var b) ? b : (float.MinValue, float.MinValue, 0f, 0f);
                bins[key] = h > had.Item1 ? (h, had.Item1, x, y) : h > had.Item2 ? (had.Item1, h, had.Item3, had.Item4) : had;
            }

            var (worst, under, count) = (0f, 0f, 0);
            var offs = new List<(float Off, float Beside)>();
            foreach (var (_, b) in bins)
            {
                var skin = b.Second > float.MinValue ? b.Second : b.First;
                var drop = profile.DropAt(b.X, b.Y);
                if (!float.IsFinite(drop))
                    continue;
                var off = -drop - skin;
                offs.Add((off, MathF.Sqrt(b.X * b.X + b.Y * b.Y)));
                (worst, under, count) = (MathF.Max(worst, MathF.Abs(off)), MathF.Min(under, off), count + 1);
            }

            var sorted = offs.Select(o => o.Off).OrderBy(o => o).ToList();
            if (sorted.Count > 0)
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"note  touch depth: {SurfaceWork.NameOf(path)}: table minus outermost skin, mm: 1% {sorted[sorted.Count / 100] * 1000f:F1}, 5% {sorted[sorted.Count / 20] * 1000f:F1}, median {sorted[sorted.Count / 2] * 1000f:F1}, 95% {sorted[sorted.Count * 19 / 20] * 1000f:F1}; under by more than 3 mm: {offs.Count(o => o.Off < -0.003f)} of {offs.Count} bins (within 6 cm: {offs.Count(o => o.Off < -0.003f && o.Beside < 0.06f)} of {offs.Count(o => o.Beside < 0.06f)})"));

            // Frills, seams and the underside of a breast stand out of what a table of centimetre rings can hold: most of it, not all.
            t.Check($"touch depth: {SurfaceWork.NameOf(path)}: the measured outer skin within 3 mm of its outermost skin or outside it in {offs.Count(o => o.Off >= -0.003f)} of {count} bins of 5 mm within 9 cm, under it by {Mm(-under)} mm at the most",
                count > 40 && offs.Count(o => o.Off < -0.003f) <= count / 10);
        }
    }

    // ---- what is not a chest stays as it was ----

    /// <summary> The bones of an arm and its hand that the controls compare. </summary>
    private static readonly string[] ArmBones = ["j_ude_a", "j_ude_b", "j_te", "j_hito_a", "j_hito_b", "j_naka_a", "j_naka_b", "j_ko_a", "j_oya_a"];

    /// <summary> How far apart two runs put an arm's bones, at the most over every frame both have: in metres and in degrees. </summary>
    private static (float Metres, float Degrees, int Frames) Apart(Play one, Play two)
    {
        var (metres, degrees) = (0f, 0f);
        var frames = Math.Min(one.Arm.Count, two.Arm.Count);
        for (var k = 0; k < frames; k++)
        {
            for (var b = 0; b < one.Arm[k].Length; b++)
            {
                metres = MathF.Max(metres, Vector3.Distance(one.Arm[k][b].Pos, two.Arm[k][b].Pos));
                degrees = MathF.Max(degrees, 2f * MathF.Acos(MathF.Min(1f, MathF.Abs(Quaternion.Dot(one.Arm[k][b].Rot, two.Arm[k][b].Rot)))) / DeformMath.RadiansPerDegree);
            }
        }

        return (metres, degrees, frames + Math.Abs(one.Arm.Count - two.Arm.Count) * 1000);
    }

    /// <summary> One's own hand on a place that is not the chest, a large chest measured on the body. </summary>
    private static Play OwnElsewhere(string place, ActKind kind, Vector2 on, bool outer, bool right = true)
    {
        using var body = FakeCharacter.Busty(Vector3.Zero, 0f);
        var (world, me) = Alone(body, Truth.Outfit, 60f, 1f, outer);
        var spot = me.Spots.First(s => s.Setup.Name == place);
        float Head(Vector3 q) => spot.Setup.Template == PartTemplates.Head
            ? Vector3.Distance(q, spot.WorldPos - spot.WorldOut * 0.09f) - 0.09f
            : Vector3.Dot(q - spot.WorldPos, spot.WorldOut);
        return Act(world, body, [body], [(me.Hands[right ? Right : Left], Ask(me, place, kind, on))], null, 60f, head: Head, armBones: true);
    }

    private static void Controls(T t)
    {
        // Hips, waist and thigh, and somebody's buttock: the same arm and hand as without, to the bone.
        foreach (var (place, kind, on) in new[] { ("Right hip", ActKind.Hold, Vector2.Zero), ("Right side of the waist", ActKind.Hold, Vector2.Zero), ("Right thigh", ActKind.Tap, new Vector2(0f, 0.09f)), ("Right hip", ActKind.Tap, Vector2.Zero) })
        {
            var (was, now) = Both(outer => OwnElsewhere(place, kind, on, outer));
            var (metres, degrees, frames) = Apart(was, now);
            t.Check($"touch depth: own {place.ToLowerInvariant()} ({(kind == ActKind.Hold ? "hold" : "pet")}) with a large chest: arm and hand as without, {Mm(metres)} mm and {N(degrees, "F2")} degrees apart at the most over {frames} frames",
                now.Began && frames == was.Arm.Count && metres <= 0.002f && degrees <= 2f);
        }

        foreach (var truth in Truth.Both)
        {
            var (was, now) = Both(outer =>
            {
                using var one = FakeCharacter.Busty(Vector3.Zero, 0f, plain: true);
                using var two = FakeCharacter.Busty(new Vector3(0f, 0f, 0.36f), 0f);
                var (world, a, b) = Facing(one, two, null, truth, 60f, 1f, outer);
                return Act(world, one, [one, two], [(a.Hands[Right], Ask(b, "Left buttock", ActKind.Hold))], null, 60f, armBones: true);
            });
            var (metres, degrees, frames) = Apart(was, now);
            t.Check($"touch depth: holding their buttock from behind, a large chest on them ({truth.Name}): arm and hand as without, {Mm(metres)} mm and {N(degrees, "F2")} degrees apart at the most over {frames} frames",
                now.Began && frames == was.Arm.Count && metres <= 0.002f && degrees <= 2f);
        }

        // Top of the head and the cheeks: lands as without, ends where it did, no deeper into the head or the hip.
        foreach (var (place, right) in new[] { ("Head", true), ("Right cheek", true), ("Left cheek", false) })
        {
            var (was, now) = Both(outer => OwnElsewhere(place, ActKind.Tap, Vector2.Zero, outer, right));
            t.Check($"touch depth: a pet on one's own {place.ToLowerInvariant()} with a large chest lands at frame {now.LandedAt} (was {was.LandedAt}) and strokes to {Mm(Vector3.Distance(now.SettledGrip, was.SettledGrip))} mm of where it did, the palm {Mm(now.PalmInHead)} mm into the head (was {Mm(was.PalmInHead)})",
                now.LandedAt >= 0 && Math.Abs(now.LandedAt - was.LandedAt) <= 2 && Vector3.Distance(now.SettledGrip, was.SettledGrip) <= 0.002f && now.PalmInHead <= was.PalmInHead + 0.002f);
        }

        {
            var (was, now) = Both(outer => OwnElsewhere("Right hip", ActKind.Hold, Vector2.Zero, outer));
            t.Check($"touch depth: a hold on one's own hip with a large chest: the palm {Mm(now.PalmInHead)} mm into the hip (was {Mm(was.PalmInHead)})", now.Began && now.PalmInHead <= was.PalmInHead + 0.002f);
        }

        // One's own buttock: taken or not as without.
        string Buttock(bool outer)
        {
            using var body = FakeCharacter.Busty(Vector3.Zero, 0f);
            var (world, me) = Alone(body, Truth.Outfit, 60f, 1f, outer);
            var hand = me.Hands[Right];
            hand.Refused = null;
            hand.Asked = Ask(me, "Right buttock", ActKind.Hold);
            world.Run(20);
            return string.Join(" / ", world.Notes.Where(n => n.Contains("\"Right buttock\"", StringComparison.Ordinal) && !n.Contains("found", StringComparison.Ordinal)));
        }

        var (buttWas, buttNow) = (Buttock(false), Buttock(true));
        t.Check($"touch depth: with a large chest a hold on one's own buttock goes as without ({buttNow})", buttNow == buttWas && buttNow.Length > 0);
    }

    // ---- bodies nobody measured: exactly as before ----

    /// <summary> Scenes on bodies without a measure: acts of all kinds, a hug, hands held, a placed hand. Each gives a sum over every bone for each frame. </summary>
    private static IEnumerable<(string Name, Func<bool, List<ulong>> Run)> Unmeasured()
    {
        List<ulong> Own(bool outer, string place, ActKind kind, bool right, string? then = null)
        {
            using var body = FakeCharacter.Soft(Vector3.Zero, 0f);
            var (world, me) = Alone(body, null, 60f, 1f, outer);
            var ask = Ask(me, place, kind);
            return Act(world, body, [body], [(me.Hands[right ? Right : Left], ask)], null, 60f, holdFor: 2.5f, each: then == null ? null : s =>
            {
                if (s > 1f)
                    ask.Spot = me.Spots.First(p => p.Setup.Name == then);
            }, sums: true).Sums;
        }

        List<ulong> Theirs(bool outer, string place, ActKind kind)
        {
            using var one = FakeCharacter.Soft(Vector3.Zero, 0f);
            using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.45f), 180f);
            var (world, a, b) = Facing(one, two, null, null, 60f, 1f, outer);
            var ask = Ask(b, place, kind);
            return Act(world, one, [one, two], [(a.Hands[Right], ask)], null, 60f, each: s => ask.On = new Vector2(0.03f * MathF.Sin(s * 2f), 0.02f * MathF.Cos(s * 1.3f)), sums: true).Sums;
        }

        List<ulong> Two(bool outer, Vector3 at, float yaw, Action<Member, Member> setup, int frames = 300)
        {
            using var one = FakeCharacter.Soft(Vector3.Zero, 0f);
            using var two = FakeCharacter.Soft(at, yaw);
            var world = new World { HandsEnabled = true };
            world.Engine.AllowActs = true;
            Outer(world, outer);
            var a = world.Add(one, "User", CharacterSetup.CreateOpen("User"));
            var b = world.Add(two, "Friend", CharacterSetup.CreateOpen("Friend"));
            a.Setup.Sanitize();
            b.Setup.Sanitize();
            a.IsLocal = true;
            b.Kin = Kin.Pair;
            setup(a, b);
            var sums = new List<ulong>();
            for (var k = 0; k < frames; k++)
            {
                world.Frame();
                sums.Add(Sum(two, Sum(one, 14695981039346656037UL)));
            }

            return sums;
        }

        yield return ("own chest, pet", outer => Own(outer, "Right side of the chest", ActKind.Tap, true));
        yield return ("own chest, hold", outer => Own(outer, "Left side of the chest", ActKind.Hold, false));
        yield return ("own belly, pet", outer => Own(outer, "Belly", ActKind.Tap, true));
        yield return ("own head, hold", outer => Own(outer, "Head", ActKind.Hold, true));
        yield return ("own cheek, pet", outer => Own(outer, "Right cheek", ActKind.Tap, true));
        yield return ("own chest to cheek, hold", outer => Own(outer, "Right side of the chest", ActKind.Hold, true, "Right cheek"));
        yield return ("their chest, hold", outer => Theirs(outer, "Left side of the chest", ActKind.Hold));
        yield return ("their chest, pet", outer => Theirs(outer, "Left side of the chest", ActKind.Tap));
        yield return ("their head, pet", outer => Theirs(outer, "Head", ActKind.Tap));
        yield return ("their waist, hold", outer => Theirs(outer, "Left side of the waist", ActKind.Hold));
        yield return ("hug", outer => Two(outer, new Vector3(0f, 0f, 0.40f), 180f, (a, b) => a.Setup.Hugs = b.Setup.Hugs = true));
        yield return ("hands held", outer => Two(outer, new Vector3(-0.60f, 0f, 0f), 0f, (a, b) =>
        {
            a.Setup.Hugs = false;
            a.Setup.Hands![Right].GrabDistance = 0.6f;
            foreach (var hand in a.Setup.Hands)
                hand.Touch = false;
        }));
        yield return ("placed hand", outer => Two(outer, new Vector3(0f, 0f, 0.50f), 180f, (a, b) =>
        {
            a.Setup.Hugs = b.Setup.Hugs = false;
            a.Setup.Holding = b.Setup.Holding = false;
            (a.Setup.Hands![Right].PinTo, a.Setup.Hands[Right].PinSpot) = ("Friend", "Left side of the chest");
            (a.Setup.Hands[Left].PinTo, a.Setup.Hands[Left].PinSpot) = ("Friend", "Right shoulder");
        }));
    }

    private static void Identity(T t)
    {
        foreach (var (name, run) in Unmeasured())
        {
            var was = run(false);
            var now = run(true);
            var first = Enumerable.Range(0, Math.Min(was.Count, now.Count)).FirstOrDefault(k => was[k] != now[k], -1);
            t.Check($"touch depth: nobody measured, {name}: every bone the same with the hand kept to the outer skin as without ({now.Count} frames{(first >= 0 ? $", first differs at frame {first}" : string.Empty)})",
                was.Count == now.Count && first < 0 && was.Count > 0);
        }
    }

    /// <summary> "touchdepth dump FILE" writes each unmeasured scene's sums; "touchdepth same FILE" says whether this build gives the same. </summary>
    public static int Dump(string[] args)
    {
        var at = Array.IndexOf(args, "touchdepth");
        var (word, file) = (args[at + 1], args[at + 2]);
        var lines = new List<string>();
        foreach (var (name, run) in Unmeasured())
        {
            // Made with the hand not kept to the outer skin; held against with it kept to it.
            var sums = run(word == "same");
            for (var k = 0; k < sums.Count; k++)
                lines.Add(string.Create(CultureInfo.InvariantCulture, $"{name}|{k}|{sums[k]:x16}"));
        }

        if (word == "dump")
        {
            File.WriteAllLines(file, lines);
            Console.WriteLine($"{lines.Count} frames written to {file}");
            return 0;
        }

        var kept = File.ReadAllLines(file);
        var differ = 0;
        for (var k = 0; k < Math.Max(kept.Length, lines.Count); k++)
        {
            if (k >= kept.Length || k >= lines.Count || kept[k] != lines[k])
            {
                if (differ++ < 5)
                    Console.WriteLine($"differs: {(k < kept.Length ? kept[k] : "-")} / {(k < lines.Count ? lines[k] : "-")}");
            }
        }

        Console.WriteLine(differ == 0 ? $"all {lines.Count} frames the same" : $"{differ} of {lines.Count} frames differ");
        return differ == 0 ? 0 : 1;
    }
}

/// <summary> "touchprobe": the made-up breasts' measures, bit for bit, for telling whether a change to the measure moved them. </summary>
internal static class TouchDepthProbe
{
    public static void Run()
    {
        foreach (var each in Truth.Both)
        {
            using var bust = FakeCharacter.Busty(Vector3.Zero, 0f);
            var cloud = Cloud(bust, each, out var bind, out _, out _);
            foreach (var place in PartTemplates.NewSpots(PartTemplates.Chest))
            {
                var m = SurfaceMeasure.Measure(place, cloud, bind, out _)!.Value;
                uint B(float f) => BitConverter.SingleToUInt32Bits(f);
                Console.WriteLine($"{each.Name} {place.Name}: {B(m.Depth):x8} {B(m.Aside.X):x8} {B(m.Aside.Y):x8} {B(m.Aside.Z):x8} {B(m.Round):x8} {B(m.Rise):x8} {m.SwellBone} {B(m.SwellDepth):x8} {m.Vertices}");
            }
        }
    }
}
