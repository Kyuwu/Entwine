using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary>
/// One arm, frame by frame: how far the hand is rolled round the forearm, the forearm round its own length against the
/// upper arm, the twist bone at the wrist, and the upper arm about its own length, each as shown and as the animation has
/// it; how far the wrist bends; and which way the elbow bends against the upper arm's own hinge. Rolls are counted on
/// through half a turn, so a hand that winds right round shows as winding.
/// </summary>
internal sealed class ArmGauge
{
    private const float Deg = 180f / MathF.PI;

    public readonly FakeCharacter Body;
    public readonly Member Who;
    public readonly string Side;
    public readonly string Label;
    private readonly Quaternion upperMade, lowerMade, handMade, twistMade;
    private readonly Vector3 alongMade;

    public readonly List<float> Wrist = new(), WristAnim = new(), Forearm = new(), ForearmAnim = new(), TwistBone = new(), Upper = new();
    public readonly List<float> Flex = new(), Dev = new(), FlexAnim = new(), DevAnim = new(), ElbowOff = new(), ElbowBend = new(), Weight = new();
    public readonly List<string> Partner = new();

    /// <summary>
    /// Every frame with a partner: the angle between this palm and the way to the partner's hand (wrist to finger base,
    /// midpoint), in degrees: near 0 where the partner's hand lies against this palm, past 90 where it is behind this
    /// hand (the hands have swapped sides). And the angle between the two palms (180: facing). NaN without a partner.
    /// </summary>
    public readonly List<float> ToPartner = new(), Facing = new();

    /// <summary> Every frame, in the world: the palm's direction, the forearm's (elbow to wrist), and the palm's direction the hold asks for (zero where none). </summary>
    public readonly List<Vector3> Palms = new(), Forearms = new(), Wanted = new();

    public ArmGauge(FakeCharacter body, Member who, string side, string label)
    {
        (Body, Who, Side, Label) = (body, who, side, label);
        upperMade = body.Rest($"j_ude_a_{side}").Rot;
        lowerMade = body.Rest($"j_ude_b_{side}").Rot;
        handMade = body.Rest($"j_te_{side}").Rot;
        twistMade = body.Rest($"n_hte_{side}").Rot;
        alongMade = Vector3.Normalize(body.Rest($"j_te_{side}").Pos - body.Rest($"j_ude_b_{side}").Pos);
    }

    public HandState Hand => Who.Hands.First(h => h.Setup.End == $"j_te_{Side}");

    private static float About(Quaternion turn, Vector3 axis)
        => TwistMeter.Wrapped(2f * MathF.Atan2(Vector3.Dot(new Vector3(turn.X, turn.Y, turn.Z), axis), turn.W) * Deg);

    private static void Add(List<float> list, float degrees)
        => list.Add(list.Count == 0 ? degrees : list[^1] + TwistMeter.Wrapped(degrees - TwistMeter.Wrapped(list[^1])));

    /// <summary> Which way the palm faces, model space, read off the finger bones, as shown or as the animation has it. </summary>
    private Vector3 ModelPalm(bool animated)
    {
        Vector3 P(string name) => animated ? Body.Rest(name).Pos : Body.Now(name).Pos;
        var fingers = Vector3.Normalize(P($"j_naka_a_{Side}") - P($"j_te_{Side}"));
        var across = P($"j_hito_a_{Side}") - P($"j_ko_a_{Side}");
        var palm = Side == "r" ? Vector3.Cross(across, fingers) : Vector3.Cross(fingers, across);
        return Vector3.Normalize(palm);
    }

    private Xform Bone(string name, bool animated) => animated ? new Xform(Body.Rest(name).Pos, Body.Rest(name).Rot, Vector3.One) : Body.Now(name);

    public void Sample()
    {
        foreach (var animated in new[] { false, true })
        {
            var u = Bone($"j_ude_a_{Side}", animated);
            var l = Bone($"j_ude_b_{Side}", animated);
            var h = Bone($"j_te_{Side}", animated);

            // Each joint as the child's turn against the parent, counted from how both were made; its part about the
            // forearm's length (as made) is the roll.
            var atElbow = Quaternion.Normalize(upperMade * Quaternion.Conjugate(u.Rot) * l.Rot * Quaternion.Conjugate(lowerMade));
            if (animated)
            {
                Add(WristAnim, 0f);
            }
            else
            {
                // The hand's roll about the forearm as shown, from where the forearm bone as shown would carry the
                // animation's hand: the palm's direction round the forearm, whatever the wrist bends besides.
                var la = Body.Rest($"j_ude_b_{Side}");
                var carry = Quaternion.Normalize(l.Rot * Quaternion.Conjugate(la.Rot));
                var palmAnim = ModelPalm(true);
                var palmCarried = Vector3.Transform(palmAnim, carry);
                var forearmNow = Vector3.Normalize(h.Pos - l.Pos);
                var roll = HandShape.Roll(forearmNow, palmCarried, ModelPalm(false));
                Add(Wrist, float.IsFinite(roll) ? roll * Deg : (Wrist.Count > 0 ? TwistMeter.Wrapped(Wrist[^1]) : 0f));
            }

            Add(animated ? ForearmAnim : Forearm, About(atElbow, alongMade));
            var (flex, dev) = ClaspMeter.Wrist(Body, Side, animated);
            (animated ? FlexAnim : Flex).Add(flex);
            (animated ? DevAnim : Dev).Add(dev);
        }

        var lowerNow = Body.Now($"j_ude_b_{Side}");
        var twist = Body.Now($"n_hte_{Side}");
        var atTwist = Quaternion.Normalize(lowerMade * Quaternion.Conjugate(lowerNow.Rot) * twist.Rot * Quaternion.Conjugate(twistMade));
        Add(TwistBone, About(atTwist, alongMade));

        // The upper arm's roll about its own length beyond the shortest swing from where the animation has it.
        var ua = Body.Rest($"j_ude_a_{Side}");
        var un = Body.Now($"j_ude_a_{Side}");
        var dirA = Vector3.Normalize(Body.Rest($"j_ude_b_{Side}").Pos - ua.Pos);
        var dirN = Vector3.Normalize(lowerNow.Pos - un.Pos);
        var carried = Quaternion.Normalize(DeformMath.FromTo(dirA, dirN) * ua.Rot);
        Add(Upper, About(Quaternion.Normalize(un.Rot * Quaternion.Conjugate(carried)), dirN));

        // Which way the elbow bends: the forearm against the upper arm's own hinge carried along with the upper arm
        // bone. 0 is the way an elbow bends, 180 backwards. Only means something where the elbow bends at all.
        var hingeMade = Vector3.UnitX * (Side == "r" ? 1f : 1f);
        var hingeNow = Vector3.Transform(hingeMade, Quaternion.Normalize(un.Rot * Quaternion.Conjugate(upperMade)));
        var fore = Vector3.Normalize(Body.Now($"j_te_{Side}").Pos - lowerNow.Pos);
        var bendAxis = Vector3.Cross(dirN, fore);
        var bend = MathF.Asin(Math.Clamp(bendAxis.Length(), 0f, 1f)) * Deg;
        if (Vector3.Dot(dirN, fore) < 0f)
            bend = 180f - bend;
        ElbowBend.Add(bend);

        // The animation's arm bends its elbow about -X as made (ArmMover): bending the hand forward and up.
        var wanted = -hingeNow;
        ElbowOff.Add(bendAxis.LengthSquared() > 1e-6f ? DeformMath.AngleDegrees(Vector3.Normalize(bendAxis), Vector3.Normalize(wanted - dirN * Vector3.Dot(wanted, dirN))) : 0f);

        var hand = Hand;
        Palms.Add(HandLookTests.Palm(Body, Side));
        Forearms.Add(Vector3.Normalize(Body.WorldNow($"j_te_{Side}") - Body.WorldNow($"j_ude_b_{Side}")));
        var wantedPalm = Vector3.Zero;
        if (hand.Partner is { } other && hand.Weight > 0.05f)
        {
            var lead = hand.Id < other.Id ? hand : other;
            if (ReferenceEquals(lead.ContactWith, ReferenceEquals(lead, hand) ? other : hand))
                wantedPalm = ReferenceEquals(lead, hand) ? lead.Contact : -lead.Contact;
        }

        Wanted.Add(wantedPalm);
        Weight.Add(hand.Weight);
        Partner.Add(hand.Partner is { } p && hand.Weight > 0.05f ? $"{p.Owner.Label} {(p.Setup.End.EndsWith("_r", StringComparison.Ordinal) ? "R" : "L")}" : "-");
    }

    /// <summary> What one arm did over a run, from frame <paramref name="from"/> on, counting only frames held at least <paramref name="least"/>. </summary>
    public Stats Measure(float fps, int from = 0, float least = 0.5f)
    {
        var s = new Stats { Label = Label };
        var second = Math.Max(1, (int)MathF.Round(fps));
        float B(List<float> shown, List<float> anim, int k) => shown[k] - anim[k];
        var partners = new Dictionary<string, int>();
        for (var k = Math.Max(from, 1); k < Wrist.Count; k++)
        {
            if (Weight[k] < least)
                continue;
            s.Held++;
            partners[Partner[k]] = partners.GetValueOrDefault(Partner[k]) + 1;
            var wrist = B(Wrist, WristAnim, k);
            var fore = B(Forearm, ForearmAnim, k);
            var total = wrist + fore;
            var wring = Wrist[k] - TwistBone[k];
            s.Wrist = MathF.Max(s.Wrist, MathF.Abs(wrist));
            s.Forearm = MathF.Max(s.Forearm, MathF.Abs(fore));
            s.Total = MathF.Max(s.Total, MathF.Abs(total));
            s.Upper = MathF.Max(s.Upper, MathF.Abs(Upper[k]));
            s.Wring = MathF.Max(s.Wring, MathF.Abs(wring));
            s.TwistBone = MathF.Max(s.TwistBone, MathF.Abs(TwistBone[k] - 0f));
            s.FlexPast = MathF.Max(s.FlexPast, MathF.Max(Flex[k] - MathF.Max(70f, FlexAnim[k]), -Flex[k] - MathF.Max(70f, -FlexAnim[k])));
            s.DevPast = MathF.Max(s.DevPast, MathF.Max(Dev[k] - MathF.Max(20f, DevAnim[k]), -Dev[k] - MathF.Max(30f, -DevAnim[k])));
            s.Flex = MathF.Max(s.Flex, MathF.Abs(Flex[k]));
            s.Dev = MathF.Max(s.Dev, MathF.Abs(Dev[k]));
            if (ElbowBend[k] > 25f)
                s.ElbowOff = MathF.Max(s.ElbowOff, ElbowOff[k]);
            if (Weight[k - 1] >= least)
            {
                // Per frame, as at 60 frames a second, beyond what the animation itself turns.
                var scale = fps / 60f;
                var stepW = MathF.Abs(wrist - B(Wrist, WristAnim, k - 1)) * scale;
                var stepF = MathF.Abs(fore - B(Forearm, ForearmAnim, k - 1)) * scale;
                var stepU = MathF.Abs(Upper[k] - Upper[k - 1]) * scale;
                var stepT = MathF.Abs(TwistBone[k] - TwistBone[k - 1]) * scale;
                s.StepWrist = MathF.Max(s.StepWrist, stepW);
                s.StepForearm = MathF.Max(s.StepForearm, stepF);
                s.StepUpper = MathF.Max(s.StepUpper, stepU);
                s.StepTwist = MathF.Max(s.StepTwist, stepT);
                s.Spins += stepW > 30f || stepF > 30f || stepU > 30f ? 1 : 0;
            }

            // Back and forth within a second: how far the roll goes, all told.
            if (k >= second)
            {
                var (lo, hi) = (float.MaxValue, float.MinValue);
                for (var j = k - second; j <= k; j++)
                {
                    var t = B(Wrist, WristAnim, j) + B(Forearm, ForearmAnim, j);
                    (lo, hi) = (MathF.Min(lo, t), MathF.Max(hi, t));
                }

                s.Swing = MathF.Max(s.Swing, hi - lo);
            }

            if (MathF.Abs(total) > 90f)
                s.PastReal++;

            // How the turn is spread along a firmly held arm turned well round: the forearm's part of the whole, and the
            // twist bone's of what is left to the hand.
            if (Weight[k] >= 0.99f && MathF.Abs(total) >= ShareFrom)
            {
                s.Spread++;
                s.ForearmPart = MathF.Min(s.ForearmPart, fore / total);
                if (MathF.Abs(wrist) >= ShareFrom * 0.5f)
                    s.TwistPart = MathF.Min(s.TwistPart, TwistBone[k] / Wrist[k]);
            }
            if (k < ToPartner.Count && float.IsFinite(ToPartner[k]) && Weight[k] > 0.95f)
            {
                s.ToPartner = MathF.Max(s.ToPartner, ToPartner[k]);
                s.Swapped += ToPartner[k] > 90f ? 1 : 0;
                s.Facing = MathF.Min(s.Facing, Facing[k]);
            }
        }

        s.Partners = string.Join(", ", partners.OrderByDescending(p => p.Value).Select(p => $"{p.Key} {100f * p.Value / Math.Max(1, s.Held):F0}%"));
        return s;
    }

    /// <summary> From how far round its forearm a held hand is turned, beyond the animation, in degrees, its arm counts for how the turn is spread (see <see cref="Stats.ForearmPart"/>). </summary>
    public const float ShareFrom = 45f;

    internal sealed class Stats
    {
        public string Label = string.Empty, Partners = string.Empty;
        public int Held, Spins, PastReal, Swapped;

        /// <summary> Over the firmly held frames turned at least <see cref="ShareFrom"/>: how many, the least share of the whole turn the forearm bone took, and the least share of the hand's own turn the twist bone took. </summary>
        public int Spread;
        public float ForearmPart = 1f, TwistPart = 1f;
        public float ToPartner, Facing = 180f;
        public float Wrist, Forearm, Total, Upper, Wring, TwistBone, Flex, Dev, FlexPast, DevPast, ElbowOff, Swing;
        public float StepWrist, StepForearm, StepUpper, StepTwist;

        public override string ToString() => string.Create(CultureInfo.InvariantCulture,
            $"{Label,-12} held {Held,5} [{Partners}]  roll beyond anim: wrist {Wrist,4:F0} forearm {Forearm,4:F0} total {Total,4:F0} upper {Upper,4:F0} | skin wring at wrist {Wring,4:F0} | steps/frame w {StepWrist,3:F0} f {StepForearm,3:F0} u {StepUpper,3:F0} tw {StepTwist,3:F0}, >30: {Spins} | 1s swing {Swing,4:F0} | >90 total {PastReal} fr | wrist flex {Flex,3:F0} dev {Dev,3:F0} past {MathF.Max(0f, FlexPast),3:F0}/{MathF.Max(0f, DevPast),3:F0} | elbow off hinge {ElbowOff,4:F0} | partner's hand off palm {ToPartner,4:F0}, swapped {Swapped} fr, palms facing >= {Facing,4:F0}");
    }
}

/// <summary>
/// Three people in a small circle facing inward: an arm can twist wildly, as if it did not turn properly, with Brio's
/// right hand held by Aria's right hand, a same-side pair, while Brio's other hand hovers by Lina's. These scenes
/// hold one arm in mirror and same-side pairs, face to face and as neighbours in a
/// ring of three, and the whole ring, and measure every held arm with an <see cref="ArmGauge"/>.
/// Run: Entwine.Tests.exe ringtwist [word] [trace] [arm=Brio:r] [frames=600-700] [axes]
/// </summary>
internal static class RingTwistTests
{
    internal sealed record Body(string Name, Vector3 At, float Yaw);

    /// <summary> A hand switched on from a time on, in seconds: body index and side. </summary>
    internal sealed record On(float From, int Body, string Side);

    internal sealed record Scene(string Name, Body[] Bodies, On[] Hands, float Seconds)
    {
        public float Grab { get; init; } = 0.5f;
        public bool TurnAxes { get; init; }

        /// <summary> A body that plays an emote with both arms from 2 s on, and which one (see EmoteTests.Emotes). </summary>
        public int EmoteBody { get; init; } = -1;
        public int Emote { get; init; } = 2;
        public float EmoteSpeed { get; init; } = 0.6f;

        /// <summary> One body starts turned this many degrees (yaw) and turns back to where it stands between two times, in seconds; and how much of the turn it keeps. </summary>
        public (int Body, float Degrees, float From, float To) Turn { get; init; } = (-1, 0f, 0f, 0f);
        public float TurnKept { get; init; }

        /// <summary> Bodies shift where they stand, as people do, by this many metres at the most. </summary>
        public float Shift { get; init; } = 0.02f;
    }

    private static Vector3 Ring(float degrees, float radius) => new Vector3(MathF.Sin(degrees * MathF.PI / 180f), 0f, MathF.Cos(degrees * MathF.PI / 180f)) * radius;

    /// <summary> Three in a ring facing the middle: Aria, then Lina on her right, then Brio on her left. </summary>
    private static Body[] Three(float radius) =>
    [
        new("Aria", Ring(0f, radius), 180f),
        new("Lina", Ring(120f, radius), 300f),
        new("Brio", Ring(240f, radius), 60f),
    ];

    public static List<Scene> Scenes()
    {
        var list = new List<Scene>();

        // Face to face, one pair: mirror (my right in your left) and same side (right in right), at two distances.
        foreach (var gap in new[] { 0.45f, 0.55f })
        {
            var two = new[] { new Body("Aria", Vector3.Zero, 0f), new Body("Brio", new Vector3(0f, 0f, gap), 180f) };
            foreach (var (a, b, kind) in new[] { ("r", "l", "mirror"), ("l", "r", "mirror"), ("r", "r", "same side"), ("l", "l", "same side") })
                list.Add(new Scene(N($"face {gap * 100:F0} cm, {kind}, Aria {a} in Brio {b}"), two, [new(0f, 0, a), new(0f, 1, b)], 12f));
            list.Add(new Scene(N($"face {gap * 100:F0} cm, both hands, as they come"), two, [new(0f, 0, "r"), new(0f, 0, "l"), new(0f, 1, "r"), new(0f, 1, "l")], 12f));

            // Both same-side pairs: left in left first, then right in right.
            list.Add(new Scene(N($"face {gap * 100:F0} cm, both same side, left first"), two, [new(0f, 0, "l"), new(0f, 1, "l"), new(1.5f, 0, "r"), new(1.5f, 1, "r")], 12f));
        }

        // Side by side, the usual look: Aria's right in Brio's left.
        {
            var two = new[] { new Body("Aria", Vector3.Zero, 0f), new Body("Brio", new Vector3(-0.60f, 0f, 0f), 0f) };
            list.Add(new Scene("side by side 60 cm, Aria r in Brio l", two, [new(0f, 0, "r"), new(0f, 1, "l")], 12f));
            list.Add(new Scene("side by side 60 cm, Aria r in Brio l, Brio dances", two, [new(0f, 0, "r"), new(0f, 1, "l")], 12f) { EmoteBody = 1 });
        }

        // Same-side pairs where they are natural: face to face with Brio stepped over so the two right hands (or left)
        // are straight across, as in a handshake; and a ring neighbour with Aria turned toward her.
        foreach (var (a, x) in new[] { ("r", -0.48f), ("l", 0.48f) })
        {
            var two = new[] { new Body("Aria", Vector3.Zero, 0f), new Body("Brio", new Vector3(x, 0f, 0.45f), 180f) };
            list.Add(new Scene(N($"handshake, Aria {a} in Brio {a}"), two, [new(0f, 0, a), new(0f, 1, a)], 12f));
            list.Add(new Scene(N($"handshake, Aria {a} in Brio {a}, Brio dances"), two, [new(0f, 0, a), new(0f, 1, a)], 12f) { EmoteBody = 1 });
        }

        foreach (var kept in new[] { 45f, 60f })
        {
            var ring = Three(0.40f);
            var two = new[] { ring[0], ring[2] };
            list.Add(new Scene(N($"ring 40 cm, neighbours, same side, Aria turned {kept:F0}, Aria r in Brio r"), two, [new(0f, 0, "r"), new(0f, 1, "r")], 12f) { Turn = (0, kept, 0f, 0f), TurnKept = kept });
        }

        // Two neighbours of a ring of three (fronts 120 degrees apart), Brio on Aria's left: every pair of hands.
        foreach (var radius in new[] { 0.40f, 0.48f })
        {
            var ring = Three(radius);
            var two = new[] { ring[0], ring[2] };
            foreach (var (a, b, kind) in new[] { ("l", "r", "mirror"), ("r", "r", "same side"), ("l", "l", "same side, Brio across"), ("r", "l", "both across") })
                list.Add(new Scene(N($"ring {radius * 100:F0} cm, neighbours, {kind}, Aria {a} in Brio {b}"), two, [new(0f, 0, a), new(0f, 1, b)], 12f));
        }

        // The whole ring: every hand free; and a set of pairs taken one after the other.
        foreach (var radius in new[] { 0.40f, 0.48f })
        {
            var ring = Three(radius);
            var all = new List<On>();
            foreach (var body in new[] { 0, 1, 2 })
            {
                foreach (var side in new[] { "r", "l" })
                    all.Add(new On(0f, body, side));
            }

            list.Add(new Scene(N($"ring of three {radius * 100:F0} cm, all hands free"), ring, all.ToArray(), 16f));
            list.Add(new Scene(N($"ring of three {radius * 100:F0} cm, all hands free, Lina dances"), ring, all.ToArray(), 16f) { EmoteBody = 1 });

            // Aria R - Brio R first, then Aria L - Lina L, then Brio L and Lina R free.
            On[] byTurns = [new(0f, 0, "r"), new(0f, 2, "r"), new(1.5f, 0, "l"), new(1.5f, 1, "l"), new(3f, 2, "l"), new(3f, 1, "r")];
            list.Add(new Scene(N($"ring of three {radius * 100:F0} cm, pairs by turns"), ring, byTurns, 16f));
            list.Add(new Scene(N($"ring of three {radius * 100:F0} cm, pairs by turns, Lina dances"), ring, byTurns, 16f) { EmoteBody = 1 });
            list.Add(new Scene(N($"ring of three {radius * 100:F0} cm, pairs by turns, Lina waves slowly"), ring, byTurns, 16f) { EmoteBody = 1, Emote = 1, EmoteSpeed = 0.3f });
        }

        // A same-side pair, led in: Aria starts turned 60 degrees toward Brio, so Brio stands on her right and right
        // takes right as in a handshake; then she turns back to face the middle over two seconds, the hold kept. From
        // 5 s Brio's left and Lina's right are free (a pair that can keep taking and dropping), and from 6 s Aria's
        // left and Lina's left.
        foreach (var radius in new[] { 0.40f, 0.48f })
        {
            var ring = Three(radius);
            On[] led = [new(0f, 0, "r"), new(0f, 2, "r"), new(5f, 2, "l"), new(5f, 1, "r"), new(6f, 0, "l"), new(6f, 1, "l")];
            list.Add(new Scene(N($"same side led in {radius * 100:F0} cm"), ring, led, 18f) { Turn = (0, 60f, 2f, 4f) });
            list.Add(new Scene(N($"same side led in {radius * 100:F0} cm, Lina dances"), ring, led, 18f) { Turn = (0, 60f, 2f, 4f), EmoteBody = 1 });
            foreach (var kept in new[] { 30f, 40f, 50f })
            {
                list.Add(new Scene(N($"same side led in {radius * 100:F0} cm, Aria stays turned {kept:F0}"), ring, led, 18f) { Turn = (0, 60f, 2f, 4f), TurnKept = kept });
                list.Add(new Scene(N($"same side led in {radius * 100:F0} cm, Aria stays turned {kept:F0}, Lina dances"), ring, led, 18f) { Turn = (0, 60f, 2f, 4f), TurnKept = kept, EmoteBody = 1 });
            }
        }

        return list;
    }

    internal sealed class Stage : IDisposable
    {
        public World World = null!;
        public readonly List<FakeCharacter> Bodies = new();
        public readonly List<Member> Members = new();
        public readonly List<Dictionary<string, ArmMover>> Arms = new();
        public readonly List<ArmGauge> Gauges = new();

        public void Dispose()
        {
            foreach (var body in Bodies)
                body.Dispose();
        }
    }

    public static Stage Build(Scene scene)
    {
        var stage = new Stage { World = new World { HandsEnabled = true } };
        foreach (var (b, i) in scene.Bodies.Select((b, i) => (b, i)))
        {
            var body = FakeCharacter.WithSockets(b.At, b.Yaw);
            if (scene.TurnAxes)
                HoldSeatedTests.TurnBoneAxes(body, 11 + i);
            stage.Bodies.Add(body);
            var member = stage.World.Add(body, b.Name);
            member.Setup.Hugs = false;
            foreach (var hand in member.Setup.Hands!)
            {
                hand.GrabDistance = scene.Grab;
                hand.Touch = false;
                hand.Enabled = false;
            }

            stage.Members.Add(member);
            stage.Arms.Add(new Dictionary<string, ArmMover> { ["r"] = new ArmMover(body, "r"), ["l"] = new ArmMover(body, "l") });
        }

        foreach (var (body, i) in stage.Bodies.Select((b, i) => (b, i)))
        {
            foreach (var side in new[] { "r", "l" })
                stage.Gauges.Add(new ArmGauge(body, stage.Members[i], side, $"{scene.Bodies[i].Name} {side.ToUpperInvariant()}"));
        }

        return stage;
    }

    public static void Move(Scene scene, Stage stage, float s)
    {
        for (var i = 0; i < scene.Bodies.Length; i++)
        {
            foreach (var on in scene.Hands)
            {
                if (on.Body == i && s >= on.From)
                    stage.Members[i].Setup.Hands!.First(h => h.End == $"j_te_{on.Side}").Enabled = true;
            }

            var p = 1.3f + 0.7f * i;
            foreach (var side in new[] { "r", "l" })
            {
                if (i == scene.EmoteBody && s > 2f)
                {
                    var into = DeformMath.SmoothStep(2f, 2.5f, s);
                    var e = EmoteTests.Emotes[scene.Emote].Move((s - 2f) * scene.EmoteSpeed + (side == "r" ? 0f : 0.9f));
                    stage.Arms[i][side].Pose(e.Raise * into, e.Outward * into, e.Bend * into, e.Roll * into, e.Flex * into);
                    continue;
                }

                stage.Arms[i][side].Pose(3f * MathF.Sin(s * p), 2f + 2f * MathF.Sin(s * 0.9f + i), 6f + 4f * MathF.Sin(s * 1.1f + p), 5f * MathF.Sin(s * 0.7f + i), 3f * MathF.Sin(s * 1.9f + p));
            }

            var b = scene.Bodies[i];
            var turned = scene.Turn.Body == i ? scene.TurnKept + (scene.Turn.Degrees - scene.TurnKept) * (1f - DeformMath.SmoothStep(scene.Turn.From, scene.Turn.To, s)) : 0f;
            stage.Bodies[i].Place(b.At + new Vector3(scene.Shift * MathF.Sin(s * 0.9f + i), 0f, scene.Shift * 0.8f * MathF.Sin(s * 0.6f + 2f * i)), b.Yaw + turned + 4f * MathF.Sin(s * 0.5f + i), 1f);
        }
    }

    public static Stage Play(Scene scene, float fps = 60f, Action<Stage, int>? eachFrame = null)
    {
        var stage = Build(scene);
        var frames = (int)(scene.Seconds * fps);
        for (var k = 0; k < frames; k++)
        {
            Move(scene, stage, k / fps);
            stage.World.Frame(1f / fps);
            foreach (var g in stage.Gauges)
                g.Sample();
            foreach (var g in stage.Gauges)
            {
                var hand = g.Hand;
                var other = hand.Partner is { } p && hand.Weight > 0.05f ? stage.Gauges.FirstOrDefault(o => ReferenceEquals(o.Hand, p)) : null;
                if (other == null)
                {
                    g.ToPartner.Add(float.NaN);
                    g.Facing.Add(float.NaN);
                    continue;
                }

                Vector3 Centre(ArmGauge a) => (a.Body.WorldNow($"j_te_{a.Side}") + a.Body.WorldNow($"j_naka_a_{a.Side}")) * 0.5f;
                var palm = HandLookTests.Palm(g.Body, g.Side);
                var way = Centre(other) - Centre(g);
                g.ToPartner.Add(way.LengthSquared() > 1e-8f ? DeformMath.AngleDegrees(palm, Vector3.Normalize(way)) : 0f);
                g.Facing.Add(DeformMath.AngleDegrees(palm, HandLookTests.Palm(other.Body, other.Side)));
            }

            eachFrame?.Invoke(stage, k);
        }

        return stage;
    }

    public static string? Arm;
    public static int From = -1, To = -1;

    /// <summary>
    /// What a real arm does, for the checks: the furthest a held wrist is rolled round its forearm from where the forearm
    /// carries the animation's hand, in calm scenes and under a partner's emote; the most the skin at the wrist is wrung;
    /// the least two held palms face each other (180: facing); and how far a calm arm's roll swings within a second
    /// while the one it holds plays an emote. Degrees.
    /// </summary>
    /// <remarks>
    /// With the forearm taking a third of a held hand's roll and the twist bone keeping up with the wrist, the calm scenes
    /// reach a wrist of 83, a wring of 48 and palms facing at 158 at the worst; under an emote a held wrist reaches 115.
    /// Each take and let-go under an emote rolls the calm one's wrist too, so its swing limit stays wide.
    /// </remarks>
    public const float CalmWristMost = 110f, EmoteWristMost = 125f, CalmWringMost = 60f, CalmFacingLeast = 150f, CalmSwingMost = 185f;

    /// <summary>
    /// A firmly held hand turned well round (see <see cref="ArmGauge.ShareFrom"/>): the least share of its whole turn the
    /// forearm bone takes (a third is aimed at), and the least share of what is left to
    /// the hand the twist bone takes (a half is aimed at).
    /// </summary>
    public const float CalmForearmPartLeast = 0.25f, CalmTwistPartLeast = 0.4f;

    /// <summary> What every held arm of a scene did, worst first: for the checks and the probe's summary. </summary>
    internal sealed class Worst
    {
        public string Scene = string.Empty;
        public bool Emote;
        public float Wrist, Wring, Facing = 180f, Swing, CalmSwing, ForearmPart = 1f, TwistPart = 1f;
        public string WristWho = string.Empty, CalmSwingWho = string.Empty;
        public int Spins, Held, Takes, LetGoes, TooFar, Spread;
    }

    internal static Worst Judge(Scene scene, float fps = 60f)
    {
        using var stage = Play(scene, fps);
        var worst = new Worst { Scene = scene.Name, Emote = scene.EmoteBody >= 0 };
        worst.Takes = stage.World.Notes.Count(n => n.Contains(" takes ", StringComparison.Ordinal));
        worst.LetGoes = stage.World.Notes.Count(n => n.Contains(" lets go", StringComparison.Ordinal));
        worst.TooFar = stage.World.Notes.Count(n => n.Contains("turn too far", StringComparison.Ordinal));
        foreach (var g in stage.Gauges)
        {
            var st = g.Measure(fps, from: (int)fps);
            if (st.Held == 0)
                continue;
            worst.Held += st.Held;
            if (st.Wrist > worst.Wrist)
                (worst.Wrist, worst.WristWho) = (st.Wrist, st.Label);
            worst.Wring = MathF.Max(worst.Wring, st.Wring);
            worst.Facing = MathF.Min(worst.Facing, st.Facing);
            worst.Swing = MathF.Max(worst.Swing, st.Swing);
            worst.Spins += st.Spins;
            worst.Spread += st.Spread;
            worst.ForearmPart = MathF.Min(worst.ForearmPart, st.ForearmPart);
            worst.TwistPart = MathF.Min(worst.TwistPart, st.TwistPart);

            // The calm one of a pair under an emote: any arm of a body that does not play it.
            if (scene.EmoteBody >= 0 && !ReferenceEquals(g.Who, stage.Members[scene.EmoteBody]) && st.Swing > worst.CalmSwing)
                (worst.CalmSwing, worst.CalmSwingWho) = (st.Swing, st.Label);
        }

        return worst;
    }

    /// <summary> The scenes held to what a real arm does: wrists, wring, palms facing, swing under a partner's emote, and no spinning. </summary>
    public static void Run(T t)
    {
        var all = Scenes().Select(s => Judge(s)).Where(w => w.Held > 0).ToList();
        var calm = all.Where(w => !w.Emote).ToList();
        var emote = all.Where(w => w.Emote).ToList();
        var wrist = calm.MaxBy(w => w.Wrist)!;
        t.Check(N($"arms: calm holds, no held wrist is rolled further than {CalmWristMost:F0} degrees round its forearm ({wrist.Wrist:F0} at most: {wrist.WristWho} in \"{wrist.Scene}\")"), wrist.Wrist <= CalmWristMost);
        var wring = calm.MaxBy(w => w.Wring)!;
        t.Check(N($"arms: calm holds, the skin at a held wrist is wrung no further than {CalmWringMost:F0} degrees ({wring.Wring:F0} at most, in \"{wring.Scene}\")"), wring.Wring <= CalmWringMost);
        var facing = calm.MinBy(w => w.Facing)!;
        t.Check(N($"arms: calm holds, held palms face each other to within {180f - CalmFacingLeast:F0} degrees ({180f - facing.Facing:F0} off at most, in \"{facing.Scene}\")"), facing.Facing >= CalmFacingLeast);
        var forearm = calm.Where(w => w.Spread > 0).MinBy(w => w.ForearmPart)!;
        t.Check(N($"arms: calm holds, a hand turned {ArmGauge.ShareFrom:F0} degrees and more round its forearm has its forearm turn along by at least {CalmForearmPartLeast:F2} of it ({forearm.ForearmPart:F2} at the least, in \"{forearm.Scene}\"; {calm.Sum(w => w.Spread)} held arm-frames)"),
            forearm.ForearmPart >= CalmForearmPartLeast && calm.Sum(w => w.Spread) > 1000);
        var twist = calm.Where(w => w.Spread > 0).MinBy(w => w.TwistPart)!;
        t.Check(N($"arms: calm holds, the twist bone at the wrist turns along by at least {CalmTwistPartLeast:F2} of what is left to the hand ({twist.TwistPart:F2} at the least, in \"{twist.Scene}\")"),
            twist.TwistPart >= CalmTwistPartLeast);
        var spins = all.Sum(w => w.Spins);
        t.Check(N($"arms: no held arm bone rolls more than 30 degrees in a frame, calm or under an emote ({spins} frames in {all.Count} scenes)"), spins == 0);
        var under = emote.MaxBy(w => w.Wrist)!;
        t.Check(N($"arms: under a partner's emote, no held wrist is rolled further than {EmoteWristMost:F0} degrees ({under.Wrist:F0} at most: {under.WristWho} in \"{under.Scene}\")"), under.Wrist <= EmoteWristMost);
        var swing = emote.MaxBy(w => w.CalmSwing)!;
        t.Check(N($"arms: under a partner's emote, the calm one's wrist swings no further than {CalmSwingMost:F0} degrees within a second ({swing.CalmSwing:F0} at most: {swing.CalmSwingWho} in \"{swing.Scene}\")"), swing.CalmSwing <= CalmSwingMost);

        // Two of the checks for groups (GroupHoldChecks): a still ring of four, and a hand let go of under an emote.
        var still = CircleTests.Play(CircleTests.Scenes().First(r => r.Name.StartsWith("4 still", StringComparison.Ordinal) && r.Count == 4 && MathF.Abs(r.Radius - 0.40f) < 1e-3f && r.Grab == "default"));
        t.Check(N($"arms: wrists in a still ring of four stay within 120 degrees of the animation ({still.MostFar:F0} at most)"), still.MostFar <= 120f);
        var spin = CircleTests.Play(CircleTests.Random(1, 34)[0]);
        t.Check(N($"arms: random ring 34, letting go under an emote does not spin the hand ({spin.MostTravel:F0} degrees within a second at most, {spin.MostFar:F0} from the animation, {spin.Winds} winds)"),
            spin.MostTravel < 180f && spin.MostFar < 180f && spin.Winds == 0);
    }

    /// <summary> "ringtwist summary": one line a scene, and the worst of the calm scenes and of those under an emote. </summary>
    public static void Summary(string? word)
    {
        var all = Scenes().Where(s => word == null || s.Name.Contains(word, StringComparison.OrdinalIgnoreCase)).Select(s => Judge(s)).ToList();
        foreach (var w in all)
            Console.WriteLine(N($"{w.Scene,-64} | wrist {w.Wrist,4:F0} ({w.WristWho,-9}) wring {w.Wring,4:F0} palms facing {w.Facing,4:F0} 1 s swing {w.Swing,4:F0} calm one's {w.CalmSwing,4:F0} | spins {w.Spins} | held {w.Held,5} | {w.Takes} takes, {w.LetGoes} lets go, {w.TooFar} too far | turned well round {w.Spread} fr: forearm part {w.ForearmPart:F2}, twist part {w.TwistPart:F2}"));
        foreach (var (name, set) in new[] { ("calm", all.Where(w => !w.Emote && w.Held > 0).ToList()), ("under an emote", all.Where(w => w.Emote && w.Held > 0).ToList()) })
        {
            if (set.Count > 0)
                Console.WriteLine(N($"{name}: {set.Count} scenes held | worst wrist {set.Max(w => w.Wrist):F0}, wring {set.Max(w => w.Wring):F0}, palms facing at least {set.Min(w => w.Facing):F0}, 1 s swing {set.Max(w => w.Swing):F0}, the calm one's {set.Max(w => w.CalmSwing):F0}, spins {set.Sum(w => w.Spins)}, held frames {set.Sum(w => w.Held)}, takes {set.Sum(w => w.Takes)}, lets go {set.Sum(w => w.LetGoes)}, too far {set.Sum(w => w.TooFar)}, turned well round {set.Sum(w => w.Spread)} fr: forearm part at least {set.Min(w => w.ForearmPart):F2}, twist part at least {set.Min(w => w.TwistPart):F2}"));
        }
    }

    public static void Probe(string? word, bool trace, bool axes)
    {
        foreach (var scene0 in Scenes())
        {
            var scene = axes ? scene0 with { TurnAxes = true } : scene0;
            if (word != null && !scene.Name.Contains(word, StringComparison.OrdinalIgnoreCase))
                continue;

            var timed = new List<string>();
            var seen = 0;
            using var stage = Play(scene, 60f, (st, k) =>
            {
                for (; seen < st.World.Notes.Count; seen++)
                    timed.Add($"{k,5} ({k / 60f:F2} s) {st.World.Notes[seen]}");
            });
            Console.WriteLine($"== {scene.Name}{(axes ? " (bone axes turned)" : string.Empty)}");
            var takes = stage.World.Notes.Count(n => n.Contains(" takes ", StringComparison.Ordinal));
            var lets = stage.World.Notes.Count(n => n.Contains(" lets go", StringComparison.Ordinal));
            var tooFar = stage.World.Notes.Count(n => n.Contains("turn too far", StringComparison.Ordinal));
            Console.WriteLine($"   notes: {takes} takes, {lets} lets go ({tooFar} wrists too far)");
            foreach (var g in stage.Gauges)
            {
                var st = g.Measure(60f, from: 60);
                if (st.Held > 0)
                    Console.WriteLine("   " + st);
            }

            if (trace)
            {
                foreach (var n in timed.Where(n => n.Contains(" takes ", StringComparison.Ordinal) || n.Contains("lets go", StringComparison.Ordinal)).Take(60))
                    Console.WriteLine("      note: " + n);
                foreach (var g in stage.Gauges)
                {
                    if (Arm != null && !g.Label.Replace(" ", ":").Equals(Arm, StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (Arm == null && g.Weight.Max() < 0.5f)
                        continue;
                    Console.WriteLine($"   trace {g.Label}: frame partner weight | wrist(beyond) forearm(beyond) total twistbone upper | flex/dev (anim) | elbow bend off | palm, forearm, palm wanted (world)");
                    for (var k = 0; k < g.Wrist.Count; k++)
                    {
                        var inRange = From >= 0 ? k >= From && k <= To : k % 12 == 0;
                        if (!inRange)
                            continue;
                        var w = g.Wrist[k] - g.WristAnim[k];
                        var f = g.Forearm[k] - g.ForearmAnim[k];
                        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                            $"     {k,5} {g.Partner[k],-10} {g.Weight[k],4:F2} | {g.Wrist[k],6:F0}({w,5:F0}) {g.Forearm[k],5:F0}({f,5:F0}) {w + f,5:F0} {g.TwistBone[k],5:F0} {g.Upper[k],5:F0} | {g.Flex[k],4:F0}/{g.Dev[k],4:F0} ({g.FlexAnim[k],3:F0}/{g.DevAnim[k],3:F0}) | {g.ElbowBend[k],4:F0} {g.ElbowOff[k],4:F0} | {V(g.Palms[k])} {V(g.Forearms[k])} {V(g.Wanted[k])}"));
                    }
                }
            }
        }
    }

    private static string N(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);

    private static string V(Vector3 v) => string.Create(CultureInfo.InvariantCulture, $"({v.X,5:F2},{v.Y,5:F2},{v.Z,5:F2})");
}
