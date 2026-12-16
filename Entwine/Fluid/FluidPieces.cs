using System;
using System.Numerics;

namespace Entwine.Fluid;

/// <summary>
/// Turns the drops of <see cref="FluidSim"/> into the shapes the drawers draw: a ball in the air, a rod along a string, and on skin and the floor a patch of
/// film that keeps the drop's volume (lower as it spreads), joined to its nearest neighbour by a strip, with a thin strip where it ran down. So landed cum
/// reads as a wet film with runs, not as spots.
/// </summary>
internal sealed class FluidPieces
{
    /// <summary> How wide a landed drop's patch is as it lands and once settled (times its radius, the settled one times how far it spread), on the floor a little wider. </summary>
    public const float LandedFrom = 1.1f, LandedWider = 1.22f, PoolWider = 1.4f;

    /// <summary>
    /// How much of a drop's volume its patch of film holds. Drops in the air are drawn big so a shot reads as a rope; landed, a quarter of that is about
    /// what a glue mod shows on a body after a whole climax (a dozen millilitres), so landed ropes lie as streaks a few millimetres high, not as heaps.
    /// </summary>
    public const float FilmVolume = 0.5f;

    /// <summary> How far apart two landed drops may be, centre to centre, to be joined by a smear: at most this far, and no more than this many times their size (nearly touching: a smear closes a small gap, it does not draw a bar). </summary>
    public const float BridgeMost = 0.014f, BridgeTimes = 1.3f;

    /// <summary>
    /// How long a string may be drawn: in the air, and lying on skin or the floor once it has landed (a rope from a shot). Landed drops that ran apart
    /// further than that have torn the rope between them: it is no longer drawn as a bar across.
    /// </summary>
    public const float StringInAir = 0.03f, StringLanded = 0.022f;

    /// <summary> How far behind what the scene shows a drop may be and still be seen: on skin (whose shape the plugin only estimates), on the floor, in the air. </summary>
    public const float OnSkinAllowance = 0.02f, OnFloorAllowance = 0.012f, InAirAllowance = 0.003f;

    /// <summary> How wide a drop's run is, as times its patch's half width: where it landed and next to it now; and how high, as times its patch's height. </summary>
    public const float TrailNarrow = 0.2f, TrailWide = 0.36f, TrailLow = 0.05f, TrailHigh = 0.2f;

    private const int Cells = 4096;
    private const float Cell = 0.025f;
    private readonly int[] head = new int[Cells];
    private int[] next = [];

    // Glue models: each drop's own blob (its place in Pieces, -1 for none), and how it is drawn, for the strings and runs after.
    private int[] mainOf = [];
    private (float R, float Flat, Vector4 Tint, Vector3 Normal)[] looks = [];
    private int[] nearest = [];
    private float[] size = [], drop = [];

    /// <summary> The shapes of the last gather. </summary>
    public FluidPiece[] Pieces { get; private set; } = new FluidPiece[1024];

    /// <summary> The drops as shapes; how many there are. <paramref name="shown"/> and <paramref name="colours"/> have one each per look of <see cref="FluidScene"/>. </summary>
    public int Gather(FluidSim sim, ReadOnlySpan<bool> shown, ReadOnlySpan<Vector3> colours)
    {
        var used = sim.Used;
        // Four shapes a drop at most, and the run of up to two thousand drops.
        var most = used * 4 + Math.Min(used, 2000) * (FluidSim.TrailPoints + 1);
        if (Pieces.Length < most)
            Pieces = new FluidPiece[Math.Max(most, Pieces.Length * 2)];
        if (next.Length < used)
            (next, nearest, size, drop) = (new int[Math.Max(used, 1024)], new int[Math.Max(used, 1024)], new float[Math.Max(used, 1024)], new float[Math.Max(used, 1024)]);

        // How big each drop is drawn, and the landed ones in cells for their neighbours.
        Array.Fill(head, -1);
        for (var i = 0; i < used; i++)
        {
            nearest[i] = -1;
            size[i] = 0f;
            var state = sim.State[i];
            var owner = sim.Owner[i];
            if (state == DropState.Free || owner >= shown.Length || !shown[owner])
                continue;

            var fade = Math.Clamp(sim.Fade[i], 0f, 1f);
            var r = sim.Radius[i] * (0.4f + 0.6f * fade) * (0.82f + 0.4f * Hash(i, sim.Generation[i]));
            drop[i] = r;
            if (state != DropState.Air)
            {
                var settle = Math.Clamp(sim.Spread[i].Y, 0f, 1f);
                var wide = MathF.Max(sim.Spread[i].X, 1f) * LandedWider * (state == DropState.Floor ? PoolWider : 1f);
                r *= LandedFrom + (MathF.Max(wide, LandedFrom) - LandedFrom) * settle;
                var c = CellOf(sim.At[i]);
                next[i] = head[c];
                head[c] = i;
            }

            size[i] = r;
        }

        // Each landed drop's nearest neighbour where it lies (the same body, or both on the floor), close enough to run into it.
        for (var i = 0; i < used; i++)
        {
            if (size[i] <= 0f || sim.State[i] == DropState.Air)
                continue;

            var at = sim.At[i];
            var reach = MathF.Min(BridgeMost, BridgeTimes * size[i]);
            var best = reach * reach;
            var (cx, cy, cz) = Coords(at);
            for (var dx = -1; dx <= 1; dx++)
            for (var dy = -1; dy <= 1; dy++)
            for (var dz = -1; dz <= 1; dz++)
            {
                for (var j = head[Hash(cx + dx, cy + dy, cz + dz)]; j >= 0; j = next[j])
                {
                    if (j == i || sim.State[j] != sim.State[i] || (sim.State[i] == DropState.Stuck && sim.Body[j] != sim.Body[i]))
                        continue;

                    var d = Vector3.DistanceSquared(at, sim.At[j]);
                    if (d < best)
                        (best, nearest[i]) = (d, j);
                }
            }
        }

        var count = 0;
        var pieces = Pieces;
        for (var i = 0; i < used; i++)
        {
            var r = size[i];
            if (r <= 0f)
                continue;

            var state = sim.State[i];
            var at = sim.At[i];
            var colour = colours[Math.Min((int)sim.Owner[i], colours.Length - 1)];
            var allowance = state switch
            {
                DropState.Stuck => OnSkinAllowance,
                DropState.Floor => OnFloorAllowance,
                _ => InAirAllowance,
            };
            var tint = new Vector4(colour, allowance);
            var normal = sim.Normal[i];
            var high = Height(i);

            // A string: a rod to the drop it hangs on in the air; a strip of film once both ends have landed in the same place (a rope from a shot).
            if (sim.Linked(i, out var j) && size[j] > 0f)
            {
                var length = Vector3.Distance(at, sim.At[j]);
                var landed = state != DropState.Air && sim.State[j] == state && (state != DropState.Stuck || sim.Body[i] == sim.Body[j]);
                // A landed rope stays where it landed; once its drops run, they run out of it and no bar goes along between them.
                var ran = landed && (sim.TrailCount(i) > 1 || sim.TrailCount(j) > 1);
                if (!ran && length < (landed ? StringLanded : StringInAir) && (landed || state == DropState.Air || sim.State[j] == DropState.Air))
                {
                    if (landed)
                    {
                        pieces[count++] = new FluidPiece
                        {
                            A = new Vector4(at, drop[i] * 0.7f), B = new Vector4(sim.At[j], drop[j] * 0.7f), N = new Vector4(normal, 0f), C = tint,
                            D = new Vector4(FluidPiece.Strip, MathF.Min(high, drop[i] * 0.5f) * 0.6f, MathF.Min(Height(j), drop[j] * 0.5f) * 0.6f, 0f),
                        };
                    }
                    else
                    {
                        var rest = MathF.Max(drop[i] + drop[j], 1e-4f);
                        var thin = Math.Clamp(rest / MathF.Max(length, rest), 0.35f, 1f);
                        pieces[count++] = new FluidPiece
                        {
                            A = new Vector4(at, drop[i] * thin), B = new Vector4(sim.At[j], drop[j] * thin), N = new Vector4(0f, 1f, 0f, 0f), C = tint,
                            D = new Vector4(FluidPiece.Rod, 0f, 0f, 0f),
                        };
                        if (state == DropState.Air)
                            continue;
                    }
                }
            }

            if (state == DropState.Air)
            {
                pieces[count++] = new FluidPiece
                {
                    A = new Vector4(at, r), B = new Vector4(at, r), N = new Vector4(0f, 1f, 0f, 0f), C = tint, D = new Vector4(FluidPiece.Ball, 0f, 0f, 0f),
                };
                continue;
            }

            // Landed: a patch of film, as wide as it has spread and as high as its volume leaves it.
            pieces[count++] = new FluidPiece
            {
                A = new Vector4(at, r), B = new Vector4(at, r), N = new Vector4(normal, 0f), C = tint, D = new Vector4(FluidPiece.Patch, high, 0f, 0f),
            };

            // Joined to its nearest neighbour by a strip (once for each pair), lower than both.
            var k = nearest[i];
            if (k >= 0 && (nearest[k] != i || i < k))
            {
                var neck = 0.5f * MathF.Min(r, size[k]);
                var low = 0.45f * MathF.Min(high, Height(k));
                pieces[count++] = new FluidPiece
                {
                    A = new Vector4(at, neck), B = new Vector4(sim.At[k], neck), N = new Vector4(normal, 0f), C = tint, D = new Vector4(FluidPiece.Strip, low, low, 0f),
                };
            }

            // Its run: a thin strip along the skin it ran over, from where it landed to where it is, narrower and lower the older it is.
            var points = state == DropState.Stuck ? sim.TrailCount(i) : 0;
            if (points == 0 || count + points + 1 > pieces.Length)
                continue;

            var under = at - normal * drop[i] * FluidSim.SitsOut;
            var (prev, prevNormal, prevShare, havePrev) = (Vector3.Zero, normal, 0f, false);
            for (var p = 0; p <= points; p++)
            {
                Vector3 point, facing;
                if (p < points)
                {
                    if (!sim.TrailAt(i, p, out point, out facing))
                    {
                        havePrev = false;
                        continue;
                    }
                }
                else
                {
                    (point, facing) = (under, normal);
                    if (havePrev && Sideways(prev, point, r * 0.5f))
                        break;
                }

                var share = (p + 1f) / (points + 1f);
                var apart = Vector3.Distance(prev, point);
                if (havePrev && apart > 1e-4f && apart < 0.05f)
                {
                    pieces[count++] = new FluidPiece
                    {
                        A = new Vector4(prev, r * (TrailNarrow + (TrailWide - TrailNarrow) * prevShare)),
                        B = new Vector4(point, r * (TrailNarrow + (TrailWide - TrailNarrow) * share)),
                        N = new Vector4(Between(prevNormal, facing), 0f), C = tint,
                        D = new Vector4(FluidPiece.Strip, high * (TrailLow + (TrailHigh - TrailLow) * prevShare), high * (TrailLow + (TrailHigh - TrailLow) * share), 0f),
                    };
                }

                (prev, prevNormal, prevShare, havePrev) = (point, facing, share, true);
            }
        }

        return count;
    }

    /// <summary>
    /// Glue models: how far a drop's blob reaches, as times the drop (its surface then stands where the drop is, and blobs of drops nearer than about two
    /// and a half drops run into one); how flat a landed blob lies on its skin, as it lands and once settled; how thick strings and runs are, as times
    /// the drop they belong to.
    /// </summary>
    public const float GlueReach = 1.75f, GlueFlatFrom = 0.7f, GlueFlatSettled = 0.45f, GlueString = 0.5f, GlueRun = 0.38f;

    /// <summary> Glue models: a string that has landed lies as a flat streak, this much wider than in the air and this flat. </summary>
    public const float GlueStreakWider = 1.5f, GlueStreakFlat = 0.35f;

    /// <summary>
    /// The drops as blobs for the glue drawer, which melts them into one surface of glue in 3D: a ball for each drop (a flat one where it has landed), a
    /// rod along each string and along the skin each landed drop ran over. In the air <see cref="FluidPiece.Ball"/> and <see cref="FluidPiece.Rod"/>;
    /// landed <see cref="FluidPiece.Patch"/> and <see cref="FluidPiece.Strip"/>, flattened along N by N.W. A and B: their ends, W how far each reaches.
    /// A drop in the air that hangs on one that landed (a drip, a bead, the end of a rope) is moved onto the surface drawn with that one (D.W).
    /// </summary>
    public int GatherGlue(FluidSim sim, ReadOnlySpan<bool> shown, ReadOnlySpan<Vector3> colours)
    {
        var used = sim.Used;
        // A blob, a string and a run with its corners cut for every drop.
        var most = used * (2 + 2 * FluidSim.TrailPoints);
        if (Pieces.Length < most)
            Pieces = new FluidPiece[Math.Max(most, Pieces.Length * 2)];
        if (mainOf.Length < used)
            (mainOf, looks) = (new int[Math.Max(used, 1024)], new (float, float, Vector4, Vector3)[Math.Max(used, 1024)]);

        // First every drop's own blob, so each has its place before a string or a drop in the air refers to it.
        var pieces = Pieces;
        var count = 0;
        for (var i = 0; i < used; i++)
        {
            mainOf[i] = -1;
            var state = sim.State[i];
            var owner = sim.Owner[i];
            if (state == DropState.Free || owner >= shown.Length || !shown[owner])
                continue;

            var fade = Math.Clamp(sim.Fade[i], 0f, 1f);
            var r = sim.Radius[i] * (0.4f + 0.6f * fade) * (0.85f + 0.3f * Hash(i, sim.Generation[i]));
            var at = sim.At[i];
            var colour = colours[Math.Min((int)owner, colours.Length - 1)];
            var landed = state != DropState.Air;
            var tint = new Vector4(colour, landed ? (state == DropState.Floor ? OnFloorAllowance : OnSkinAllowance) : InAirAllowance);
            var normal = landed ? sim.Normal[i] : Vector3.UnitY;
            var settled = landed ? Math.Clamp(sim.Spread[i].Y, 0f, 1f) : 0f;
            var flat = landed ? GlueFlatFrom + (GlueFlatSettled - GlueFlatFrom) * settled : 1f;

            // A landed drop spreads as it settles: wider and flatter, about the same glue.
            var reach = r * GlueReach * (landed ? 1f + 0.35f * (MathF.Max(sim.Spread[i].X, 1f) - 1f) * settled : 1f);
            (mainOf[i], looks[i]) = (count, (r, flat, tint, normal));
            pieces[count++] = new FluidPiece
            {
                A = new Vector4(at, reach), B = new Vector4(at, reach), N = new Vector4(normal, flat), C = tint,
                D = new Vector4(landed ? FluidPiece.Patch : FluidPiece.Ball, 0f, 0f, 0f),
            };
        }

        // Then the strings and the runs.
        for (var i = 0; i < used; i++)
        {
            if (mainOf[i] < 0)
                continue;

            var (r, flat, tint, normal) = looks[i];
            var state = sim.State[i];
            var at = sim.At[i];
            var landed = state != DropState.Air;
            // In the air, hanging on a landed drop: moved with that one's blob (1 + its place, 0 for none).
            var anchor = landed ? 0f : AnchorOf(sim, i) + 1f;
            pieces[mainOf[i]].D.W = anchor;
            if (count + 1 + 2 * FluidSim.TrailPoints > pieces.Length)
                break;

            // A string to the drop it hangs on: a rope between them. Between a landed drop and one in the air, it moves with the landed one.
            if (sim.Linked(i, out var j) && sim.State[j] != DropState.Free)
            {
                var length = Vector3.Distance(at, sim.At[j]);
                var both = landed && sim.State[j] == state;
                var ran = both && (sim.TrailCount(i) > 1 || sim.TrailCount(j) > 1);
                if (!ran && length < (both ? StringLanded : StringInAir * 2f))
                {
                    var thin = r * GlueString * GlueReach * (both ? GlueStreakWider : 1f);
                    var moveWith = both ? 0f : landed ? mainOf[i] + 1f : anchor;
                    pieces[count++] = new FluidPiece
                    {
                        A = new Vector4(at, thin), B = new Vector4(sim.At[j], thin), N = new Vector4(normal, both ? GlueStreakFlat : 1f), C = tint,
                        D = new Vector4(both ? FluidPiece.Strip : FluidPiece.Rod, 0f, 0f, moveWith),
                    };
                }
            }

            // Its run: a rope along the skin it ran over, thinner the older, each bit flat on the skin it lies on. The points it ran over are a
            // centimetre or two apart, so its corners are cut, or it reads as bent wire.
            var points = state == DropState.Stuck ? sim.TrailCount(i) : 0;
            var made = 0;
            for (var p = 0; p <= points && points > 0; p++)
            {
                Vector3 point, facing;
                if (p < points)
                {
                    if (!sim.TrailAt(i, p, out point, out facing))
                    {
                        count = Run(pieces, count, made, r, flat, tint);
                        made = 0;
                        continue;
                    }
                }
                else
                {
                    (point, facing) = (at, normal);
                    // A drop handed on sideways along the skin sits beside where its run got to: no bar across to it, its own blob covers the gap.
                    if (made > 0 && Sideways(runAt[made - 1], point, r * GlueReach * 0.5f))
                        break;
                }

                if (made > 0)
                {
                    var apart = Vector3.Distance(runAt[made - 1], point);
                    if (apart <= 1e-4f)
                        continue;

                    // Too far to be one run (the skin it lay on moved apart): a new one from here.
                    if (apart >= 0.05f)
                    {
                        count = Run(pieces, count, made, r, flat, tint);
                        made = 0;
                    }
                }

                (runAt[made], runFacing[made], runShare[made]) = (point, facing, (p + 1f) / (points + 1f));
                made++;
            }

            count = Run(pieces, count, made, r, flat, tint);
        }

        return count;
    }

    // Glue models: the points of the run being drawn, and with its corners cut.
    private readonly Vector3[] runAt = new Vector3[FluidSim.TrailPoints + 1], runFacing = new Vector3[FluidSim.TrailPoints + 1];
    private readonly float[] runShare = new float[FluidSim.TrailPoints + 1];
    private readonly Vector3[] cutAt = new Vector3[2 * FluidSim.TrailPoints + 2], cutFacing = new Vector3[2 * FluidSim.TrailPoints + 2];
    private readonly float[] cutShare = new float[2 * FluidSim.TrailPoints + 2];

    /// <summary>
    /// Glue models: one run as strips along the points in runAt, its ends where they are and each corner cut a quarter of the way along both sides, so it
    /// curves; how many pieces there are then.
    /// </summary>
    private int Run(FluidPiece[] pieces, int count, int made, float r, float flat, Vector4 tint)
    {
        if (made < 2)
            return count;

        var n = 0;
        (cutAt[n], cutFacing[n], cutShare[n]) = (runAt[0], runFacing[0], runShare[0]);
        n++;
        for (var k = 0; k + 1 < made; k++)
        {
            if (k > 0)
                Cut(k, 0.25f);
            if (k + 2 < made)
                Cut(k, 0.75f);
        }

        (cutAt[n], cutFacing[n], cutShare[n]) = (runAt[made - 1], runFacing[made - 1], runShare[made - 1]);
        n++;
        for (var k = 0; k + 1 < n && count < pieces.Length; k++)
        {
            pieces[count++] = new FluidPiece
            {
                A = new Vector4(cutAt[k], r * GlueRun * GlueReach * (0.55f + 0.45f * cutShare[k])),
                B = new Vector4(cutAt[k + 1], r * GlueRun * GlueReach * (0.55f + 0.45f * cutShare[k + 1])),
                N = new Vector4(Between(cutFacing[k], cutFacing[k + 1]), flat * 0.7f), C = tint, D = new Vector4(FluidPiece.Strip, 0f, 0f, 0f),
            };
        }

        return count;

        void Cut(int k, float along)
        {
            cutAt[n] = Vector3.Lerp(runAt[k], runAt[k + 1], along);
            cutFacing[n] = Between(runFacing[k], runFacing[k + 1]);
            cutShare[n] = runShare[k] + (runShare[k + 1] - runShare[k]) * along;
            n++;
        }
    }

    /// <summary> The blob of the landed drop a drop in the air hangs on, through a few drops of a string at most; -1 for none. </summary>
    private int AnchorOf(FluidSim sim, int i)
    {
        var j = i;
        for (var step = 0; step < 4; step++)
        {
            if (!sim.Linked(j, out var k) || sim.State[k] == DropState.Free)
                return -1;

            if (sim.State[k] != DropState.Air)
                return mainOf[k];

            j = k;
        }

        return -1;
    }

    /// <summary> How high a landed drop's dome is in its middle: the drop's volume (times <see cref="FilmVolume"/>) as a dome as wide as its patch. </summary>
    private float Height(int i)
    {
        var (r, wide) = (drop[i], size[i]);
        return wide > 1e-6f ? FilmVolume * (10f / 3f) * r * r * r / (wide * wide) : 0f;
    }

    /// <summary> From one point to the next a run goes sideways or up, further than a little: as the sim keeps runs, they only go down. </summary>
    private static bool Sideways(Vector3 from, Vector3 to, float least)
    {
        var step = to - from;
        var length = step.Length();
        return length > least && -step.Y < 0.3f * length;
    }

    /// <summary> The way two skin points face together; where they face opposite ways (across a fold), the newer one's. </summary>
    private static Vector3 Between(Vector3 older, Vector3 newer)
    {
        var sum = older + newer;
        return sum.LengthSquared() > 0.04f ? Vector3.Normalize(sum) : newer.LengthSquared() > 1e-8f ? Vector3.Normalize(newer) : Vector3.UnitY;
    }

    private static (int X, int Y, int Z) Coords(Vector3 at) => ((int)MathF.Floor(at.X / Cell), (int)MathF.Floor(at.Y / Cell), (int)MathF.Floor(at.Z / Cell));

    private static int CellOf(Vector3 at)
    {
        var (x, y, z) = Coords(at);
        return Hash(x, y, z);
    }

    private static int Hash(int x, int y, int z) => (int)(((uint)(x * 73856093) ^ (uint)(y * 19349663) ^ (uint)(z * 83492791)) % Cells);

    /// <summary> A number from 0 to 1 that stays the same for a drop for as long as it is the same drop. </summary>
    private static float Hash(int slot, int generation)
    {
        var h = (uint)(slot * 374761393) ^ (uint)(generation * 668265263);
        h = (h ^ (h >> 13)) * 1274126177u;
        h ^= h >> 16;
        return (h & 0xFFFFFF) / 16777215f;
    }
}
