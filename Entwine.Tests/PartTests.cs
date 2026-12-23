using System;
using System.Collections.Generic;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> An error in the kisses, in leaning for things or in hands on things switches off that part alone: the rest of what two bodies do goes on. </summary>
internal static class PartTests
{
    public static void Run(T t)
    {
        Kisses(t);
        OnThings(t, EnginePart.Things);
        OnThings(t, EnginePart.Reaching);
        Elsewhere(t);
    }

    /// <summary> Frames that may fail: the part an error switched off, none for frames without one. As the plugin does after an error, every body begins anew. </summary>
    private static EnginePart Failing(World world, List<Member> members, int frames)
    {
        for (var k = 0; k < frames; k++)
        {
            try
            {
                world.Frame();
            }
            catch (InvalidOperationException)
            {
                foreach (var member in members)
                {
                    member.ResetKiss();
                    member.ResetReach();
                }

                return world.Engine.SwitchOff();
            }
        }

        return EnginePart.None;
    }

    private static void Kisses(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.38f), 180f);
        var (world, a, b) = SceneKit.FieldScene(one, two);
        (a.Setup.Kiss, b.Setup.Kiss, a.Setup.Hugs, b.Setup.Hugs, a.Setup.Holding, b.Setup.Holding) = (true, true, true, true, false, false);
        world.Run(300);
        var before = a.KissWeight;
        world.Engine.FailsIn = EnginePart.Kisses;
        var off = Failing(world, [a, b], 5);
        var again = Failing(world, [a, b], 300);
        t.Check($"parts: an error in a kiss ({before:F2}) switches off the {off}, no error follows ({again}), nobody kisses any more ({a.KissWeight:F2}) and the hug goes on ({a.HugWeight:F2})",
            before > 0.9f && off == EnginePart.Kisses && again == EnginePart.None && a.KissWeight == 0f && a.KissPartner == null && a.HugWeight > 0.9f);
    }

    private static void OnThings(T t, EnginePart part)
    {
        using var body = FeetTests.Body(Vector3.Zero, 0f);
        var world = new World { HandsEnabled = true };
        world.Engine.AllowActs = true;
        var me = world.Add(body, "Aria");
        (me.IsLocal, me.Setup.Sockets, me.Setup.Plugs) = (true, [], []);
        world.Run(3);
        var hand = StrokeTests.HandOf(me, right: true);
        var (serial, place) = (991000 + 10 * (int)part, new WorldPlace(new Vector3(hand.ShoulderWorld.X - 0.04f, 0.95f, 0.28f), Vector3.UnitY, Vector3.Zero));
        ActAsk Ask() => new() { Serial = ++serial, Kind = ActKind.Hold, Target = world.Engine.Things, Spot = world.Engine.Thing, Strength = 1f, World = place };
        var ask = hand.Asked = Ask();
        EnginePart Keep(int frames)
        {
            for (var k = 0; k < frames; k++)
            {
                ask.Quiet = 0f;
                if (Failing(world, [me], 1) is not EnginePart.None and var failed)
                {
                    // As after an error: the hand has nothing, and the hold that stays asks for it anew.
                    hand.Act = null;
                    ask = hand.Asked = Ask();
                    return failed;
                }
            }

            return EnginePart.None;
        }

        Keep(120);
        var held = hand.Act is { World: not null, Phase: ActPhase.Held };
        world.Engine.FailsIn = part;
        var off = Keep(5);
        var again = Keep(200);
        var holds = hand.Act is { World: not null, Phase: ActPhase.Held };
        t.Check($"parts: an error in {part} with a hand on a table ({held}) switches off that ({off}), no error follows ({again}); the hand {(holds ? "goes back to the table by itself" : $"stays off it ({hand.Refused})")}",
            held && off == part && again == EnginePart.None && (part == EnginePart.Things ? !holds && hand.Refused == "switched off" : holds));
    }

    /// <summary> An error outside those parts is nobody's: the plugin stops then, as it always did. </summary>
    private static void Elsewhere(T t)
    {
        var engine = new LinkEngine();
        t.Check("parts: an error anywhere else switches off no part", engine.SwitchOff() == EnginePart.None && engine.SwitchOff() == EnginePart.None);
    }
}
