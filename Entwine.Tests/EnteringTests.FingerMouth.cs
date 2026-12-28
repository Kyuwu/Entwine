using System;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> A hand held on the lips of a mouth that takes things in: two fingertips rest on the lower lip, go in as it is held up at the mouth, and the mouth answers them. </summary>
internal static partial class EnteringTests
{
    /// <summary> Where the hold is asked for on the lips place: at the mouth itself, and down on the chin. </summary>
    private const float AtMouth = 0f, OnChin = -0.035f;

    public static void RunFingerMouth(T t)
    {
        LipThenIn(t);
        MouthCalm(t);
        MouthGoesWithThem(t);
        OnlyWhoMay(t);
        NotFromBehind(t);
        FingersAtAnyFrameRate(t);
        LetsGoAgain(t);
        StaysStill(t);
        BetweenTheLips(t);
        OutWithTheHeadBowed(t);
    }

    /// <summary> Dragged down to the chin the fingers come out onto the lower lip, on the game's own face, also with the head bowed or held up as in most poses; and back up they go in again. </summary>
    private static void OutWithTheHeadBowed(T t)
    {
        foreach (var bow in new[] { 0f, 10f, 20f, 28f, 40f, 55f, -15f, -40f })
        {
            using var shot = LipScene(face: GameFaceBody(new Vector3(0f, 0f, 0.42f), 180f));
            var editor = shot.Body.Editor!;
            shot.World.BeforeStep = () =>
            {
                if (editor.Find("j_kubi") is { Valid: true } neck && editor.TryGet(neck, out var at))
                    editor.MoveSubtree(neck, at.Pos, at.Pos, Quaternion.CreateFromAxisAngle(Vector3.UnitX, bow * MathF.PI / 180f), includeSelf: true, exclude: BoneRef.None);
            };
            shot.World.Run(2);
            var e = shot.Mouth.Enter;
            var ask = HoldLips(shot, 0f);
            Run(shot, 180, 1f / 60f, ask);
            var went = e.Fingers;
            ask.On = new Vector2(0f, -0.035f);
            Run(shot, 120, 1f / 60f, ask);
            var (came, held) = (!e.Fingers, StrokeTests.HandOf(shot.Actor, true).Act?.FingerHeld ?? 0f);
            ask.On = Vector2.Zero;
            Run(shot, 120, 1f / 60f, ask);
            t.Check($"finger mouth, the head bowed {bow:F0} degrees: held at the mouth they go in ({went}), dragged to the chin they come out onto the lip ({came}, held {Mm(-held)} mm below the mouth), and back up they go in again ({e.Fingers})", went && came && e.Fingers);
        }
    }

    /// <summary> Where the fingers go through the face is between the lips, not only where their tips end up: from any side a hand comes, whichever hand it is. </summary>
    private static void BetweenTheLips(T t)
    {
        foreach (var (up, aside, right) in new[] { (0f, 0f, true), (0.15f, 0f, true), (0.15f, 0f, false), (-0.15f, 0f, true), (0f, 0.12f, false), (0f, -0.12f, true) })
        {
            using var shot = LipScene();
            var e = shot.Mouth.Enter;
            shot.Face.Place(new Vector3(aside, up, 0.42f), 180f, 1f);
            shot.World.Run(2);
            var ask = StrokeTests.Ask(shot.Body, "Lips", ActKind.Hold, new Vector2(0f, AtMouth));
            StrokeTests.HandOf(shot.Actor, right).Asked = ask;
            Run(shot, 240, 1f / 60f, ask);
            var (under, over) = (shot.Face.Now(UpperMiddle, 1).Pos.Y - e.MouthCrossAt.Y, e.MouthCrossAt.Y - shot.Face.Now(LowerMiddle, 1).Pos.Y);
            t.Check($"finger mouth, between the lips: the face {up * 100f:F0} cm up and {aside * 100f:F0} aside, the {(right ? "right" : "left")} hand: the fingers pass {Mm(under)} mm under the upper lip and {Mm(over)} mm over the lower, {Mm(e.FingerThick)} mm thick to either side",
                e.Fingers && e.MouthCrossed && under > e.FingerThick && over > e.FingerThick);
        }
    }

    /// <summary> Fingers that are in stay in, and neither they nor the mouth move: wherever near the mouth they are held, and on a body that sways. </summary>
    private static void StaysStill(T t)
    {
        foreach (var (height, sway) in new[] { (0f, 0f), (-0.008f, 0f), (-0.012f, 0f), (-0.008f, 0.012f), (0.009f, 0.012f) })
        {
            using var shot = LipScene();
            var e = shot.Mouth.Enter;
            var upper = shot.Face.Now(UpperMiddle, 1).Pos.Y;
            var ask = HoldLips(shot, height);
            Run(shot, 150, 1f / 60f, ask);
            var (jawLow, jawHigh, inLow, inHigh, lipMost, hollow) = (float.MaxValue, 0f, float.MaxValue, 0f, 0f, 0f);
            var (turns, was, clock) = (0, e.Fingers, 0f);
            for (var frame = 0; frame < 360; frame++)
            {
                clock += 1f / 60f;
                if (sway > 0f)
                    shot.Face.Place(new Vector3(sway * MathF.Sin(clock * 2.1f), 0f, 0.42f + sway * MathF.Sin(clock * 3.3f)), 180f, 1f);
                Run(shot, 1, 1f / 60f, ask);
                var jaw = Jaw(shot.Face);
                (jawLow, jawHigh) = (MathF.Min(jawLow, jaw), MathF.Max(jawHigh, jaw));
                (inLow, inHigh) = (MathF.Min(inLow, e.FingerDepth), MathF.Max(inHigh, e.FingerDepth));
                lipMost = MathF.Max(lipMost, MathF.Abs(shot.Face.Now(UpperMiddle, 1).Pos.Y - upper));
                hollow = MathF.Max(hollow, e.Hollow);
                if (e.Fingers != was)
                    (turns, was) = (turns + 1, e.Fingers);
            }

            t.Check($"finger mouth, still: held {Mm(height)} mm up from the mouth, the body swaying {Mm(sway)} mm: in all the while ({turns} times in or out), {Mm(inLow)} to {Mm(inHigh)} mm deep, the jaw at {jawLow:F1} to {jawHigh:F1} degrees, the upper lip {Mm(lipMost)} mm from where it was, the cheeks drawn in {hollow:F2}",
                e.Fingers && turns == 0 && inLow > 0.01f && inHigh - inLow < (sway > 0f ? 0.012f : 0.002f) && jawHigh - jawLow < 0.5f && jawLow > 3f && jawHigh < 13f && lipMost < 0.0035f && hollow < 0.01f);
        }
    }

    private sealed record LipShot(World World, Member Actor, Member Body, FakeCharacter ActorBody, FakeCharacter Face) : IDisposable
    {
        public SocketState Mouth => Body.Sockets.First(s => s.Setup.Template == PartTemplates.Mouth);

        public void Dispose()
        {
            ActorBody.Dispose();
            Face.Dispose();
        }
    }

    /// <summary> An actor and a face before it, 42 cm off and looking at it (or away, <paramref name="yaw"/> 0); the face's mouth takes things in unless <paramref name="mouth"/> is off. </summary>
    private static LipShot LipScene(bool mouth = true, float yaw = 180f, Action<World, Member, Member>? set = null, FakeCharacter? face = null)
    {
        face ??= FaceBody(new Vector3(0f, 0f, 0.42f), yaw);
        var actor = StrokeTests.Actor(default, 0f);
        var world = new World { HandsEnabled = true, Reactions = true };
        world.Engine.AllowActs = true;
        var a = world.Add(actor, "Actor");
        var b = world.Add(face, "Body");
        a.IsLocal = true;
        b.Kin = Kin.Pair;
        a.Setup.Sockets = [];
        a.Setup.Plugs = [];
        foreach (var hand in b.Setup.Hands!)
            hand.Enabled = false;
        if (mouth)
            PartTemplates.Set(b.Setup, PartTemplates.Mouth, true);
        PartTemplates.SetAllow(b.Setup, PartTemplates.Lips, Allow.Grab, true);
        set?.Invoke(world, a, b);
        world.Run(2);
        return new LipShot(world, a, b, actor, face);
    }

    private static ActAsk HoldLips(LipShot shot, float height, float aside = 0f)
    {
        var ask = StrokeTests.Ask(shot.Body, "Lips", ActKind.Hold, new Vector2(aside, height));
        StrokeTests.HandOf(shot.Actor, true).Asked = ask;
        return ask;
    }

    private static void Run(LipShot shot, int frames, float dt, ActAsk ask)
    {
        for (var frame = 0; frame < frames; frame++)
        {
            ask.Quiet = 0f;
            shot.World.Frame(dt);
        }
    }

    private static Vector3 TipOf(HandBody hand, string stem) => hand.Fingers.Last(p => p.Name.StartsWith(stem, StringComparison.Ordinal)).To;

    private static Vector3 RootOf(HandBody hand, string stem) => hand.Fingers.First(p => p.Name.StartsWith(stem, StringComparison.Ordinal)).From;

    /// <summary> The middle of the mouth at the front of the lips as the face has it at rest, and which way is in, in the world: neither moves with the jaw. </summary>
    private static (Vector3 Lips, Vector3 Into) MouthAtRest(LipShot shot)
        => (shot.Face.World(new Vector3(0f, MouthLine, 0.100f)), Vector3.Normalize(shot.Face.World(Vector3.Zero) - shot.Face.World(Vector3.UnitZ)));

    /// <summary> How far past the front of the lips a point is, straight in, in metres. </summary>
    private static float PastLips(LipShot shot, Vector3 at)
    {
        var (lips, into) = MouthAtRest(shot);
        return Vector3.Dot(at - lips, into);
    }

    /// <summary> Where the hand's fingertips are against the mouth: the index and middle finger's together, how far in, how far from the mouth's middle the two pass
    /// between the lips, and the furthest in of the ring and little finger. </summary>
    private static (Vector3 Two, float In, float Beside, float OthersIn) AtMouthNow(LipShot shot)
    {
        var hand = new HandBody(shot.ActorBody, "r");
        var two = 0.5f * (TipOf(hand, "hito") + TipOf(hand, "naka"));
        var root = 0.5f * (RootOf(hand, "hito") + RootOf(hand, "naka"));
        var (lips, _) = MouthAtRest(shot);
        var (depth, before) = (PastLips(shot, two), PastLips(shot, root));
        var beside = depth > 0f && before < 0f ? Vector3.Distance(root + (two - root) * (before / (before - depth)), lips) : Vector3.Distance(two, lips);
        return (two, depth, beside, MathF.Max(PastLips(shot, TipOf(hand, "kusu")), PastLips(shot, TipOf(hand, "ko"))));
    }

    /// <summary> How far apart the middles of the upper and the lower lip are, up the face, in metres. </summary>
    private static float LipsApart(FakeCharacter face) => face.Now(UpperMiddle, 1).Pos.Y - face.Now(LowerMiddle, 1).Pos.Y;


    private static void LipThenIn(T t)
    {
        using var shot = LipScene();
        var hand = StrokeTests.HandOf(shot.Actor, true);
        var e = shot.Mouth.Enter;
        var shut = LipsApart(shot.Face);
        var ask = HoldLips(shot, OnChin);
        Run(shot, 120, 1f / 60f, ask);

        var lower = 0.5f * (shot.Face.WorldNow("j_f_dlip_01_l") + shot.Face.WorldNow("j_f_dlip_01_r"));
        var (two, depth, _, _) = AtMouthNow(shot);
        t.Check($"finger mouth, lip: held on the chin, the index and middle fingertip rest at the lower lip ({Mm(Vector3.Distance(two, lower))} mm from its bones, {Mm(depth)} mm past the lips), not in",
            hand.Act is { Phase: ActPhase.Held, FingerSaid: true, FingerMouth: true } && Vector3.Distance(two, lower) < 0.02f && depth < 0.004f && !e.Fingers);
        t.Check($"finger mouth, lip: the mouth parts a little under them ({e.Mouth:F2} of the mouth face, lips {Mm(LipsApart(shot.Face) - shut)} mm further apart), and the body feels them ({shot.Body.Sensitive:F2})",
            e.Mouth > 0.1f && e.Mouth < 0.6f && LipsApart(shot.Face) - shut > 0.0005f && shot.Body.Sensitive > 0.1f);

        ask.On = new Vector2(0f, AtMouth);
        Run(shot, 120, 1f / 60f, ask);
        var (deepest, shallowest, widest, others) = (0f, float.MaxValue, 0f, float.MinValue);
        var (apart, jaw) = (float.MaxValue, 0f);
        for (var frame = 0; frame < 90; frame++)
        {
            Run(shot, 1, 1f / 60f, ask);
            var now = AtMouthNow(shot);
            (deepest, shallowest) = (MathF.Max(deepest, now.In), MathF.Min(shallowest, now.In));
            (widest, others) = (MathF.Max(widest, now.Beside), MathF.Max(others, now.OthersIn));
            (apart, jaw) = (MathF.Min(apart, LipsApart(shot.Face)), MathF.Max(jaw, Jaw(shot.Face)));
        }

        t.Check($"finger mouth, in: held at the mouth, the two are in ({shallowest * 100f:F1} to {deepest * 100f:F1} cm past the lips, {Mm(widest)} mm beside the way in at the most); the ring and little finger are folded away and stay out ({Mm(others)} mm)",
            shallowest > 0.012f && deepest < 0.06f && widest < 0.015f && others < 0.002f && e.Fingers && hand.TwoFront && hand.Tucked > 0.9f);
        t.Check($"finger mouth, in: they lie still there ({Mm(deepest - shallowest)} mm)", deepest - shallowest < 0.001f);
        t.Check($"finger mouth, in: the mouth goes round them: {e.Mouth:F2} of the mouth face, {Mm(2f * e.MouthAcross)} mm across and {e.MouthOval * 100f:F0} % as tall, the lips at the least {Mm(apart)} mm apart for fingers {Mm(2f * e.FingerThick)} mm thick, the jaw {jaw:F1} degrees",
            e.Mouth > 0.8f && e.MouthFingers && e.MouthOval < 0.8f && apart > 1.2f * e.FingerThick && apart < 0.04f && jaw > 0.5f && jaw < 20f);
        t.Check($"finger mouth, in: the log says so ({shot.World.Notes.Count(n => n.Contains("two fingers"))} lines)",
            shot.World.Notes.Any(n => n.Contains("puts two fingers to")) && shot.World.Notes.Any(n => n.Contains("two fingers go into")) && shot.World.Notes.Any(n => n.Contains("held open for two fingers")));
        var last = AtMouthNow(shot).Two;
        t.Check("finger mouth, in: every number stays a number", float.IsFinite(last.X + last.Y + last.Z + e.Mouth + e.MouthWide + e.Hollow + LipsApart(shot.Face) + Jaw(shot.Face)));
    }

    private static void MouthCalm(T t)
    {
        using var shot = LipScene();
        var e = shot.Mouth.Enter;
        var ask = HoldLips(shot, AtMouth);
        Run(shot, 150, 1f / 60f, ask);
        var cheek = shot.Face.Now("j_f_dhoho_l", 1).Pos.X;
        var still = e.Hollow;

        // Drawn out by the mouse, quickly: from the mouth down to the chin in a fifth of a second.
        var (most, inward) = (0f, 0f);
        for (var frame = 0; frame < 30; frame++)
        {
            ask.On = new Vector2(0f, AtMouth + (OnChin - AtMouth) * Math.Clamp(frame / 12f, 0f, 1f));
            Run(shot, 1, 1f / 60f, ask);
            most = MathF.Max(most, e.Hollow);
            inward = MathF.Max(inward, cheek - shot.Face.Now("j_f_dhoho_l", 1).Pos.X);
        }

        t.Check($"finger mouth, calm: with the fingers in the cheeks stay as they are ({still:F2}), and as they are drawn out as well ({most:F2}, the cheek {Mm(inward)} mm in)",
            still < 0.01f && most < 0.01f && inward < 0.0003f);
        Run(shot, 90, 1f / 60f, ask);
        t.Check($"finger mouth, calm: once they are out on the lip they no longer count as in", e.Hollow < 0.05f && !e.Fingers);
    }

    private static void MouthGoesWithThem(T t)
    {
        using var shot = LipScene();
        var e = shot.Mouth.Enter;
        var ask = HoldLips(shot, AtMouth);
        Run(shot, 150, 1f / 60f, ask);
        var (middle, cross) = (AtMouthNow(shot).Two, e.MouthCrossAt);

        ask.On = new Vector2(0.02f, AtMouth);
        Run(shot, 120, 1f / 60f, ask);
        var moved = AtMouthNow(shot).Two - middle;
        var side = Vector3.Cross(Vector3.UnitY, MouthAtRest(shot).Into);
        var follows = Vector3.Dot(e.MouthCrossAt - cross, e.MouthFrame.Side);
        t.Check($"finger mouth, aside: held to one side the fingers go there, a little ({Mm(MathF.Abs(Vector3.Dot(moved, side)))} mm), still in ({AtMouthNow(shot).In * 100f:F1} cm), and the mouth goes with them ({Mm(MathF.Abs(follows))} mm)",
            MathF.Abs(Vector3.Dot(moved, side)) > 0.003f && MathF.Abs(Vector3.Dot(moved, side)) < 0.012f && e.Fingers && MathF.Abs(follows) > 0.002f && e.MouthCrossed);
    }

    private static void OnlyWhoMay(T t)
    {
        using (var off = LipScene(mouth: false))
        {
            var ask = HoldLips(off, AtMouth);
            Run(off, 120, 1f / 60f, ask);
            var hand = StrokeTests.HandOf(off.Actor, true);
            t.Check("finger mouth, who may: a mouth that takes nothing in gets a hand on the lips and no more",
                hand.Act is { Phase: ActPhase.Held, Fingering: false } && !hand.TwoFront && off.World.Notes.All(n => !n.Contains("two fingers")));
        }

        using (var child = LipScene(set: (_, _, b) => b.NoAdult = true))
        {
            var ask = HoldLips(child, AtMouth);
            Run(child, 120, 1f / 60f, ask);
            var hand = StrokeTests.HandOf(child.Actor, true);
            t.Check($"finger mouth, who may: not on a body that adult content is off for (the mouth face stays at {child.Mouth.Enter.Mouth:F2})",
                hand.Act is not { Fingering: true } && child.Mouth.Enter.Mouth <= 0f && !child.Mouth.Enter.Fingers);
        }

        using (var faces = LipScene(set: (_, _, b) => b.Setup.MouthFace = false))
        {
            var ask = HoldLips(faces, AtMouth);
            Run(faces, 150, 1f / 60f, ask);
            var e = faces.Mouth.Enter;
            t.Check($"finger mouth, who may: with the body's own Mouth face off the fingers still go in and the jaw opens plainly ({Jaw(faces.Face):F1} degrees), with no mouth face ({e.Mouth:F2})",
                e.Fingers && e.Mouth <= 0f && Jaw(faces.Face) > 0.5f);
        }
    }

    private static void NotFromBehind(T t)
    {
        using var shot = LipScene(yaw: 0f);
        var ask = HoldLips(shot, AtMouth);
        Run(shot, 150, 1f / 60f, ask);
        var hand = StrokeTests.HandOf(shot.Actor, true);
        t.Check($"finger mouth, from behind: a hand that comes from behind the head puts no fingers in ({(hand.Act is { } act ? act.Phase.ToString() : "no act")}, the mouth face at {shot.Mouth.Enter.Mouth:F2})",
            hand.Act is not { Fingering: true } && !shot.Mouth.Enter.Fingers && shot.Mouth.Enter.Mouth <= 0f);
    }

    private static void FingersAtAnyFrameRate(T t)
    {
        Span<float> depths = stackalloc float[3];
        Span<float> opens = stackalloc float[3];
        var rates = new[] { 30f, 60f, 144f };
        for (var i = 0; i < rates.Length; i++)
        {
            using var shot = LipScene();
            var ask = HoldLips(shot, AtMouth);
            Run(shot, (int)(3f * rates[i]), 1f / rates[i], ask);
            var (sum, count) = (0f, 0);
            for (var frame = 0; frame < (int)(2f * rates[i]); frame++)
            {
                Run(shot, 1, 1f / rates[i], ask);
                sum += AtMouthNow(shot).In;
                count++;
            }

            (depths[i], opens[i]) = (sum / count, shot.Mouth.Enter.Mouth);
        }

        t.Check($"finger mouth, frame rate: as deep on the whole at 30, 60 and 144 frames a second ({depths[0] * 100f:F1}, {depths[1] * 100f:F1}, {depths[2] * 100f:F1} cm), the mouth as far round them ({opens[0]:F2}, {opens[1]:F2}, {opens[2]:F2})",
            MathF.Abs(depths[0] - depths[1]) < 0.004f && MathF.Abs(depths[2] - depths[1]) < 0.004f && MathF.Abs(opens[0] - opens[1]) < 0.05f && MathF.Abs(opens[2] - opens[1]) < 0.05f);
    }

    private static void LetsGoAgain(T t)
    {
        using var shot = LipScene();
        var hand = StrokeTests.HandOf(shot.Actor, true);
        var e = shot.Mouth.Enter;
        var shut = LipsApart(shot.Face);
        var ask = HoldLips(shot, AtMouth);
        Run(shot, 150, 1f / 60f, ask);
        var open = e.Mouth;

        hand.Asked = null;
        shot.World.Run(150);
        t.Check($"finger mouth, lets go: once the hold ends the mouth closes again (from {open:F2} to {e.Mouth:F2}, the lips {Mm(LipsApart(shot.Face) - shut)} mm from shut), the jaw is back ({Jaw(shot.Face):F1} degrees) and the hand has gone",
            open > 0.8f && e.Mouth <= 0f && MathF.Abs(LipsApart(shot.Face) - shut) < 0.0005f && Jaw(shot.Face) < 0.1f && hand.Act == null && !e.Fingers);
        t.Check("finger mouth, lets go: the log says the fingers came out", shot.World.Notes.Any(n => n.Contains("the fingers are out of")) || shot.World.Notes.Any(n => n.Contains("lets go of")));
    }
}
