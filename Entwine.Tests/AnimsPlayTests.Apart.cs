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
            Layer.Begin([cast[mine], cast[1 - mine]], ["0", "1"], [.. bodies.Select((b, i) => new AnimBody(b, sizes[i], true))], goesOn, spots: new AnimSpots(mine, iMove, apart));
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
