using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Entwine.Clothes;
using Entwine.Deform;

namespace Entwine.Windows;

/// <summary> Pulling clothes off with the mouse: a hold on a place with clothes and a pull, over the body or off it. A top comes off quickest up, a bottom down. </summary>
internal sealed partial class ActInput
{
    private readonly Tug tug = new();

    /// <summary> How far along the body its up is looked at on screen, in metres. </summary>
    private const float UpAhead = 0.1f;

    /// <summary> Shorter than this on screen, in pixels, up can't be told: looked at from straight above, say. </summary>
    private const float UpLeast = 3f;

    /// <summary> How far the body goes round a place, an arm and a leg, in metres, for whether the mouse is still over it. </summary>
    private const float RoundPlace = 0.07f, RoundArm = 0.06f, RoundLeg = 0.08f;

    /// <summary> Let go within this many seconds after something came off, the hand comes away too, Holds stay on or not. </summary>
    private const double AwayWithin = 1.0;

    /// <summary> How fast the mouse goes is looked at over this long, and whether it rests over this long, in seconds. </summary>
    private const double HurryFor = 0.08, RestFor = 0.2;

    /// <summary> Moved less than this meanwhile it rests, in metres. </summary>
    private const float Rest = 0.02f;

    /// <summary> So many times it is said at the hand how to pull; who has done it that often knows. </summary>
    internal const int Lessons = 3;

    /// <summary> Whether the key for things was down while the button was, and that the keys came up in this very frame. </summary>
    private bool thingKeyWas, keysJustUp;

    /// <summary> Where the mouse was of late, while the button is down: a pull is measured from every one of them, and the best counts. </summary>
    private readonly List<(double At, Vector2 Mouse)> trail = new();

    /// <summary> Where the mouse was last while it was over the body. </summary>
    private Vector2 lastOver;

    /// <summary> For the checks: how tight the cloth is, and what it would come to. </summary>
    internal (float Tight, (Piece Piece, bool Off)? Means) TugSeen => (tug.Tight, press?.Tugging);

    /// <summary> A press begins: whether there are clothes under it that may come off. </summary>
    private void TakeHold(Press started)
    {
        tug.Drop();
        trail.Clear();
        trail.Add((started.At, started.From));
        lastOver = started.From;
        if (mine == null || started.Feet || !started.HasHold || started.HoldSpot.IsShaft || plugin.Clothes is not { } clothes)
            return;

        clothes.Held(started.Owner);
        started.Cloth = Grip.At(started.HoldSpot.Setup.Template);
        started.ByArm = started.HoldSpot.Setup.Template is PartTemplates.Shoulders or PartTemplates.UpperArms;
        if (started.Cloth is { Top: true } or { Bottom: true })
            started.Loose = clothes.Offered(mine, started.Owner);
    }

    /// <summary> Every frame with the button down: where the mouse is now, and what is too long ago goes. </summary>
    private void Remember(Vector2 mouse)
    {
        var (now, old) = (ImGui.GetTime(), 0);
        while (old < trail.Count && now - trail[old].At > Tug.Remembers)
            old++;
        trail.RemoveRange(0, old);
        if (trail.Count == 0 || now - trail[^1].At >= 1.0 / 60.0)
            trail.Add((now, mouse));
    }

    /// <summary> How far the mouse came in the last moments, in metres; null with a press younger than that. </summary>
    private float? CameIn(Press on, Vector2 mouse, double moments, out float seconds)
    {
        var (now, scale) = (ImGui.GetTime(), Closeness(on.HoldSpot.WorldPos));
        seconds = 0f;
        for (var i = trail.Count - 1; i >= 0 && scale > 0f; i--)
        {
            seconds = (float)(now - trail[i].At);
            if (seconds >= moments)
                return Vector2.Distance(mouse, trail[i].Mouse) / scale;
        }

        return null;
    }

    /// <summary> A hand picked up goes on to nobody and nothing while it moves as fast as a pull, nor just after one: where it is meant to go shows once the mouse slows down. </summary>
    private bool Pulling(Vector2 mouse)
    {
        if (press is not { } on)
            return false;

        return on.PulledAt is { } at && ImGui.GetTime() - at < AwayWithin
            || on.Loose != Loose.None && (CameIn(on, mouse, HurryFor, out var seconds) is not { } came || came > 0.5f * Tug.Short / Tug.QuickFor * seconds);
    }

    /// <summary> Every frame of a hold: how tight the cloth is by now. True when it came off with the mouse beside the body, and the hold is over with it; over the body the hand stays. </summary>
    private bool Tugs(Vector2 mouse)
    {
        if (press is not { Thing: false, Feet: false } on || on.Cloth is (false, false) || on.PulledAt != null || mine == null || plugin.Clothes is not { } clothes)
            return false;

        on.Loose = clothes.Offered(mine, on.Owner);
        on.HandAt = handShown ? handAt : null;
        var over = Over(on, mouse);
        if (over)
            lastOver = mouse;

        var best = Best(on, mouse, over);
        on.Tugging = best.Means;

        // A hand picked up may be on its way to somebody else: beside the body it pulls only once the mouse rests there, with nobody and nothing to go on to.
        if (on.Picked && !over)
            best.Tight = on.NotThere ? 0f : CameIn(on, mouse, RestFor, out _) < Rest ? best.Tight : MathF.Min(best.Tight, 0.95f);
        if (!tug.Step(best.Tight, ImGui.GetIO().DeltaTime) || best.Means is not { } means)
            return false;

        Takes(on, means);
        if (over)
            return false;

        Free();
        EndPress();
        return true;
    }

    /// <summary> The button comes up: a pull that went far enough by then counts, also one so quick that no hand was there yet. True when the press is over with it. </summary>
    private bool LetGoPulls(Vector2 mouse)
    {
        if (press is not { Thing: false, Feet: false } on || on.Cloth is (false, false) || mine == null)
            return false;

        if (on.PulledAt == null && plugin.Clothes is { } clothes && (on.Loose = clothes.Offered(mine, on.Owner)) != Loose.None)
        {
            // A hand picked up goes where it is let go, if there is somebody or something; only else it pulled. A click on its mark only takes it off.
            var over = Over(on, mouse);
            if (on.Picked && !over && (Vector2.Distance(mouse, on.From) < Gesture.WayFrom || OffSkin(mouse) || on.NotThere))
                return false;
            if (Best(on, mouse, over) is { Tight: >= 1f, Means: { } means })
                Takes(on, means);
        }

        if (on.PulledAt is not { } at || ImGui.GetTime() - at > AwayWithin)
            return false;

        if (on.Holding)
            Free();
        EndPress();
        return true;
    }

    /// <summary> The keys came up before the button, as they do half the time: as when the button does. The frame has not got the bodies: a hand picked up needs them, to go on to whom it was on its way to. </summary>
    private bool KeysUpPull(Vector2 mouse)
    {
        if (press is not { Thing: false } on || !plugin.Configuration.Works)
            return false;

        lock (plugin.Deformer.Gate)
        {
            mine ??= Holder(playAs);
            if (!on.Picked || on.PulledAt != null || on.Loose == Loose.None || Over(on, mouse))
                return LetGoPulls(mouse);

            keysJustUp = true;
            Collect(true);
            var went = mine != null && OffSkin(mouse);
            keysJustUp = false;
            return went && press is not { Thing: false };
        }
    }

    /// <summary> Whether the mouse is over the body that is held, wherever on it. </summary>
    private bool Over(Press on, Vector2 mouse) => BodyOf(on.Owner) is { } body && Probe(hold: true, mouse, body).Found || OverBody(on, mouse);

    /// <summary> The tightest of the ways to pull. </summary>
    private (float Tight, (Piece Piece, bool Off)? Means) Best(Press on, Vector2 mouse, bool over)
    {
        var ups = Ups(on);
        var best = Dragged(on, mouse, ups);
        return !over && Away(on, mouse, ups) is var away && away.Tight > best.Tight ? away : best;
    }

    /// <summary> It comes off, or goes back on. The same press takes nothing more. </summary>
    private void Takes(Press on, (Piece Piece, bool Off) means)
    {
        // Whether it still may be is asked once more: adult content may be off by now.
        if (plugin.Clothes is { } clothes && clothes.Offered(mine!, on.Owner).HasFlag(means switch { (Piece.Top, true) => Loose.TopOff, (Piece.Top, false) => Loose.TopOn, (_, true) => Loose.BottomOff, _ => Loose.BottomOn }))
            clothes.Pull(on.Owner, means.Piece, means.Off);

        (on.Loose, on.Tugging, on.PulledAt) = (Loose.None, null, ImGui.GetTime());
        tug.Drop();
    }

    /// <summary> How tight a drag of the last moments makes it, wherever the mouse went: only the mouse counts, so a body or a camera that moves under it pulls at nothing. </summary>
    private (float Tight, (Piece Piece, bool Off)? Means) Dragged(Press on, Vector2 mouse, (Vector2 Trunk, Vector2 Limb) ups)
    {
        var (now, scale, screen) = (ImGui.GetTime(), Closeness(on.HoldSpot.WorldPos), ImGui.GetIO().DisplaySize.Y);

        // Slowly along the body only the user's own and their companions' come off, as a pair is asked each time; and a hand picked up is only being put elsewhere.
        var quick = on.Picked || !on.Owner.Runtime.IsLocal && !on.Owner.FromCompanion;

        // A click may be a slap that swings: that only pulls when it goes far, and the way the piece comes off.
        var swing = on is { Holding: false, HasPat: true } && Slaps(on.Owner, on.PatSpot, on.Feet);
        var best = (Tight: 0f, Means: ((Piece Piece, bool Off)?)null);
        foreach (var (at, was) in trail)
        {
            var (seconds, up) = ((float)(now - at), Up(on, mouse - was, ups));
            if (quick && seconds > Tug.QuickFor || Grip.Means(on.Cloth, up, on.Loose) is not { Off: true } means)
                continue;

            // Down an arm a hand only strokes, however fast.
            var along = means.Piece == Piece.Top ? up : -up;
            if ((on.ByArm || swing) && along <= Grip.Along)
                continue;

            var need = Tug.Need(seconds, along);
            var tight = Tug.Of(Vector2.Distance(mouse, was), swing ? MathF.Max(need, Tug.Long) : need, scale, screen);
            if (tight > best.Tight)
                best = (tight, means);
        }

        return best;
    }

    /// <summary> How tight it is with the mouse beside the body, however slowly it went there: from the hand, and from where the mouse left the body. </summary>
    private (float Tight, (Piece Piece, bool Off)? Means) Away(Press on, Vector2 mouse, (Vector2 Trunk, Vector2 Limb) ups)
    {
        if (on.HandAt is not { } hold || Grip.Means(on.Cloth, Up(on, mouse - on.From, ups), on.Loose) is not { } means)
            return (0f, null);

        // From the edge only what leads away from the hand counts: a mouse on its way back to a body that moved pulls at nothing.
        var (scale, screen, off) = (Closeness(on.HoldSpot.WorldPos), ImGui.GetIO().DisplaySize.Y, mouse - hold);
        var past = off.LengthSquared() < 1f ? 0f : MathF.Max(0f, Vector2.Dot(mouse - lastOver, Vector2.Normalize(off)));
        var (hand, edge) = means.Off ? (Tug.Short, Tug.Edge) : (Tug.Back, Tug.BackEdge);
        return (MathF.Min(Tug.Of(off.Length(), hand, scale, screen), Tug.Of(past, edge, scale, screen)), means);
    }

    /// <summary> Whether the mouse shows over any of a body: also over a shin and places that are closed, where no hand can go; over an arm only with a hold that began on one, as it hangs in the way of every other. </summary>
    private bool OverBody(Press on, Vector2 mouse)
    {
        var body = on.Owner.Runtime;
        foreach (var spot in body.Spots)
        {
            if (spot.Found && Shows(spot.WorldPos, out var at) && Vector2.Distance(mouse, at) < RoundPlace * Closeness(spot.WorldPos))
                return true;
        }

        foreach (var arm in body.Hands)
        {
            if (on.ByArm && arm is { Standard: true, Found: true } && (Along(arm.UpperWorld, arm.LowerWorld, RoundArm, mouse) || Along(arm.LowerWorld, arm.ShownGripWorld, RoundArm, mouse)))
                return true;
        }

        foreach (var leg in body.Feet)
        {
            if (leg.Found && (Along(leg.UpperWorld, leg.LowerWorld, RoundLeg, mouse) || Along(leg.LowerWorld, leg.GripWorld, RoundLeg, mouse)))
                return true;
        }

        return false;
    }

    /// <summary> Whether a point of the screen lies this close to the line between two points of the world. </summary>
    private static bool Along(Vector3 one, Vector3 other, float round, Vector2 mouse)
    {
        if (!Shows(one, out var from) || !Shows(other, out var to))
            return false;

        var way = to - from;
        var share = way.LengthSquared() < 1e-3f ? 0f : Math.Clamp(Vector2.Dot(mouse - from, way) / way.LengthSquared(), 0f, 1f);
        return Vector2.Distance(mouse, from + way * share) < round * Closeness(Vector3.Lerp(one, other, share));
    }

    /// <summary> Which way is up on screen where the hand is, each one long or nothing where that can't be told: up the trunk as it stands, bends or lies, and up the leg. </summary>
    private static (Vector2 Trunk, Vector2 Limb) Ups(Press on)
    {
        var spot = on.HoldSpot;
        var trunk = OnScreen(spot, ThingPick.Trunk(on.Owner.Runtime, out var low, out var top, out _, out _) && Vector3.DistanceSquared(low, top) > 1e-4f
            ? Vector3.Normalize(top - low) : Vector3.Transform(Vector3.UnitY, spot.FrameRot));
        return (trunk, spot.Setup.Template is PartTemplates.Thighs or PartTemplates.InnerThighs or PartTemplates.LowerLegs && spot.LineWorld.LengthSquared() > 1e-6f
            ? OnScreen(spot, -Vector3.Normalize(spot.LineWorld)) : trunk);
    }

    private static Vector2 OnScreen(SpotState spot, Vector3 way)
        => Shows(spot.WorldPos, out var at) && Shows(spot.WorldPos + way * UpAhead, out var ahead) && Vector2.Distance(at, ahead) >= UpLeast ? Vector2.Normalize(ahead - at) : Vector2.Zero;

    /// <summary> How far a pull goes up the body as it lies on screen: 1 straight to the head, -1 straight to the feet, 0 across or where that can't be told. A bottom goes down the leg as well, however that is bent. </summary>
    private static float Up(Press on, Vector2 way, (Vector2 Trunk, Vector2 Limb) ups)
    {
        if (way.LengthSquared() < 1f)
            return 0f;

        way = Vector2.Normalize(way);
        var up = Vector2.Dot(way, ups.Trunk);
        return on.Cloth.Top ? up : MathF.Min(up, Vector2.Dot(way, ups.Limb));
    }

    /// <summary> The cloth in the hand: a ring that fills as it gets tight, and what is about to happen; before that, the first few times, how to pull. </summary>
    private void DrawTug(ImDrawListPtr list)
    {
        if (press is not { Thing: false, Holding: true } on || on.Loose == Loose.None || !handShown)
            return;

        var shown = Math.Clamp((tug.Tight - 0.1f) * 4f, 0f, 1f);
        if (on.Tugging is not { } means || shown <= 0f)
        {
            if (plugin.Configuration.PullsDone < Lessons && ImGui.GetTime() - on.At > 0.5)
                Say(list, Under(PadRound(on) / S), HowTo(on), mineTone, 0.85f);
            return;
        }

        var (radius, tone) = (20f * S, means.Off ? mineTone : keptTone);
        list.AddCircle(handAt, radius, Dark(0.5f * shown), 40, 5f * S);
        list.PathClear();
        list.PathArcTo(handAt, radius, -MathF.PI * 0.5f, -MathF.PI * 0.5f + MathF.Tau * tug.Tight, 40);
        list.PathStroke(Theme.U32(tone, 0.95f * shown), ImDrawFlags.None, 3f * S);
        Say(list, Under(radius / S, over: means is (Piece.Top, true)), (means.Piece, means.Off) switch
        {
            (Piece.Top, true) => "Top off",
            (Piece.Top, false) => "Top back on",
            (_, true) => "Bottom off",
            _ => "Bottom back on",
        }, tone, shown);

        // Under the hand; over it where that comes after it from below, or the screen ends right there.
        Vector2 Under(float round, bool over = false) => handAt + new Vector2(0f, !over && handAt.Y + (round + 28f) * S < ImGui.GetIO().DisplaySize.Y ? (round + 6f) * S : -(round + 24f) * S);
    }

    /// <summary> How far the mark of the hand goes round it on screen, in pixels. </summary>
    private float PadRound(Press on)
        => on.Hands.Count > 0 && (on.Hands[0].Right ? rightHand : leftHand) is { } hand ? 1.2f * PadSize(hand) * Closeness(on.HoldSpot.WorldPos) : 0f;

    /// <summary> Which way to pull here, for what can come off: "Pull up: top off". </summary>
    private static string HowTo(Press on)
    {
        var (top, bottom) = (on.Cloth.Top && on.Loose.HasFlag(Loose.TopOff), on.Cloth.Bottom && on.Loose.HasFlag(Loose.BottomOff));
        return top && bottom ? "Pull up: top off. Down: bottom off" : top ? "Pull up: top off" : bottom ? "Pull down: bottom off" : string.Empty;
    }
}
