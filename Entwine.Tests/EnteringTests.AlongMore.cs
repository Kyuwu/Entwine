using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Deform;
using Entwine.Sound;

namespace Entwine.Tests;

/// <summary> More of the body's answer to strokes: the hips go no further than they are pushed, straight legs with one foot before the other do not send them aside, a knee
/// on the ground stays under a stroke from a side, what comes after never comes before, the stroke heard is the one that lands, all of it at any size, and the bounce
/// off a hit whose skins only come near. </summary>
internal static partial class EnteringTests
{
    private static void RunAlongMore(T t)
    {
        NeverFurtherThanPushed(t);
        StraightLegsNotAside(t);
        KneesStayFromASide(t);
        AfterNeverBefore(t);
        HeardAsItLands(t);
        AlongAtAnySize(t);
        DeepByThePose(t);
        PlugTakenOutWhileKept(t);
        AllOfItTogether(t);
        TwoPlugsOverRedraw(t);
        BouncesOffANearMiss(t);
        NoKickWherePushed(t);
        FastStrokesDoNotStandOff(t);
        AStrokeThatStops(t);
        BounceOverRedraw(t);
        BounceAfterAway(t);
        ShallowEveryStroke(t);
        BounceAtAnyFrameRate(t);
        BounceSwitches(t);
        StrokesAtTheReachsEnd(t);
    }

    /// <summary> The hips go no further than they are pushed. Where the animation has the two skins well into each other they still meet on screen with the hips gone along
    /// and the other's pushed back; the little the hips go by how much of the plug is in is all that can be between two who only just touch. And nothing jumps where the
    /// push takes over from that little. </summary>
    private static void NeverFurtherThanPushed(T t)
    {
        (float Left, float Hips, float Own) Pressed(float into, float strength)
        {
            using var s = Taken(Stance.BentOver, (a, b) => (b.Setup.Jiggles, a.Setup.ReactStrength, b.Setup.ReactStrength) = (false, strength, strength));
            s.Glide(0.10f, s.Skin - into, 60);
            s.Hold(s.Skin - into, 150);
            var (hips, own) = (s.Went("j_kosi"), s.A.Along.Length());
            return (-s.E.SkinsApart - hips - own, hips, own);
        }

        var usual = new[] { 0.015f, 0.02f, 0.04f, 0.06f, 0.08f }.Select(into => (Into: into, Got: Pressed(into, 1f))).ToArray();
        var strong = new[] { 0.02f, 0.04f, 0.08f }.Select(into => (Into: into, Got: Pressed(into, CharacterSetup.MaxReactStrength))).ToArray();
        string Said((float Into, (float Left, float Hips, float Own) Got)[] all)
            => string.Join(", ", all.Select(one => $"{one.Into * 100f:0.#} cm in: {Mm(one.Got.Hips)} and {Mm(one.Got.Own)} mm, {Mm(one.Got.Left)} left"));
        t.Check($"never further than pushed: with the two skins into each other, the hips gone along and the other's pushed back, they still meet on screen: {Said(usual)}; "
                + $"with \"Body reacts\" as strong as it goes: {Said(strong)}",
            usual.All(one => one.Got.Left > 0f && one.Got.Hips > 0.005f && one.Got.Own > 0.0005f) && strong.All(one => one.Got.Left > 0f && one.Got.Hips > 0.005f)
            && usual.Zip(usual.Skip(1), (near, far) => far.Got.Hips > near.Got.Hips).All(more => more));

        var grazing = Pressed(0.005f, 1f);
        t.Check($"never further than pushed: two who only just touch, half a centimetre into each other, have {Mm(-grazing.Left)} mm between them on screen: the little the hips go by how much of the plug is in "
                + $"({Mm(grazing.Hips)} mm, {LinkEngine.AlongByEntry * LinkEngine.AlongMost * 1000f:F1} at the most), and never more than that",
            grazing.Hips > 0.002f && -grazing.Left < LinkEngine.AlongByEntry * LinkEngine.AlongMost && -grazing.Left < grazing.Hips);

        // From apart to well into each other, slowly: the hips only ever go on, and never by a jump where the push takes over.
        using var slow = Taken(Stance.BentOver, (_, b) => b.Setup.Jiggles = false);
        slow.Hold(slow.Skin + 0.03f, 150);
        var (was, back, step, least) = (slow.Went("j_kosi"), 0f, 0f, slow.Went("j_kosi"));
        slow.Glide(slow.Skin + 0.03f, slow.Skin - 0.04f, 720, each: _ =>
        {
            var now = slow.Went("j_kosi");
            (back, step, was) = (MathF.Max(back, was - now), MathF.Max(step, now - was), now);
        });
        t.Check($"never further than pushed: brought from 3 cm apart to 4 cm into each other over twelve seconds the hips go from {Mm(least)} to {Mm(was)} mm and only ever on "
                + $"({back * 1e6f:F0} thousandths of a mm back at the most), {step * 1000f:F3} mm a frame at the most: no jump where the push takes over from the little by entry",
            was > least + 0.012f && back < 2e-5f && step < 0.00015f);
    }

    /// <summary> Straight legs with one foot before the other. Two legs that cannot give in the knee would each hold their hip fast, and between them send the hips to a
    /// side. A leg that stands gives a hair at its ankle and the hips answer in the upright plane of the stroke: so they go along, straight on, and no knee snaps for it. </summary>
    private static void StraightLegsNotAside(T t)
    {
        foreach (var (apart, called) in new[] { (1.5f, "2 cm"), (3f, "8 cm") })
        {
            foreach (var knee in new[] { 1.5f, 3.5f, 5f })
            {
                using var s = Taken(Stance.Standing, (_, b) => b.Setup.Jiggles = false, pose: body =>
                {
                    // One foot before the hips, and with the wider stand the other as far behind; the knees as straight as said.
                    foreach (var (side, swung) in new[] { ("l", -apart), ("r", apart > 2f ? apart : 0f) })
                    {
                        bool Leg(string bone) => OfLeg(bone) && bone.EndsWith($"_{side}", StringComparison.Ordinal);
                        Pitch(body, body.Rest($"j_asi_a_{side}").Pos, swung, Leg);
                        var (hip, bend, ankle) = (body.Rest($"j_asi_a_{side}").Pos, body.Rest($"j_asi_b_{side}").Pos, body.Rest($"j_asi_d_{side}").Pos);
                        var bent = DeformMath.AngleDegrees(bend - hip, ankle - body.Rest($"j_asi_c_{side}").Pos);
                        Pitch(body, bend, knee - bent, bone => Leg(bone) && BelowKnee(bone));
                    }
                });
                var taker = s.Taker;
                var (front, behind) = (KneeBend(taker, "l", animated: true), KneeBend(taker, "r", animated: true));
                var stagger = MathF.Abs(SceneKit.Animated(taker, "j_asi_d_l").Z - SceneKit.Animated(taker, "j_asi_d_r").Z);
                var (hips, aside, low, high, ankles, bends) = (0f, 0f, 0f, 0f, 0f, 0f);
                var watch = new Steps(taker, ("j_kosi", 0), ("j_asi_b_l", 0), ("j_asi_b_r", 0));
                s.Stroke(s.Skin - In, s.Skin + 0.04f, 0.8f, 4, each: _ =>
                {
                    var off = SceneKit.Off(taker, "j_kosi");
                    hips = MathF.Max(hips, Vector3.Dot(off, s.Way));
                    aside = MathF.Max(aside, MathF.Abs(Vector3.Dot(off, Vector3.UnitX)));
                    (low, high) = (MathF.Min(low, off.Y), MathF.Max(high, off.Y));
                    foreach (var side in new[] { "l", "r" })
                    {
                        ankles = MathF.Max(ankles, LegOff(taker, "j_asi_d", side));
                        bends = MathF.Max(bends, MathF.Abs(KneeBend(taker, side) - KneeBend(taker, side, animated: true)));
                    }

                    watch.Sample();
                });

                // With the feet 8 cm apart two legs that cannot give leave the hips little room, as in a stride; with 2 cm they sway as one who stands does.
                t.Check($"straight legs, the feet {called} apart along the stroke ({stagger * 100f:F1} cm) and the knees at {front:F1} and {behind:F1} degrees: the hips go {Mm(hips)} mm along and {Mm(aside)} mm to a side, "
                        + $"{Mm(-low)} mm down and {Mm(high)} up; the ankles stay within {Mm(ankles)} mm and no knee snaps for it ({bends:F2} degrees at the most); "
                        + $"the hips and the knees change their pace by {watch.MostKick * 1000f:F2} mm a frame at the most ({watch.KickWhere})",
                    hips > (apart > 2f ? 0.004f : 0.012f) && aside < 0.002f && -low < 0.004f && high < 0.004f && ankles < 0.0015f && bends < (knee < 4f ? 2f : 6f) && watch.MostKick < 0.0015f);
            }
        }
    }

    /// <summary> A knee on the ground stays there under a stroke that comes from a side: the hips go aside with it, and the leg is turned so the knee is where it kneels. </summary>
    private static void KneesStayFromASide(T t)
    {
        using var s = Taken(Stance.AllFours, (_, b) => b.Setup.Jiggles = false);
        var taker = s.Taker;
        var deep = s.Skin - In;
        const int frames = 48;
        const float slant = 0.47f;
        void Strokes(int count, Action? each = null)
        {
            for (var k = 0; k < count * frames; k++)
            {
                var gap = deep + (In + 0.04f) * 0.5f * (1f + MathF.Cos(2f * MathF.PI * (k + 1) / frames));
                s.Put(gap, Vector3.UnitX * ((gap - deep) * slant));
                s.World.Frame();
                each?.Invoke();
            }
        }

        s.Ease(deep + In + 0.04f);
        Strokes(8);
        var told = DeformMath.AngleDegrees(s.E.PoseWay, s.Way);
        var (hips, aside, knees, ankles, hands) = (0f, 0f, 0f, 0f, 0f);
        var watch = new Steps(taker, ("j_kosi", 0), ("j_asi_b_l", 0), ("j_asi_b_r", 0));
        Strokes(3, () =>
        {
            var off = SceneKit.Off(taker, "j_kosi");
            hips = MathF.Max(hips, Vector3.Dot(off, s.Way));
            aside = MathF.Max(aside, MathF.Abs(Vector3.Dot(off, Vector3.UnitX)));
            foreach (var side in new[] { "l", "r" })
            {
                knees = MathF.Max(knees, LegOff(taker, "j_asi_b", side));
                ankles = MathF.Max(ankles, LegOff(taker, "j_asi_d", side));
                hands = MathF.Max(hands, SceneKit.Off(taker, $"j_te_{side}").Length());
            }

            watch.Sample();
        });
        t.Check($"knees stay, on all fours with the strokes coming {told:F1} degrees from a side: the hips go {Mm(hips)} mm along and {Mm(aside)} mm aside with them; the knees stay within {Mm(knees)} mm "
                + $"of where they kneel, the ankles within {Mm(ankles)} and the hands within {Mm(hands)}; the hips and the knees change their pace by {watch.MostKick * 1000f:F2} mm a frame at the most ({watch.KickWhere})",
            told > 15f && hips > 0.01f && aside > 0.004f && knees < 0.0025f && ankles < 0.0015f && hands < 0.004f && watch.MostKick < 0.0015f);
    }

    /// <summary> What comes after never comes before: while the hips go in fastest the shoulders are behind them and the head behind the shoulders, and the other way
    /// about as they come out; each is furthest in a moment after the one below it. </summary>
    private static void AfterNeverBefore(T t)
    {
        foreach (var stance in new[] { Stance.BentOver, Stance.AllFours, Stance.Standing })
        {
            using var s = Taken(stance, (_, b) => b.Setup.Jiggles = false);
            const int frames = 48;
            var (hips, shoulders, head) = (new float[frames], new float[frames], new float[frames]);
            s.Stroke(s.Skin - In, s.Skin + 0.04f, 0.8f, 5, each: k =>
            {
                if (k >= 4 * frames)
                    (hips[k - 4 * frames], shoulders[k - 4 * frames], head[k - 4 * frames]) = (s.Went("j_kosi"), s.Went("j_sebo_c"), s.Went("j_kao"));
            });

            // Where the hips go in fastest and where they come out fastest, in the one stroke that is watched.
            float Pace(int k) => hips[k] - hips[(k + frames - 1) % frames];
            var (goesIn, comesOut) = (0, 0);
            for (var k = 1; k < frames; k++)
                (goesIn, comesOut) = (Pace(k) > Pace(goesIn) ? k : goesIn, Pace(k) < Pace(comesOut) ? k : comesOut);

            // Where each is furthest in, to less than a frame: the top of the bow through its highest frame and the two beside it.
            float Top(float[] of)
            {
                var at = Array.IndexOf(of, of.Max());
                var (before, here, after) = (of[(at + frames - 1) % frames], of[at], of[(at + 1) % frames]);
                var bow = before - 2f * here + after;
                return at + (bow < -1e-9f ? Math.Clamp(0.5f * (before - after) / bow, -0.5f, 0.5f) : 0f);
            }

            float After(float[] later, float[] sooner)
            {
                var by = ((Top(later) - Top(sooner)) % frames + frames) % frames;
                return by > frames * 0.5f ? by - frames : by;
            }

            var (backIn, headIn) = (shoulders[goesIn] - hips[goesIn], head[goesIn] - shoulders[goesIn]);
            var (backOut, headOut) = (shoulders[comesOut] - hips[comesOut], head[comesOut] - shoulders[comesOut]);
            var (backLate, headLate) = (After(shoulders, hips), After(head, shoulders));
            // Pushed along its spine a head has no way to be behind along the stroke: its neck nods for it. There it is only never before the shoulders.
            var how = stance switch { Stance.BentOver => "bent over", Stance.AllFours => "on all fours, pushed along its spine", _ => "standing" };
            var headToo = stance == Stance.AllFours
                ? headIn < 0.00005f && headOut > -0.00005f && headLate is >= -0.1f and <= 10f
                : headIn < -0.0001f && headOut > 0.0001f && headLate is >= 0.5f and <= 10f;
            t.Check($"after, never before, {how}: while the hips go in fastest the shoulders are {Mm(-backIn)} mm behind them and the head {Mm(-headIn)} mm behind the shoulders; as they come out fastest, "
                    + $"{Mm(backOut)} and {Mm(headOut)} mm the other way; the shoulders are furthest in {backLate:F1} frames after the hips and the head {headLate:F1} after the shoulders",
                backIn < -0.0002f && backOut > 0.0002f && backLate is >= 1f and <= 10f && headToo);
        }
    }

    /// <summary> The stroke one hears is the one that lands: the sounds ask the engine which stroke to tell, and where the body is told of its strokes that is the same one,
    /// as hard, in the same frame. Where it is not, the strokes are told from the plug's depth as ever. Asked as the plugin asks: intimate mode's own link for the body, once
    /// a frame after the engine's step, with the sounds' own director playing from its pack. </summary>
    private static void HeardAsItLands(T t)
    {
        (int Landed, int Heard, int Apart, float Differs, int Told, int Hits, float Hardest, int Plaps, int Doors, int Lost) Listen(bool thrusts, bool wavers = false)
        {
            using var s = Taken(Stance.BentOver);
            if (!thrusts)
                s.World.SwitchOff(EnginePart.Thrusts);

            var director = new SoundDirector { PlapPack = true };
            var layers = new List<SoundLayer>();
            SocketState? wasIn = null;
            var (landed, heard, apart, differs, told, hits, hardest, plaps, doors, lost) = (0, 0, 0, 0f, 0, 0, 0f, 0, 0, 0);
            s.Stroke(s.Skin - In, s.Skin + 0.04f, 0.8f, 5, each: _ =>
            {
                // A plug whose hold wavers lets go in the very step its stroke lands: the hit lands by how the plug was held a step ago, and the hold is worked out later
                // in the step. Intimate mode has no plug that is in then, and no socket.
                var hit = thrusts ? s.E.Hit : 0f;
                if (wavers && hit > 0f)
                    s.E.Strength = 0.4f;

                var link = LinkEngine.IntimateLinkOf(s.B);
                var said = LinkEngine.StrokeHeard(link, ref wasIn);
                layers.Clear();
                var hard = director.Step(said.Inside, said.Socket?.Setup.Template == PartTemplates.Mouth, said.Depth, said.Share, false, 1f / 60f, layers, said.Told);
                told += said.Told.HasValue ? 1 : 0;
                landed += hit > 0f ? 1 : 0;
                heard += hard > 0f ? 1 : 0;
                apart += hit > 0f != hard > 0f ? 1 : 0;
                differs = MathF.Max(differs, MathF.Abs(hard - Math.Clamp(hit, 0f, 1f)));
                hardest = MathF.Max(hardest, hard);
                hits += s.World.Engine.Impacts.Count;
                plaps += layers.Any(layer => layer.Pool.StartsWith("thrust.", StringComparison.Ordinal)) ? 1 : 0;
                doors += layers.Count(layer => layer.Pool == SoundRecipes.Enter);
                lost += hit > 0f && link.Socket == null ? 1 : 0;
            });
            return (landed, heard, apart, differs, told, hits, hardest, plaps, doors, lost);
        }

        var (on, off) = (Listen(true), Listen(false));
        t.Check($"heard as it lands: over five strokes the body is told of {on.Landed} and {on.Heard} are heard, never one without the other ({on.Apart} frames) and as hard ({on.Differs:F4} apart at the most, "
                + $"the hardest {on.Hardest * 100f:F0} %); every one a hit on the body ({on.Hits}) and a plap from the pack ({on.Plaps}); the engine told the stroke in {on.Told} of 240 frames",
            on.Landed == 5 && on.Heard == 5 && on.Apart == 0 && on.Differs < 1e-6f && on.Hits == 5 && on.Plaps == 5 && on.Told == 240 && on.Hardest > 0.5f);
        t.Check($"heard as it lands: with the answer to strokes off the engine tells none ({off.Told} frames) and nothing lands ({off.Hits} hits), and the strokes are heard from the plug's depth as ever "
                + $"({off.Heard} of five, the hardest {off.Hardest * 100f:F0} %)",
            off.Told == 0 && off.Hits == 0 && off.Heard is >= 4 and <= 5 && off.Hardest > 0.3f);

        // A stroke lands by how the plug was a step ago, and the sounds ask by how it is now: a plug whose hold wavers counts as in no more on the very frame its stroke
        // landed, and intimate mode has no socket for it. That stroke is heard all the same, in the socket the sounds were in a step before, and nothing goes out or in for it.
        var wavering = Listen(true, wavers: true);
        t.Check($"heard as it lands: with a plug that lets go on the very step each stroke lands (the link has no socket on {wavering.Lost} of {wavering.Landed} such frames), all {wavering.Heard} are heard and as hard "
                + $"({wavering.Differs:F4} apart at the most, {wavering.Apart} frames with one and not the other), each a plap ({wavering.Plaps}); and no more sounds of going in or out than with a plug that holds ({wavering.Doors} against {on.Doors})",
            wavering.Landed == 5 && wavering.Lost == 5 && wavering.Heard == 5 && wavering.Apart == 0 && wavering.Differs < 1e-6f && wavering.Plaps == 5 && wavering.Doors == on.Doors);

        // The one step after and no longer; nothing of a plug that is out and landed nothing; and a plug that only lies beside a socket hears nothing of what another's lands there.
        using var edge = Taken(Stance.BentOver);
        edge.Hold(edge.Skin - In, 30);
        var e = edge.E;
        var followed = e.PoseSeen;
        SocketState? was = edge.Socket;
        e.Hit = 0.6f;
        var late = LinkEngine.StrokeHeard(default, ref was);
        var forgot = was == null;
        var again = LinkEngine.StrokeHeard(default, ref was);
        was = edge.Socket;
        e.Hit = 0f;
        var nothing = LinkEngine.StrokeHeard(default, ref was);
        e.Hit = 0.6f;
        was = null;
        var beside = LinkEngine.StrokeHeard(new IntimateLink(true, edge.B, true, 0f, 0f, edge.Socket, Outside: true, Along: 0.3f), ref was);
        e.Hit = 0f;
        t.Check($"heard as it lands: the socket the sounds were in is asked once more on the one step after (followed: {followed}): a stroke that landed with 60 % is told as in there, as deep as the pose has it and as hard "
                + $"({late.Inside}, {ReferenceEquals(late.Socket, edge.Socket)}, {late.Told is { } hard && MathF.Abs(hard - 0.6f) < 1e-6f}), and on no step after that ({forgot}, {!again.Inside}); with nothing landed it stays out "
                + $"({!nothing.Inside}, told nothing: {!nothing.Told.HasValue}); and a plug that lies beside a socket hears nothing of a stroke another's plug lands there ({!beside.Inside}, {!beside.Told.HasValue})",
            followed && late.Inside && ReferenceEquals(late.Socket, edge.Socket) && late.Told is { } told && MathF.Abs(told - 0.6f) < 1e-6f && MathF.Abs(late.Depth - e.PoseDepth) < 1e-6f
            && MathF.Abs(late.Share - e.Share) < 1e-6f && forgot && !again.Inside && again.Socket == null && !nothing.Inside && !nothing.Told.HasValue && nothing.Socket == null
            && !beside.Inside && !beside.Told.HasValue && ReferenceEquals(beside.Socket, edge.Socket) && was == null);
    }

    /// <summary> Bodies smaller and bigger than their rigs: all of it by their own size. </summary>
    private static void AlongAtAnySize(T t)
    {
        foreach (var stance in new[] { Stance.BentOver, Stance.AllFours })
        {
            var went = new Dictionary<float, (float Hips, float Aside, float Ankles, float Knees, float Hands, int Hits)>();
            foreach (var size in new[] { 1f, 0.85f, 1.15f })
            {
                using var s = Taken(stance, size: size);
                var taker = s.Taker;
                var (hips, aside, ankles, knees, hands, hits) = (0f, 0f, 0f, 0f, 0f, 0);
                s.Stroke(s.Skin - In * size, s.Skin + 0.04f * size, 0.8f, 4, each: _ =>
                {
                    var off = SceneKit.Off(taker, "j_kosi");
                    hips = MathF.Max(hips, Vector3.Dot(off, s.Way));
                    aside = MathF.Max(aside, MathF.Abs(Vector3.Dot(off, Vector3.UnitX)));
                    hits += s.World.Engine.Impacts.Count;
                    foreach (var side in new[] { "l", "r" })
                    {
                        ankles = MathF.Max(ankles, LegOff(taker, "j_asi_d", side));
                        knees = MathF.Max(knees, LegOff(taker, "j_asi_b", side));
                        hands = MathF.Max(hands, SceneKit.Off(taker, $"j_te_{side}").Length());
                    }
                });
                went[size] = (hips, aside, ankles, knees, hands, hits);
            }

            var (usual, small, big) = (went[1f], went[0.85f], went[1.15f]);
            var how = stance == Stance.BentOver ? "bent over" : "on all fours";
            var planted = stance == Stance.AllFours;
            t.Check($"any size, {how}: the same strokes by the body's own size take the hips {Mm(small.Hips)} mm at 85 %, {Mm(usual.Hips)} as the rig has it and {Mm(big.Hips)} at 115 %, a hit with every stroke ({small.Hits}, {usual.Hits}, {big.Hits}); "
                    + $"the ankles stay within {Mm(small.Ankles)}, {Mm(usual.Ankles)} and {Mm(big.Ankles)} mm{(planted ? $", the knees within {Mm(small.Knees)}, {Mm(usual.Knees)} and {Mm(big.Knees)}, the hands within {Mm(small.Hands)}, {Mm(usual.Hands)} and {Mm(big.Hands)}" : string.Empty)}; "
                    + $"nothing goes to a side ({Mm(MathF.Max(small.Aside, MathF.Max(usual.Aside, big.Aside)))} mm)",
                usual.Hips > 0.012f && MathF.Abs(small.Hips / 0.85f - usual.Hips) < usual.Hips * 0.06f && MathF.Abs(big.Hips / 1.15f - usual.Hips) < usual.Hips * 0.06f
                && small.Hits == 4 && usual.Hits == 4 && big.Hits == 4 && MathF.Max(small.Ankles, MathF.Max(usual.Ankles, big.Ankles)) < 0.0015f
                && MathF.Max(small.Aside, MathF.Max(usual.Aside, big.Aside)) < 0.001f
                && (!planted || (MathF.Max(small.Knees, MathF.Max(usual.Knees, big.Knees)) < 0.003f && MathF.Max(small.Hands, MathF.Max(usual.Hands, big.Hands)) < 0.003f)));
        }
    }

    /// <summary> How deep a plug is, for the shiver a body gives as it comes in deep, is by where the animation has it: a body whose hips go along shivers as often as one
    /// whose hips are held still. By the depth as solved it would not: there the hips' own going keeps the plug short of deep. </summary>
    private static void DeepByThePose(T t)
    {
        (int Shivers, float Hips, float Solved, float Posed) Slow(bool along)
        {
            using var s = Taken(Stance.BentOver, (_, b) => b.Setup.Jiggles = false);
            if (!along)
                s.World.SwitchOff(EnginePart.Thrusts);

            // Slow strokes to where the two skins only just meet: deep by the pose, and short of it by what the hips go.
            var (shivers, hips, solved, posed, since) = (0, 0f, 0f, 0f, s.B.React.SinceShiver);
            s.Stroke(s.Skin - 0.005f, s.Skin + 0.06f, 2.8f, 5, each: _ =>
            {
                shivers += s.B.React.SinceShiver < since ? 1 : 0;
                since = s.B.React.SinceShiver;
                hips = MathF.Max(hips, s.Went("j_kosi"));
                (solved, posed) = (MathF.Max(solved, s.E.Share), MathF.Max(posed, s.E.Share + (s.E.Length > 1e-4f ? s.E.AlongApart / s.E.Length : 0f)));
            });
            return (shivers, hips, solved, posed);
        }

        var (along, still) = (Slow(true), Slow(false));
        t.Check($"deep by the pose: over five slow strokes to where the skins only just meet a body whose hips go {Mm(along.Hips)} mm along shivers {along.Shivers} times, as one whose hips are held still does ({still.Shivers}); "
                + $"the plug is {still.Solved * 100f:F1} % in at its deepest there, and with the hips gone along {along.Solved * 100f:F1} % as solved, {along.Posed * 100f:F1} % as the animation has it, deep from {LinkEngine.DeepShare * 100f:F0} %",
            along.Hips > 0.003f && still.Hips == 0f && still.Shivers >= 3 && along.Shivers == still.Shivers
            && still.Solved >= LinkEngine.DeepShare && along.Solved < LinkEngine.DeepShare && along.Posed >= LinkEngine.DeepShare);
    }

    /// <summary> A plug that is kept in its socket while its body is drawn anew, and is taken out of that body's parts meanwhile: the socket lets go of it at once, as of
    /// one whose body left, and takes a plug again after. </summary>
    private static void PlugTakenOutWhileKept(T t)
    {
        using var s = Taken(Stance.BentOver, (_, b) => b.Setup.Jiggles = false);
        s.Glide(0.10f, s.Skin - In, 60);
        s.Hold(s.Skin - In, 120);
        var (were, part, state) = (s.Went("j_kosi"), s.A.Setup.Plugs![0], s.A.Plugs[0]);

        s.World.Away.Add(s.Giver);
        s.Hold(s.Skin - In, 6);
        var kept = state.Unseen && ReferenceEquals(s.E.LastPlug, state);
        s.A.Setup.Plugs = new();
        s.Hold(s.Skin - In, 30);
        var (letGo, said) = (s.E.LastPlug == null && s.E.Plug == null && state.Target == null, s.World.Notes.Any(n => n.Contains("has it no more while drawn anew")));
        s.World.Away.Remove(s.Giver);
        s.Hold(s.Skin - In, 150);
        var (gone, stillIn) = (s.Went("j_kosi"), s.E.Plug != null);

        s.A.Setup.Plugs = [part];
        s.Hold(s.Skin - In, 180);
        var again = s.E.Plug is { } now && ReferenceEquals(now.Owner, s.A) && !ReferenceEquals(now, state) && now.Depth > 0.03f;
        t.Check($"taken out while kept: with the one whose plug it is not drawn the plug is kept in ({kept}); taken out of that body's parts meanwhile, the socket lets go of it at once ({letGo}, the log says so: {said}) "
                + $"and the hips go back from {Mm(were)} to {Mm(gone)} mm (a plug in: {stillIn}); given back, it goes in again ({again}) and the hips go along anew ({Mm(s.Went("j_kosi"))} mm)",
            were > 0.015f && kept && letGo && said && !stillIn && MathF.Abs(gone) < 0.0005f && again && s.Went("j_kosi") > were * 0.9f);
    }

    /// <summary> All of it at once, as it runs in the game: hits and hips, jiggle and reactions. Nothing of the body's own frame jolts: head, shoulders, hands, knees, feet.
    /// The hands hang at the end of the arms, where the small wave a hit sends up the back and the shiver of a plug that goes deep both come out largest, and here the two
    /// come at the same moment: they are let change their pace by a little more than what is nearer the hips. </summary>
    private static void AllOfItTogether(T t)
    {
        foreach (var stance in new[] { Stance.BentOver, Stance.AllFours, Stance.Standing })
        {
            using var s = Taken(stance);
            var watch = new Steps(s.Taker, ("j_kao", 0), ("j_sebo_c", 0), ("j_kosi", 0), ("j_asi_b_l", 0), ("j_asi_b_r", 0), ("j_asi_d_l", 0), ("j_asi_d_r", 0));
            var hands = new Steps(s.Taker, ("j_te_l", 0), ("j_te_r", 0));
            var own = new Steps(s.Giver, ("j_kao", 0), ("j_sebo_b", 0), ("j_kosi", 0), ("j_asi_b_l", 0), ("j_asi_d_l", 0));
            var (hits, hips) = (0, 0f);
            s.Stroke(s.Skin - In, s.Skin + 0.04f, 0.8f, 6, each: _ =>
            {
                watch.Sample();
                hands.Sample();
                own.Sample();
                hits += s.World.Engine.Impacts.Count;
                hips = MathF.Max(hips, s.Went("j_kosi"));
            });
            var how = stance switch { Stance.BentOver => "bent over", Stance.AllFours => "on all fours", _ => "standing" };
            t.Check($"all of it together, {how}: six strokes with hits and hips both on ({hits} hits, the hips {Mm(hips)} mm along): the head, the shoulders, the knees and the ankles change their pace by "
                    + $"{watch.MostKick * 1000f:F2} mm a frame at the most ({watch.KickWhere}), the hands by {hands.MostKick * 1000f:F2} ({hands.KickWhere}), and those of the one who gives by {own.MostKick * 1000f:F2} ({own.KickWhere})",
                hits == 6 && hips > 0.012f && watch.MostKick < 0.0015f && hands.MostKick < 0.002f && own.MostKick < 0.0015f);
        }
    }

    /// <summary> Two plugs in one body, one held pressed in and one stroking, and one of the three is drawn anew in the middle of a stroke: the hips keep what both asked,
    /// and set off again softly. </summary>
    private static void TwoPlugsOverRedraw(T t)
    {
        foreach (var who in new[] { "the one who strokes", "the one who holds", "the one who takes them" })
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
            var (inFront, inBehind) = (b.Sockets[0].WorldPos, b.Sockets[1].WorldPos);
            static void Put(FakeCharacter giver, Vector3 entrance, float yaw, float gap)
                => giver.Place(entrance - Vector3.Transform(Vector3.UnitZ, Yawed(yaw)) * gap - Vector3.Transform(new Vector3(0f, 0.85f, 0.05f), Yawed(yaw)), yaw, 1f);

            float Hips() => SceneKit.Off(taker, "j_kosi").Z;
            for (var k = 0; k < 150; k++)
            {
                Put(front, inFront, 0f, 0.10f);
                Put(behind, inBehind, 180f, 0.10f);
                world.Frame();
            }

            var (skinFront, skinBehind) = (b.Sockets[0].Enter.SkinOut, b.Sockets[1].Enter.SkinOut);
            const int frames = 48;
            float Behind(int k) => skinBehind - In + (In + 0.04f) * 0.5f * (1f + MathF.Cos(2f * MathF.PI * (k + 1) / frames));
            for (var k = 1; k <= 120; k++)
            {
                var share = DeformMath.SmoothStep(0f, 1f, k / 60f);
                Put(front, inFront, 0f, 0.10f + (skinFront - In - 0.10f) * share);
                Put(behind, inBehind, 180f, 0.10f + (Behind(-1) - 0.10f) * share);
                world.Frame();
            }

            // Four strokes; in the second, a third of the way in, one of them is not drawn for a third of a second.
            var gone = who == "the one who strokes" ? behind : who == "the one who holds" ? front : taker;
            var (step, kick, was, pace, seen, least, most, both) = (0f, 0f, Hips(), 0f, 0, float.MaxValue, float.MinValue, true);
            var (kept, across, hidden) = (0f, 0f, false);
            for (var k = 0; k < 4 * frames; k++)
            {
                if (k == frames + 16)
                    world.Away.Add(gone);
                if (k == frames + 36)
                    world.Away.Remove(gone);

                Put(front, inFront, 0f, skinFront - In);
                Put(behind, inBehind, 180f, Behind(k));
                world.Frame();

                // The body whose hips they are is not on screen while it is not drawn: there is what the engine keeps for it, and where it stands in its first frame back.
                if (world.Away.Contains(taker))
                {
                    (kept, hidden) = (MathF.Max(kept, MathF.Abs(b.Along.Z - was)), true);
                    continue;
                }

                var now = Hips();
                if (hidden)
                    (across, hidden, seen) = (MathF.Abs(now - was), false, 0);
                if (seen > 0)
                    kick = MathF.Max(kick, MathF.Abs(now - was - pace));
                (step, pace, was, seen) = (MathF.Max(step, MathF.Abs(now - was)), now - was, now, seen + 1);
                if (k >= 3 * frames)
                {
                    (least, most) = (MathF.Min(least, now), MathF.Max(most, now));
                    both &= b.Sockets[0].Enter.Plug != null && b.Sockets[1].Enter.Plug != null;
                }
            }

            var over = gone == taker ? $"; kept within {Mm(kept)} mm of where they were while it was not drawn, and {Mm(across)} mm from there in its first frame back" : string.Empty;
            t.Check($"two plugs over a redraw: with {who} not drawn for a third of a second in the middle of a stroke the hips never jump ({Mm(step)} mm a frame at the most, their pace changing by {Mm(kick)}{over}), "
                    + $"and a stroke later they go as before, between {Mm(least)} and {Mm(most)} mm, both plugs in ({both})",
                step < 0.004f && kick < 0.0015f && kept < 0.0015f && across < 0.004f && both && most > 0.008f && least < most - 0.008f);
        }
    }

    // ---- off a hit the body bounces ---------------------------------------------------------------------------------------------------------------------------

    /// <summary> What strokes whose skins come no nearer than so far leave in the hips: the hits told; once the first three strokes are over, the most a hit kicked with
    /// (0 to 1), how far the hips rise after a hit, how many frames of a sixtieth of a second after it they are furthest, how far they get past where the pose alone asks
    /// them, and how far from that they are as each hit is told; how far the one who gives went, the hardest change of pace of hips, shoulders and head from one frame
    /// to the next, and all the hips went at the most. Lengths in metres. </summary>
    private readonly record struct Hop(int Hits, float Kick, float Rise, float TopAfter, float Lift, float AtHit, float Own, float Jolt, float Hips);

    /// <summary> Strokes of so many seconds each, the two skins <paramref name="apart"/> from each other at their nearest (below zero: pressed that far into each other). </summary>
    private static Hop Hopped(float apart, float seconds, int count = 8, float fps = 60f, Action<Member, Member>? setUp = null, Action<AlongScene>? first = null, float travel = 0.08f)
    {
        using var s = Taken(Stance.BentOver, (a, b) =>
        {
            b.Setup.Jiggles = false;
            setUp?.Invoke(a, b);
        });
        first?.Invoke(s);
        var frames = Math.Max(2, (int)MathF.Round(seconds * fps));
        var watch = new Steps(s.Taker, ("j_kao", 0), ("j_sebo_c", 0), ("j_kosi", 0));
        var (went, plain, hitAt) = (new List<float>(), new List<float>(), new List<int>());
        var (hits, kick, own, hips) = (0, 0f, 0f, 0f);
        s.Stroke(s.Skin + apart, s.Skin + apart + travel, seconds, count, fps, each: k =>
        {
            watch.Sample();
            went.Add(s.Went("j_kosi"));
            plain.Add(Vector3.Dot(s.E.AlongAsked, s.Way));
            if (s.E.Hit > 0f)
            {
                hits++;
                hitAt.Add(k);
            }

            (kick, own, hips) = (k >= 3 * frames ? MathF.Max(kick, s.E.Bounce) : kick, MathF.Max(own, s.A.Along.Length()), MathF.Max(hips, s.Went("j_kosi")));
        });

        // Of the strokes once the first three are over, whose hit has a whole stroke after it.
        var (rise, topAfter, atHit, told) = (0f, 0f, 0f, 0);
        foreach (var at in hitAt.Where(at => at >= 3 * frames && at + frames <= went.Count))
        {
            var top = at;
            for (var k = at; k < at + frames; k++)
                top = went[k] > went[top] ? k : top;
            (rise, topAfter, atHit, told) = (rise + went[top] - went[at], topAfter + (top - at) * 60f / fps, MathF.Max(atHit, MathF.Abs(went[at] - plain[at])), told + 1);
        }

        var lift = went.Count > 3 * frames ? Enumerable.Range(3 * frames, went.Count - 3 * frames).Max(k => went[k] - plain[k]) : 0f;
        return new Hop(hits, kick, told > 0 ? rise / told : 0f, told > 0 ? topAfter / told : 0f, lift, atHit, own, watch.MostKick, hips);
    }

    /// <summary> Off a hit the body bounces, also where the other's skin only comes near and never presses into it: there nothing pushes the hips, and the hit kicks them on
    /// for a moment. Softly on and softly off, back where the pose has them by the next hit, and nothing of it for the one who gives. Where the two skins never come near,
    /// nothing. </summary>
    private static void BouncesOffANearMiss(T t)
    {
        var (near, far) = (Hopped(0.015f, 0.435f), Hopped(0.06f, 0.435f));
        t.Check($"bounces: strokes of 0.435 s whose skins stay 1.5 cm apart at their nearest: every one lands ({near.Hits} of 8), a hit kicks with {near.Kick * 100f:F0} % and the hips rise {Mm(near.Rise)} mm after it, "
                + $"{Mm(near.Lift)} mm past where the pose alone has them, furthest {near.TopAfter:F1} frames after it is told; with the skins never nearer than 6 cm, {far.Kick * 100f:F0} % and {Mm(far.Rise)} mm ({Mm(far.Lift)} past)",
            near.Hits == 8 && near.Kick is > 0.5f and < 1.01f && near.Rise is > 0.005f and < 0.014f && near.Lift > far.Lift + 0.005f && near.Lift < 0.014f && near.TopAfter is >= 5f and <= 13f
            && far.Hits == 8 && far.Kick == 0f && far.Rise < 0.0015f && far.Lift < 0.004f);
        t.Check($"bounces: as each hit is told the hips are back where the pose alone has them, {Mm(near.AtHit)} mm from it at the most ({Mm(far.AtHit)} mm where nothing is kicked); "
                + $"the one who gives is not moved at all ({Mm(near.Own)} mm); and no jolt in it: hips, shoulders and head change their pace by {near.Jolt * 1000f:F2} mm a frame at the most",
            near.AtHit < 0.0025f && near.Own == 0f && near.Jolt < 0.0015f);
    }

    /// <summary> Where the two skins press into each other the body is pushed, in time with the stroke, and a hit kicks nothing on top: two centimetres in and deeper
    /// nothing at all, between that and skins that only just meet a part of it. </summary>
    private static void NoKickWherePushed(T t)
    {
        var (deep, graze, meet) = (Hopped(-In, 0.435f), Hopped(-0.01f, 0.435f), Hopped(0f, 0.435f));
        t.Check($"bounces: a stroke that presses {Cm(In)} cm into the skin kicks nothing ({deep.Kick * 100f:F0} %, the hips {Mm(deep.Hips)} mm along by the push); one that presses 1 cm kicks with {graze.Kick * 100f:F0} %, "
                + $"one whose skins only just meet with {meet.Kick * 100f:F0} %",
            deep.Hits == 8 && deep.Kick == 0f && deep.Hips > 0.012f && graze.Kick is > 0.25f and < 0.75f && meet.Kick > 0.9f && meet.Kick <= 1.0001f);
    }

    /// <summary> Fast goes less far: a kick is in the hips for a third of a second, so strokes that come faster kick less and from five a second nothing. The body is
    /// back for every hit, and never stands off the one who gives. </summary>
    private static void FastStrokesDoNotStandOff(T t)
    {
        var said = new List<string>();
        var ok = true;
        var kicks = new List<float>();
        foreach (var seconds in new[] { 0.435f, 0.3f, 0.25f, 0.2f })
        {
            var hop = Hopped(0.015f, seconds, count: 12);
            kicks.Add(hop.Kick);
            said.Add(FormattableString.Invariant($"{seconds:F3} s a stroke: kicked with {hop.Kick * 100f:F0} %, the hips {Mm(hop.Lift)} mm past where the pose has them at the most and {Mm(hop.AtHit)} mm from it as a hit is told ({hop.Hits} hits, their pace changing by {hop.Jolt * 1000f:F2} mm a frame)"));
            ok &= hop.Hits == 12 && hop.AtHit < 0.003f && hop.Jolt < 0.0015f;
        }

        t.Check($"bounces, fast strokes: {string.Join("; ", said)}", ok && kicks[0] > 0.5f && kicks[1] < kicks[0] && kicks[2] < kicks[1] * 0.6f && kicks[3] < 0.05f);
    }

    /// <summary> A stroke that comes in and stops is told only once all has stood still for a while: it lands as it does, and kicks nothing, or the body would hop when
    /// nothing moves. </summary>
    private static void AStrokeThatStops(T t)
    {
        using var s = Taken(Stance.BentOver, (_, b) => b.Setup.Jiggles = false);
        s.Ease(s.Skin + 0.10f);
        s.Hold(s.Skin + 0.10f, 60);
        var (told, toldAfter, kick, k0) = (0, -1, 0f, 0);
        void Watch(int _)
        {
            k0++;
            if (s.E.Hit > 0f)
                (told, toldAfter) = (told + 1, k0 - 14);
            kick = MathF.Max(kick, MathF.Max(s.E.Bounce, s.E.BounceKick));
        }

        s.Glide(s.Skin + 0.10f, s.Skin + 0.015f, 14, each: Watch);
        var (steady, was) = (0f, s.Went("j_kosi"));
        s.Hold(s.Skin + 0.015f, 150, each: k =>
        {
            Watch(k);
            var now = s.Went("j_kosi");
            if (k >= 90)
                steady = MathF.Max(steady, MathF.Abs(now - was));
            was = now;
        });
        t.Check($"bounces: a stroke that comes in fast and stops 1.5 cm short of the skin is told {told} time(s), {(toldAfter >= 0 ? $"{toldAfter} frames after it stopped" : "never")}, and kicks nothing ({kick * 100f:F0} %); "
                + $"the hips stand ({steady * 1e6f:F1} thousandths of a mm a frame at the end)",
            told <= 1 && kick == 0f && steady < 2e-5f);
    }

    /// <summary> One of the two is drawn anew a moment after a hit, in the middle of the bounce: what is kept of the ask is what the pose alone asks, without the kick. So the
    /// hips come down softly to where the pose has them, and are not held up where the hit had kicked them to drop from there. </summary>
    private static void BounceOverRedraw(T t)
    {
        using var s = Taken(Stance.BentOver, (_, b) => b.Setup.Jiggles = false);
        var (deep, shallow, frames) = (s.Skin + 0.015f, s.Skin + 0.095f, 26);
        s.Stroke(deep, shallow, frames / 60f, 4);

        // One more stroke, until three frames after its hit is told.
        float GapAt(int k) => deep + (shallow - deep) * 0.5f * (1f + MathF.Cos(2f * MathF.PI * (k + 1) / frames));
        var (after, at) = (-1, 0);
        for (; at < frames && after < 3; at++)
        {
            s.Hold(GapAt(at), 1);
            after = s.E.Hit > 0f ? 0 : after >= 0 ? after + 1 : -1;
        }

        var (asked, kicked, hop) = (Vector3.Dot(s.E.AlongAsked, s.Way), Vector3.Dot(s.B.AlongWanted, s.Way), s.Went("j_kosi"));
        s.World.Away.Add(s.Giver);
        var (most, jump, was) = (0f, 0f, hop);
        s.Hold(GapAt(at - 1), 20, each: _ =>
        {
            var now = s.Went("j_kosi");
            (most, jump, was) = (MathF.Max(most, Vector3.Dot(s.B.AlongWanted, s.Way)), MathF.Max(jump, MathF.Abs(now - was)), now);
        });
        var end = s.Went("j_kosi");
        s.World.Away.Remove(s.Giver);
        t.Check($"bounces, over a redraw: three frames after a hit the hips are asked {Mm(kicked)} mm along, {Mm(asked)} of it by the pose alone; with the one whose plug it is not drawn for a third of a second "
                + $"they are asked {Mm(most)} mm at the most, come down from {Mm(hop)} to {Mm(end)} mm and never jump ({Mm(jump)} mm a frame at the most)",
            after == 3 && kicked > asked + 0.003f && most <= asked + 1e-5f && MathF.Abs(end - asked) < 0.0015f && jump < 0.0015f);
    }

    /// <summary> How long ago the last hit was is by the clock, also over a moment in which one of the two is not drawn and no stroke is followed: the first hit after it
    /// kicks the hips on as any other as hard as it, and not as one that came right after the last. How hard it is, is by what was seen of it: its last part. </summary>
    private static void BounceAfterAway(T t)
    {
        using var s = Taken(Stance.BentOver, (_, b) => b.Setup.Jiggles = false);
        var (deep, shallow, frames) = (s.Skin + 0.015f, s.Skin + 0.095f, 42);
        float GapAt(int k) => deep + (shallow - deep) * 0.5f * (1f + MathF.Cos(2f * MathF.PI * (k + 1) / frames));
        s.Ease(shallow);

        // Strokes of 0.7 s. Three frames after the fourth hit the body that takes it is not drawn for a little under half a second, and is back a fifth of a second before
        // the next stroke turns.
        var (usual, after, hard, hits, sinceHit, away, backAt, fifthAt) = (0f, float.NaN, (Usual: 0f, After: 0f), 0, -1, 0, -1, -1);
        for (var k = 0; k < 7 * frames; k++)
        {
            if (hits == 4 && sinceHit == 3 && away == 0)
                s.World.Away.Add(s.Taker);
            if (s.World.Away.Contains(s.Taker) && ++away > 27)
            {
                s.World.Away.Remove(s.Taker);
                backAt = k;
            }

            s.Hold(GapAt(k), 1);
            if (s.E.Hit > 0f)
            {
                hits++;
                // What a hit kicks with, for each bit of how hard it is.
                if (hits is 3 or 4)
                    (usual, hard.Usual) = (MathF.Max(usual, s.E.BounceKick / s.E.Hit), MathF.Max(hard.Usual, s.E.Hit));
                else if (hits == 5)
                    (after, hard.After, fifthAt) = (s.E.BounceKick / s.E.Hit, s.E.Hit, k);
                sinceHit = 0;
            }
            else if (sinceHit >= 0)
            {
                sinceHit++;
            }
        }

        var share = usual > 0f ? after / usual : float.NaN;
        t.Check($"bounces, after a redraw: with the body that takes it not drawn for 0.45 s right after a hit, the next stroke is told {fifthAt - backAt} frames after it is back, {hard.After * 100f:F0} % hard "
                + $"by what was seen of it (the ones before {hard.Usual * 100f:F0} %), and for that it kicks the hips on with {share * 100f:F0} % of what those did ({hits} hits in seven strokes)",
            usual > 0f && hits == 7 && backAt >= 0 && fifthAt > backAt && fifthAt - backAt <= 16 && hard.After > 0.3f && share is > 0.95f and < 1.05f);
    }

    /// <summary> A stroke lands by the depth the animation has: hips that go along, or are still off from the last hit, never make a shallow stroke count as out. </summary>
    private static void ShallowEveryStroke(T t)
    {
        // How much less deep the plug is solved than the pose has it, held where it only just counts as in: so the strokes can be put a hair past that.
        float less, from;
        using (var held = Taken(Stance.BentOver, (_, b) => (b.Setup.Jiggles, b.Setup.Reacts) = (false, false)))
        {
            from = MathF.Min(IntimateWatch.InFrom, IntimateWatch.InShare * held.E.Length);
            var gap = held.E.Length - from - 0.002f;
            held.Ease(gap);
            held.Hold(gap, 90);
            less = held.E.PoseDepth - held.E.Depth;
        }

        (int Hits, float Hips, float Least) Run(bool reacts, float past)
        {
            using var s = Taken(Stance.BentOver, (_, b) => (b.Setup.Jiggles, b.Setup.Reacts) = (false, reacts));
            var deep = s.E.Length - from - less - past;
            var (hits, hips, least) = (0, 0f, float.MaxValue);
            s.Stroke(deep, deep + 0.06f, 0.435f, 12, each: _ =>
            {
                hits += s.E.Hit > 0f ? 1 : 0;
                hips = MathF.Max(hips, s.Went("j_kosi"));
                if (s.E.Hit > 0f)
                    least = MathF.Min(least, s.E.Depth);
            });
            return (hits, hips, least);
        }

        var said = new List<string>();
        var (same, landed, shallower) = (true, 0, false);
        foreach (var past in new[] { 0.0014f, 0.0016f, 0.002f, 0.004f })
        {
            var (along, still) = (Run(true, past), Run(false, past));
            said.Add($"{Mm(past)} mm past it: {along.Hits} with the hips going {Mm(along.Hips)} mm along (the plug as solved {(along.Least < float.MaxValue ? Mm(along.Least) : "-")} mm in at the shallowest hit), {still.Hits} with nobody moving");
            (same, landed) = (same && along.Hits == still.Hits && along.Hips > 0.0003f, Math.Max(landed, still.Hits));
            shallower |= along.Hits > 0 && along.Least < from;
        }

        t.Check($"by the pose alone: twelve strokes whose deepest point is only just past where a plug counts as in ({Mm(from)} mm) land as often with the hips going along as with nobody moving: {string.Join("; ", said)}",
            same && landed >= 11 && shallower);
    }

    /// <summary> The same bounce at any frame rate. </summary>
    private static void BounceAtAnyFrameRate(T t)
    {
        var rates = new[] { 30f, 60f, 144f };
        var hops = rates.Select(fps => Hopped(0.015f, 0.435f, fps: fps)).ToArray();
        var lifts = hops.Select(h => h.Lift).ToArray();
        t.Check($"bounces, at any frame rate: {string.Join("; ", rates.Zip(hops, (fps, h) => $"at {fps:F0} a second a hit kicks with {h.Kick * 100f:F0} % and the hips get {Mm(h.Lift)} mm past where the pose has them, furthest {h.TopAfter / 60f * 1000f:F0} ms after the hit is told, {h.Hits} hits"))}",
            hops.All(h => h.Hits == 8) && lifts.Max() - lifts.Min() < MathF.Max(0.15f * lifts.Max(), 0.002f) && lifts.Min() > 0.005f);
    }

    /// <summary> No new switches: the bounce is of the push, so it goes by "Body reacts" alone, also with the jiggle off; not in an emote of its own. </summary>
    private static void BounceSwitches(T t)
    {
        var usual = Hopped(0.015f, 0.435f);
        var off = Hopped(0.015f, 0.435f, setUp: (_, b) => b.Setup.Reacts = false);
        var noHits = Hopped(0.015f, 0.435f, setUp: (_, b) => b.Setup.Sockets![0].Impacts = false);
        var emote = Hopped(0.015f, 0.435f, first: s => s.B.Emoting = true);
        var strong = Hopped(0.015f, 0.435f, setUp: (_, b) => b.Setup.ReactStrength = CharacterSetup.MaxReactStrength);
        t.Check($"bounces, switches: with \"Body reacts\" off nothing is kicked ({off.Kick * 100f:F0} %, the hips {Mm(off.Hips)} mm) and every stroke is still told ({off.Hits}); with \"On thrusts\" off the hips bounce as ever "
                + $"({Mm(noHits.Rise)} mm, {Mm(usual.Rise)} with it on); in an emote of its own nothing ({emote.Kick * 100f:F0} %, {Mm(emote.Hips)} mm); with \"Body reacts\" as strong as it goes {Mm(strong.Rise)} mm, "
                + $"the hips never past {LinkEngine.AlongMostEver * 1000f:F0} mm ({Mm(strong.Hips)}) and no jolt ({strong.Jolt * 1000f:F2} mm a frame)",
            off.Kick == 0f && off.Hips == 0f && off.Hits == 8 && MathF.Abs(noHits.Rise - usual.Rise) < 0.0005f && emote.Kick == 0f && MathF.Abs(emote.Hips) < 1e-5f
            && strong.Rise > usual.Rise && strong.Hips <= LinkEngine.AlongMostEver + 1e-4f && strong.Jolt < 0.0015f);
    }

    /// <summary> Strokes whose deepest point lies right where the plug's reach still holds whole: there is next to no room to go along there, so the hips are neither pushed
    /// nor kicked past it, and the plug holds very nearly as it would on a body that does not go along at all. </summary>
    private static void StrokesAtTheReachsEnd(T t)
    {
        const float apart = 0.015f, travel = 0.02f, room = 0.005f;
        (List<float> Holds, float Hips, float Jolt, int Hits, float Kick, float Stands, float PerOne) Run(bool reacts, float reach, bool strokes = true)
        {
            using var s = Taken(Stance.BentOver, (a, b) => (b.Setup.Jiggles, b.Setup.Reacts, a.Setup.Plugs![0].Reach) = (false, reacts, reach));
            // A skin that stands 10 cm out before the entrance, as real bodies have it: a made-up body's own stands out too little for the least reach a plug can be given.
            s.World.Engine.KeepToRealSkin = true;
            WholeSkin? skin = null;
            s.World.BeforeStep = () =>
            {
                if (skin == null && s.World.Editors[1].Ready)
                    s.B.Surface = new BodySurface { WholeSkin = skin = SkinBehind(s.World.Editors[1], s.Entrance, 0.10f, 0.10f, "j_kosi") };
            };
            s.Hold(0.14f, 90);
            var (stands, perOne) = (s.E.SkinOut, (s.A.Plugs.FirstOrDefault()?.ReachWorld ?? 0f) / MathF.Max(s.A.Setup.Plugs![0].Reach, 1e-3f));
            if (!strokes)
                return ([], 0f, 0f, 0, 0f, stands, perOne);

            var watch = new Steps(s.Taker, ("j_kao", 0), ("j_sebo_c", 0), ("j_kosi", 0));
            var (holds, hips, hits, kick) = (new List<float>(), 0f, 0, 0f);
            s.Stroke(stands + apart, stands + apart + travel, 0.435f, 10, each: _ =>
            {
                watch.Sample();
                holds.Add(s.E.Strength);
                (hips, hits, kick) = (MathF.Max(hips, s.Went("j_kosi")), hits + (s.E.Hit > 0f ? 1 : 0), MathF.Max(kick, s.E.Bounce));
            });
            return (holds, hips, watch.MostKick, hits, kick, stands, perOne);
        }

        // How far the skin stands out and what a reach of one comes to, for a reach that ends just past the strokes.
        var seen = Run(true, 1.6f, strokes: false);
        var reach = (seen.Stands + apart + room) / (0.85f * MathF.Max(seen.PerOne, 1e-4f));
        var (near, still, usual) = (Run(true, reach), Run(false, reach), Run(true, 1.6f));
        var less = near.Holds.Zip(still.Holds, (with, without) => without - with).Max();
        t.Check($"never out of reach, in strokes: a skin that stands {Cm(near.Stands)} cm out and a reach of {reach:F2}, which holds whole to {Mm(room)} mm past the deepest point of strokes {Cm(travel)} cm long: "
                + $"the hips go {Mm(near.Hips)} mm along at the most ({Mm(usual.Hips)} with the usual reach), a hit kicks with {near.Kick * 100f:F0} %; the plug's hold ({near.Holds.Min():F2} to {near.Holds.Max():F2} over the strokes) "
                + $"is never more than {less:F3} less than on a body that does not go along, and nothing jolts ({near.Jolt * 1000f:F2} mm a frame); {near.Hits} and {still.Hits} hits",
            near.Hits == still.Hits && near.Hits >= 9 && usual.Hips > 0.004f && near.Hips < usual.Hips * 0.6f && near.Hips <= room * 0.8f + 0.0005f && less < 0.08f && near.Jolt < 0.0015f);
    }
}
