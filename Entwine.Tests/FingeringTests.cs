using System;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> A hand held between the legs of a body that shows no penis: its fingertips rub in front, and two fingers go in as it is held lower down. </summary>
internal static class FingeringTests
{
    /// <summary> Where on the place a hold is asked for: up on the mound (a rub), at its middle (where most holds land), and low down. </summary>
    private const float High = 0.07f, Middle = 0.0f, Low = -0.06f;

    public static void Run(T t)
    {
        Latch(t);
        RubsAndGoesIn(t);
        LocksIn(t);
        FromAnywhere(t);
        NotFromBelow(t);
        OnOneself(t);
        OwnBend(t);
        OwnBendNotWithAThing(t);
        ComesOver(t);
        AnyFrameRate(t);
        OnlyWhereItFits(t);
        OneHandAtATime(t);
        WithAPlugIn(t);
    }

    private sealed record Shot(World World, Member Actor, Member Body, FakeCharacter ActorBody, FakeCharacter TheirBody) : IDisposable
    {
        public SocketState Vagina => Body.Sockets.First(s => s.Setup.Template == PartTemplates.Vagina);

        public void Dispose()
        {
            ActorBody.Dispose();
            TheirBody.Dispose();
        }
    }

    /// <summary> Two bodies face to face, 40 cm apart; the second shows no penis unless <paramref name="shown"/>. </summary>
    private static Shot Scene(bool shown = false, Action<World, Member, Member>? set = null, Vector3 from = default, float drop = 0f, float yaw = 0f)
    {
        var body = EnteringTests.RueBody(new Vector3(0f, 0f, 0.40f), 180f);
        var actor = StrokeTests.Actor(from, yaw, drop);
        var world = new World { HandsEnabled = true, Reactions = true };
        world.Engine.AllowActs = true;
        var a = world.Add(actor, "Actor");
        var b = world.Add(body, "Body");
        a.IsLocal = true;
        b.Kin = Kin.Pair;
        a.Setup.Sockets = [];
        a.Setup.Plugs = [];
        foreach (var hand in b.Setup.Hands!)
            hand.Enabled = false;
        PartTemplates.SetAllow(b.Setup, PartTemplates.Crotch, Allow.Grab, true);
        if (!shown)
            b.Surface = new BodySurface { ShaftHidden = true };
        set?.Invoke(world, a, b);
        world.Run(2);
        return new Shot(world, a, b, actor, body);
    }

    private static ActAsk Hold(Shot shot, bool right, float height)
    {
        var ask = StrokeTests.Ask(shot.Body, "Crotch", ActKind.Hold, new Vector2(0f, height));
        StrokeTests.HandOf(shot.Actor, right).Asked = ask;
        return ask;
    }

    private static void Run(Shot shot, int frames, float dt, params ActAsk[] asks)
    {
        for (var frame = 0; frame < frames; frame++)
        {
            foreach (var ask in asks)
                ask.Quiet = 0f;
            shot.World.Frame(dt);
        }
    }

    private static Vector3 Tip(HandBody hand, string stem) => hand.Fingers.Last(p => p.Name.StartsWith(stem, StringComparison.Ordinal)).To;

    /// <summary> Where a hand's fingertips are against the vagina: the middle and ring finger's together, how far in and how far beside the way in; and the furthest in of the index and little finger. </summary>
    private static (Vector3 Two, float Depth, float Beside, float OthersIn) Fingertips(Shot shot, bool right)
    {
        var hand = new HandBody(shot.ActorBody, right ? "r" : "l");
        var socket = shot.Vagina;
        var two = 0.5f * (Tip(hand, "naka") + Tip(hand, "kusu"));
        var depth = Vector3.Dot(two - socket.WorldPos, socket.WorldIntoBody);
        var beside = (two - socket.WorldPos - socket.WorldIntoBody * depth).Length();
        var others = MathF.Max(Vector3.Dot(Tip(hand, "hito") - socket.WorldPos, socket.WorldIntoBody), Vector3.Dot(Tip(hand, "ko") - socket.WorldPos, socket.WorldIntoBody));
        return (two, depth, beside, others);
    }

    /// <summary> The lock by itself, as arithmetic: in once the hold is low for a moment, out only once it is well above, whatever the frame rate. </summary>
    private static void Latch(T t)
    {
        static (bool Locked, int Changes) Play(bool locked, float seconds, float dt, Func<float, float> height)
        {
            var (kept, since, changes) = (float.NaN, 0f, 0);
            for (var time = 0f; time < seconds; time += dt)
            {
                var now = LinkEngine.FingerLatch(locked, ref kept, ref since, height(time), dt);
                changes += now != locked ? 1 : 0;
                locked = now;
            }

            return (locked, changes);
        }

        static float Wobble(float time) => 0.0055f + 0.0055f * MathF.Sin(time * 2f * MathF.PI * 1.25f);
        var rubs = Play(false, 10f, 1f / 60f, Wobble);
        var stays = Play(true, 10f, 1f / 60f, Wobble);
        var locksAt = new[] { 30f, 60f, 144f }.Select(fps =>
        {
            var (kept, since, at) = (float.NaN, 0f, -1f);
            for (var time = 0f; time < 1f && at < 0f; time += 1f / fps)
                at = LinkEngine.FingerLatch(false, ref kept, ref since, -0.01f, 1f / fps) ? time + 1f / fps : -1f;
            return at;
        }).ToArray();
        var brief = Play(true, 1f, 1f / 60f, time => time is > 0.3f and < 0.45f ? 0.02f : 0f);
        var longer = Play(true, 1f, 1f / 60f, time => time is > 0.3f and < 0.56f ? 0.02f : 0f);
        var sweep = Play(false, 1f, 1f / 144f, time => time < 0.1f ? 0.03f - 0.6f * time * (time < 0.05f ? 1f : -1f) - (time < 0.05f ? 0f : 0.06f) : 0.03f);
        var (keptBad, sinceBad) = (0.002f, 0.05f);
        var bad = LinkEngine.FingerLatch(true, ref keptBad, ref sinceBad, float.NaN, float.NaN);
        t.Check($"finger lock: a hold that trembles between 0 and 1.1 cm above the clitoris for 10 s neither locks ({rubs.Changes} changes) nor, once locked, lets go ({stays.Changes})",
            !rubs.Locked && rubs.Changes == 0 && stays.Locked && stays.Changes == 0);
        t.Check($"finger lock: held 1 cm below, it locks after {string.Join(", ", locksAt.Select(at => $"{at:F2}"))} s at 30, 60 and 144 frames a second",
            locksAt.All(at => at is >= LinkEngine.FingerLockAfter and < LinkEngine.FingerLockAfter + 0.05f));
        t.Check($"finger lock: locked, 2 cm above for 0.15 s and back it stays ({brief.Changes} changes), for longer than 0.2 s it lets go ({longer.Changes}); a sweep down and up within 0.1 s locks nothing ({sweep.Changes}); a height that is no number changes nothing",
            brief is { Locked: true, Changes: 0 } && longer.Changes == 1 && sweep.Changes == 0 && bad && float.IsFinite(keptBad + sinceBad));
    }

    /// <summary> A hold at the middle of the place begins with the fingers in and keeps them in while the hand trembles and drifts; only drawn up onto the mound do they come out. </summary>
    private static void LocksIn(T t)
    {
        using var shot = Scene();
        var hand = StrokeTests.HandOf(shot.Actor, true);
        var socket = shot.Vagina;
        var ask = Hold(shot, true, Middle);
        Run(shot, 120, 1f / 60f, ask);
        var began = Fingertips(shot, true);
        var (held, locked) = (hand.Act?.FingerHeld ?? float.NaN, hand.Act?.FingerLocked ?? false);
        t.Check($"lock: a hold at the middle of the place ({held * 100f:F1} cm above the clitoris) begins with the two fingers in ({began.Depth * 100f:F1} cm, {began.Beside * 1000f:F0} mm beside the way in)",
            locked && socket.Enter.Fingers && began.Depth > 0.015f && began.Beside < 0.012f);

        // The hand trembles and drifts up a centimetre and back: the fingers stay in.
        var (shallowest, deepest, outs) = (float.MaxValue, 0f, shot.World.Notes.Count(n => n.Contains("fingers are out")));
        var (handNear, handFar) = (float.MaxValue, float.MinValue);
        for (var frame = 0; frame < 300; frame++)
        {
            ask.On = new Vector2(0f, Middle + 0.008f * MathF.Sin(frame / 60f * 2f * MathF.PI * 1.25f) + 0.004f * MathF.Sin(frame / 60f * 2f * MathF.PI * 7f));
            Run(shot, 1, 1f / 60f, ask);
            var depth = Fingertips(shot, true).Depth;
            (shallowest, deepest) = (MathF.Min(shallowest, depth), MathF.Max(deepest, depth));
            var goes = Vector3.Dot(hand.ShownGripWorld - socket.WorldPos, socket.WorldIntoBody);
            (handNear, handFar) = (MathF.Min(handNear, goes), MathF.Max(handFar, goes));
        }

        var outsNow = shot.World.Notes.Count(n => n.Contains("fingers are out"));
        t.Check($"lock: the hand trembling and drifting a centimetre for 5 s, they stay in ({shallowest * 100f:F1} to {deepest * 100f:F1} cm; {outsNow - outs} times out), the hand stroking {(handFar - handNear) * 1000f:F0} mm in and out by itself",
            hand.Act is { FingerLocked: true } && socket.Enter.Fingers && shallowest > 0.012f && outsNow == outs && handFar - handNear is > 0.005f and < 0.02f);

        // The body under them moves: they go with the opening.
        var (aside, least) = (0f, float.MaxValue);
        ask.On = new Vector2(0f, Middle);
        for (var frame = 0; frame < 180; frame++)
        {
            shot.TheirBody.Place(new Vector3(0.01f * MathF.Sin(frame / 60f * 2f * MathF.PI), 0f, 0.40f), 180f, 1f);
            Run(shot, 1, 1f / 60f, ask);
            var tips = Fingertips(shot, true);
            (aside, least) = (MathF.Max(aside, tips.Beside), MathF.Min(least, tips.Depth));
        }

        shot.TheirBody.Place(new Vector3(0f, 0f, 0.40f), 180f, 1f);
        t.Check($"lock: the body swaying a centimetre to either side, the fingers go with it ({aside * 1000f:F0} mm beside the way in at the most, {least * 100f:F1} cm in at the least)",
            aside < 0.012f && least > 0.01f && socket.Enter.Fingers);

        ask.On = new Vector2(0f, High);
        Run(shot, 120, 1f / 60f, ask);
        var back = Fingertips(shot, true);
        t.Check($"lock: drawn up onto the mound, the fingers come out ({back.Depth * 1000f:F0} mm) and rub, said once ({shot.World.Notes.Count(n => n.Contains("fingers are out")) - outs} times)",
            hand.Act is { FingerLocked: false } && back.Depth <= 0.003f && !socket.Enter.Fingers && shot.World.Notes.Count(n => n.Contains("fingers are out")) - outs == 1);
    }

    private static void RubsAndGoesIn(T t)
    {
        using var shot = Scene();
        var hand = StrokeTests.HandOf(shot.Actor, true);
        var socket = shot.Vagina;
        var ask = Hold(shot, true, High);
        Run(shot, 90, 1f / 60f, ask);

        var clit = shot.TheirBody.WorldNow("iv_kuritto");
        var (two, depth, _, _) = Fingertips(shot, true);
        var (least, most) = (float.MaxValue, 0f);
        var felt = float.MaxValue;
        for (var frame = 0; frame < 60; frame++)
        {
            Run(shot, 1, 1f / 60f, ask);
            var now = Fingertips(shot, true).Two;
            least = MathF.Min(least, Vector3.Distance(now, clit));
            most = MathF.Max(most, Vector3.Distance(now, two));
            felt = MathF.Min(felt, shot.Body.Sensitive);
        }

        t.Check($"rub: held high up, the two fingertips are at the clitoris ({least * 1000f:F0} mm from its bone at the nearest, {depth * 1000f:F0} mm in), not in",
            hand.Act is { Phase: ActPhase.Held, FingerSaid: true } && least < 0.015f && depth <= 0.003f && !socket.Enter.Fingers);
        t.Check($"rub: they move over it by themselves ({most * 1000f:F1} mm), and the body feels it all the while ({felt:F2})", most > 0.003f && most < 0.02f && felt > 0.3f);
        t.Check($"rub: nothing opens ({socket.Enter.Open:F2}), and the body does not react as to something in it ({shot.Body.React.Entered:F2} is the touch)",
            socket.Enter.Open < 0.01f && shot.Body.React.Touched);

        ask.On = new Vector2(0f, Low);
        Run(shot, 90, 1f / 60f, ask);
        var (deepest, shallowest, widest, others) = (0f, float.MaxValue, 0f, float.MinValue);
        var opened = 0f;
        for (var frame = 0; frame < 60; frame++)
        {
            Run(shot, 1, 1f / 60f, ask);
            var tips = Fingertips(shot, true);
            (deepest, shallowest) = (MathF.Max(deepest, tips.Depth), MathF.Min(shallowest, tips.Depth));
            widest = MathF.Max(widest, tips.Beside);
            others = MathF.Max(others, tips.OthersIn);
            opened = MathF.Max(opened, socket.Enter.Open);
        }

        t.Check($"in: held lower down, the middle and ring finger are in ({shallowest * 100f:F1} to {deepest * 100f:F1} cm, {widest * 1000f:F0} mm beside the way in at the most), the others are not ({others * 1000f:F0} mm)",
            shallowest > 0.02f && deepest < 0.08f && widest < 0.012f && others < 0.01f && socket.Enter.Fingers);
        t.Check($"in: they go in and out by themselves a little ({(deepest - shallowest) * 1000f:F0} mm)", deepest - shallowest > 0.004f);
        t.Check($"in: the vagina opens for them ({opened:F2}, {(shot.TheirBody.Now("iv_omanko").Scale.X - 1f) * 100f:F0} % wider), and the body reacts as to something in it ({shot.Body.React.Entered:F2})",
            opened > 0.2f && shot.Body.React.Entered > 0.3f && !shot.Body.React.Touched);
        t.Check($"in: the log says so ({shot.World.Notes.Count(n => n.Contains("two fingers"))} lines)",
            shot.World.Notes.Any(n => n.Contains("plays at") && n.Contains("two fingers")) && shot.World.Notes.Any(n => n.Contains("two fingers go into")));

        ask.On = new Vector2(0f, High);
        Run(shot, 120, 1f / 60f, ask);
        var back = Fingertips(shot, true);
        t.Check($"out: held high up again, the fingers are out ({back.Depth * 1000f:F0} mm) and it has closed ({socket.Enter.Open:F2})",
            back.Depth <= 0.003f && socket.Enter.Open < 0.02f && !socket.Enter.Fingers && shot.World.Notes.Any(n => n.Contains("fingers are out")));

        hand.Asked = null;
        var frames = 0;
        for (; frames < 1200 && !(hand.Act == null && shot.ActorBody.PoseIsUntouched(out _) && shot.TheirBody.PoseIsUntouched(out _)); frames++)
            Run(shot, 1, 1f / 60f);
        var (mine, theirs) = (shot.ActorBody.PoseIsUntouched(out var whyMine), shot.TheirBody.PoseIsUntouched(out var whyTheirs));
        t.Check($"out: let go, the hand is back as the animation has it and the two fingers are straight again (after {frames / 60f:F1} s{whyMine}{whyTheirs})",
            hand.Act == null && mine && theirs && hand.TwoIn == 0f && frames < 600);
    }

    private static void FromAnywhere(T t)
    {
        foreach (var (why, right, from, drop, yaw) in new (string, bool, Vector3, float, float)[]
                 {
                     ("the left hand", false, default, 0f, 0f),
                     ("standing 25 cm to one side", true, new Vector3(0.25f, 0f, 0.05f), 0f, 0f),
                     ("standing 25 cm to the other side, with the left hand", false, new Vector3(-0.25f, 0f, 0.05f), 0f, 0f),
                     ("standing close", true, new Vector3(0f, 0f, 0.12f), 0f, 0f),
                 })
        {
            using var shot = Scene(from: from, drop: drop, yaw: yaw);
            var hand = StrokeTests.HandOf(shot.Actor, right);
            var ask = Hold(shot, right, High);
            Run(shot, 120, 1f / 60f, ask);
            var clit = shot.TheirBody.WorldNow("iv_kuritto");
            var near = float.MaxValue;
            for (var frame = 0; frame < 30; frame++)
            {
                Run(shot, 1, 1f / 60f, ask);
                near = MathF.Min(near, Vector3.Distance(Fingertips(shot, right).Two, clit));
            }

            var steep = hand.Act?.FingerSteep ?? -1f;
            var said = $"{(hand.Act == null ? "no act" : hand.Act.FingerSaid ? "plays" : "plain")}, {(hand.Act?.FingerMiss ?? 0f) * 1000f:F0} mm off, arm {hand.Shortfall * 1000f:F0} mm short";
            ask.On = new Vector2(0f, Low);
            Run(shot, 120, 1f / 60f, ask);
            var (shallowest, widest, others, bent) = (float.MaxValue, 0f, float.MinValue, 0f);
            for (var frame = 0; frame < 45; frame++)
            {
                Run(shot, 1, 1f / 60f, ask);
                var tips = Fingertips(shot, right);
                (shallowest, widest, others) = (MathF.Min(shallowest, tips.Depth), MathF.Max(widest, tips.Beside), MathF.Max(others, tips.OthersIn));
                bent = MathF.Max(bent, WristBent(shot, right));
            }

            t.Check($"from: {why} (the arm comes {steep:F0} degrees steep), the fingertips rub ({near * 1000f:F0} mm from the clitoris) and the two go in ({shallowest * 100f:F1} cm at the least, {widest * 1000f:F0} mm beside; the others {others * 1000f:F0} mm); the wrist bends {bent:F0} degrees [{said}]",
                near < 0.015f && shallowest > 0.02f && widest < 0.012f && others < 0.01f && shot.Vagina.Enter.Fingers && bent < 75f);
        }
    }

    /// <summary> Where the arm comes from below or from behind, the hand cannot lie on top with its fingers down: it holds as it always did. </summary>
    private static void NotFromBelow(T t)
    {
        foreach (var (why, from, drop, yaw) in new (string, Vector3, float, float)[]
                 {
                     ("kneeling in front", new Vector3(0f, 0f, -0.05f), 0.45f, 0f),
                     ("standing behind", new Vector3(0f, 0f, 0.72f), 0f, 180f),
                 })
        {
            using var shot = Scene(from: from, drop: drop, yaw: yaw);
            using var plain = Scene(true, from: from, drop: drop, yaw: yaw);
            var (ask, same) = (Hold(shot, true, Low), Hold(plain, true, Low));
            Run(shot, 120, 1f / 60f, ask);
            Run(plain, 120, 1f / 60f, same);
            var hand = StrokeTests.HandOf(shot.Actor, true);
            var held = hand.Act != null;
            var apart = held ? Vector3.Distance(Fingertips(shot, true).Two, Fingertips(plain, true).Two) : 0f;
            t.Check($"below: {why} the hand {(held ? "holds" : "does not get there")} as it always did ({apart * 1000f:F1} mm from a plain hold), no fingers play",
                hand.TwoIn == 0f && apart < 0.0005f && !shot.Vagina.Enter.Fingers && !shot.World.Notes.Any(n => n.Contains("two fingers")));
        }
    }

    /// <summary> A body's own hand between its own legs, where touching oneself is switched on. </summary>
    /// <summary> One's own hand between one's own legs on a body whose back is too long for its arm: the back bends a little for it, and straightens when the hand lets go. </summary>
    private static void OwnBend(T t)
    {
        var first = 0f;
        foreach (var longer in new[] { 0f, 0.03f })
        {
            using var body = StrokeTests.Actor(Vector3.Zero, 0f);
            foreach (var partial in body.Partials)
            {
                foreach (var bone in partial.Bones)
                {
                    if (!(bone.Name is "n_root" or "n_hara" or "j_kosi" || bone.Name.StartsWith("j_asi", StringComparison.Ordinal) || bone.Name.StartsWith("iv_", StringComparison.Ordinal)))
                        bone.Pos.Y += longer;
                }
            }

            var world = new World { HandsEnabled = true, Reactions = true };
            world.Engine.AllowActs = true;
            world.Engine.AllowSelfActs = true;
            world.Engine.AllowAdult = true;
            var me = world.Add(body, "One");
            me.IsLocal = true;
            foreach (var template in PartTemplates.Spots)
                PartTemplates.Set(me.Setup, template.Id, true);
            me.Surface = new BodySurface { ShaftHidden = true };
            world.Run(2);

            var shot = new Shot(world, me, me, body, body);
            var hand = StrokeTests.HandOf(me, true);
            var ask = Hold(shot, true, High);
            Run(shot, 120, 1f / 60f, ask);
            ask.On = new Vector2(0f, Low);
            Run(shot, 240, 1f / 60f, ask);
            var (lean, miss, short_) = (me.Lean.Length() * 57.3f, hand.Act?.FingerMiss ?? 1f, hand.Gap);
            var tips = Fingertips(shot, true);
            var said = hand.Act == null ? $"no act ({hand.Refused})" : hand.Act.Fingering ? "plays" : "plain";
            hand.Asked = null;
            var frames = 0;
            for (; frames < 1200 && !(hand.Act == null && body.PoseIsUntouched(out _)); frames++)
                Run(shot, 1, 1f / 60f);

            var label = $"own bend, the back {longer * 100f:F0} cm longer";
            t.Check($"{label}: the back bends {lean:F1} degrees for its own hand{(longer > 0f ? $", more than the {first:F1} of the shorter back" : string.Empty)}, the fingers are {tips.Depth * 100f:F1} cm in "
                    + $"({miss * 1000f:F0} mm off, the hand {short_ * 1000f:F0} mm from where it was sent), and let go it straightens again (after {frames / 60f:F1} s) [{said}]",
                lean > MathF.Max(0.5f, first) && lean < 16f * 1.8f && me.Lean == Vector3.Zero && frames < 600 && tips.Depth > 0.02f);
            first = lean;
        }
    }

    /// <summary> A body made as <see cref="OwnBend"/> makes it, with its own hands allowed on itself. </summary>
    private static (World World, Member Me, Shot Shot) Oneself(FakeCharacter body, float longer)
    {
        foreach (var partial in body.Partials)
        {
            foreach (var bone in partial.Bones)
            {
                if (!(bone.Name is "n_root" or "n_hara" or "j_kosi" || bone.Name.StartsWith("j_asi", StringComparison.Ordinal) || bone.Name.StartsWith("iv_", StringComparison.Ordinal)))
                    bone.Pos.Y += longer;
            }
        }

        var world = new World { HandsEnabled = true, Reactions = true };
        world.Engine.AllowActs = true;
        world.Engine.AllowSelfActs = true;
        world.Engine.AllowAdult = true;
        var me = world.Add(body, "One");
        me.IsLocal = true;
        foreach (var template in PartTemplates.Spots)
            PartTemplates.Set(me.Setup, template.Id, true);
        me.Surface = new BodySurface { ShaftHidden = true };
        world.Run(2);
        return (world, me, new Shot(world, me, me, body, body));
    }

    /// <summary> A body whose arm gets between its own legs only with the bend of its back, with its other hand on a thing: the back is that hand's and does not bend for
    /// the fingers too. So the place does not count as one the bend brings there, for the mouse and for a press, or the hand would be sent to hang in the air before it. </summary>
    private static void OwnBendNotWithAThing(T t)
    {
        var tried = string.Empty;
        foreach (var longer in new[] { 0.03f, 0.05f, 0.07f, 0.09f, 0.11f, 0.13f })
        {
            using var body = StrokeTests.Actor(Vector3.Zero, 0f);
            var (world, me, shot) = Oneself(body, longer);
            var (hand, other) = (StrokeTests.HandOf(me, true), StrokeTests.HandOf(me, false));
            var ask = Hold(shot, true, High);
            Run(shot, 120, 1f / 60f, ask);
            ask.On = new Vector2(0f, Low);
            Run(shot, 240, 1f / 60f, ask);
            if (hand.Act is not { Phase: ActPhase.Held, Fingering: true } act)
            {
                tried += $" {longer * 100f:F0} cm: not taken ({hand.Refused ?? "nothing said"});";
                continue;
            }

            var (spot, point) = (act.Spot, act.Point);
            var (armAlone, withBend) = (LinkEngine.Reaches(hand, point, 1f, lean: false), LinkEngine.ReachesOwn(hand, spot, point, 1f));
            if (armAlone || !withBend)
            {
                tried += $" {longer * 100f:F0} cm: the arm alone {(armAlone ? "gets there" : "does not")}, with the bend {(withBend ? "it does" : "not either")};";
                continue;
            }

            var (lean, miss) = (me.Lean.Length() * 57.3f, act.FingerMiss);
            var table = body.WorldNow("j_te_l") + new Vector3(0f, 0.02f, 0.06f);
            var thing = new ActAsk { Serial = 880001, Kind = ActKind.Hold, Target = world.Engine.Things, Spot = world.Engine.Thing, World = new WorldPlace(table, Vector3.UnitY, Vector3.Zero), Strength = 1f };
            other.Asked = thing;
            hand.Asked = null;
            for (var frames = 0; frames < 600 && hand.Act != null; frames++)
                Run(shot, 1, 1f / 60f);
            Run(shot, 120, 1f / 60f, thing);

            var onThing = other.Act is { World: not null, Phase: ActPhase.Held };
            var offered = LinkEngine.ReachesOwn(hand, spot, point, 1f);
            t.Check($"own bend, the back {longer * 100f:F0} cm longer: the arm alone does not get there, with the back bent {lean:F1} degrees it does ({miss * 1000f:F0} mm off). "
                    + $"With the other hand on a thing ({onThing}) the back is that hand's and does not bend for the fingers too: the place counts as out of reach there ({!offered}), not as one the bend brings",
                onThing && hand.Act == null && !offered);
            return;
        }

        t.Check($"own bend with a thing: a body that needs the bend was found ({tried.Trim()})", false);
    }

    /// <summary> A hold dragged from elsewhere on a body onto the place between its legs: the hold's own spring carries the hand over, and only once it is there does it
    /// go with the body. The last of the way is never pulled in within a frame or two. </summary>
    private static void ComesOver(T t)
    {
        foreach (var rate in new[] { 60f, 144f })
        {
            using var shot = Scene(set: (_, _, b) => PartTemplates.SetAllow(b.Setup, PartTemplates.Belly, Allow.Grab, true));
            var hand = StrokeTests.HandOf(shot.Actor, true);
            var ask = StrokeTests.Ask(shot.Body, "Belly", ActKind.Hold);
            hand.Asked = ask;
            Run(shot, (int)(1.5f * rate), 1f / rate, ask);
            var held = hand.Act is { Phase: ActPhase.Held };
            var from = shot.ActorBody.WorldNow("j_te_r");
            (ask.Spot, ask.On) = (shot.Body.Spots.First(s => s.Setup.Name == "Crotch"), new Vector2(0f, Low));

            var path = new System.Collections.Generic.List<Vector3> { from };
            for (var frame = 0; frame < (int)(2.5f * rate); frame++)
            {
                Run(shot, 1, 1f / rate, ask);
                path.Add(shot.ActorBody.WorldNow("j_te_r"));
            }

            var end = path[^1];
            var (fastest, furthest) = (0f, 0f);
            for (var k = 1; k < path.Count; k++)
            {
                // The very first frame is the hold taking its new place, the same for any hold that is dragged on.
                if (k > 1 && Vector3.Distance(path[k - 1], end) < 0.10f)
                    (fastest, furthest) = (MathF.Max(fastest, Vector3.Distance(path[k], path[k - 1]) * rate), MathF.Max(furthest, Vector3.Distance(path[k], path[k - 1])));
            }

            var tips = Fingertips(shot, true);
            var same = hand.Act is { Phase: ActPhase.Held, Fingering: true } now && now.Serial == ask.Serial;
            t.Check($"comes over at {rate:F0} fps: a hold ({held}) dragged from the belly onto the place between the legs ({Vector3.Distance(from, end) * 100f:F0} cm away) goes over its last ten centimetres "
                    + $"at {fastest:F2} m/s at the most ({furthest * 1000f:F0} mm in one frame: as the hold's own spring brings it, not pulled in at once); then two fingers are {tips.Depth * 100f:F1} cm in ({same})",
                held && same && Vector3.Distance(from, end) > 0.12f && fastest < 1f && tips.Depth > 0.02f && shot.Vagina.Enter.Fingers);
        }
    }

    private static void OnOneself(T t)
    {
        var body = StrokeTests.Actor(Vector3.Zero, 0f);
        var world = new World { HandsEnabled = true, Reactions = true };
        world.Engine.AllowActs = true;
        world.Engine.AllowSelfActs = true;
        world.Engine.AllowAdult = true;
        var me = world.Add(body, "One");
        me.IsLocal = true;
        foreach (var template in PartTemplates.Spots)
            PartTemplates.Set(me.Setup, template.Id, true);
        me.Surface = new BodySurface { ShaftHidden = true };
        world.Run(2);

        using var keep = body;
        var shot = new Shot(world, me, me, body, body);
        var hand = StrokeTests.HandOf(me, true);
        var ask = Hold(shot, true, 0.07f);
        Run(shot, 150, 1f / 60f, ask);
        var (near, felt) = (0f, float.MaxValue);
        for (var frame = 0; frame < 30; frame++)
        {
            Run(shot, 1, 1f / 60f, ask);
            near = MathF.Max(near, hand.Act?.FingerMiss ?? 1f);
            felt = MathF.Min(felt, me.Sensitive);
        }

        var steep = hand.Act?.FingerSteep ?? -1f;
        ask.On = new Vector2(0f, Low);
        Run(shot, 150, 1f / 60f, ask);
        var (shallowest, widest, others, bent) = (float.MaxValue, 0f, float.MinValue, 0f);
        for (var frame = 0; frame < 45; frame++)
        {
            Run(shot, 1, 1f / 60f, ask);
            var tips = Fingertips(shot, true);
            (shallowest, widest, others) = (MathF.Min(shallowest, tips.Depth), MathF.Max(widest, tips.Beside), MathF.Max(others, tips.OthersIn));
            bent = MathF.Max(bent, WristBent(shot, true));
        }

        var said = $"{(hand.Act == null ? "no act" : hand.Act.FingerSaid ? "plays" : "plain")}, {(hand.Act?.FingerMiss ?? 0f) * 1000f:F0} mm off, arm {hand.Shortfall * 1000f:F0} mm short";
        t.Check($"own: on a body without a bone for the clitoris, its own hand (the arm comes {steep:F0} degrees steep) rubs where that is taken to be ({near * 1000f:F0} mm off at the most, felt {felt:F2}) and two fingers go in ({shallowest * 100f:F1} cm at the least, {widest * 1000f:F0} mm beside; the others {others * 1000f:F0} mm); the wrist bends {bent:F0} degrees [{said}]",
            near < 0.02f && felt > 0.3f && shallowest > 0.02f && widest < 0.012f && others < 0.01f && shot.Vagina.Enter.Fingers && bent < 75f);
    }

    /// <summary> How far the hand is bent against its forearm, in degrees. </summary>
    private static float WristBent(Shot shot, bool right)
    {
        var hand = new HandBody(shot.ActorBody, right ? "r" : "l");
        var middle = shot.ActorBody.WorldNow($"j_naka_a_{(right ? "r" : "l")}");
        var cos = Vector3.Dot(Vector3.Normalize(hand.Wrist - hand.Elbow), Vector3.Normalize(middle - hand.Wrist));
        return MathF.Acos(Math.Clamp(cos, -1f, 1f)) / DeformMath.RadiansPerDegree;
    }

    private static void AnyFrameRate(T t)
    {
        var depths = new float[3];
        var rates = new[] { 30f, 60f, 144f };
        for (var i = 0; i < rates.Length; i++)
        {
            using var shot = Scene();
            var ask = Hold(shot, true, Low);
            var (sum, count) = (0f, 0);
            Run(shot, (int)(2f * rates[i]), 1f / rates[i], ask);
            for (var frame = 0; frame < (int)(2f * rates[i]); frame++)
            {
                Run(shot, 1, 1f / rates[i], ask);
                sum += Fingertips(shot, true).Depth;
                count++;
            }

            depths[i] = sum / count;
        }

        t.Check($"rates: the fingers are as far in at 30, 60 and 144 frames a second ({depths[0] * 100f:F1}, {depths[1] * 100f:F1}, {depths[2] * 100f:F1} cm)",
            depths.Min() > 0.02f && depths.Max() - depths.Min() < 0.006f);
    }

    private static void OnlyWhereItFits(T t)
    {
        foreach (var (why, shown, set) in new (string, bool, Action<World, Member, Member>?)[]
                 {
                     ("a body that shows a penis", true, null),
                     ("the vagina part off", false, (_, _, b) => b.Setup.Sockets!.First(s => s.Template == PartTemplates.Vagina).Enabled = false),
                 })
        {
            using var shot = Scene(shown, set);
            using var plain = Scene(true);
            var (ask, same) = (Hold(shot, true, Low), Hold(plain, true, Low));
            Run(shot, 90, 1f / 60f, ask);
            Run(plain, 90, 1f / 60f, same);
            var hand = StrokeTests.HandOf(shot.Actor, true);
            var apart = Vector3.Distance(Fingertips(shot, true).Two, Fingertips(plain, true).Two);
            t.Check($"fits: on {why} the hand holds as it always did ({apart * 1000f:F1} mm from a plain hold), no fingers play",
                hand.Act is { Phase: ActPhase.Held, FingerSaid: false } && hand.TwoIn == 0f && apart < 0.0005f && !shot.World.Notes.Any(n => n.Contains("two fingers")));
        }

        foreach (var (why, set) in new (string, Action<World, Member, Member>)[]
                 {
                     ("adult content off here", (w, _, _) => w.Engine.AllowAdult = false),
                     ("adult content off for the one who does it", (_, a, _) => a.Setup.Adult = false),
                     ("the one who does it a body without adult content", (_, a, _) => a.NoAdult = true),
                     ("the one it is done to a body without adult content", (_, _, b) => b.NoAdult = true),
                 })
        {
            using var shot = Scene(false, set);
            var ask = Hold(shot, true, Low);
            Run(shot, 60, 1f / 60f, ask);
            var hand = StrokeTests.HandOf(shot.Actor, true);
            t.Check($"fits: with {why}, no hand goes there at all", hand.Act == null && shot.ActorBody.PoseIsUntouched(out _) && shot.TheirBody.PoseIsUntouched(out _));
        }
    }

    private static void WithAPlugIn(T t)
    {
        var body = EnteringTests.RueBody(EnteringTests.At(0.06f), 180f);
        var actor = EnteringTests.PlugBodyWithFace(Vector3.Zero, 0f, arms: true);
        var world = new World { HandsEnabled = true, Reactions = true };
        world.Engine.AllowActs = true;
        var a = world.Add(actor, "Actor");
        var b = world.Add(body, "Body");
        a.IsLocal = true;
        b.Kin = Kin.Pair;
        foreach (var theirs in b.Setup.Hands!)
            theirs.Enabled = false;
        PartTemplates.SetAllow(b.Setup, PartTemplates.Crotch, Allow.Grab, true);
        b.Surface = new BodySurface { ShaftHidden = true };
        world.Run(150);

        using var shot = new Shot(world, a, b, actor, body);
        var socket = shot.Vagina;
        var deep = socket.Enter.Plug != null ? socket.Enter.Depth : 0f;
        var ask = Hold(shot, true, Low);
        Run(shot, 120, 1f / 60f, ask);
        var hand = StrokeTests.HandOf(a, true);
        t.Check($"plug: with a penis in it ({deep * 100f:F1} cm), a hand held there holds as it always did ({(hand.Act == null ? "no hold" : hand.Act.Phase.ToString())}): no fingers play",
            deep > 0.02f && hand.Act is { Phase: ActPhase.Held, FingerSaid: false } && hand.TwoIn == 0f && !socket.Enter.Fingers && socket.Enter.Plug != null);
    }

    private static void OneHandAtATime(T t)
    {
        using var shot = Scene();
        var (right, left) = (Hold(shot, true, Low), Hold(shot, false, Low));
        Run(shot, 120, 1f / 60f, right, left);
        var (one, other) = (StrokeTests.HandOf(shot.Actor, true), StrokeTests.HandOf(shot.Actor, false));
        var playing = (one.Act?.FingerSaid == true ? 1 : 0) + (other.Act?.FingerSaid == true ? 1 : 0);
        var free = one.Act?.FingerSaid == true ? other : one;
        t.Check($"one hand: with both hands held there, the fingers of one play ({playing}), the other holds as it always did (two fingers {free.TwoIn:F2})",
            one.Act != null && other.Act != null && playing == 1 && free.TwoIn == 0f);
    }

}
