using System;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> A hand held between the legs of a body that shows no penis: its fingertips rub in front, and two fingers go in as it is held lower down. </summary>
internal static class FingeringTests
{
    private const float High = 0.03f, Low = -0.06f;

    public static void Run(T t)
    {
        RubsAndGoesIn(t);
        FromAnywhere(t);
        NotFromBelow(t);
        OnOneself(t);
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
