using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Anims;
using Entwine.Deform;
using Entwine.Pairing;

namespace Entwine.Tests;

/// <summary> An animation for two that stands still just outside until a place is picked, and again whenever Outside is (<see cref="OutHold"/>, <see cref="OutMoment"/>): the arithmetic, the layer,
/// what the round of the two says of it, and what goes over the wire. On made-up bodies; what the engine sees of real ones only the game shows. </summary>
internal static partial class AnimsPlayTests
{
    internal static void RunStandsOut(T t)
    {
        OutHolds(t);
        OutWaits(t);
        OutMoments(t);
        OutOnLayer(t);
        OutOnTwoScreens(t);
        OutInTheRound(t);
        OutOnTheWire(t);
    }

    /// <summary> Waiting outside, nothing has begun: the layer says so of both, and the faces the animation has for that moment wait with it. </summary>
    private static void OutWaits(T t)
    {
        using var two = new Two { Out = 0.6, Held = true };
        two.Begin();
        var waits = true;
        for (var k = 0; k < 120; k++)
        {
            two.Layer.Pause(true);
            two.Frame();
            waits &= two.Members.All(m => m is { Animated: true, Waits: true });
        }

        two.Layer.Pause(false, mine: true);
        two.Frame();
        var begun = two.Members.All(m => m is { Animated: true, Waits: false });
        two.Layer.Stop();
        for (var k = 0; k < 240; k++)
            two.Frame();
        t.Check("outside, waiting: for as long as it stands still outside the engine is told of both that nothing has begun; from the frame a place is picked, and after it, it is not",
            waits && begun && two.Members.All(m => !m.Waits));

        var body = Person();
        using var stage = new Stage(body);
        var sits = Sits(body);
        sits.Comes([new FaceCue(0f, 60f, "smile")], null!);
        stage.Play.Start(FittedMotion.For([new AnimRole(sits, body, body, 1f, true)])!);
        var who = new Member(CharacterSetup.CreateDefault("One"), "One");
        stage.Frame();
        stage.Play.Tell(0, who, stage.Laid, waits: true);
        var (held, said) = (who.FaceCue, who.Waits);
        stage.Frame();
        stage.Play.Tell(0, who, stage.Laid);
        t.Check($"outside, waiting: the face the animation has there waits with it (\"{held}\"), and is made as it begins (\"{who.FaceCue}\")", held.Length == 0 && said && who is { FaceCue: "smile", Waits: false });
    }

    /// <summary> The hold by itself: it stays at its moment, never quite still, and lets go slowly. </summary>
    private static void OutHolds(T t)
    {
        const float Dt = 1f / 60f;
        const double At = 0.75;
        var hold = new OutHold();
        var idle = !hold.On && hold.Lags(1f) == 0.0;
        hold.Begin(At);
        var (low, high, travels, clock) = (double.MaxValue, double.MinValue, 0.0, At);
        for (var s = 0f; s < 60f; s += Dt)
        {
            var next = hold.Step(clock, 1f, Dt);
            travels += Math.Abs(next - clock);
            clock = next;
            (low, high) = (Math.Min(low, clock), Math.Max(high, clock));
        }

        t.Check($"outside, hold: held for a minute it stays at its moment, never before it and no more than {(high - At) * 1000.0:F0} ms on, and never quite still ({travels:F1} s of it gone there and back)",
            idle && hold is { On: true, Holds: true } && low >= At - 1e-9 && high < At + 0.08 && travels > 1.0);

        // Let go: slowly, forward, never faster than it is to go; and how far it falls behind by that is known before.
        foreach (var pace in new[] { 1f, 0.6f, 1.4f })
        {
            var lets = new OutHold();
            lets.Begin(At);
            clock = At;
            for (var s = 0f; s < 5f; s += Dt)
                clock = lets.Step(clock, pace, Dt);
            var lag = lets.Lags(pace);
            lets.LetGo();
            var (from, back, fastest, took, frames, half) = (clock, 0.0, 0.0, -1f, 0, -1f);
            var (lagMid, fromMid, framesMid) = (0.0, 0.0, 0);
            for (var s = 0f; s < 4f; s += Dt, frames++)
            {
                if (frames == 36)
                    (lagMid, fromMid, framesMid) = (lets.Lags(pace), clock, frames);
                var was = clock;
                clock = lets.Step(clock, pace, Dt);
                var speed = (clock - was) / Dt;
                (back, fastest) = (Math.Min(back, speed), Math.Max(fastest, speed));
                half = half < 0f && speed > 0.5 * pace ? s : half;
                took = took < 0f && !lets.On ? s + Dt : took;
            }

            var (fell, fellMid) = (frames * Dt * pace - (clock - from), (frames - framesMid) * Dt * pace - (clock - fromMid));
            t.Check($"outside, hold: let go at {pace:F1} it begins slowly: half its pace after {half:F1} s and all of it after {took:F1} s, never back, never faster than it goes ({fastest / pace:F2} of that); "
                    + $"and it falls {fell * 1000.0:F0} ms behind, as was known before ({lag * 1000.0:F0}), and {fellMid * 1000.0:F0} of that from 0.6 s on ({lagMid * 1000.0:F0})",
                took is > 1.7f and < 1.9f && half is > 0.7f and < 1.1f && back >= 0.0 && fastest <= 1.001 * pace && Math.Abs(lag - fell) < 0.02 && Math.Abs(lagMid - fellMid) < 0.02 && lag > 0.4 * pace
                && !lets.On && lets.Lags(pace) == 0.0);
        }

        // Held again in the middle of letting go, and let go of twice: as if for the first time.
        var again = new OutHold();
        again.Begin(At);
        again.LetGo();
        for (var s = 0f; s < 0.5f; s += Dt)
            clock = again.Step(clock, 1f, Dt);
        again.Begin(At);
        var held = again is { Holds: true, On: true } && Math.Abs(again.Step(clock, 1f, Dt) - At) < 0.01;
        again.LetGo();
        again.LetGo();
        again.Reset();
        t.Check("outside, hold: held again halfway through letting go it stands at its moment once more, and set back it is nothing", held && !again.On && again.Lags(1f) == 0.0);
    }

    /// <summary> Which moment that is: the first at which the hips are about as far apart as a stroke takes them. </summary>
    private static void OutMoments(T t)
    {
        static float[] Made(int count, Func<int, float> far) => [.. Enumerable.Range(0, count).Select(far)];
        static float Stroke(int s, float nearest = 0.10f, float way = 0.12f, int every = 24, bool beginsOut = false)
            => nearest + 0.5f * way * (1f + (beginsOut ? 1f : -1f) * MathF.Cos(MathF.Tau * s / every));

        var strokes = Made(360, s => Stroke(s));
        var out0 = Made(360, s => Stroke(s, beginsOut: true));
        var walksUp = Made(360, s => s < 90 ? 1.5f - 1.4f * s / 90f : Stroke(s - 90));
        var deep = Made(360, s => Stroke(s, 0.05f, 0.40f, 60));
        var (never, flat, odd) = (Made(360, s => 0.6f + 0.1f * MathF.Sin(s * 0.2f)), Made(360, _ => 0.30f), Made(360, s => s == 5 ? float.NaN : Stroke(s)));
        var (first, begins, walk, long16) = (OutMoment.Of(strokes), OutMoment.Of(out0), OutMoment.Of(walksUp), OutMoment.Of(deep));
        t.Check($"outside, moment: of strokes that begin deep in it is the end of the first one out (moment {first} of 24 a stroke), and of one that begins out its very beginning ({begins})",
            first == 12 && begins == 0);
        t.Check($"outside, moment: two who walk up to each other first stand where it begins ({walk}); a stroke of 40 cm is stood out of by 16 at the most ({(long16 is { } at16 ? deep[at16] - 0.05f : -1f) * 100f:F1} cm, moment {long16})",
            walk == 0 && long16 is { } l && deep[l] - 0.05f is > 0.13f and < 0.18f);
        t.Check($"outside, moment: hips that are never near each other have none ({OutMoment.Of(never)?.ToString() ?? "none"}), nor has what cannot be read ({OutMoment.Of(odd)?.ToString() ?? "none"}); two who hardly move stand as it begins ({OutMoment.Of(flat)}), and so does nothing at all ({OutMoment.Of([])?.ToString() ?? "none"})",
            OutMoment.Of(never) == null && OutMoment.Of(odd) == null && OutMoment.Of(flat) == 0 && OutMoment.Of([]) == null);

        // By the hips of two made-up bodies, each as large as they are: read as the engine reads them.
        var (a, b) = (Person(), Person(1.06f, 101));
        (FittedMotion[] Cast, AnimBody[] Bodies) Two(Vector3 offOne, Vector3 offTwo, float size = 1f, float other = 1f)
        {
            BoneMotion[] parts = [Sits(a, 2f, 0.4f, off: offOne), Sits(b, 3f, 0.3f, round: MathF.PI, off: offTwo)];
            return (FittedMotion.For([new AnimRole(parts[0], a, a, size), new AnimRole(parts[1], b, b, other)])!, [new AnimBody(a, size, true), new AnimBody(b, other, true)]);
        }

        float[] Hips(FittedMotion[] cast, AnimBody[] bodies, int count)
        {
            var longest = MathF.Max(cast[0].Motion.Duration, cast[1].Motion.Duration);
            var (one, two) = (new Figure(cast[0].Motion, bodies[0].Bones, cast[0]), new Figure(cast[1].Motion, bodies[1].Bones, cast[1]));
            var far = new float[count];
            for (var s = 0; s < count; s++)
            {
                one.At(AnimPlay.TimeOf(cast[0].Motion, longest, s / 30f), null, true);
                two.At(AnimPlay.TimeOf(cast[1].Motion, longest, s / 30f), null, true);
                far[s] = Vector3.Distance(one.Place(Figure.FirstOfTrunk) * bodies[0].Size, two.Place(Figure.FirstOfTrunk) * bodies[1].Size);
            }

            return far;
        }

        var says = new List<string>();
        var ok = true;
        foreach (var (size, other) in new[] { (1f, 1f), (1.04f, 0.97f) })
        {
            var (cast, bodies) = Two(new Vector3(0f, 0f, -0.15f), new Vector3(0.02f, 0f, 0.15f), size, other);
            var far = Hips(cast, bodies, 90);
            var (least, most) = (far.Min(), far.Max());
            var moment = OutMoment.Of(cast, bodies);
            var there = moment is { } m ? far[(int)Math.Round(m * 30.0)] : float.NaN;
            ok &= moment is >= 0.0 and < 3.0 && there >= least + 0.84f * MathF.Min(most - least, 0.16f) && OutMoment.Of(cast[0], bodies[0], cast[1], bodies[1]) == moment;
            says.Add($"{moment:F2} s in, the hips {there * 100f:F1} cm apart of {least * 100f:F1} to {most * 100f:F1}");
        }

        var apart = Two(new Vector3(0f, 0f, -0.5f), new Vector3(0f, 0f, 0.5f));
        var atHead = Two(new Vector3(0f, 0f, -0.05f), new Vector3(0f, 0.2f, 0.05f));
        var (headFar, alone) = (Hips(atHead.Cast, atHead.Bodies, 90), Two(new Vector3(0f, 0f, -0.15f), new Vector3(0.02f, 0f, 0.15f)));
        t.Check($"outside, moment: on two made-up bodies it is where their hips are furthest apart in a stroke, whatever their size ({string.Join("; ", says)})", ok);
        t.Check($"outside, moment: two who are a metre apart have none, nor two of whom one has the hips at the other's head ({headFar.Min() * 100f:F0} cm from hips to hips), nor a cast of one or of three",
            OutMoment.Of(apart.Cast, apart.Bodies) == null && headFar.Min() < 0.42f && OutMoment.Of(atHead.Cast, atHead.Bodies) == null
            && OutMoment.Of([alone.Cast[0]], [alone.Bodies[0]]) == null && OutMoment.Of([alone.Cast[0], alone.Cast[1], alone.Cast[0]], [alone.Bodies[0], alone.Bodies[1], alone.Bodies[0]]) == null);
    }

    /// <summary> The layer: it begins held, goes on when a place is picked, and stands still again when Outside is. </summary>
    private static void OutOnLayer(T t)
    {
        const float Dt = 1f / 60f;
        const double At = 0.6;

        // Begun held: there from its first moment, for as long as it is said to.
        using var two = new Two { Out = At, Held = true };
        two.Begin();
        var layer = two.Layer;
        var begins = layer is { Paused: true, PausedOrStarts: true, MayPause: true, OutGives: "0" };
        var (low, high) = (double.MaxValue, double.MinValue);
        Vector3[] first = [];
        for (var k = 1; k <= 600; k++)
        {
            layer.Pause(true);
            two.Frame();
            (low, high) = (Math.Min(low, layer.Clock), Math.Max(high, layer.Clock));
            if (k == 120)
                two.Most = 0f;
            if (k == 216)
                first = [.. two.Bones(0), .. two.Bones(1)];
        }

        t.Check($"outside, layer: one that begins held stands at its moment from the first frame on, for ten seconds and more: between {low:F3} and {high:F3} s of it, no bone going further than {two.Most * 1000f:F1} mm in a frame",
            begins && layer is { Paused: true, MayPause: true } && low >= At - 1e-6 && high < At + 0.08 && two.Most < 0.004f && !layer.TakeStarted());

        // A place is picked on this screen: it goes on slowly from there, and says once where the two go on from.
        layer.Pause(false, mine: true);
        two.Frame();
        var (lets, once) = (layer is { Paused: false, PausedOrStarts: true }, layer.TakeStarted() && !layer.TakeStarted());
        var (goesOn, offMost, took) = (layer.GoesOnAt, 0.0, -1f);
        two.Most = 0f;
        for (var k = 1; k <= 240; k++)
        {
            layer.Pause(false, mine: true);
            two.Frame();
            if (layer.PausedOrStarts)
                offMost = Math.Max(offMost, Math.Abs(layer.GoesOnAt - (goesOn + k * Dt * layer.Wish)));
            else if (took < 0f)
                took = k * Dt;
        }

        t.Check($"outside, layer: a place picked here, it goes on from there in {took:F1} s with no leap ({two.Most * 1000f:F0} mm in a frame at the most) and says so once; where the clock of two is to be for that stays the same all the while (within {offMost * 1000.0:F0} ms, two frames)",
            lets && once && took is > 1.7f and < 2f && offMost < 0.034 && two.Most < 0.05f && !layer.TakeStarted() && layer.Clock > At + 1.5);

        // Outside is picked later: back to that moment softly, and there it stands as it stood.
        two.Most = 0f;
        Vector3[] second = [];
        for (var k = 1; k <= 300; k++)
        {
            layer.Pause(true);
            two.Frame();
            if (k == 216)
                second = [.. two.Bones(0), .. two.Bones(1)];
        }

        var off = Off(first, second);
        t.Check($"outside, layer: Outside picked later, the two go back to that moment softly ({two.Most * 1000f:F0} mm in a frame at the most) and stand as they stood before (within {off * 1000f:F1} mm)",
            layer.Paused && Math.Abs(layer.Clock - At) < 0.08 && two.Most < 0.05f && off < 0.003f);

        // The parts changed while it stands: it stands on. And a place picked by the other one lets it go without a word from here.
        two.Swap();
        for (var k = 0; k < 60; k++)
        {
            layer.Pause(true);
            two.Frame();
        }

        var swapped = layer is { Paused: true, MayPause: true };
        layer.Pause(false);
        two.Frame();
        t.Check("outside, layer: with the parts changed it stands on; and let go of by the other one's pick it says nothing of where the two go on from", swapped && layer is { Paused: false, PausedOrStarts: true } && !layer.TakeStarted());

        // Nobody says anything of it, as where intimate mode is off: it goes on by itself, soon.
        using var unsaid = new Two { Out = At, Held = true };
        unsaid.Begin();
        var by = -1f;
        for (var k = 1; k <= 240 && by < 0f; k++)
        {
            unsaid.Frame();
            by = unsaid.Layer.Paused ? by : k * Dt;
        }

        // The switch goes off in the middle of one: on at once, whatever is said; and nothing stands still again while it is off.
        using var off1 = new Two { Out = At, Held = true };
        off1.Begin();
        for (var k = 0; k < 60; k++)
        {
            off1.Layer.Pause(true);
            off1.Frame();
        }

        off1.Layer.Pauses = false;
        off1.Layer.Pause(true, mine: true);
        off1.Frame();
        var letGo = off1.Layer is { Paused: false, MayPause: false } && !off1.Layer.TakeStarted();
        for (var k = 0; k < 180; k++)
        {
            off1.Layer.Pause(true);
            off1.Frame();
        }

        var stayedOn = !off1.Layer.PausedOrStarts && off1.Layer.Clock > At + 1.5;
        off1.Layer.Pauses = true;
        off1.Layer.Pause(true);
        off1.Frame();
        t.Check($"outside, layer: with nothing said of it, it goes on by itself after {by:F1} s; and with the switch turned off in the middle it goes on at once, never stands still while that is off, and does again once it is on",
            by is > 1.4f and < 1.7f && !unsaid.Layer.TakeStarted() && letGo && stayedOn && off1.Layer.Paused);

        // One that has no such moment never stands still, whatever is said; nor one that plays with nobody held.
        using var none = new Two();
        none.Begin();
        for (var k = 0; k < 120; k++)
        {
            none.Layer.Pause(true);
            none.Frame();
        }

        using var plays = new Two { Out = At };
        plays.Begin();
        plays.Run(1f);
        t.Check($"outside, layer: an animation without such a moment never stands still ({none.Layer.Clock:F1} s of it gone in two), and one that has it but begins with a place picked plays from its beginning ({plays.Layer.Clock:F1} s in one)",
            none.Layer is { Paused: false, MayPause: false, OutGives: "" } && none.Layer.Clock > 1.5 && plays.Layer is { Paused: false, MayPause: true } && plays.Layer.Clock is > 0.8 and < 1.2);
    }

    /// <summary> Two screens of a pair: whoever picked says where both go on from, the other one hears of it late, and both are at the same moment soon. </summary>
    private static void OutOnTwoScreens(T t)
    {
        const float Dt = 1f / 60f;
        var says = new List<string>();
        var ok = true;
        foreach (var (late, pace) in new[] { (0.0f, 1f), (0.35f, 1f), (0.9f, 0.7f), (1.5f, 1.3f) })
        {
            using var mine = new Two { Out = 0.6, Held = true };
            using var theirs = new Two(mine: 1) { Out = 0.6, Held = true };
            mine.Begin();
            theirs.Begin();
            var now = 50_000.0;

            // The clock of the two runs on while both stand still, as it does in the plugin.
            var beat = new AnimBeat((long)now, mine.Layer.GoesOnAt, pace);
            var (heard, fastest, back, fromBeat) = (false, 0.0, 0.0, 0.0);
            var round = mine.Layer.Round;
            double Off(double a, double b) => Math.Abs(round > 0.0 ? Math.IEEERemainder(a - b, round) : a - b);
            for (var s = 0f; s < 5f + 20f; s += Dt, now += 1000.0 * Dt)
            {
                var picked = s >= 5f;
                heard = s >= 5f + late;
                foreach (var (screen, said, own) in new[] { (mine, picked, true), (theirs, heard, false) })
                {
                    var layer = screen.Layer;
                    var was = layer.Clock;
                    layer.Pause(!said, mine: said && own);
                    screen.Frame();
                    if (layer.TakeStarted())
                        beat = new AnimBeat((long)now, layer.GoesOnAt, beat.Speed);
                    var stands = layer.PausedOrStarts;
                    layer.Shared = MathF.Max(0f, stands ? beat.Speed : beat.Toward(layer.Soon, (long)now, layer.Round));
                    if (said)
                        (fastest, back) = (Math.Max(fastest, (layer.Clock - was) / Dt), Math.Min(back, (layer.Clock - was) / Dt));

                    // Where each is to be by the next frame, against the clock of the two as it is in this one: as the plugin reckons.
                    fromBeat = own ? Off(layer.Soon, beat.Where((long)now)) : Math.Max(fromBeat, Off(layer.Soon, beat.Where((long)now)));
                }
            }

            var apart = Off(mine.Layer.Clock, theirs.Layer.Clock);
            ok &= apart < 0.03 && fromBeat < 0.03 && fastest <= (pace + AnimBeat.CatchUp) * 1.001 && back > -1e-6 && !mine.Layer.PausedOrStarts && !theirs.Layer.PausedOrStarts;
            says.Add($"heard {late:F2} s late at {pace:F1}: {apart * 1000.0:F0} ms apart, {fromBeat * 1000.0:F0} from the clock of the two, {fastest / pace:F2} of the pace at the most");
        }

        t.Check($"outside, two screens: one picks a place and the other hears of it late; twenty seconds on both are at the same moment, with nobody ever going back or hurrying ({string.Join("; ", says)})", ok);
    }

    /// <summary> The round of the two: on from the first moment, with both places to pick and nothing kept out until Outside is picked, and what each screen says of standing still. </summary>
    private static void OutInTheRound(T t)
    {
        var both = new PickSockets("Vagina", "Anus", SocketPick.None, true, true, Finishes: true);
        var waits = new IntimateRun { In = false, StandsOut = true, Sockets = both };
        var plain = new IntimateRun();
        waits.Frame();
        plain.Frame();
        var atOnce = waits.State.Active && !plain.State.Active;
        waits.Wait(0.5f);
        var view = waits.View;
        t.Check($"outside, round: standing still the round is on in its first frame, where one that waits for something to go in is not; the menu's row shows with nothing picked, Outside not lit ({view.SocketIn}) and both places in reach",
            atOnce && view is { ShowSockets: true, MayPickSocket: true, SocketIn: -1 } && view.SocketReach is [true, true, true] && view.SocketPicked == -1);

        var state = waits.State;
        var keptOut = !state.KeepsOut(waits.Micros) && state.Share(waits.Micros).Paused && state.PartnerPaused;

        // Nothing is lit while it stands with nothing picked, wherever the plug is: any place can be clicked. Outside picked while it stands: then it is kept out, and the row has Outside lit.
        var picksOut = new IntimateRun { In = false, StandsOut = true, Sockets = both };
        picksOut.Wait(0.5f);
        var before = !picksOut.State.KeepsOut(picksOut.Micros) && picksOut.View is { SocketPicked: -1, SocketIn: -1 };
        var saysBefore = picksOut.View.SocketNote;
        picksOut.PickSocket(SocketPick.Outside);
        picksOut.Wait(1.5f);
        // A round that is on and has the row, but does not stand still.
        var rowOnly = new IntimateRun { Sockets = both };
        rowOnly.Wait(2f);
        t.Check($"outside, round: while it stands still with nothing picked the menu says what it waits for (\"{saysBefore}\"), and no longer once a place is picked (\"{picksOut.View.SocketNote}\"); "
                + $"a round that is on with the same row but does not stand still never says it (\"{rowOnly.View.SocketNote}\", on {rowOnly.State.Active}, row {rowOnly.View.ShowSockets})",
            saysBefore == IntimateState.WaitsForAPick && picksOut.View.SocketNote.Length == 0 && rowOnly.State.Active && rowOnly.View.ShowSockets && rowOnly.View.SocketNote.Length == 0);
        // What a menu lights: the place picked, and with none picked the one it is in.
        var lit = picksOut.View.SocketPicked >= 0 ? picksOut.View.SocketPicked : picksOut.View.SocketIn;
        t.Check($"outside, round: nothing is kept out while it stands still with nothing picked, and no place is lit; with Outside picked it is kept out, and Outside is lit ({lit})",
            before && picksOut.State is { Active: true, Paused: true } && picksOut.State.KeepsOut(picksOut.Micros) && lit == 2);
        waits.Wait(8f);
        var together = !state.PartnerGoesOn(waits.Micros) && state.Active;

        // Theirs does not stand still, as with the switch off there: this one is not left standing alone. With a companion nobody says anything, and it stands on.
        var alone = new IntimateRun { In = false, StandsOut = true, Sockets = both, PartnerStands = false };
        alone.Wait(3f);
        var notYet = !alone.State.PartnerGoesOn(alone.Micros);
        alone.Wait(1.5f);
        var then = alone.State.PartnerGoesOn(alone.Micros);
        var companion = new IntimateRun { In = false, StandsOut = true, Sockets = both, Paired = false };
        companion.Wait(10f);
        t.Check("outside, round: nothing is kept out meanwhile and the partner is told that it stands still; where their screen says for four seconds that it does not stand still, this one goes on too, and with a companion it stands on",
            keptOut && together && notYet && then && companion.State is { Active: true, Paused: true } && !companion.State.PartnerGoesOn(companion.Micros));

        // Who picked: this screen, then the other one, then this one again.
        waits.PickSocket(SocketPick.Vagina);
        var here = state is { PickedHere: true, Socket.Pick: SocketPick.Vagina } && waits.Picks is [.., (SocketPick.Vagina, PickResult.Taken)] && !state.PartnerGoesOn(waits.Micros);
        waits.StandsOut = false;
        waits.In = true;
        waits.Wait(1f);
        var goes = state is { Active: true, Paused: false } && !state.KeepsOut(waits.Micros) && !state.Share(waits.Micros).Paused;
        waits.PartnerPicks(SocketPick.Outside);
        waits.Wait(0.2f);
        var theirs = state is { PickedHere: false, Socket.Pick: SocketPick.Outside };
        waits.PickSocket(SocketPick.Anus);
        t.Check("outside, round: a place picked here is this screen's own pick and is taken though nothing is in yet; one the other screen makes is theirs, and the next one here this screen's again",
            here && goes && theirs && state is { PickedHere: true, Socket.Pick: SocketPick.Anus });

        // Not allowed, as with intimate mode off: nothing stands still for it, and nothing is said.
        var off = new IntimateRun { In = false, StandsOut = true, Allowed = false, Sockets = both };
        off.Wait(2f);
        t.Check("outside, round: where intimate mode is not allowed no round begins for it and nothing is said of standing still", off.State is { Active: false, Paused: false } && !off.State.Share(off.Micros).Paused);
    }

    /// <summary> What each screen says of it to the other, to whoever watches, and of what it knows. </summary>
    private static void OutOnTheWire(T t)
    {
        Span<byte> record = stackalloc byte[IntimateWire.Bytes];
        var flow = new IntimateShared(7, 3, false, 0, Mine: true, KnowsFinish: true, SaysRock: true, Rocks: true);
        IntimateWire.Write(record, IntimateWire.Says.On, flow with { Paused = true }, default);
        var read = IntimateWire.TryRead(record, out _, out var heard, out _) && heard is { Paused: true, Rests: false, SaysRock: true, Rocks: true, Rev: 7 } && record[8] == 2;
        IntimateWire.Write(record, IntimateWire.Says.On, flow with { Paused = true, Rests = true }, default);
        var both = IntimateWire.TryRead(record, out _, out heard, out _) && heard is { Paused: true, Rests: true } && record[8] == 3;
        IntimateWire.Write(record, IntimateWire.Says.On, flow with { Rests = true }, default);
        var rests = IntimateWire.TryRead(record, out _, out heard, out _) && heard is { Paused: false, Rests: true };
        IntimateWire.Write(record, IntimateWire.Says.On, flow, default);
        var none = IntimateWire.TryRead(record, out _, out heard, out _) && heard is { Paused: false, Rests: false } && record[8] == 0;
        t.Check("outside, wire: that a screen stands still is said to the partner in a bit of its own, beside the one for resting, and one from before says nothing of it", read && both && rests && none);

        RoundWire.Write(record, IntimateWire.Says.On, flow with { Paused = true, Socket = SocketPick.None }, RoundWire.Has.Gives | RoundWire.Has.InStep, 0x01020304);
        var watched = RoundWire.TryRead(record, out _, out heard, out var has, out var with) && heard is { Paused: true, SaysRock: false } && has == (RoundWire.Has.Gives | RoundWire.Has.InStep) && with == 0x01020304
                      && record[29] == 4;
        RoundWire.Write(record, IntimateWire.Says.On, flow with { Socket = SocketPick.Vagina }, RoundWire.Has.Gives, 0x01020304);
        var goes = RoundWire.TryRead(record, out _, out heard, out _, out _) && heard is { Paused: false, Socket: SocketPick.Vagina } && record[29] == 0;
        t.Check("outside, wire: whoever watches the two is told the same in the round record, and nothing once a place is picked", watched && goes);

        // What a build knows: said in the live box only, and without it all else is as it was.
        var plain = new byte[PairCrypto.LiveBytes];
        ToolsWire.WriteTail(plain, ToolsWire.ThisBuild);
        var all = ToolsWire.ReadTail(plain);
        ToolsWire.WriteTail(plain, ToolsWire.ThisBuild & ~ToolsWire.Knows.Pauses);
        var without = ToolsWire.ReadTail(plain);
        t.Check($"outside, wire: a build says that it stands still outside ({all.HasFlag(ToolsWire.Knows.Pauses)}), and with its switch off it says all it knows but that ({without})",
            all == ToolsWire.ThisBuild && all.HasFlag(ToolsWire.Knows.Pauses) && without == (ToolsWire.ThisBuild & ~ToolsWire.Knows.Pauses) && without.HasFlag(ToolsWire.Knows.Rounds | ToolsWire.Knows.Duos));
    }
}
