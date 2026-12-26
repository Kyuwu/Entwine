using System;
using System.Collections.Generic;
using System.Numerics;
using Entwine.Deform;
using Entwine.Pairing;

namespace Entwine.Anims;

/// <summary> What the user's own Entwine makes of an animation that a pair sent. </summary>
/// <param name="Adult"> It is for adults. </param>
/// <param name="Holds"> Both bodies stay whole in it, and near the spot it is played at. Otherwise it is played on nobody. </param>
internal readonly record struct AnimLooked(bool Adult, bool Holds);

/// <summary> Looks at how the two move in one that was sent. The sender chooses every number and every word of it, so what they say of it is worth nothing and only what it does counts. </summary>
internal static partial class AnimTogether
{
    /// <summary>
    /// How far the joints from the middle of the body to the end of a limb may be shifted apart all together, in metres on a body whose hips are a metre high, and the same for a tail or a skirt; and how
    /// far from the spot the hips may ever be, in metres. In the 292 for two in the mods here it is 0.96, 1.61 and 3.5 at the most, and nearly always nothing at all: bones turn.
    /// </summary>
    private const float MostStretch = 1.1f, MostHanging = 1.7f, MostOff = 5f;

    /// <summary> By how much the body a movement says it was made on may be larger or smaller than that body is here, as with a skeleton mod; and between what its hips are high when that is not known. </summary>
    private const float MostUnlike = 0.25f, LeastHips = 0.7f, MostHips = 1.6f;

    /// <summary> Everything there is to know of one that was sent before the user is asked. Goes through whole movements: for a worker. </summary>
    /// <param name="apart"> How the two are set apart in it by hand as it begins. </param>
    public static AnimLooked Look(AnimParcel parcel, AnimBody me, AnimBody them, Func<int, ClipBody?> bodyOf, in LineUpOffset apart = default)
        => new(ForAdults(parcel) || parcel.Leading is { } into && ForAdults(into) || ShowsAdult(parcel, me, them, bodyOf, apart),
            Holds(parcel, me, them, bodyOf) && (parcel.Leading is not { } way || Holds(way, me, them, bodyOf)));

    /// <summary> What the two do shows that it is for adults, as it was made or with the two set apart so: two who move a step from each other may do something else once somebody sets them closer. For a
    /// worker. </summary>
    public static bool ShowsAdult(AnimParcel parcel, AnimBody me, AnimBody them, Func<int, ClipBody?> bodyOf, in LineUpOffset apart)
    {
        var (first, second) = (bodyOf(parcel.First.Model) ?? me.Bones, bodyOf(parcel.Second.Model) ?? them.Bones);
        return ToAndFro(parcel, first, second, default) || !Slight(apart) && ToAndFro(parcel, first, second, apart) || parcel.Leading is { } into && ShowsAdult(into, me, them, bodyOf, apart);
    }

    /// <summary> A little closer or turned a little it is the same animation still, in metres and degrees. Looked at once more, two of the 14 everyday ones here are taken for another one by a few centimetres
    /// already: to rock in each other's arms goes that little to and fro. </summary>
    private const float SlightOff = 0.15f, SlightTurn = 20f;

    private static bool Slight(in LineUpOffset apart) => apart.Local.Length() <= SlightOff && MathF.Abs(LineUpOffset.Wrap(apart.Turn)) <= SlightTurn;

    // ---- what it shows ----

    /// <summary> So far a distance has to go back before it has turned round, and so far it has to have gone since the turn before, in metres: less is breathing, and more are steps, as in a dance. </summary>
    private const float Turns = 0.01f, LeastStroke = 0.015f, MostStroke = 0.2f;

    /// <summary> Only what is as near as this counts, in metres; and with so many turns within so many seconds the two go to and fro. </summary>
    private const float Close = 0.7f, Within = 8f;
    private const int Often = 6;

    /// <summary>
    /// Whether the hips of the one go to and fro against the hips or the head of the other for a while, close to them. Everyday ones do not: two who sit, lie or rock in each other's arms move together, and
    /// two who dance do it in steps or further apart. Tried on all in the mods here: of 262 for adults it finds 200, of 14 everyday ones none, two dances among them. The others are as still as a cuddle,
    /// and where neither a name nor a bone says so nothing tells those from one.
    /// </summary>
    private static bool ToAndFro(AnimParcel parcel, ClipBody first, ClipBody second, LineUpOffset apart)
    {
        var (one, two) = (new Figure(parcel.First, first), new Figure(parcel.Second, second));
        var longest = MathF.Max(parcel.First.Duration, parcel.Second.Duration);
        Span<Swing> swings = [new(), new(), new()];
        var (spot, turn) = (new Vector3(0f, 0f, parcel.Opposite ?? 0f), apart.Turning);
        Vector3 Set(Vector3 place) => spot + Vector3.Transform(place - spot, turn) + apart.Local;

        // A short one goes round and round.
        var count = (int)(MathF.Max(longest, 2f * Within) * PerSecond);
        for (var k = 0; k < count; k++)
        {
            var time = k / PerSecond;
            one.At(AnimPlay.TimeOf(parcel.First, longest, time));
            two.At(AnimPlay.TimeOf(parcel.Second, longest, time), parcel.Opposite);
            var (hips, others) = (one.Place(Figure.FirstOfTrunk), Set(two.Place(Figure.FirstOfTrunk)));
            if (swings[0].Rocks(Vector3.Distance(hips, others), time) || swings[1].Rocks(Vector3.Distance(hips, Set(two.Place(Figure.Head))), time) || swings[2].Rocks(Vector3.Distance(others, one.Place(Figure.Head)), time))
                return true;
        }

        return false;
    }

    /// <summary> Moments a second that are looked at. </summary>
    private const float PerSecond = 15f;

    /// <summary> How a distance goes to and fro. </summary>
    private sealed class Swing
    {
        private readonly Queue<float> turns = new();
        private float last = float.NaN, before = float.NaN;
        private int way;

        /// <summary> The next moment of it. True once it has turned round so often in so short a time that it goes to and fro. </summary>
        public bool Rocks(float far, float time)
        {
            if (float.IsNaN(last))
                last = far;
            if (way >= 0 && far >= last || way <= 0 && far <= last)
            {
                // Which way it goes at first is not known before it went a little.
                if (way != 0)
                    last = far;
                else if (MathF.Abs(far - last) > Turns)
                    (before, last, way) = (last, far, far > last ? 1 : -1);
                return false;
            }

            if (MathF.Abs(far - last) < Turns)
                return false;

            var stroke = MathF.Abs(last - before);
            if (stroke is >= LeastStroke and <= MostStroke && MathF.Min(last, before) < Close)
                turns.Enqueue(time);
            (before, last, way) = (last, far, -way);
            while (turns.Count > 0 && time - turns.Peek() > Within)
                turns.Dequeue();
            return turns.Count >= Often;
        }
    }

    // ---- whether the bodies stay whole ----

    /// <summary> Whether both bodies stay whole in it with either part, as the two may swap: by how far each bone can be shifted at any moment, so there is no moment to hide in. </summary>
    private static bool Holds(AnimParcel parcel, AnimBody me, AnimBody them, Func<int, ClipBody?> bodyOf)
    {
        for (var mine = 0; mine < 2; mine++)
        {
            if (Fit(parcel, mine, false, me, them, bodyOf) is not [var one, var two] || !Holds(one, me.Bones, bodyOf) || !Holds(two, them.Bones, bodyOf))
                return false;
        }

        return true;
    }

    private static bool Holds(FittedMotion fitted, ClipBody wearer, Func<int, ClipBody?> bodyOf)
    {
        // Whoever says that the body it was made on is tiny has every shift made larger for this one.
        var motion = fitted.Motion;
        if (bodyOf(motion.Model) is { } made ? MathF.Abs(motion.Height / Figure.HipsAtRest(made) - 1f) > MostUnlike : motion.Height is < LeastHips or > MostHips)
            return false;

        var (shifts, hangs) = (new float[wearer.Names.Length], new bool[wearer.Names.Length]);
        for (var i = 0; i < motion.Count; i++)
        {
            if (wearer.IndexOf(motion.Bone(i)) is >= 0 and var bone)
                (shifts[bone], hangs[bone]) = (motion.Shift(i) * fitted.Grown, Array.IndexOf(BoneMotion.Known, motion.Bone(i)) >= BoneMotion.FirstHanging);
        }

        var (hips, trunk, height) = (wearer.IndexOf("n_hara"), wearer.IndexOf("j_kosi"), Figure.HipsAtRest(wearer));
        var spot = fitted.Put(0f, Vector3.Zero, Quaternion.Identity).At.Length() + MathF.Abs(fitted.Highest);
        if (!(spot + (hips >= 0 ? shifts[hips] : 0f) + (trunk >= 0 ? shifts[trunk] : 0f) <= MostOff))
            return false;

        for (var bone = 0; bone < shifts.Length; bone++)
        {
            var all = 0f;
            for (var b = bone; b >= 0 && b != hips; b = wearer.Parents[b])
                all += shifts[b];
            if (!(all <= (hangs[bone] ? MostHanging : MostStretch) * height))
                return false;
        }

        return true;
    }
}
