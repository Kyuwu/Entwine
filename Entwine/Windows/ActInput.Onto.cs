using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Entwine.Deform;

namespace Entwine.Windows;

/// <summary> A hand or foot in the user's hand that goes over from a thing to somebody's skin, on to somebody else and back; and the nearest spot of somebody's skin that a limb gets to where the
/// mouse is on one it does not. </summary>
internal sealed partial class ActInput
{
    /// <summary> What comes of a limb that is dragged over somebody: it is not over anybody, it is on them now, or it does not get to them. </summary>
    private enum Onto
    {
        Not, There, TooFar,
    }

    /// <summary> The spot found last for a limb: which place on it and where on that the mouse was, where that took the limb (no place where it gets to none), and in which frame. </summary>
    private struct NearSpot
    {
        public HandState? Limb;
        public SpotState? For, To;
        public Vector2 At, On;
        public int Frame;
    }

    private readonly NearSpot[] nearSpots = new NearSpot[4];

    /// <summary> With the mouse this near where it was on the skin, in metres, a limb keeps the spot found for it while it gets there, or the pad would wander with every breath; and where there
    /// was none it is looked for again after so many frames. </summary>
    private const float NearSame = 0.012f;
    private const int NearAgain = 8;

    /// <summary> With Auto a foot goes where a hand would have to stay so much further from the mouse, in metres. </summary>
    private const float FootNearerBy = 0.08f;

    /// <summary> How far off the nearest allowed skin a point of somebody's body may be for a dragged limb to go there, in metres: hair, a skirt, a place in between. </summary>
    private const float SkinCatch = 0.2f;

    /// <summary> The user's own limb has to be so much nearer the eye than the skin under the mouse to be what the mouse is on, in metres. </summary>
    private const float LimbBefore = 0.02f;

    /// <summary> The point of somebody's skin nearest to the one the mouse is on that a limb gets to. False where there is none near enough. </summary>
    private bool NearestOn(HandState limb, Body body, SkinMap map, ref int node, ref Vector2 on)
    {
        ref var had = ref nearSpots[LimbIndex(limb.IsRight, limb.Foot)];
        var (spot, at, frame) = (map.Nodes[node].Spot, on, ImGui.GetFrameCount());
        if (ReferenceEquals(had.Limb, limb) && ReferenceEquals(had.For, spot) && Vector2.Distance(had.At, at) < NearSame)
        {
            if (had.To == null && frame - had.Frame is >= 0 and < NearAgain)
                return false;
            if (had.To != null && map.IndexOf(had.To) is var to and >= 0 && map.At(to, had.On) is { } skin && LinkEngine.SkinGets(limb, body.Owner.Runtime, had.To, skin.At))
            {
                (node, on) = (to, had.On);
                return true;
            }
        }

        var found = LinkEngine.SkinNearer(limb, body.Owner.Runtime, map, ref node, ref on);
        had = new NearSpot { Limb = limb, For = spot, At = at, To = found ? map.Nodes[node].Spot : null, On = on, Frame = frame };
        return found;
    }

    /// <summary> Puts what is under the mouse on another point of the same body's skin, which a limb gets to. False where that does not show. </summary>
    private static bool Put(ref Hit hit, SkinMap map, int node, Vector2 on)
    {
        if (!Seen(map, node, on, out var world, out var at, out var acrossAt, out var alongAt, out _, out _))
            return false;

        var twin = map.Twin(node);
        (hit.Spot, hit.Twin, hit.On, hit.World) = (map.Nodes[node].Spot, twin >= 0 ? map.Nodes[twin].Spot : null, on, world);
        (hit.At, hit.AcrossAt, hit.AlongAt) = (at, acrossAt, alongAt);
        (hit.Out, hit.Scale, hit.InReach) = (map.At(node, on)?.Out ?? map.Nodes[node].Out, MathF.Max(Vector2.Distance(acrossAt, at), Vector2.Distance(alongAt, at)) / Small, true);
        return true;
    }

    /// <summary> With no press: where no limb gets to the skin under the mouse, the spot nearest to it that one gets to takes its place, as a thing out of reach gets the hand as far as it goes.
    /// With Auto a hand, or a foot where only that comes near. </summary>
    private void NearerOnSkin()
    {
        var over = overPat.Found ? overPat : overHold;
        if (!over.Found || over.InReach || over.Body.Own || over.Spot.IsShaft)
            return;

        var body = over.Body;
        var feet = !withFeet && body.Owner.Runtime.Setup.FeetToo && (rightFoot != null || leftFoot != null);
        var byHand = Nearest(overPat, overHold, rightHand, leftHand, out var pat, out var hold);
        var byFoot = float.MaxValue;
        var (patFoot, holdFoot) = (default(Hit), default(Hit));
        if (feet)
            byFoot = Nearest(overPat, overHold, rightFoot, leftFoot, out patFoot, out holdFoot);
        if (byHand == float.MaxValue && byFoot == float.MaxValue)
            return;

        if (byFoot < byHand - FootNearerBy)
        {
            (rightHand, leftHand, withFeet) = (rightFoot, leftFoot, true);
            (pat, hold) = (patFoot, holdFoot);
        }

        // Only what a limb gets to counts: a place to hold and none near to pet, or the other way round.
        (overPat, overHold) = (pat.InReach ? pat : default, hold.InReach ? hold : default);

        // How far off the mouse's own spot the nearest one is for either of two limbs, and what is under the mouse then.
        float Nearest(in Hit patted, in Hit held, HandState? one, HandState? two, out Hit pat, out Hit hold)
        {
            (pat, hold) = (patted, held);
            var off = patted.Found ? Go(ref pat, body.Pat) : float.MaxValue;
            if (held.Found && patted.Found && body.Same)
                hold = pat;
            else if (held.Found)
                off = MathF.Min(off, Go(ref hold, body.Hold));
            return off;

            float Go(ref Hit hit, SkinMap map)
            {
                var (from, best, node, on) = (map.IndexOf(hit.Spot), float.MaxValue, -1, Vector2.Zero);
                foreach (var limb in (ReadOnlySpan<HandState?>)[one, two])
                {
                    var (n, there) = (from, hit.On);
                    if (limb == null || from < 0 || !NearestOn(limb, body, map, ref n, ref there) || map.At(n, there) is not { } skin)
                        continue;

                    var away = Vector3.Distance(skin.At, hit.World);
                    if (away < best)
                        (best, node, on) = (away, n, there);
                }

                return node >= 0 && Put(ref hit, map, node, on) ? best : float.MaxValue;
            }
        }
    }

    /// <summary> True with the user's own free limb under the mouse before the skin there: a foot always, as it is often right at somebody else's leg, a hand only where nothing gets to that skin.
    /// A press picks it up then. Only with the touch key itself held. </summary>
    private bool LimbBeforeSkin(Vector2 mouse)
    {
        var skin = overPat.Found ? overPat : overHold;
        if (!skin.Found || skin.Body.Own || mine == null || !ThingKey() || !Pointer(mouse, out var from, out var way))
            return false;

        var limb = OwnLimbUnder(mouse, from, way, null, Vector3.Dot(skin.World - from, way) - LimbDepth - LimbBefore);
        return limb != null && (limb.Foot || !(skin.InReach || FootReach(skin.Body, skin.Spot, skin.World)));
    }

    /// <summary> Somebody else's allowed skin under the mouse for a limb that is dragged: where the mouse is, or the nearest to it where it is on hair or clothes with no place of their own.
    /// False with nobody there, or with a thing before them. </summary>
    private bool SkinUnder(Vector2 mouse, out Hit hit)
    {
        hit = Probe(hold: true, mouse);
        if (hit.Found)
            return !hit.Body.Own && !ThingBeforeSkin(mouse, hit);

        if (!Pointer(mouse, out var from, out var way) || Picker().Find(from, way, past: true, out _, out var blocked) || !float.IsFinite(blocked))
            return false;

        var (point, least) = (from + way * blocked, SkinCatch);
        for (var b = 0; b < bodyCount; b++)
        {
            var body = bodies[b];
            if (body.Own || !body.Hold.NearestTo(point, out var node, out var on) || body.Hold.At(node, on) is not { } skin || !(Vector3.Distance(skin.At, point) is var off && off < least))
                continue;

            var there = new Hit { Found = true, Body = body };
            if (Put(ref there, body.Hold, node, on))
                (hit, least) = (there, off);
        }

        return hit.Found;
    }

    /// <summary> A single limb of a press on a thing, or one of the user's own that was picked up, comes over somebody: it goes onto their skin, where the mouse is or as near that as it gets, and
    /// stays there when it is let go of, as it would on a thing. </summary>
    private Onto OntoSkin(Vector2 mouse)
    {
        var started = press!;
        if (mine == null || started.Hands is not [var doing] || (doing.Right ? rightHand : leftHand) is not { } limb || !SkinUnder(mouse, out var hit))
            return Onto.Not;

        started.MissWhy = null;
        if (Within(limb, ref hit))
        {
            HoldSkin(doing.Right, hit);
            return Onto.There;
        }

        (started.MissSpot, started.MissWhy) = (new WorldSpot(hit.World, hit.Out, 0f, 0, false), LinkEngine.ArmWay(limb, hit.World, keep: false) ?? LinkEngine.TooFar(limb));
        return Onto.TooFar;
    }

    /// <summary> True when a limb gets to what is under the mouse, which else becomes the nearest spot it gets to. </summary>
    private bool Within(HandState limb, ref Hit hit)
    {
        // A hand does not go to the far side of somebody, however near that is: there it would only let go of what it is on.
        if (Gets(limb, hit.Body, hit.Spot, hit.World, 1f) && !FarSide(limb, hit.Body, hit.Spot, hit.World))
            return true;

        var map = hit.Body.Hold;
        var (node, on) = (map.IndexOf(hit.Spot), hit.On);
        return !hit.Spot.IsShaft && node >= 0 && NearestOn(limb, hit.Body, map, ref node, ref on) && Put(ref hit, map, node, on);
    }

    /// <summary> The press goes on as a hold on somebody's skin, with the limb it has: what that was on lets go by itself as the new place is asked for. </summary>
    private void HoldSkin(bool right, in Hit hit)
    {
        var started = press!;
        var next = new Press
        {
            Owner = hit.Body.Owner, Button = started.Button, From = started.From, At = started.At, Place = hit.Spot.Setup.Name, Feet = started.Feet,
            HasHold = true, Holding = true, Picked = true, HoldSpot = hit.Spot, HoldOn = hit.On,
        };
        var doing = new Doing(right, ++serial, false);
        next.Hands.Add(doing);
        var limb = limbs[LimbIndex(right, next.Feet)];
        (limb.AskedSerial, limb.AskedOn, limb.AskedSpot, limb.AskedAt, limb.AskedOut, limb.AskedThing) = (doing.Serial, hit.Body.Owner.Runtime, hit.Spot, hit.World, hit.Out, false);
        press = next;
        plugin.Deformer.AskAct(mine!, right, next.Owner, next.Place, ActKind.Hold, doing.Serial, next.HoldOn, 0f, Vector2.Zero, Vector3.Zero, foot: next.Feet);
        FileLog.Write($"touch: the {(right ? "right" : "left")} {(next.Feet ? "foot" : "hand")} is dragged onto {Whose(next.Owner.Name, next.Place)}");
    }

    /// <summary> A picked-up limb on somebody's skin, with the mouse off them: on somebody else it goes there, on a thing it goes onto that. False where it stays with whom it is on. </summary>
    private bool OffSkin(Vector2 mouse)
    {
        var started = press!;
        started.NotThere = false;
        var right = started.Hands[0].Right;
        if (mine == null || (right ? rightHand : leftHand) is not { } limb)
            return false;

        if (SkinUnder(mouse, out var hit))
        {
            if (ReferenceEquals(hit.Body.Owner, started.Owner))
                return false;
            if (!Within(limb, ref hit))
            {
                started.NotThere = true;
                return false;
            }

            HoldSkin(right, hit);
            return true;
        }

        if (hit.Found && hit.Body.Own)
            return false;
        if (!(ThingKey() || keysJustUp && thingKeyWas) || !Pointer(mouse, out var from, out var way))
            return false;

        var pick = Picker();
        if (!pick.Find(from, way, past: true, out var spot, out _))
            return false;

        var to = pick.Drag(spot, limb, null, null, default);
        if (to.Why != null)
            return false;

        var place = new WorldPlace(to.Spot.Point, to.Spot.Normal, Vector3.Zero) { Wall = to.Spot.Wall, Edge = to.Spot.Edge };
        var next = new Press
        {
            Owner = mine, Button = started.Button, From = started.From, At = started.At, Place = to.Spot.Kind, Feet = started.Feet, Thing = true, Picked = true, HasThing = true, ThingAt = place,
        };
        next.Hands.Add(new Doing(right, ++serial, false));
        PressedThing(next, place.Point, place.Normal, default, default);
        press = next;

        // Asked for right here: with the button up already nothing below would, and the hand would hang on whom it was on.
        next.Holding = plugin.Deformer.AskThing(mine, right, next.Feet, next.Hands[0].Serial, place);
        FileLog.Write($"touch: the {(right ? "right" : "left")} {(next.Feet ? "foot" : "hand")} is dragged off {Whose(started.Owner.Name, started.Place)} onto a {to.Spot.Kind}");
        FollowThing(mouse);
        return true;
    }
}
