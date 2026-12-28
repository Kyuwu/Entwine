using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Entwine.Deform;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace Entwine.Windows;

/// <summary> Touching things with the mouse: the ground, a wall, whatever the world's ray meets. A limb put on a thing stays there by itself; a press on the user's own hand or
/// foot picks it up. Only with the touch key itself held. Which limb a thing is for and where on it that goes is ThingPick's. </summary>
internal sealed partial class ActInput
{
    /// <summary> How long after a press on skin has ended things take no press, in seconds: a click just off the skin does not land on the floor behind. </summary>
    private const double SkinGuard = 0.3;

    /// <summary> The user's own limb is under the mouse inside its pad made this much larger, or this many pixels from its middle at the least. </summary>
    private const float LimbCatch = 1.15f, LimbLeast = 10f;

    /// <summary> How far behind what the ray meets a limb of the user's own may be and still count as on top, in metres: along the ray, as a sole stands a little above the ground, and
    /// behind the face of something upright. </summary>
    private const float LimbDepth = 0.15f, LimbBehind = 0.03f;

    /// <summary> How much nearer the eye than the skin behind it a thing has to be for the mouse to be on the thing, in metres: where that skin is out of reach, and where it is not. </summary>
    private const float BeforeFarSkin = 0.1f, BeforeSkin = 0.35f;

    /// <summary> How long the body stands before a limb of a press that the engine let go of goes out again, in seconds, and how little it moves to count as standing, in metres. </summary>
    private const double StandsFor = 0.3;
    private const float StandsWithin = 0.01f;

    private ThingHit overThing;

    /// <summary> This frame: the user's own free hand or foot under the mouse, where a press picks it up; the gap from the mouse to it on screen; and the way back to the camera. </summary>
    private HandState? limbUnder;
    private Vector2 limbGap;
    private Vector3 limbFacing;

    /// <summary> When the last press on skin ended, in the draw pass's seconds. </summary>
    private double skinEndedAt = double.NegativeInfinity;

    private WorldProbe.Ray? castRay;
    private WorldProbe.Ray CastRay => castRay ??= Cast;
    private ThingPick? picker;

    /// <summary> Where the body stood while the engine had let go of a limb of the press, since when, and when such a limb was last asked for anew. </summary>
    private Vector3 stoodAt;
    private double stoodSince, askedAgainAt;

    /// <summary> What picks the limb and its place, told of this frame's limbs and every body that is seen. </summary>
    private ThingPick Picker()
    {
        var pick = picker ??= new ThingPick(CastRay);
        (pick.Own, pick.Right, pick.Left, pick.RightFoot, pick.LeftFoot, pick.Feet) = (mine?.Runtime, rightHand, leftHand, rightFoot, leftFoot, withFeet);
        pick.Bodies.Clear();
        foreach (var other in plugin.Deformer.Scene)
        {
            if (other.Present && !other.Hidden)
                pick.Bodies.Add(other.Runtime);
        }

        return pick;
    }

    /// <summary> The touch key itself is down, or the one for both: only then do things take a press, never with Keep mouse on alone, so the camera keeps every other click. </summary>
    private bool ThingKey()
    {
        var config = plugin.Configuration;
        return config.TouchThings && (KeyDown(config.ActKey) || KeyDown(config.ActBothKey));
    }

    /// <summary> Switches touching the ground, walls and furniture on or off. Off, every hand and foot that is on a thing lets go of it, a companion's too: nothing is left there that could
    /// not be put there. </summary>
    internal void SetThings(bool on)
    {
        var config = plugin.Configuration;
        config.TouchThings = on;
        config.Save();
        FileLog.Write($"touching things switched {(on ? "on" : "off")}");
        if (on)
            return;

        if (press is { Thing: true })
            Stop();
        foreach (var hold in new List<KeptHold>(kept).Concat(keptOf.Values.SelectMany(static holds => holds)).Where(static hold => hold.World != null).ToList())
            Lift(hold);
    }

    /// <summary> True while the press under way has a limb on a thing, which stays there however the press ends. </summary>
    private bool ThingStays() => press is { Thing: true, HasThing: true } && (press.Holding || press.Picked);

    /// <summary> The middle button while a hand or foot is held on a thing: the body bends for it the other way from then on, teasing or as anybody would, and the press goes on.
    /// Nothing without adult content, or on a body kept out of it. </summary>
    private void FlipBend()
    {
        var config = plugin.Configuration;
        if (!config.AdultContent || mine is not { Runtime.NoAdult: false } me)
            return;

        var setup = config.SetupFor(me.Name);
        var teases = setup.Bend != BendPose.Teasing;
        setup.Bend = teases ? BendPose.Teasing : BendPose.Neutral;
        config.Save();

        // No quick click any more: let go at once on the mark of a limb that stays, the limb is not taken off.
        press!.At -= 1.0;
        FileLog.Write($"bends for things: {(teases ? "teasing" : "neutral")}, by the middle mouse button");
        plugin.Toasts.Say(teases ? PartsEditor.TeaseTile : "Neutral", teases ? "Ass up, back arched." : AsSelf ? "You bend as anyone would." : "Bends as anyone would.", ToastKind.Info, TimeSpan.FromSeconds(3));
    }

    /// <summary> A press on skin that went on until now has ended: things wait <see cref="SkinGuard"/> before they take a press. </summary>
    private void SkinEnded(bool wasOnSkin)
    {
        if (wasOnSkin && press is not { Thing: false })
            skinEndedAt = ImGui.GetTime();
    }

    /// <summary> True where a thing stands before the skin under the mouse, as a table before somebody's legs: the mouse is on the thing then. By a little for skin out of reach, by more for
    /// skin that is not, and then only for what the game itself lets nobody through and a limb gets to. Only with the touch key itself held. </summary>
    private bool ThingBeforeSkin(Vector2 mouse, in Hit skin)
    {
        if (!skin.Found || mine == null || !ThingKey() || !Pointer(mouse, out var from, out var way))
            return false;

        var pick = Picker();
        if (!pick.Find(from, way, past: false, out var spot, out _))
            return false;

        var before = Vector3.Dot(skin.World - from, way) - spot.Distance;
        if (!skin.InReach && !FootReach(skin.Body, skin.Spot, skin.World))
            return before >= BeforeFarSkin;
        return before >= BeforeSkin && spot.Material != 0 && pick.Aim(spot, both: false).InReach;
    }

    /// <summary> With no press, after skin: the user's own free limb under the mouse, else a thing the ray meets. Only with the touch key itself held,
    /// no skin under the mouse, no window of the user's under it, and no press on skin just ended. </summary>
    private void ProbeThing(int mode, Vector2 mouse)
    {
        if (mode == 0 || mine == null || !ThingKey() || overPat.Found || overHold.Found || ImGui.GetTime() - skinEndedAt < SkinGuard
            || (press == null && GameWindowUnder())
            || (!catcherHovered && !catcherTook && ImGui.IsWindowHovered(ImGuiHoveredFlags.AnyWindow)) || !Pointer(mouse, out var from, out var way))
            return;

        limbFacing = -way;
        var pick = Picker();
        var met = pick.Find(from, way, past: false, out var spot, out var blocked);
        limbUnder = OwnLimbUnder(mouse, from, way, met ? spot : null, blocked);
        if (limbUnder != null || !met)
            return;

        overThing = pick.Aim(spot, both: mode == 2);
        if (overThing.Feet)
            (rightHand, leftHand, withFeet) = (pick.Right, pick.Left, true);
    }

    /// <summary> True with a window or a bar of the game's own under the mouse: a click there is for that. Name plates are no window. Only read, and never on the preview. </summary>
    private unsafe bool GameWindowUnder()
    {
        if (WorldSource != null)
            return false;

        try
        {
            var stage = AtkStage.Instance();
            var under = stage == null || stage->AtkCollisionManager == null ? null : stage->AtkCollisionManager->IntersectingAddon;
            return under != null && under->NameString != "NamePlate";
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary> The user's own hand or foot under the mouse, free to be picked up: by where it shows and its pad's size there, whatever the bar says.
    /// One with a hold or pet of its own goes by its mark; one behind a thing or somebody is not under the mouse. </summary>
    private HandState? OwnLimbUnder(Vector2 mouse, Vector3 from, Vector3 way, WorldSpot? thing, float blocked)
    {
        var hidden = thing?.Distance ?? blocked;
        HandState? found = null;
        var best = float.MaxValue;
        foreach (var limb in mine!.Runtime.Limbs)
        {
            if (!limb.Found || !limb.Setup.Enabled || !(limb.Foot ? limb.HasPalm : limb.Standard) || limb.Act != null || limb.Asked != null
                || Vector3.Dot(limb.ShownGripWorld - from, way) > hidden + LimbDepth
                || (thing is { } on && MathF.Abs(on.Normal.Y) < 0.5f && Vector3.Dot(on.Point - limb.ShownGripWorld, on.Normal) > LimbBehind)
                || !Lay(null, null, limb, limb.ShownGripWorld, PadSize(limb) * LimbCatch, -way, out var middle, out var pixels, out _))
                continue;

            var away = Vector2.Distance(mouse, middle);
            var share = away / MathF.Max(pixels, 1f);
            if ((!InsidePad(mouse) && away > LimbLeast * S) || share >= best)
                continue;

            (found, best, limbGap) = (limb, share, middle - mouse);
        }

        return found;
    }

    /// <summary> True where a point of the screen is inside the pad last laid (see Lay); its edge goes round one way. </summary>
    private bool InsidePad(Vector2 point)
    {
        var sign = 0;
        for (var i = 0; i < PadSteps; i++)
        {
            var (a, b) = (padAt[i], padAt[(i + 1) % PadSteps]);
            var cross = (b.X - a.X) * (point.Y - a.Y) - (b.Y - a.Y) * (point.X - a.X);
            if (MathF.Abs(cross) < 1e-6f)
                continue;

            var side = cross > 0f ? 1 : -1;
            if (sign != 0 && side != sign)
                return false;
            sign = side;
        }

        return sign != 0;
    }

    /// <summary> A press begins on a thing: which limb or limbs it is for is settled now, where they go once it has lasted as long as a hold takes. </summary>
    private void BeginThing(Vector2 mouse, ImGuiMouseButton button)
    {
        var hit = overThing;
        var started = new Press { Owner = mine!, Button = button, From = mouse, At = ImGui.GetTime(), Feet = hit.Feet, Thing = true, Place = hit.Spot.Kind };
        var right = button == ImGuiMouseButton.Right;
        if (hit.Both && rightHand != null && leftHand != null)
        {
            // Both come along: the second waits where it has no place yet, and gets one as the mouse goes on.
            right = hit.PointRight;
            started.Hands.Add(new Doing(right, ++serial, false));
            started.Hands.Add(new Doing(!right, ++serial, true));
            (started.BothRight, started.BothLeft) = (LinkEngine.RootStands(rightHand), LinkEngine.RootStands(leftHand));
        }
        else
        {
            right = Picker().TakesRight(hit, right);
            started.Hands.Add(new Doing(right, ++serial, false));
        }

        var spot = right ? hit.RightSpot : hit.LeftSpot;
        PressedThing(started, spot.Point, spot.Normal, hit.Twin.Point, hit.Twin.Normal);
        press = started;
        lock (plugin.Deformer.Gate)
            FileLog.Write($"touch: {ThingWords(hit, button)} The {(right ? "right" : "left")} one goes{(hit.Both ? ", the other with it" : string.Empty)}");
    }

    /// <summary> A press on the user's own free hand or foot: it is in the hand, to be put on whatever the ray meets; the gap to the mouse is kept, so it does not jump. </summary>
    private void PickLimb(HandState limb, Vector2 mouse, ImGuiMouseButton button)
    {
        if (mine == null)
            return;

        var started = new Press { Owner = mine, Button = button, From = mouse, At = ImGui.GetTime(), Feet = limb.Foot, Thing = true, Picked = true, Gap = limbGap };

        // The ray through it meets the surface beyond it: kept from there to just under the limb, so it does not jump as the mouse sets off.
        if (Pointer(mouse + limbGap, out var from, out var way) && Picker().Find(from, way, past: true, out var spot, out _))
        {
            var grip = limb.ShownGripWorld;
            var up = Vector3.Dot(grip - spot.Point, spot.Normal);
            started.Slide = MathF.Abs(up) <= LimbDepth ? grip - spot.Normal * up - spot.Point : Vector3.Zero;
        }

        started.Hands.Add(new Doing(limb.IsRight, ++serial, false));
        PressedThing(started, limb.ShownGripWorld, limbFacing, default, default);
        press = started;
    }

    /// <summary> A press on the mark of a limb that stays on a thing: it is in the hand again, to move it or, with a quick click, to take it off.
    /// One that waits goes on with a new number once the mouse finds it a place it gets to. </summary>
    private void PickThing(KeptHold hold, WorldPlace place, Vector2 gap, Vector2 mouse, ImGuiMouseButton button)
    {
        if (mine == null || !Staying.Remove(hold))
            return;

        var number = hold.Running ? hold.Serial : ++serial;
        if (!hold.Running)
            plugin.Deformer.LetGo(mine, hold.Right, hold.Serial, hold.Feet);

        var started = new Press
        {
            Owner = mine, Button = button, From = mouse, At = ImGui.GetTime(), Place = hold.Place, Feet = hold.Feet,
            Thing = true, Picked = true, Holding = hold.Running, HasThing = true, ThingAt = place, Gap = gap,
        };
        started.Hands.Add(new Doing(hold.Right, number, false));
        PressedThing(started, place.Point, place.Normal, default, default);
        press = started;
    }

    /// <summary> Follows a press on a thing or on a limb of the user's own, with the scene's gate held. The limb goes where the mouse is on whatever the ray meets;
    /// let go, it stays there. A quick click on its mark, or the stay key held as it is let go, takes it off. </summary>
    private void FollowThing(Vector2 mouse)
    {
        var started = press!;
        var deformer = plugin.Deformer;
        var held = ImGui.GetTime() - started.At;
        if (ImGui.IsMouseDown(started.Button))
        {
            // A quick click on a thing does nothing: until the press lasts as long as a hold takes, nothing moves.
            if (!started.HasThing && held <= Gesture.TapWithin)
                return;

            // Over somebody it goes onto them; where it does not get to them it stays where it last was.
            var onto = OntoSkin(mouse);
            if (onto == Onto.There)
                return;

            var found = onto == Onto.Not && MoveThing(mouse);
            if (!started.HasThing || (!started.Holding && !found))
                return;
            if (started.Holding && found)
                AskAgain(started);

            foreach (var doing in started.Hands)
            {
                if (!doing.Mirrored)
                {
                    if (started.Holding)
                        deformer.HoldOnThing(mine!, doing.Right, started.Feet, doing.Serial, started.ThingAt!);
                    else
                        deformer.AskThing(mine!, doing.Right, started.Feet, doing.Serial, started.ThingAt!);
                }
                else if (started.HasTwin)
                {
                    if (started.TwinAsked)
                        deformer.HoldOnThing(mine!, doing.Right, started.Feet, doing.Serial, started.TwinAt!);
                    else
                        started.TwinAsked = deformer.AskThing(mine!, doing.Right, started.Feet, doing.Serial, started.TwinAt!);
                }
            }

            started.Holding = true;
            return;
        }

        var clicked = started.Picked && held <= PickTap && (mouse - started.From).Length() < Gesture.WayFrom;
        if (!clicked && !StayKeyHeld() && started.HasThing && (started.Holding || started.Picked))
        {
            KeepThing();
            return;
        }

        SayNothingCame(started, held);
        if (started.Holding || started.Picked)
            Free();
        EndPress();
    }

    /// <summary> A limb of the press that the engine let go of, as when its body walked off or an emote had it, goes out again with a new number once the body stands. </summary>
    private void AskAgain(Press started)
    {
        var (me, now) = (mine!.Runtime, ImGui.GetTime());
        if (!(Vector3.Distance(me.LastGameRoot, stoodAt) <= StandsWithin))
            (stoodAt, stoodSince) = (me.LastGameRoot, now);
        if (now - stoodSince < StandsFor || now - askedAgainAt < StandsFor)
            return;

        for (var i = 0; i < started.Hands.Count; i++)
        {
            var doing = started.Hands[i];
            if ((doing.Right ? rightHand : leftHand) is not { Act: null or { Phase: ActPhase.Return } } limb || (limb.EndedSerial != doing.Serial && limb.RefusedSerial != doing.Serial)
                || (doing.Mirrored ? started.TwinAt : started.ThingAt) is not { } place)
                continue;

            started.Hands[i] = doing = doing with { Serial = ++serial };
            limbs[LimbIndex(doing.Right, started.Feet)].AskedSerial = doing.Serial;
            plugin.Deformer.AskThing(mine!, doing.Right, started.Feet, doing.Serial, place);
            askedAgainAt = now;
        }
    }

    /// <summary> Takes the place of a press on a thing to where the mouse is now, and the second limb's with it.
    /// True when the first limb gets there; where the ray meets nothing, or nothing it gets to, it stays where it last was. </summary>
    private bool MoveThing(Vector2 mouse)
    {
        var started = press!;
        started.MissWhy = null;
        var first = started.Hands[0].Right ? rightHand : leftHand;
        if (first == null || mine == null || !Pointer(mouse + started.Gap, out var from, out var way))
            return false;

        var pick = Picker();
        if (!pick.Find(from, way, past: true, out var spot, out _))
            return false;

        // One picked up goes as far beside the ray as it was when it was taken, where the thing goes on there.
        var slide = started.Slide - spot.Normal * Vector3.Dot(started.Slide, spot.Normal);
        if (slide != Vector3.Zero && WorldProbe.FindNear(CastRay, spot.Point + slide, spot.Normal, out var beside) == null)
            spot = beside with { Distance = spot.Distance };

        var second = started.Hands.Count < 2 ? null : started.Hands[1].Right ? rightHand : leftHand;
        var on = (first.Act?.Serial == started.Hands[0].Serial ? LinkEngine.OnThing(first) : null) ?? started.ThingAt;
        var to = pick.Drag(spot, first, second, on, (started.BothRight, started.BothLeft));
        if (to.Why is { } why)
        {
            (started.MissSpot, started.MissWhy) = (to.Spot, why);
            return false;
        }

        (started.ThingAt, started.HasThing) = (new WorldPlace(to.Spot.Point, to.Spot.Normal, Vector3.Zero) { Wall = to.Spot.Wall, Edge = to.Spot.Edge }, true);
        Asking(started.Hands[0], started.ThingAt);
        if (to.Along)
        {
            (started.TwinAt, started.HasTwin) = (new WorldPlace(to.Twin.Point, to.Twin.Normal, Vector3.Zero) { Wall = to.Twin.Wall, Edge = to.Twin.Edge }, true);
            Asking(started.Hands[1], started.TwinAt);
        }

        return true;
    }

    /// <summary> The limbs of the press being let go stay where they are on the thing: from now on asked for without the mouse, by the place as the engine has it
    /// (where the body stood included, so walking off lets them go). One hold to a limb: an older one of the same limb ends. </summary>
    private void KeepThing()
    {
        if (press == null)
            return;

        lock (plugin.Deformer.Gate)
            KeepThing(press);
        ClearPins();
        press = null;
    }

    /// <summary> With the scene's gate held. The body is looked up where the frame has not got it: the touch key let go before the mouse button. </summary>
    private void KeepThing(Press done)
    {
        var deformer = plugin.Deformer;
        mine ??= Holder(playAs);
        if (mine == null)
            return;

        if (AsSelf)
            keptBy = deformer.LocalName;
        foreach (var doing in done.Hands)
        {
            if (doing.Mirrored ? !done.HasTwin : !done.HasThing)
                continue;

            var limb = (done.Feet ? mine.Runtime.Feet : mine.Runtime.Hands).Find(h => (done.Feet ? h.Foot : h.Standard) && h.IsRight == doing.Right);
            var place = (limb != null && limb.Act?.Serial == doing.Serial ? LinkEngine.OnThing(limb) : null) ?? (doing.Mirrored ? done.TwinAt : done.ThingAt);
            if (place == null)
                continue;

            // One the engine never took does not wait for a chance; one that lost its place for a moment counts from where the body stands now, so walking off ends it too.
            if (!place.Placed)
            {
                if (limb == null || limb.RefusedSerial == doing.Serial || LinkEngine.PlacedNow(mine.Runtime, place, Plugin.ClientState.TerritoryType) is not { } stood)
                {
                    deformer.LetGo(mine, doing.Right, doing.Serial, done.Feet);
                    continue;
                }

                place = stood;
            }

            Staying.RemoveAll(old => old.Right == doing.Right && old.Feet == done.Feet);
            Staying.Add(new KeptHold
            {
                Of = playAs, Owner = mine.Name, Place = place.Kind, Right = doing.Right, Feet = done.Feet, Own = true, On = Vector2.Zero,
                Serial = doing.Serial, Running = done.Holding, World = place,
            });
        }
    }

    /// <summary> A press on a thing, or on a limb of the user's own, has begun: each limb remembers where it is for, for its pad while the button is down. </summary>
    private void PressedThing(Press started, Vector3 at, Vector3 facing, Vector3 twinAt, Vector3 twinFacing)
    {
        foreach (var doing in started.Hands)
        {
            var limb = limbs[LimbIndex(doing.Right, started.Feet)];
            (limb.AskedSerial, limb.AskedOn, limb.AskedSpot, limb.AskedThing) = (doing.Serial, null, null, true);
            (limb.AskedAt, limb.AskedOut) = doing.Mirrored ? (twinAt, twinFacing) : (at, facing);
        }
    }

    /// <summary> Where the pad of one limb of the press shows while it is asked for. </summary>
    private void Asking(in Doing doing, WorldPlace place)
    {
        var limb = limbs[LimbIndex(doing.Right, press!.Feet)];
        if (limb.AskedSerial == doing.Serial)
            (limb.AskedAt, limb.AskedOut) = (place.Point, place.Normal);
    }
}
