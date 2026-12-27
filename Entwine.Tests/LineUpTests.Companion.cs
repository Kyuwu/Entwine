using System;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> Adjust with a companion, where the user moves either of the two: that one really stands where it is put, and the user is only drawn elsewhere. </summary>
internal static unsafe partial class LineUpTests
{
    private static void CompanionBoth(T t)
    {
        CompanionSpots(t);
        CompanionDrawn(t);
        CompanionHandsOver(t);
        CompanionAway(t);
    }

    /// <summary> The user's own body goes over from the line-up with one companion to that with another, or back where it really is, and neither companion goes anywhere. </summary>
    private static void CompanionHandsOver(T t)
    {
        var random = new Random(3);
        float Some(float most) => (random.NextSingle() * 2f - 1f) * most;
        LineUpOffset Home() => new LineUpOffset(Some(1.5f), Some(1.5f), Some(0.1f), Some(180f)).Quantized();
        var (over, sent, wobble, late) = (0f, 0f, 0f, 0);
        for (var run = 0; run < 80; run++)
        {
            var (homeA, homeB) = (Home(), Home());
            var (a, b) = (new LineUpState(), new LineUpState());
            void Frames(int count)
            {
                for (var k = 0; k < count; k++)
                {
                    foreach (var (state, home) in new[] { (a, homeA), (b, homeB) })
                    {
                        state.See(home);
                        state.Step(new LineUpSeen(true, Vector3.Zero, Vector3.Zero, PartnerMoves: false), 1f / 60f);
                    }
                }
            }

            a.See(homeA);
            b.See(homeB);
            a.Begin(homeA);
            b.Begin(homeB);
            Frames(30);
            for (var k = 0; k < 12; k++)
            {
                if (k % 4 == 0)
                    a.SetMover(!a.MoveSelf);
                a.Nudge((LineUpAxis)random.Next(4), random.Next(2) * 2 - 1, (LineUpStep)random.Next(3));
                b.Nudge((LineUpAxis)random.Next(4), random.Next(2) * 2 - 1, (LineUpStep)random.Next(3));
            }

            // In the middle of a movement as well: every other time nothing has settled yet.
            Frames(run % 2 == 0 ? 90 : 3);
            var (setA, setB, shownA, shownB) = (a.Spots(homeA), b.Spots(homeB), a.Spots(homeA, shown: true), b.Spots(homeB, shown: true));
            a.TakeOver(homeA, LineUpOffset.Zero, LineUpOffset.Zero);
            b.TakeOver(homeB, setA.Me, shownA.Me);
            over = MathF.Max(over, MathF.Max(Between(b.Spots(homeB).Me, setA.Me), Between(b.Spots(homeB, shown: true).Me, shownA.Me)));
            over = MathF.Max(over, MathF.Max(Between(a.Spots(homeA, shown: true).Them, shownA.Them), Between(b.Spots(homeB, shown: true).Them, shownB.Them)));
            over = MathF.Max(over, MathF.Max(Between(a.Spots(homeA).Them, setA.Them), Between(b.Spots(homeB).Them, setB.Them)));
            over = MathF.Max(over, a.HasMe ? 1f : 0f);

            // And home from there.
            Frames(60);
            var them = b.Spots(homeB, shown: true).Them;
            var frames = 0;
            for (; b.HasMe && frames < 200; frames++)
            {
                b.SendMeHome(homeB);
                Frames(1);
                wobble = MathF.Max(wobble, Between(b.Spots(homeB, shown: true).Them, them));
            }

            late = Math.Max(late, frames);
            Frames(1);
            sent = MathF.Max(sent, MathF.Max(Between(b.Spots(homeB, shown: true).Me, default), Between(b.Spots(homeB).Them, them)));
        }

        t.Check($"adjust with two companions, 80 rounds: the user goes over from the one to the other with nobody going anywhere ({over * 1000f:F2} mm at the most), and is sent home in {late} frames at the most while the companion stays ({wobble * 1000f:F2} mm on the way, {sent * 1000f:F2} after)",
            over < 2e-3f && sent < 2.5e-3f && wobble < 2.5e-3f && late is > 10 and < 30);
    }

    /// <summary> The companion is drawn anew, or gone, while the user is somewhere else; and it is put far from where the game has the user. </summary>
    private static void CompanionAway(T t)
    {
        using var a = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var b = FakeCharacter.WithSockets(new Vector3(0f, 0f, 2.8f), 180f);
        var (ea, eb) = (new PoseEditor(0, 1), new PoseEditor(1, 2));
        var (state, driver) = (new LineUpState(), new LineUpDriver());
        var (home, hers) = (new LineUpOffset(2.8f, 0f, 0f, 180f), new Vector3(0f, 0f, 2.8f));
        state.Begin(home);
        CompanionLineUp? ask = null;
        var (most, last) = (0f, a.WorldNow("n_root"));
        void Frames(int count, bool drawn = true, bool gone = false)
        {
            for (var k = 0; k < count; k++)
            {
                a.ResetPose();
                b.ResetPose();
                ea.Begin(a.Skel);
                eb.Begin(b.Skel);
                driver.Drop();
                driver.Place(state, ea, Vector3.Zero, drawn && !gone ? eb : null, hers, true, gone, 1f / 60f, out ask, home: home);
                driver.Bake();
                ea.End();
                eb.End();
                var now = a.WorldNow("n_root");
                (most, last) = (MathF.Max(most, Vector3.Distance(now, last)), now);
            }
        }

        Frames(30);
        state.SetMover(true);
        state.LineUp();
        Frames(60);
        state.SetMover(false);
        for (var k = 0; k < 4; k++)
            state.Nudge(LineUpAxis.Forward, -1, LineUpStep.Big);
        Frames(60);
        t.Check(FormattableString.Invariant($"adjust with a companion: put {ask?.Spot.Z:F1} m from where the game has the user, who is drawn beside it, it stays on; it is where it stood that must be near"),
            state.On && ask is { } far && far.Spot.Z > 3.1f && MathF.Abs(a.WorldNow("n_root").Z - 2.8f) < 2e-3f);

        most = 0f;
        Frames(40, drawn: false);
        var (anew, asks) = (most, ask != null);
        Frames(20);
        t.Check($"adjust with a companion: it is drawn anew, and the user stays where they were put ({anew * 1000f:F2} mm), with nothing asked of it meanwhile", anew < 1e-4f && !asks && most < 1e-4f && state.On && ask != null);

        Frames(110, gone: true);
        var waits = most;
        Frames(60, gone: true);
        t.Check($"adjust with a companion: it is gone: the user stays for the moment it may come back in ({waits * 1000f:F2} mm), then goes home softly ({most * 1000f:F0} mm in a frame) and nothing is left of it (\"{state.Ended}\")",
            waits < 1e-4f && most is > 1e-3f and < 0.35f && !state.On && !state.Showing && state.Ended == "they left" && a.PoseIsUntouched(out _));
    }

    private static float Between(in LineUpOffset a, in LineUpOffset b)
        => MathF.Max(Vector3.Distance(a.Local, b.Local), MathF.Abs(LineUpOffset.Wrap(a.Turn - b.Turn)) * 0.01f);

    /// <summary> The numbers alone: any presses in any order. </summary>
    private static void CompanionSpots(T t)
    {
        var random = new Random(20261227);
        float Some(float most) => (random.NextSingle() * 2f - 1f) * most;
        var (swaps, stays, shows, backs, runs) = (0f, 0f, 0f, 0f, 0);
        for (var run = 0; run < 60; run++, runs++)
        {
            // Where it stood before; the driver says that every frame, and not where it was put meanwhile.
            var home = new LineUpOffset(Some(1.5f), Some(1.5f), Some(0.1f), Some(180f)).Quantized();
            var state = new LineUpState();
            if (run % 3 == 0)
                state.SetMover(true);
            state.See(home);
            state.Begin(home);
            void Frames(int count)
            {
                for (var k = 0; k < count; k++)
                {
                    state.See(home);
                    state.Step(new LineUpSeen(true, Vector3.Zero, Vector3.Zero, PartnerMoves: false), 1f / 60f);
                }
            }

            Frames(30);
            backs = MathF.Max(backs, MathF.Max(Between(state.Spots(home).Me, default), Between(state.Spots(home).Them, home)));
            for (var press = 0; press < 40; press++)
            {
                var was = state.Spots(home);
                if (random.Next(4) == 0)
                {
                    state.SetMover(!state.MoveSelf);
                    var now = state.Spots(home);
                    swaps = MathF.Max(swaps, MathF.Max(Between(was.Me, now.Me), Between(was.Them, now.Them)));
                }
                else
                {
                    state.Nudge((LineUpAxis)random.Next(4), random.Next(2) * 2 - 1, (LineUpStep)random.Next(3));
                    var now = state.Spots(home);
                    stays = MathF.Max(stays, state.MoveSelf ? Between(was.Them, now.Them) : Between(was.Me, now.Me));
                }

                Frames(random.Next(3) * 20);
            }

            Frames(90);
            var (set, shown) = (state.Spots(home), state.Spots(home, shown: true));
            shows = MathF.Max(shows, MathF.Max(Between(set.Me, shown.Me), Between(set.Them, shown.Them)));
            state.Back(home);
            Frames(90);
            var over = state.Spots(home, shown: true);
            backs = MathF.Max(backs, MathF.Max(Between(over.Me, default), Between(over.Them, home)));
        }

        t.Check($"adjust with a companion, {runs} rounds of 40 presses: choosing who moves moves neither ({swaps * 1000f:F2} mm at the most), the arrows move the one and never the other ({stays * 1000f:F2} mm), what is drawn gets to what is set ({shows * 1000f:F2} mm), and on, and after Reset, both are where they really are ({backs * 1000f:F2} mm)",
            swaps < 2.5e-3f && stays < 1e-4f && shows < 1e-3f && backs < 1.5e-3f);
    }

    /// <summary> And the bodies: the user's drawn where they were moved, the companion's asked to stand where it is put with none of its bones written. </summary>
    private static void CompanionDrawn(T t)
    {
        using var a = FakeCharacter.WithPlug(new Vector3(2f, 0.1f, -1f), 30f);
        using var b = FakeCharacter.WithSockets(new Vector3(2.6f, 0.1f, -0.4f), 120f);
        var (ea, eb) = (new PoseEditor(0, 1), new PoseEditor(1, 2));
        var (state, driver) = (new LineUpState(), new LineUpDriver());
        var (place, hers) = (new Vector3(2f, 0.1f, -1f), new Vector3(2.6f, 0.1f, -0.4f));
        LineUpOffset? home = null;
        CompanionLineUp ask = default;
        var (untouched, most, last) = (true, 0f, a.WorldNow("n_root"));
        void Frames(int count)
        {
            for (var k = 0; k < count; k++)
            {
                a.ResetPose();
                b.ResetPose();
                ea.Begin(a.Skel);
                eb.Begin(b.Skel);
                home ??= LineUpMath.Between(LineUpMath.AnchorOf(ea.GameRootPosition, ea.GameRootRotation, place.Y), LineUpMath.AnchorOf(eb.GameRootPosition, eb.GameRootRotation, hers.Y));
                if (!state.On && !state.Showing && k == 0 && !state.Touched)
                    state.Begin(home.Value);
                driver.Drop();
                driver.Place(state, ea, place, eb, hers, true, false, 1f / 60f, out var asked, home: home);
                ask = asked ?? default;
                driver.Bake();
                ea.End();
                eb.End();
                untouched &= b.PoseIsUntouched(out _);
                var now = a.WorldNow("n_root");
                (most, last) = (MathF.Max(most, Vector3.Distance(now, last)), now);
            }
        }

        Frames(40);
        var before = ask;
        var still = Vector3.Distance(a.WorldNow("n_root"), place with { Y = a.WorldNow("n_root").Y }) < 1e-4f && !driver.DrewThisFrame;
        t.Check($"adjust with a companion, on: it is asked to stay where it stands ({Vector3.Distance(before.Spot, hers) * 1000f:F2} mm), and the user is drawn where they are",
            before.Weight == 1f && Vector3.Distance(before.Spot, hers) < 1.5e-3f && still);

        // Now the user, ten centimetres up and twenty towards where it faces.
        state.SetMover(true);
        Frames(30);
        var chosen = Vector3.Distance(ask.Spot, before.Spot) < 1.5e-3f && !driver.DrewThisFrame;
        for (var k = 0; k < 10; k++)
            state.Nudge(LineUpAxis.Up, 1, LineUpStep.Small);
        for (var k = 0; k < 2; k++)
            state.Nudge(LineUpAxis.Forward, 1, LineUpStep.Big);
        most = 0f;
        Frames(60);
        var went = a.WorldNow("n_root") - place;
        var ahead = new Vector3(MathF.Sin(120f * Deg), 0f, MathF.Cos(120f * Deg));
        Vector3 game = a.Skel->Transform.Position;
        t.Check(FormattableString.Invariant($"adjust with a companion, now the arrows move the user: up 10 cm and 20 the way it faces, softly ({most * 1000f:F0} mm in a frame), their drawn body goes there ({Vector3.Distance(went, ahead * 0.2f + new Vector3(0f, 0.1f, 0f)) * 1000f:F2} mm out), the companion stays ({Vector3.Distance(ask.Spot, before.Spot) * 1000f:F2} mm), and where the game has the user is not written"),
            chosen && Vector3.Distance(went, ahead * 0.2f + new Vector3(0f, 0.1f, 0f)) < 2e-3f && Vector3.Distance(ask.Spot, before.Spot) < 1.5e-3f && game == place && driver.DrewThisFrame && most < 0.07f);

        // And the companion again, with the user moved: that one stays up there.
        state.SetMover(false);
        Frames(10);
        var user = a.WorldNow("n_root");
        for (var k = 0; k < 5; k++)
            state.Nudge(LineUpAxis.Up, 1, LineUpStep.Small);
        Frames(60);
        t.Check(FormattableString.Invariant($"adjust with a companion, both moved: it goes 5 cm up ({(ask.Spot.Y - before.Spot.Y) * 100f:F1} cm) and the user stays where they were put ({Vector3.Distance(a.WorldNow("n_root"), user) * 1000f:F2} mm); pairs are told where it stands against where the game has the user ({ask.Offset.Up * 100f:F1} cm up)"),
            MathF.Abs(ask.Spot.Y - before.Spot.Y - 0.05f) < 2e-3f && Vector3.Distance(a.WorldNow("n_root"), user) < 5e-4f
            && Vector3.Distance(LineUpMath.CompanionSpot(new LineUpAnchor(place, 30f * Deg), ask.Offset).Position, ask.Spot) < 1.5e-3f);

        // Let go: both back.
        state.Toggle();
        Frames(60);
        t.Check($"adjust with a companion, let go: the user is where the game has them and nothing is written any more; none of the companion's bones ever was", !state.Showing && ask.Weight == 0f && a.PoseIsUntouched(out _) && untouched && !driver.DrewThisFrame);

        // Two of them at once: the user's own body is only in one place.
        using var c = FakeCharacter.WithSockets(new Vector3(1.4f, 0.1f, -1f), 0f);
        var ec = new PoseEditor(2, 3);
        var (one, two) = (new LineUpState(), new LineUpState());
        CompanionLineUp? askOne = null, askTwo = null;
        for (var k = 0; k < 90; k++)
        {
            a.ResetPose();
            b.ResetPose();
            c.ResetPose();
            ea.Begin(a.Skel);
            eb.Begin(b.Skel);
            ec.Begin(c.Skel);
            var me = LineUpMath.AnchorOf(ea.GameRootPosition, ea.GameRootRotation, place.Y);
            var (homeOne, homeTwo) = (LineUpMath.Between(me, LineUpMath.AnchorOf(eb.GameRootPosition, eb.GameRootRotation, hers.Y)), LineUpMath.Between(me, LineUpMath.AnchorOf(ec.GameRootPosition, ec.GameRootRotation, 0.1f)));
            if (k == 0)
            {
                one.Begin(homeOne);
                two.Begin(homeTwo);
            }

            if (k == 30)
            {
                one.SetMover(true);
                one.Nudge(LineUpAxis.Up, 1, LineUpStep.Big);
                two.SetMover(true);
                two.Nudge(LineUpAxis.Up, -1, LineUpStep.Big);
            }

            driver.Drop();
            driver.Place(one, ea, place, eb, hers, true, false, 1f / 60f, out askOne, home: homeOne);
            driver.Place(two, ea, place, ec, new Vector3(1.4f, 0.1f, -1f), true, false, 1f / 60f, out askTwo, home: homeTwo);
            driver.Bake();
            ea.End();
            eb.End();
            ec.End();
        }

        t.Check(FormattableString.Invariant($"adjust with two companions at once: the first one's word counts for the user's own body ({(a.WorldNow("n_root").Y - place.Y) * 100f:F1} cm up), both stay on, and each companion stands where it stood"),
            MathF.Abs(a.WorldNow("n_root").Y - place.Y - 0.05f) < 2e-3f && one.On && two.On && askOne is { } first && askTwo is { } second && Vector3.Distance(first.Spot, hers) < 2e-3f && Vector3.Distance(second.Spot, new Vector3(1.4f, 0.1f, -1f)) < 2e-3f);
    }
}
