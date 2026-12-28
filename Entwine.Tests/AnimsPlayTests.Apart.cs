using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Anims;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> Two who play an animation, set apart by hand (Adjust): that the one is moved by just that and the other not at all, the same whoever is moved and after a swap, and that nobody leaps. </summary>
internal static partial class AnimsPlayTests
{
    private static readonly LineUpOffset SetTo = new(0.05f, -0.12f, 0.07f, 25f);

    /// <summary> The user and somebody else on one spot, played by the layer as in the plugin. </summary>
    private sealed class Two : IDisposable
    {
        public readonly AnimLayer Layer = new();
        public readonly FakeCharacter[] Fakes;
        public readonly Member[] Members;

        /// <summary> The two bodies, and those the two parts were made on: as they begin each has a part that was made on their own. </summary>
        private readonly ClipBody[] bodies, made;
        private readonly float[] sizes;
        private readonly BoneMotion[] parts;
        private readonly float? opposite;
        private int mine;
        private bool iMove;
        private Vector3[] last = [];

        /// <summary> The other one is a companion: the user may move either of the two; and where the user is from the first moment on. </summary>
        public bool Either;
        public LineUpOffset Own;

        /// <summary> The moment at which it stands still outside, and whether it begins there, held (AnimSpots.Out, Held): the user is the one who gives. </summary>
        public double? Out;
        public bool Held;

        /// <summary> The furthest any bone of theirs went in a frame since this was last set to nothing. </summary>
        public float Most;

        public Two(int mine = 0, bool iMove = false, float? opposite = null, float size = 1f, float other = 1f)
        {
            (this.mine, this.iMove, this.opposite) = (mine, iMove, opposite);
            (bodies, sizes) = ([Person(), Person(1.06f, 101)], [size, other]);
            made = mine == 0 ? bodies : [bodies[1], bodies[0]];
            parts = [Sits(made[0], 2f, 0.4f, off: new Vector3(0f, 0f, -0.15f)), Sits(made[1], 3f, 0.3f, round: opposite == null ? MathF.PI : 0f, off: new Vector3(0.02f, 0f, 0.15f))];
            Fakes = [Fake(bodies[0], size, new Vector3(3f, 0.2f, -2f), 40f), Fake(bodies[1], other, new Vector3(3f, 0.2f, -2f), 40f)];
            Members = [.. Fakes.Select((_, i) => new Member(new CharacterSetup { Name = $"{i}" }, $"{i}") { Editor = new PoseEditor(i, (ulong)i + 1), Race = bodies[i].Model, IsLocal = i == 0 })];
        }

        public void Begin(LineUpOffset apart = default, bool goesOn = false)
        {
            var roles = new AnimRole[2];
            (roles[mine], roles[1 - mine]) = (new AnimRole(parts[mine], made[mine], bodies[0], sizes[0]), new AnimRole(parts[1 - mine], made[1 - mine], bodies[1], sizes[1]));
            var cast = FittedMotion.For(roles, opposite, iMove ? 1 - mine : mine)!;
            Layer.Begin([cast[mine], cast[1 - mine]], ["0", "1"], [.. bodies.Select((b, i) => new AnimBody(b, sizes[i], true))], goesOn, spots: new AnimSpots(mine, iMove, apart, Either, Own, goesOn ? null : Out, Held, Out != null && !goesOn ? "0" : null));
        }

        public void Swap()
        {
            mine = 1 - mine;
            Begin(goesOn: true);
        }

        public unsafe void Frame(float dt = 1f / 60f, bool anew = false)
        {
            for (var i = 0; i < 2; i++)
            {
                Fakes[i].ResetPose();
                if (anew)
                    Members[i].Editor = new PoseEditor(i, (ulong)i + 1);
                Members[i].Editor!.Begin(Fakes[i].Skel);
            }

            Layer.Frame(Members, dt);
            foreach (var member in Members)
                member.Editor!.End();
            var now = Bones(0).Concat(Bones(1)).ToArray();
            Most = last.Length == 0 ? 0f : MathF.Max(Most, now.Zip(last, Vector3.Distance).Max());
            last = now;
        }

        public Two Run(float seconds)
        {
            for (var k = 0; k < (int)MathF.Round(seconds * 60f); k++)
                Frame();
            return this;
        }

        /// <summary> Every bone of the body; the root and what hangs on it alone stay on the spot. </summary>
        public Vector3[] Bones(int who) => [.. Fakes[who].Partials[0].Bones.Where(b => b.Name is not ("n_root" or "n_throw" or "n_hara_noanim_trans")).Select(b => Fakes[who].WorldNow(b.Name))];

        /// <summary> Every bone of the other one as the user's own hips have it: how the two are to each other, wherever they are. </summary>
        public Vector3[] Seen()
        {
            var at = Fakes[0].WorldNow("n_hara");
            var turn = Quaternion.Conjugate(Quaternion.Normalize(Quaternion.CreateFromAxisAngle(Vector3.UnitY, 40f * MathF.PI / 180f) * Fakes[0].Now("n_hara", 0).Rot));
            return [.. Bones(1).Select(p => Vector3.Transform(p - at, turn))];
        }

        public void Dispose()
        {
            foreach (var fake in Fakes)
                fake.Dispose();
        }
    }

    private static float Off(IReadOnlyList<Vector3> a, IReadOnlyList<Vector3> b) => a.Zip(b, Vector3.Distance).Max();

    private static void Apart(T t)
    {
        ApartExactly(t);
        ApartSoftly(t);
        ApartNumbers(t);
        ApartEither(t);
        ApartEitherNumbers(t);
    }

    /// <summary> With a companion the arrows move the one or the other, and only that one goes. </summary>
    private static void ApartEither(T t)
    {
        var facing = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 40f * MathF.PI / 180f);
        var spot = new Vector3(3f, 0.2f, -2f);

        // Level, for a tail that lies on the floor does so wherever the body is.
        var goes = SetTo with { Up = 0f };
        foreach (var opposite in new float?[] { null, 0.8f })
        {
            var (moved, stays, chosen, twice) = (0f, 0f, 0f, 0f);
            foreach (var mine in new[] { 0, 1 })
            foreach (var (size, other) in new[] { (1f, 1f), (0.95f, 1.08f) })
            {
                using var with = new Two(mine, false, opposite, size, other) { Either = true };
                using var without = new Two(mine, false, opposite, size, other);
                with.Begin();
                without.Begin();
                with.Run(0.5f);
                without.Run(0.5f);
                var apart = with.Layer.Apart;
                var took = apart.Choose(true) && !apart.Choose(true);
                with.Frame();
                without.Frame();
                chosen = MathF.Max(chosen, MathF.Max(Off(with.Bones(0), without.Bones(0)), Off(with.Bones(1), without.Bones(1))));

                // Where the user is to go by the numbers of the other one, who sees them: that frame is the other one's, a half turn round when they stand opposite each other.
                took &= apart.Place(apart.Rows.With(LineUpAxis.Forward, goes.Forward)) && apart.Place(apart.Rows.With(LineUpAxis.Right, goes.Right)) && apart.Place(apart.Rows.With(LineUpAxis.Turn, goes.Turn));
                with.Run(1f);
                without.Run(1f);
                Vector3[] Moved(Vector3[] bones, LineUpOffset by) => [.. bones.Select(p => spot + Vector3.Transform(Vector3.Transform(Vector3.Transform(p - spot, Quaternion.Conjugate(facing)), by.Turning) + by.Local, facing))];
                (moved, stays) = (MathF.Max(moved, took ? Off(with.Bones(0), Moved(without.Bones(0), apart.Own)) : 1f), MathF.Max(stays, Off(with.Bones(1), without.Bones(1))));
                var across = apart.Own.Local with { Y = 0f };
                var way = opposite == null ? 1f : -1f;
                moved = MathF.Max(moved, MathF.Abs(across.Z - way * goes.Forward) + MathF.Abs(across.X + way * goes.Right));

                // And then the other one, with the user moved: the user stays there, and that one goes on from where it was.
                var (user, was) = (apart.Own, with.Bones(1));
                took = apart.Choose(false) && apart.Nudge(LineUpAxis.Turn, 1, LineUpStep.Small) && apart.Nudge(LineUpAxis.Turn, -1, LineUpStep.Small);
                with.Run(2f);
                without.Run(2f);
                twice = MathF.Max(twice, took && apart.Own == user ? MathF.Max(Off(with.Bones(0), Moved(without.Bones(0), user)), Off(with.Bones(1), without.Bones(1))) : 1f);
            }

            var how = opposite == null ? "on one spot" : "opposite each other";
            t.Check($"apart with a companion, {how}: choosing who moves moves nobody ({chosen * 1000f:F2} mm); moved themselves every bone of the user is just that far off ({moved * 1000f:F2} mm out), and the other one does not move at all ({stays * 1000f:F2} mm)",
                chosen < 1e-5f && moved < 1.2e-3f && stays < 1e-5f);
            t.Check($"apart with a companion, {how}: and the other one after that, a click there and back: both are where they were ({twice * 1000f:F2} mm)", twice < 1.5e-3f);
        }

        // Up and down for both together, as on a chair that is too high for them: they are to each other as the animation has them.
        using var both = new Two { Either = true };
        both.Begin();
        both.Run(0.5f);
        var set = both.Layer.Apart;
        for (var k = 0; k < 6; k++)
            set.Nudge(LineUpAxis.Up, 1, LineUpStep.Small);
        set.Choose(true);
        var below = set.Rows;
        for (var k = 0; k < 6; k++)
            set.Nudge(LineUpAxis.Up, 1, LineUpStep.Small);
        both.Run(0.5f);
        t.Check($"apart with a companion: both 6 cm up, one after the other. The user was 6 cm down from the other one's view ({below}) and is level now ({set.Rows}); neither is where the animation has them, so there is something to reset",
            below.Near(new LineUpOffset(0f, 0f, -0.06f, 0f)) && set.Rows.Near(LineUpOffset.Zero) && set.Own.Near(new LineUpOffset(0f, 0f, 0.06f, 0f)) && set.Shown.Near(new LineUpOffset(0f, 0f, 0.06f, 0f)) && set.Back() && set.Own == LineUpOffset.Zero && !set.Back());

        // It goes on with the parts swapped: the user stays where they were put, and the two parts are to each other as before. And one that begins with it has it from the first moment.
        using var swapped = new Two { Either = true, Own = new LineUpOffset(0.1f, 0f, 0.05f, 10f) };
        swapped.Begin(goes);
        var atOnce = swapped.Layer.Apart.ShownOf(user: true).Near(swapped.Own) && swapped.Layer.Apart.Kept.Near(goes);
        swapped.Run(1f);
        var (kept, me) = (swapped.Layer.Apart.Kept, swapped.Layer.Apart.Own);
        swapped.Most = 0f;
        swapped.Swap();
        swapped.Run(1f);
        t.Check($"apart with a companion: one that begins with the user set off has it from the first moment; swapped, the user is still set off as they were ({swapped.Layer.Apart.Own}) and the parts are to each other as before; nobody leaps ({swapped.Most * 1000f:F0} mm in a frame)",
            atOnce && swapped.Layer.Apart.Own == me && swapped.Layer.Apart.Kept == kept && swapped.Most < 0.13f);

        // With a pair there is nothing to choose, and what was the user's own with a companion is nothing there.
        using var pair = new Two { Own = new LineUpOffset(0.1f, 0f, 0f, 0f) };
        pair.Begin();
        t.Check("apart: with a pair nobody is to choose who moves, and the user is where the animation has them", !pair.Layer.Apart.Chooses && !pair.Layer.Apart.Choose(true) && !pair.Layer.Apart.MoveMe && pair.Layer.Apart.Own == LineUpOffset.Zero && pair.Layer.Apart.ShownOf(user: true) == LineUpOffset.Zero);

        // The way there is soft for the user too, in clicks and in a leap.
        using var soft = new Two { Either = true };
        soft.Begin();
        soft.Run(1f);
        soft.Most = 0f;
        soft.Run(1f);
        var plain = soft.Most;
        soft.Most = 0f;
        soft.Layer.Apart.Choose(true);
        for (var k = 0; k < 5; k++)
        {
            soft.Layer.Apart.Nudge(LineUpAxis.Forward, 1, LineUpStep.Small);
            soft.Run(0.125f);
        }

        var clicks = soft.Most;
        soft.Most = 0f;
        soft.Layer.Apart.Place(soft.Layer.Apart.Rows.With(LineUpAxis.Turn, 180f));
        soft.Run(0.5f);
        var round = soft.Most;
        soft.Most = 0f;
        soft.Layer.Apart.Back();
        soft.Run(0.5f);
        t.Check($"apart with a companion: the user goes softly ({(clicks - plain) * 1000f:F1} mm more in a frame for clicks, {round * 1000f:F0} for half round, {soft.Most * 1000f:F0} back), and Reset is nothing at all",
            clicks - plain < 0.004f && round < 0.32f && soft.Most < 0.32f && soft.Layer.Apart.ShownOf(user: true) == LineUpOffset.Zero);
    }

    private static void ApartEitherNumbers(T t)
    {
        var random = new Random(27);
        float Some(float most) => (random.NextSingle() * 2f - 1f) * most;
        var there = true;
        for (var k = 0; k < 2000; k++)
        {
            var far = k % 2 == 0 ? 0f : 0.9f;
            var (own, view) = (AnimApart.Within(new LineUpOffset(Some(1f), Some(1f), Some(0.5f), Some(180f))), AnimApart.Within(new LineUpOffset(Some(1f), Some(1f), Some(0.5f), Some(180f))));
            there &= AnimApart.Against(AnimApart.Along(own, view, far), view, far).Near(own) && AnimApart.Along(LineUpOffset.Zero, view, far) == view;
        }

        t.Check("apart with a companion: the two gone along as one piece and counted back is where the user was", there);

        // Any presses in any order: only the one the arrows move goes, neither goes too far, and what the arrows say of their edges is so.
        var (drift, out1, wrong, edges, presses) = (0f, 0f, 0, 0, 0);
        foreach (var far in new[] { 0f, 0.8f })
        foreach (var mine in new[] { 0, 1 })
        {
            for (var run = 0; run < 12; run++)
            {
                var apart = new AnimApart();
                apart.Begin(new AnimSpots(mine, false, default, Either: true), far);
                for (var k = 0; k < 200; k++, presses++)
                {
                    if (random.Next(5) == 0)
                    {
                        var (me, it) = (apart.Own, AnimApart.Along(apart.Own, apart.View, far));
                        apart.Choose(!apart.MoveMe);
                        wrong += apart.Own == me && AnimApart.Along(apart.Own, apart.View, far) == it ? 0 : 1;
                        continue;
                    }

                    var axis = (LineUpAxis)random.Next(4);
                    var (user, other) = (apart.Own, AnimApart.Along(apart.Own, apart.View, far));
                    var (least, most) = apart.RangeOf(axis);
                    wrong += least <= most ? 0 : 1;
                    if (random.Next(3) == 0 && axis != LineUpAxis.Turn && !apart.Opposite)
                    {
                        // To the edge, and no further.
                        var way = random.Next(2) == 0;
                        apart.Place(apart.Rows.With(axis, way ? most : least));
                        edges++;
                        wrong += MathF.Abs(apart.Rows.Of(axis) - (way ? most : least)) < 1.5e-3f ? 0 : 1;
                        var before = apart.Rows;
                        apart.Nudge(axis, way ? 1 : -1, LineUpStep.Big);

                        // At the rim of the round a hair to the one side leaves a little room to the other: that much, and no step.
                        wrong += Vector3.Distance(before.Local, apart.Rows.Local) < 0.04f ? 0 : 1;
                    }
                    else
                    {
                        apart.Nudge(axis, random.Next(2) * 2 - 1, (LineUpStep)random.Next(3));
                    }

                    drift = MathF.Max(drift, apart.MoveMe ? Vector3.Distance(AnimApart.Along(apart.Own, apart.View, far).Local, other.Local) : Vector3.Distance(apart.Own.Local, user.Local));
                    out1 = MathF.Max(out1, MathF.Max(Vector3.Distance(apart.Own.Local, AnimApart.Within(apart.Own).Local), Vector3.Distance(apart.Kept.Local, AnimApart.Within(apart.Kept).Local)));
                }
            }
        }

        t.Check($"apart with a companion, {presses} presses in any order: the one the arrows do not move never goes ({drift * 1000f:F3} mm), nobody goes past a metre ({out1 * 1000f:F2} mm over), and all {edges} edges are where the arrows say ({wrong} not so)",
            drift < 1e-3f && out1 < 2e-3f && wrong == 0);

        // Dragged for a long time the other one is where it was, to a hair: it is not worked out anew from rounded numbers each time.
        var drag = new AnimApart();
        drag.Begin(new AnimSpots(0, false, new LineUpOffset(0.123f, -0.057f, 0.031f, 23.4f), Either: true, Own: new LineUpOffset(0.05f, 0.02f, 0f, -7.7f)), 0f);
        drag.Step(1f);
        var at = drag.Shown;
        drag.Choose(true);
        for (var k = 0; k < 6000; k++)
        {
            drag.Place(drag.Rows with { Forward = 0.2f * MathF.Sin(k * 0.01f), Right = 0.2f * MathF.Cos(k * 0.013f), Turn = 30f * MathF.Sin(k * 0.007f) });
            drag.Step(1f / 60f);
        }

        t.Check($"apart with a companion: the user dragged about for 6000 frames leaves the other one to the last digit where it was ({at} and {drag.Shown})", drag.Shown == at && drag.Own != LineUpOffset.Zero);
        t.Check("apart with a companion: no number moves nobody", !drag.Place(new LineUpOffset(0f, float.NaN, 0f, 0f)));

        // The settings keep where the user was as well, also with the two as the animation has them to each other; and what an Entwine from before wrote reads as nothing of it.
        List<AnimSetApart> list = [new() { Id = "me", MeUp = 0.06f }, new() { Id = "none" }, new() { Id = "odd", MeAhead = float.NaN }];
        AnimSetApart.Tidy(list);
        var written = System.Text.Json.JsonSerializer.Serialize(new AnimSetApart { Id = "x", Ahead = 0.1f, MeRight = -0.2f, MeTurn = 12f });
        var read = System.Text.Json.JsonSerializer.Deserialize<AnimSetApart>(written)!;
        var older = System.Text.Json.JsonSerializer.Deserialize<AnimSetApart>("{\"Id\":\"x\",\"Ahead\":0.1}")!;
        t.Check("apart with a companion: the settings keep where the user was, and read those from before", list is [{ Id: "me" }] && read.Me().Near(new LineUpOffset(0f, -0.2f, 0f, 12f)) && read.Offset().Near(new LineUpOffset(0.1f, 0f, 0f, 0f)) && older.Me() == LineUpOffset.Zero);
    }

    private static void ApartExactly(T t)
    {
        var facing = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 40f * MathF.PI / 180f);
        var spot = new Vector3(3f, 0.2f, -2f);

        // Beside one that is the same but for this: the other one by just that much against the spot, and the user not at all.
        var (stays, moved) = (0f, 0f);
        foreach (var (size, other) in new[] { (1f, 1f), (0.95f, 1.08f) })
        {
            using var with = new Two(size: size, other: other);
            using var without = new Two(size: size, other: other);
            with.Begin();
            without.Begin();
            with.Run(0.5f);
            var took = with.Layer.Apart.Place(SetTo);
            with.Run(1f);
            without.Run(1.5f);
            var expected = without.Bones(1).Select(p => spot + Vector3.Transform(Vector3.Transform(Vector3.Transform(p - spot, Quaternion.Conjugate(facing)), SetTo.Turning) + SetTo.Local, facing)).ToArray();
            (stays, moved) = (MathF.Max(stays, Off(with.Bones(0), without.Bones(0))), MathF.Max(moved, took ? Off(with.Bones(1), expected) : 1f));
        }

        t.Check($"apart: set off by hand every bone of the other one is just that far off, also where they are drawn larger ({moved * 1000f:F2} mm out), and the user moves by nothing ({stays * 1000f:F2} mm)", moved < 5e-4f && stays == 0f);

        // The same to each other whichever of the two is moved, on one spot and opposite each other. Level, for a tail that lies on the floor does so wherever the body is.
        foreach (var opposite in new float?[] { null, 0.8f })
        {
            var most = 0f;
            foreach (var mine in new[] { 0, 1 })
            {
                using var they = new Two(mine, false, opposite);
                using var me = new Two(mine, true, opposite);
                foreach (var two in new[] { they, me })
                {
                    two.Begin();
                    two.Layer.Apart.Place(SetTo with { Up = 0f });
                    two.Run(1.5f);
                }

                most = MathF.Max(most, Off(they.Seen(), me.Seen()));
            }

            t.Check($"apart: {(opposite == null ? "on one spot" : "opposite each other")} the two are the same to each other whichever of them is moved ({most * 1000f:F2} mm out)", most < 5e-4f);
        }

        // A swap: the second part stays as far from the first.
        using var before = new Two();
        before.Begin();
        before.Layer.Apart.Place(SetTo);
        before.Run(1f);
        var (kept, seen) = (before.Layer.Apart.Kept, before.Layer.Apart.View);
        before.Most = 0f;
        before.Swap();
        before.Run(1f);
        var leap = before.Most;
        using var begun = new Two();
        begun.Begin();
        begun.Swap();
        begun.Layer.Apart.Begin(new AnimSpots(1, false, kept), 0f);
        begun.Run(2f);
        t.Check($"apart: after a swap the second part is as far from the first as before, so the user sees it the other way round, and as if it had begun so; nobody leaps ({leap * 1000f:F0} mm in a frame)",
            before.Layer.Apart.Kept == kept && kept.Near(SetTo) && seen.Near(SetTo) && before.Layer.Apart.View.Near(SetTo.Inverse()) && Off(before.Bones(1), begun.Bones(1)) < 1e-3f && leap < 0.12f);
    }

    private static void ApartSoftly(T t)
    {
        using var two = new Two();
        two.Begin();
        two.Run(1f);
        two.Most = 0f;
        two.Run(1f);
        var plain = two.Most;
        var apart = two.Layer.Apart;
        two.Most = 0f;
        for (var k = 0; k < 5; k++)
        {
            apart.Nudge(LineUpAxis.Forward, 1, LineUpStep.Small);
            two.Run(0.125f);
        }

        t.Check($"apart: the arrows are followed softly ({(two.Most - plain) * 1000f:F1} mm more in a frame), and five clicks are 5 cm", apart.View == new LineUpOffset(0.05f, 0f, 0f, 0f) && two.Most - plain < 0.004f);

        two.Most = 0f;
        apart.Place(apart.View.With(LineUpAxis.Turn, 180f));
        two.Run(0.5f);
        var round = two.Most;
        two.Most = 0f;
        var back = apart.Back();
        two.Run(0.5f);
        t.Check($"apart: half round and Reset take their time ({round * 1000f:F0} and {two.Most * 1000f:F0} mm in a frame), and Reset is nothing at all", back && !apart.Back() && apart.Kept == LineUpOffset.Zero && apart.Shown == LineUpOffset.Zero && round < 0.32f && two.Most < 0.32f);

        // From the first frame on: it comes in as softly as without, and ends as softly.
        var atOnce = true;
        float Comes(LineUpOffset at, out Two one)
        {
            one = new Two();
            one.Run(0.2f);
            one.Begin(at);
            atOnce &= one.Layer.Apart.Shown.Near(at);
            one.Run(0.6f);
            return one.Most;
        }

        var (without, with) = (Comes(default, out var a), Comes(SetTo, out var b));
        b.Most = 0f;
        var there = b.Layer.Apart.Shown;
        b.Frame(anew: true);
        var anew = b.Most;
        b.Most = 0f;
        b.Layer.Stop();
        b.Run(1f);
        t.Check($"apart: one that is kept so counts from the first moment, and the way in is as soft ({with * 1000f:F0} mm in a frame, {without * 1000f:F0} without); drawn anew they are where they were ({anew * 1000f:F0} mm), and it ends softly ({b.Most * 1000f:F0} mm)",
            atOnce && there.Near(SetTo) && with < without + 0.02f && anew < 0.03f && b.Most < without + 0.02f && b.Fakes.All(f => f.PoseIsUntouched(out _)));
        a.Dispose();
        b.Dispose();
    }

    private static void ApartNumbers(T t)
    {
        var random = new Random(4);
        float Some(float most) => (random.NextSingle() * 2f - 1f) * most;
        var (back, within) = (true, true);
        for (var k = 0; k < 2000; k++)
        {
            var one = AnimApart.Within(new LineUpOffset(Some(1.4f), Some(1.4f), Some(0.8f), Some(400f)));
            back &= AnimApart.Other(AnimApart.Other(one, 0f), 0f).Near(one) && AnimApart.Other(AnimApart.Other(one, 0.9f), 0.9f).Near(one) && AnimApart.Other(one, 0f).Near(one.Inverse());
            within &= MathF.Sqrt(one.Forward * one.Forward + one.Right * one.Right) <= 1.0001f && MathF.Abs(one.Up) <= 0.5f && one.Turn is > -180f and <= 180f;
        }

        t.Check("apart: seen from the other one and back again it is the same", back);
        t.Check("apart: a metre whichever way and half a metre up or down at the most, and nothing for no number", within && AnimApart.Within(new LineUpOffset(float.NaN, 0f, 0f, 0f)) == LineUpOffset.Zero && AnimApart.Within(new LineUpOffset(3f, 4f, -9f, 0f)).Near(new LineUpOffset(0.6f, 0.8f, -0.5f, 0f)));

        var apart = new AnimApart();
        apart.Begin(new AnimSpots(0, false, new LineUpOffset(0.6f, 0.75f, 0f, 0f)), 0f);
        for (var k = 0; k < 40; k++)
            apart.Nudge(LineUpAxis.Forward, 1, LineUpStep.Big);
        var most = apart.View;
        var stuck = !apart.Nudge(LineUpAxis.Forward, 1, LineUpStep.Small);
        t.Check($"apart: an arrow held stops at the edge and moves nothing else ({most})", stuck && MathF.Abs(most.Forward - 0.661f) < 0.002f && MathF.Abs(most.Right - 0.75f) < 0.001f);
        t.Check("apart: no number moves nobody", !apart.Place(new LineUpOffset(float.NaN, 0f, 0f, 0f)) && apart.View == most);

        // The second of the two nudges: what they see stays on whole steps, however often.
        apart.Begin(new AnimSpots(1, true, default), 0f);
        apart.Place(new LineUpOffset(0f, 0f, 0f, 33f));
        for (var k = 0; k < 30; k++)
            apart.Nudge(LineUpAxis.Right, 1, LineUpStep.Fine);
        t.Check($"apart: thirty of the finest steps are 3 cm for the second one too ({apart.View})", apart.View.Near(new LineUpOffset(0f, 0.03f, 0f, 33f)) && MathF.Abs(apart.View.Right - 0.03f) < 1e-5f);

        // Opposite each other, and the user has the second part: the first turned half round is a long way off for them, and yet a click is a click. What has no room any more says so.
        apart.Begin(new AnimSpots(1, false, new LineUpOffset(0f, 0f, 0f, 180f)), 0.8f);
        var round = apart.View;
        var clicked = apart.Nudge(LineUpAxis.Right, 1, LineUpStep.Small) && apart.View.Near(round.With(LineUpAxis.Right, round.Right + 0.01f));
        apart.Begin(new AnimSpots(1, false, default), 0.8f);
        var free = apart.Stuck();
        for (var k = 0; k < 40; k++)
            apart.Nudge(LineUpAxis.Turn, 1, LineUpStep.Big);
        var (end, ends) = (apart.View, apart.Stuck() & (AnimApart.HalfRound | AnimApart.Bit(LineUpAxis.Turn, 1) | AnimApart.Bit(LineUpAxis.Turn, -1)));
        t.Check($"apart: opposite each other a click moves the first by just that, also from half round ({round} before), and where a turn ends the arrow says so and the way back goes on ({end})",
            clicked && free == AnimApart.HalfRound && end.Turn is > 70f and < 80f && ends == (AnimApart.HalfRound | AnimApart.Bit(LineUpAxis.Turn, 1)) && !apart.Nudge(LineUpAxis.Turn, 1, LineUpStep.Small) && apart.Nudge(LineUpAxis.Turn, -1, LineUpStep.Small));
        apart.Begin(new AnimSpots(0, false, default), 0.8f);
        t.Check("apart: and for who has the first part nothing is in the way of it", apart.Stuck() == 0 && apart.Place(new LineUpOffset(0f, 0f, 0f, 180f)));

        // What the settings keep.
        AnimSetApart One(string id, float ahead) => new() { Id = id, Ahead = ahead };
        List<AnimSetApart> list = [null!, One("", 1f), One("a", 0f), One("b", float.NaN), .. Enumerable.Range(0, 400).Select(i => One($"{i}", 0.1f))];
        AnimSetApart.Tidy(list);
        t.Check($"apart: the settings keep {list.Count} at the most, the last ones, and none that says nothing", list.Count == 300 && list[^1].Id == "399" && list[0].Id == "100" && One("x", 7f).Offset().Near(new LineUpOffset(1f, 0f, 0f, 0f)));
    }
}
