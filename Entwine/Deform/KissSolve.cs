using System;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Entwine.Deform;

/// <summary> One of two who kiss, in the upright plane through both: x toward the other, y up, in metres. Everything above its back's lowest bone leans with it. </summary>
internal struct KissBody
{
    /// <summary> The bones its back bends at, lowest first, and how many there are; none: the back is left as it is. </summary>
    public Vector2 A, B, C;
    public int Bones;

    /// <summary> The root of the neck, the head's bone, the middle of the lips and the chin. </summary>
    public Vector2 Neck, Head, Mouth, Chin;

    /// <summary> How far up its face looks, in radians, and how big the face is against a usual one. </summary>
    public float Look, Size;

    /// <summary> How far its hug leans its back toward the other already, in radians: that counts for how far a back goes at the most. </summary>
    public float Leaned;

    /// <summary> Its chest and throat as round shapes, the middle and the radius of each, and how many. They go with the back's two lowest bones. </summary>
    public KissRounds Chest;
    public int Rounds;
}

/// <summary> Room for the round shapes a chest is made of. </summary>
[InlineArray(Length)]
internal struct KissRounds
{
    public const int Length = 4;
    private Vector3 first;
}

/// <summary> How one of two who kiss bends for it, in radians, forward above zero: its back, its neck and its head. </summary>
internal readonly record struct KissBend(float Lean, float Neck, float Head)
{
    /// <summary> Part of the way from this one to another. </summary>
    public KissBend To(KissBend other, float share) => new(Lean + (other.Lean - Lean) * share, Neck + (other.Neck - Neck) * share, Head + (other.Head - Head) * share);

    /// <summary> This one with a share of another on top. </summary>
    public KissBend Plus(KissBend other, float share) => new(Lean + other.Lean * share, Neck + other.Neck * share, Head + other.Head * share);
}

/// <summary> Where two mouths meet and how both bodies get there, worked out for both at once: each back leans, each neck and head bends, as little and as evenly as brings the
/// lips together face to face, with no chin in a chest. It knows nothing of the frame before, so what stands still is answered the same. Pure arithmetic: no game, no window. </summary>
internal static class KissSolve
{
    /// <summary> What each part does without looking forced, in degrees: a back forward and backward, a neck forward and backward, a head forward and backward; and how far
    /// the two faces may look past each other. A neck bent back looks forced soonest, so the taller one does the most. </summary>
    private const float LeanEasy = 18f, BackEasy = 11f, NeckEasy = 14f, NeckBackEasy = 10f, HeadEasy = 15f, HeadBackEasy = 12f, FaceEasy = 5f;

    /// <summary> How far each goes at the most, in degrees: a back forward and backward, a neck forward and backward, a head either way, neck and head together, and a neck one way with
    /// its head the other: that is a kink in one short neck. </summary>
    public const float LeanMost = 54f, BackMost = 20f, NeckMost = 38f, NeckBackMost = 22f, HeadMost = 28f, BothMost = 46f, BothBackMost = 38f, KinkMost = 42f;

    /// <summary> How far a neck and a head go for the last bit beside what was worked out for them, in degrees: easily, and at the most. </summary>
    private const float BesideEasy = 7f, BesideMost = 14f;

    /// <summary> How sharply those last limits hold, in degrees. </summary>
    private const float Firm = 1.5f;

    /// <summary> How far a chin stays off the other's chest, and how much further into each other two chests may come than they stand, in metres on a usual face. </summary>
    private const float ChinClear = 0.018f, ChestsGive = 0.03f;

    /// <summary> How firmly two chests are kept from coming nearer, in metres on a usual face: smaller holds harder; and between which two differences in height one chest is past the other. </summary>
    private const float ChestsFirm = 0.02f, ChestsLevel = 0.12f, ChestsPast = 0.30f;

    /// <summary> How near the lips have to be, in metres on a usual face, for the backs (the heads finish it) and for the heads: smaller holds harder. </summary>
    private const float BacksWithin = 0.004f, HeadsWithin = 0.0008f;

    /// <summary> The search closes in: first the lips need only come this many times as near as in the end, then this many, then all the way. So it goes down the same valley
    /// whatever little changes, and never ends in a twisted answer beside it. </summary>
    public const float First = 12f, Second = 3.5f, All = 1f;

    private const int Parts = 6, Rounds = 24;

    /// <summary> Two who kiss have many ways of standing for it that are all but alike: a neck a little further, a head a little less. How far a part goes toward a better one in a
    /// step is held back as for a spring of this many seconds on a part that does this much easily, in degrees; the lips and what a body cannot do are followed at once. </summary>
    private const float Settles = 0.5f, SettlesEasy = 15f;

    /// <summary> How far above and below its middle a round of a chest still stands out, as a share of its radius. </summary>
    private const float Slope = 1.2f;

    /// <summary> Another answer has to be this much less forced than the one two are in before they change to it. </summary>
    private const float Better = 0.75f;

    /// <summary> Bends both so that their lips are <paramref name="gap"/> apart; <paramref name="left"/> is how far apart they stay past that, in metres. </summary>
    public static (KissBend One, KissBend Two) Solve(in KissBody one, in KissBody two, float gap, out float left)
    {
        var bowed = Guessed(0, one, two, gap, out left, out var cost);
        var arched = Guessed(1, one, two, gap, out var apart, out var forced);
        if (!(forced < cost))
            return bowed;

        left = apart;
        return arched;
    }

    /// <summary> The same for two whose answer of the step before is known, <paramref name="dt"/> seconds on. It goes on from that one, calmly where the choice hardly matters, until
    /// another is clearly less forced: two large chests against each other leave two ways that are all but alike, and a breath would decide between them.
    /// <paramref name="look"/> says which first guess is tried for that this time, below zero none; <paramref name="changed"/> that they go over to another way. </summary>
    public static (KissBend One, KissBend Two) GoOn(in KissBody one, in KissBody two, float gap, (KissBend One, KissBend Two) was, float dt, int look, out float left, out bool changed)
    {
        var still = 1f / (SettlesEasy * DeformMath.RadiansPerDegree * MathF.Sqrt(Math.Clamp(dt, 0.001f, 0.1f) / Settles));
        ReadOnlySpan<float> start = [was.One.Lean, was.One.Neck, was.One.Head, was.Two.Lean, was.Two.Neck, was.Two.Head];
        var best = From(start, one, two, gap, out left, out var cost, Second, still);
        var known = cost < float.MaxValue;
        changed = false;
        if (known && look < 0)
            return best;

        var other = Guessed(Math.Max(look, 0), one, two, gap, out var apart, out var forced);
        changed = !known || forced < cost * Better - 0.5f;
        if (!changed)
            return best;

        left = apart;
        return other;
    }

    /// <summary> An answer from one of two first guesses that go the right way: the higher one bowed and the lower one looking up, the more the further they are apart in height;
    /// or the higher one bowed far with its neck back, the lower one leaning away. From one of the two the best answer is always found. </summary>
    private static (KissBend One, KissBend Two) Guessed(int guess, in KissBody one, in KissBody two, float gap, out float left, out float cost)
    {
        Span<float> start = stackalloc float[Parts];
        var size = MathF.Max(0.5f * (one.Size + two.Size), 1e-2f);
        var bow = Math.Clamp((one.Mouth.Y - two.Mouth.Y) / (0.3f * size), -1f, 1f);
        for (var i = 0; i < 2; i++)
        {
            var (high, at) = (i == 0 ? bow : -bow, i * 3);
            (start[at], start[at + 1], start[at + 2]) = (guess, high > 0f || (high == 0f && i == 0)) switch
            {
                (0, true) => (0.6f * high, 0.4f * high, 0.05f * high),
                (0, false) => (0f, 0.15f * high, 0.25f * high),
                (_, true) => (0.8f, -0.4f, 0f),
                _ => (-0.3f, -0.38f, -0.25f),
            };
        }

        return From(start, one, two, gap, out left, out cost, guess == 0 ? First : All);
    }

    /// <summary> The last bit, from where the leans have brought both bodies: necks and heads go to what was worked out for them, and as little beside it as brings the lips together.
    /// Worked out anew they could go down a valley of their own while a back is still on its way; and until it has <paramref name="come"/>, 0 to 1, no neck stretches for it. </summary>
    public static (KissBend One, KissBend Two) Finish(in KissBody one, in KissBody two, KissBend first, KissBend second, float gap, float come = 1f)
    {
        Span<float> x = [0f, first.Neck, first.Head, 0f, second.Neck, second.Head];
        Span<float> next = stackalloc float[Parts];
        Span<float> normal = stackalloc float[Parts * Parts];
        Span<float> slope = stackalloc float[Parts];
        foreach (var loose in (ReadOnlySpan<float>)[Second, All])
            Down(x, new Problem(one, two, gap, loose, (first, second)), next, normal, slope);
        var (mine, theirs) = (Beside(first, x[1], x[2], come), Beside(second, x[4], x[5], come));
        return float.IsFinite(mine.Neck + mine.Head + theirs.Neck + theirs.Head) ? (mine, theirs) : (first with { Lean = 0f }, second with { Lean = 0f });
    }

    /// <summary> A neck and a head no further beside what was worked out for them than they go for the last bit. </summary>
    private static KissBend Beside(KissBend asked, float neck, float head, float come)
    {
        var most = BesideMost * DeformMath.RadiansPerDegree * Math.Clamp(come, 0f, 1f);
        return new KissBend(0f, asked.Neck + Math.Clamp(neck - asked.Neck, -most, most), asked.Head + Math.Clamp(head - asked.Head, -most, most));
    }

    /// <summary> The search itself, from a first guess of all six angles, closing in from <paramref name="loosest"/> on; how forced the answer is says <paramref name="cost"/>.
    /// With <paramref name="still"/>, per radian, every part is held back by that much from leaving where it starts. </summary>
    internal static (KissBend One, KissBend Two) From(ReadOnlySpan<float> start, in KissBody one, in KissBody two, float gap, out float left, out float cost, float loosest = First, float still = 0f)
    {
        Span<float> x = stackalloc float[Parts];
        start.CopyTo(x);
        Span<float> next = stackalloc float[Parts];
        Span<float> normal = stackalloc float[Parts * Parts];
        Span<float> slope = stackalloc float[Parts];
        cost = 0f;
        foreach (var loose in (ReadOnlySpan<float>)[First, Second, All])
        {
            if (loose <= loosest)
                cost = Down(x, new Problem(one, two, gap, loose) { Start = start, Still = still }, next, normal, slope);
        }

        var plain = new Problem(one, two, gap, All);
        left = plain.Left(x);
        if (still > 0f)
            cost = plain.Cost(x, default, default);
        var (first, second) = (new KissBend(x[0], x[1], x[2]), new KissBend(x[3], x[4], x[5]));
        if (float.IsFinite(first.Lean + first.Neck + first.Head + second.Lean + second.Neck + second.Head + left))
            return (first, second);

        (left, cost) = (float.MaxValue, float.MaxValue);
        return default;
    }

    /// <summary> How far past what a body does at the most an answer goes, in degrees, with how far each back is leaned already: a kiss that asks for that is none to stand for. </summary>
    public static float Strain(KissBend first, KissBend second, float leanedOne = 0f, float leanedTwo = 0f)
    {
        static float Past(float value, float least, float most) => MathF.Max(value / DeformMath.RadiansPerDegree - most, least - value / DeformMath.RadiansPerDegree);
        static float Of(KissBend bend, float leaned) => MathF.Max(MathF.Max(MathF.Max(Past(bend.Lean + leaned, -BackMost, LeanMost), Past(bend.Neck, -NeckBackMost, NeckMost)),
            MathF.Max(Past(bend.Head, -HeadMost, HeadMost), Past(bend.Neck + bend.Head, -BothBackMost, BothMost))), Past(bend.Neck - bend.Head, -KinkMost, KinkMost));
        return MathF.Max(MathF.Max(Of(first, leanedOne), Of(second, leanedTwo)), 0f);
    }

    /// <summary> For the offline checks: how forced an answer is. </summary>
    internal static float CostOf(KissBend first, KissBend second, in KissBody one, in KissBody two, float gap)
        => new Problem(one, two, gap, 1f).Cost([first.Lean, first.Neck, first.Head, second.Lean, second.Neck, second.Head], default, default);

    /// <summary> Goes down from where it stands until nothing gets better; how forced that is. </summary>
    private static float Down(Span<float> x, in Problem problem, Span<float> next, Span<float> normal, Span<float> slope)
    {
        var cost = problem.Cost(x, normal, slope);
        var damp = 1e-3f;
        for (var round = 0; round < Rounds; round++)
        {
            if (!Step(normal, slope, damp, next))
                break;

            var most = 0f;
            for (var i = 0; i < Parts; i++)
                most = MathF.Max(most, MathF.Abs(next[i]));
            var share = most > 0.3f ? 0.3f / most : 1f;
            for (var i = 0; i < Parts; i++)
                next[i] = x[i] + next[i] * share;

            // Only a step that helps is taken; else a more careful one from the same place.
            var then = problem.Cost(next, default, default);
            if (!(then < cost))
            {
                damp *= 8f;
                if (damp > 1e4f)
                    break;
                continue;
            }

            next.CopyTo(x);
            damp = MathF.Max(damp * 0.3f, 1e-6f);
            var done = most * share < 1e-5f || cost - then < 1e-7f * cost;
            cost = problem.Cost(x, normal, slope);
            if (done)
                break;
        }

        return cost;
    }

    /// <summary> Where the parts of a body are once it bends so. </summary>
    public static KissBody Bent(in KissBody body, KissBend bend)
    {
        var bent = body;
        var (low, middle, top) = Shares(body.Bones);
        Vector2 Leaned(Vector2 p, bool chest)
        {
            if (bent.Bones > 2 && !chest)
                p = Turn(p, bent.C, bend.Lean * top);
            if (bent.Bones > 1)
                p = Turn(p, bent.B, bend.Lean * middle);
            return bent.Bones > 0 ? Turn(p, bent.A, bend.Lean * low) : p;
        }

        var (neck, head, mouth, chin) = (Leaned(body.Neck, false), Leaned(body.Head, false), Leaned(body.Mouth, false), Leaned(body.Chin, false));
        (head, mouth, chin) = (Turn(head, neck, bend.Neck), Turn(mouth, neck, bend.Neck), Turn(chin, neck, bend.Neck));
        (mouth, chin) = (Turn(mouth, head, bend.Head), Turn(chin, head, bend.Head));
        for (var i = 0; i < body.Rounds; i++)
        {
            var at = Leaned(new Vector2(body.Chest[i].X, body.Chest[i].Y), true);
            bent.Chest[i] = new Vector3(at, body.Chest[i].Z);
        }

        var second = body.Bones > 0 ? Turn(body.B, body.A, bend.Lean * low) : body.B;
        var third = body.Bones > 1 ? Turn(Turn(body.C, body.B, bend.Lean * middle), body.A, bend.Lean * low) : body.C;
        (bent.Neck, bent.Head, bent.Mouth, bent.Chin, bent.B, bent.C) = (neck, head, mouth, chin, second, third);
        bent.Look = body.Look - bend.Lean - bend.Neck - bend.Head;
        return bent;
    }

    /// <summary> How a lean is shared over the bones of a back, as <see cref="LeanSpine.Share"/> has it for one that bends all along. </summary>
    private static (float Low, float Middle, float Top) Shares(int bones) => bones switch { >= 3 => (0.3f, 0.35f, 0.35f), 2 => (0.45f, 0.55f, 0f), 1 => (1f, 0f, 0f), _ => default };

    /// <summary> A point turned forward about another: what is above it goes toward the other body. </summary>
    private static Vector2 Turn(Vector2 point, Vector2 about, float angle)
    {
        var (sin, cos) = MathF.SinCos(angle);
        var from = point - about;
        return about + new Vector2(from.X * cos + from.Y * sin, from.Y * cos - from.X * sin);
    }

    /// <summary> The next change of all six: the normal equations with a little damping, by elimination. </summary>
    private static bool Step(ReadOnlySpan<float> normal, ReadOnlySpan<float> slope, float damp, Span<float> change)
    {
        Span<float> m = stackalloc float[Parts * Parts];
        normal.CopyTo(m);
        for (var i = 0; i < Parts; i++)
        {
            m[i * Parts + i] += damp * MathF.Max(m[i * Parts + i], 1f);
            change[i] = -slope[i];
        }

        // Cholesky: the matrix is the square of the slopes, so it is never negative.
        for (var i = 0; i < Parts; i++)
        {
            for (var j = 0; j <= i; j++)
            {
                var sum = m[i * Parts + j];
                for (var k = 0; k < j; k++)
                    sum -= m[i * Parts + k] * m[j * Parts + k];
                if (i == j)
                {
                    if (!(sum > 1e-12f))
                        return false;
                    m[i * Parts + i] = MathF.Sqrt(sum);
                }
                else
                {
                    m[i * Parts + j] = sum / m[j * Parts + j];
                }
            }
        }

        for (var i = 0; i < Parts; i++)
        {
            for (var k = 0; k < i; k++)
                change[i] -= m[i * Parts + k] * change[k];
            change[i] /= m[i * Parts + i];
        }

        for (var i = Parts - 1; i >= 0; i--)
        {
            for (var k = i + 1; k < Parts; k++)
                change[i] -= m[k * Parts + i] * change[k];
            change[i] /= m[i * Parts + i];
        }

        return true;
    }

    /// <summary> What there is to be made small: how far apart the lips are, how forced each part is, how far the faces look past each other, chins in chests. </summary>
    private readonly ref struct Problem
    {
        private readonly KissBody one, two;
        private readonly float gap, within, size, loose;
        private readonly bool beside;
        private readonly KissBend aimOne, aimTwo;
        private readonly float chests, press;
        private readonly int foreOne, foreTwo;

        /// <summary> Where the search began, and how firmly each part is held there. </summary>
        public ReadOnlySpan<float> Start { private get; init; }
        public float Still { private get; init; }

        /// <summary> With <paramref name="asked"/> only the last bit: both backs are left as they are, and each neck and head is to stay near that, else near how the body has it. </summary>
        public Problem(in KissBody one, in KissBody two, float gap, float loose, (KissBend One, KissBend Two)? asked = null)
        {
            (this.one, this.two, this.gap, this.loose) = (one, two, gap, loose);
            (beside, (aimOne, aimTwo)) = (asked != null, asked ?? default);
            size = MathF.Max(0.5f * (one.Size + two.Size), 1e-2f);
            within = (beside ? HeadsWithin : BacksWithin) * size * loose;

            // Two chests go by what stands out the furthest of each, as the bodies stand. Those that press on each other already, as in a hug or with large breasts, may go on doing so.
            (foreOne, foreTwo) = (Foremost(one), Foremost(two));
            if (foreOne < 0 || foreTwo < 0)
                return;

            var (mine, theirs) = (one.Chest[foreOne], two.Chest[foreTwo]);
            chests = MathF.Max(mine.X + mine.Z + theirs.X + theirs.Z, 0f) + ChestsGive * size;

            // One well above the other hardly touches it.
            press = (1f - DeformMath.SmoothStep(ChestsLevel * size, ChestsPast * size, MathF.Abs(mine.Y - theirs.Y))) / (ChestsFirm * size * MathF.Sqrt(loose));
        }

        private static int Foremost(in KissBody body)
        {
            var (most, at) = (float.MinValue, -1);
            for (var i = 0; i < body.Rounds; i++)
            {
                if (body.Chest[i].X + body.Chest[i].Z > most)
                    (most, at) = (body.Chest[i].X + body.Chest[i].Z, i);
            }

            return at;
        }

        /// <summary> A point or a shape of the second as the first sees it. </summary>
        private static Vector2 Across(Vector2 theirs) => new(-theirs.X, theirs.Y);

        public float Left(ReadOnlySpan<float> x)
        {
            var (a, b) = (Bent(one, new KissBend(x[0], x[1], x[2])), Bent(two, new KissBend(x[3], x[4], x[5])));
            return Vector2.Distance(a.Mouth + new Vector2(gap, 0f), Across(b.Mouth));
        }

        /// <summary> The sum of the squares; with <paramref name="normal"/> also the normal equations: how it changes with each part. </summary>
        public float Cost(scoped ReadOnlySpan<float> x, Span<float> normal, Span<float> slope)
        {
            var sum = new Squares(normal, slope);
            var (a, b) = (Bent(one, new KissBend(x[0], x[1], x[2])), Bent(two, new KissBend(x[3], x[4], x[5])));
            Span<float> row = stackalloc float[Parts];
            Span<Vector2> mine = stackalloc Vector2[3];
            Span<Vector2> theirs = stackalloc Vector2[3];

            // The lips together: the first's mouth and the gap, against the second's mouth.
            Slopes(a, a.Mouth, 3, mine);
            Slopes(b, b.Mouth, 3, theirs);
            for (var i = 0; i < 3; i++)
                (row[i], row[3 + i]) = (mine[i].X / within, theirs[i].X / within);
            sum.Add((a.Mouth.X + b.Mouth.X + gap) / within, row);
            for (var i = 0; i < 3; i++)
                (row[i], row[3 + i]) = (mine[i].Y / within, -theirs[i].Y / within);
            sum.Add((a.Mouth.Y - b.Mouth.Y) / within, row);

            // The faces look at each other: as far up as the other looks down.
            var face = FaceEasy * DeformMath.RadiansPerDegree;
            row.Fill(-1f / face);
            sum.Add((a.Look + b.Look) / face, row);

            for (var body = 0; body < 2; body++)
            {
                var at = body * 3;
                Alone(ref sum, row, x, at, x[at] >= 0f ? LeanEasy : BackEasy);
                Alone(ref sum, row, x, at + 1, x[at + 1] >= 0f ? NeckEasy : NeckBackEasy);
                Alone(ref sum, row, x, at + 2, x[at + 2] >= 0f ? HeadEasy : HeadBackEasy);
                Within(ref sum, row, x[at] + (body == 0 ? one.Leaned : two.Leaned), -BackMost, LeanMost, at, -1);
                Within(ref sum, row, x[at + 1], -NeckBackMost, NeckMost, at + 1, -1);
                Within(ref sum, row, x[at + 2], -HeadMost, HeadMost, at + 2, -1);
                Within(ref sum, row, x[at + 1] + x[at + 2], -BothBackMost, BothMost, at + 1, at + 2);
                Within(ref sum, row, x[at + 1] - x[at + 2], -KinkMost, KinkMost, at + 1, at + 2, -1f);
            }

            for (var i = 0; i < Parts && Still > 0f; i++)
            {
                row.Clear();
                row[i] = Still;
                sum.Add((x[i] - Start[i]) * Still, row);
            }

            Chins(ref sum, row, mine, theirs, a, b, 0);
            Chins(ref sum, row, mine, theirs, b, a, 3);
            if (!beside)
                ChestToChest(ref sum, row, mine, theirs, a, b);
            return sum.Total;
        }

        /// <summary> A part does what is easy for it, or costs for more. A back that is to be left alone holds firmly. </summary>
        private void Alone(scoped ref Squares sum, scoped Span<float> row, scoped ReadOnlySpan<float> x, int part, float easy)
        {
            var held = beside && part % 3 == 0;
            var each = 1f / ((held ? 0.001f : beside ? BesideEasy : easy) * DeformMath.RadiansPerDegree);
            var aim = part switch { 1 => aimOne.Neck, 2 => aimOne.Head, 4 => aimTwo.Neck, 5 => aimTwo.Head, _ => 0f };
            row.Clear();
            row[part] = each;
            sum.Add((x[part] - aim) * each, row);
        }

        private static void Within(scoped ref Squares sum, scoped Span<float> row, float value, float least, float most, int part, int with, float other = 1f)
        {
            var past = value > most * DeformMath.RadiansPerDegree ? value - most * DeformMath.RadiansPerDegree : value < least * DeformMath.RadiansPerDegree ? value - least * DeformMath.RadiansPerDegree : 0f;
            if (past == 0f)
                return;

            var firm = 1f / (Firm * DeformMath.RadiansPerDegree);
            row.Clear();
            row[part] = firm;
            if (with >= 0)
                row[with] = firm * other;
            sum.Add(past * firm, row);
        }

        /// <summary> The chin of <paramref name="of"/> stays out of the chest of <paramref name="other"/>. </summary>
        private void Chins(scoped ref Squares sum, scoped Span<float> row, scoped Span<Vector2> mine, scoped Span<Vector2> theirs, in KissBody of, in KissBody other, int at)
        {
            // As loosely as the lips meanwhile: a chin that has to go over a throat to get to its place is not to be stopped before it.
            var firm = 1f / (0.004f * size * loose);
            var known = false;
            for (var i = 0; i < other.Rounds; i++)
            {
                // How far out this round of the chest stands at the chin's height, along the ground: it only ever keeps a chin before it, never under or behind.
                var round = other.Chest[i];
                var chin = Across(of.Chin);
                var (high, wide) = (chin.Y - round.Y, MathF.Max(round.Z * Slope * Slope, 1e-3f));
                var into = round.X + round.Z - high * high / wide + ChinClear * size - chin.X;
                if (!(into > 0f))
                    continue;

                if (!known)
                    Slopes(of, of.Chin, 3, mine);
                known = true;
                Slopes(other, new Vector2(round.X, round.Y), 1, theirs);
                var steep = 2f * high / wide;
                row.Clear();
                for (var k = 0; k < 3; k++)
                    row[at + k] = (mine[k].X - steep * mine[k].Y) * firm;
                row[3 - at] = (theirs[0].X + steep * theirs[0].Y) * firm;
                sum.Add(into * firm, row);
            }
        }

        /// <summary> Two chests come no nearer to each other than they are as the bodies stand, and a little: counted by how far both have come forward, which only ever grows
        /// with a lean. By how the shapes lie to each other it would be hardest half way through a bow, and a search could stop short of there with a neck bent for the rest. </summary>
        private void ChestToChest(scoped ref Squares sum, scoped Span<float> row, scoped Span<Vector2> mine, scoped Span<Vector2> theirs, in KissBody a, in KissBody b)
        {
            if (!(press > 0f))
                return;

            var (here, there) = (a.Chest[foreOne], b.Chest[foreTwo]);
            var into = here.X + here.Z + there.X + there.Z - chests;
            if (!(into > 0f))
                return;

            Slopes(a, new Vector2(here.X, here.Y), 1, mine);
            Slopes(b, new Vector2(there.X, there.Y), 1, theirs);
            row.Clear();
            (row[0], row[3]) = (mine[0].X * press, theirs[0].X * press);
            sum.Add(into * press, row);
        }

        /// <summary> How a point of a bent body moves with its back, its neck and its head; a chest's (<paramref name="parts"/> of 1) with the back's two lowest bones alone. </summary>
        private static void Slopes(in KissBody bent, Vector2 point, int parts, Span<Vector2> into)
        {
            static Vector2 About(Vector2 point, Vector2 pivot) => new(point.Y - pivot.Y, pivot.X - point.X);

            var (low, middle, top) = Shares(bent.Bones);
            var lean = Vector2.Zero;
            if (bent.Bones > 0)
                lean += About(point, bent.A) * low;
            if (bent.Bones > 1)
                lean += About(point, bent.B) * middle;
            if (bent.Bones > 2 && parts > 1)
                lean += About(point, bent.C) * top;
            into[0] = lean;
            if (parts > 1)
                (into[1], into[2]) = (About(point, bent.Neck), About(point, bent.Head));
        }
    }

    /// <summary> Adds up squares and, where asked for, how they change with each of the six parts. </summary>
    private ref struct Squares(Span<float> normal, Span<float> slope)
    {
        private readonly Span<float> normal = Cleared(normal), slope = Cleared(slope);
        public float Total;

        private static Span<float> Cleared(Span<float> of)
        {
            of.Clear();
            return of;
        }

        public void Add(float value, scoped ReadOnlySpan<float> row)
        {
            Total += value * value;
            if (normal.IsEmpty)
                return;

            for (var i = 0; i < Parts; i++)
            {
                if (row[i] == 0f)
                    continue;
                slope[i] += row[i] * value;
                for (var j = 0; j < Parts; j++)
                    normal[i * Parts + j] += row[i] * row[j];
            }
        }
    }
}
