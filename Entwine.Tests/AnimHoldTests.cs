using System;
using System.Linq;
using Entwine.Deform;
using Entwine.Intimate;

namespace Entwine.Tests;

/// <summary> Characters another plugin plays an animation on (Entwine.Anim.Hold): who is held and for how long, whose link lasts, and the speed that plugin's clock goes by. </summary>
internal static class AnimHoldTests
{
    private const float Dt = 1f / 60f;

    private static readonly HeldActor Aria = new(0, 0x1000), Brio = new(5, 0x2000), Cleo = new(9, 0x3000);

    private static PaceTarget Who(HeldActor actor, bool loops = true) => new(actor.Address, actor.Index, (ulong)actor.Index + 1, loops, false, false);

    public static void Run(T t)
    {
        Lasts(t);
        Links(t);
        FollowsThePace(t);
        LeftAlone(t);
    }

    private static void Lasts(T t)
    {
        var hold = new AnimHold();
        var began = hold.Hold([Aria, Brio], false, 1000);
        var again = hold.Hold([Aria, Brio], false, 1000 + AnimHold.LastsFor - 1);
        var still = !hold.RunOut(1000 + AnimHold.LastsFor + 500) && hold.On;
        var over = hold.RunOut(1000 + 2 * AnimHold.LastsFor) && !hold.On;
        t.Check("held animation: asked for again it goes on without news, and it runs out by itself once nobody asks", began && !again && still && over && !hold.RunOut(99999));

        hold.Hold([Aria, Brio], false, 0);
        t.Check("held animation: only who is held counts, by where it is in memory; by its place in the table only while it is not drawn",
            hold.Has(Who(Aria)) && hold.Has(Who(Brio)) && !hold.Has(Who(Cleo)) && !hold.Has(0x9999, Brio.Index) && hold.Has(0, Brio.Index) && !hold.Has(PaceTarget.None));
        t.Check("held animation: holding nobody lets go", hold.Hold([], false, 10) && !hold.On && !hold.Stop());

        var many = Enumerable.Range(0, 40).Select(i => new HeldActor(i, 0x100 + i)).ToArray();
        hold.Hold(many, false, 0);
        t.Check($"held animation: never more than {AnimHold.MostActors}", hold.Find(AnimHold.MostActors - 1) != null && hold.Find(AnimHold.MostActors) == null);
    }

    private static void Links(T t)
    {
        var hold = new AnimHold();
        var early = hold.Link(0, 5, PartTemplates.Anus).Length > 0;
        hold.Hold([Aria, Brio, Cleo], true, 0);
        var self = hold.Link(0, 0, PartTemplates.Anus).Length > 0;
        var taken = hold.Link(0, 5, PartTemplates.Vagina).Length == 0 && hold.Link(0, 9, PartTemplates.Mouth).Length == 0;
        t.Check("held animation: a link needs two held characters, and the one who gives has one place at a time",
            early && self && taken && hold.Links.Count == 1 && hold.Links[0].Receiver == Cleo && hold.Links[0].Socket == PartTemplates.Mouth);

        var moved = Cleo with { Address = 0x7777 };
        hold.Hold([Aria, moved], true, 10);
        var followed = hold.Links.Count == 1 && hold.Links[0].Receiver == moved;
        hold.Hold([Aria, Brio], true, 20);
        t.Check("held animation: a link follows a character drawn anew elsewhere in memory, and goes with one that is held no longer", followed && hold.Links.Count == 0);

        var spots = Enumerable.Range(-1, 8).Select(AnimHold.SocketOf).ToArray();
        t.Check("held animation: vagina, anus and mouth are sockets; hands, breasts and unknown numbers say why not",
            spots.Select(spot => spot.Socket).SequenceEqual([null, PartTemplates.Vagina, PartTemplates.Anus, PartTemplates.Mouth, null, null, null, null]) && spots.All(spot => (spot.Socket == null) == (spot.Why.Length > 0)));
    }

    private static void FollowsThePace(T t)
    {
        var hold = new AnimHold();
        hold.Hold([Aria, Brio], true, 0);
        var most = 0f;
        var last = hold.Speed;
        for (var k = 0; k < 120; k++)
        {
            var speed = hold.Pace(true, 0.4f, Dt);
            most = MathF.Max(most, MathF.Abs(speed - last));
            last = speed;
        }

        // Both are played at the very speed the other plugin is told, whatever loop the game says they are in: its clock and theirs never part.
        var own = hold.Ask(Who(Aria, loops: false), PaceTarget.None, 1.3f);
        var with = hold.Ask(Who(Brio, loops: false), PaceTarget.None, 0.9f);
        t.Check($"held animation that follows: eases to the pace ({hold.Speed:F2}, at most {most:F3} a frame), and both are played at the speed the other plugin is told",
            MathF.Abs(hold.Speed - 0.4f) < 0.01f && most < 0.06f && own.Target.Paced && with.Target.Paced && own.Speed == hold.Speed && with.Speed == hold.Speed);

        for (var k = 0; k < 120; k++)
            hold.Pace(false, 0.4f, Dt);
        var eased = MathF.Abs(hold.Speed - 1f) < 0.01f;
        for (var k = 0; k < 120; k++)
            hold.Pace(true, 9f, Dt);
        var clamped = MathF.Abs(hold.Speed - PaceModel.Most) < 0.01f;
        hold.Barred = true;
        for (var k = 0; k < 120; k++)
            hold.Pace(true, 0.4f, Dt);
        var barred = MathF.Abs(hold.Speed - 1f) < 0.01f;
        hold.Barred = false;
        for (var k = 0; k < 120; k++)
            hold.Pace(true, 0.4f, Dt);
        hold.Stop();
        t.Check($"held animation that follows: back to 1 as the pace lets go ({eased}), inside what is written ({clamped}), never with a body that takes no part ({barred}), and 1 at once when it ends", eased && clamped && barred && hold.Speed == 1f);
    }

    private static void LeftAlone(T t)
    {
        var hold = new AnimHold();
        hold.Hold([Aria], false, 0);
        for (var k = 0; k < 60; k++)
            hold.Pace(true, 0.4f, Dt);
        var held = hold.Ask(Who(Aria), Who(Aria), 0.4f);
        var other = hold.Ask(Who(Brio), Who(Brio), 0.4f);
        t.Check("held animation that does not follow: its speed is left alone and told as 1; somebody who is not held goes at the pace as ever",
            hold.Speed == 1f && !held.Target.Paced && other.Target.Paced && other.Speed == 0.4f);
    }
}
