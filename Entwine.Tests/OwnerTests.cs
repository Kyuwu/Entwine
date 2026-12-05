using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary>
/// Who has a hand: one thing at a time, in one order (a placed hand, a hug, holding hands, reaching out), and each
/// keeps the hand until it is over. Checked as the rule itself, and through an evening like the one in the field:
/// two players with hugs on, the user's right hand taking hold from 60 cm and the left from 20, both reaching out
/// at 20 cm, hands put on the friend while the two hug, then stepping back and walking off.
/// </summary>
internal static class OwnerTests
{
    private const int Right = 0;
    private const int Left = 1;

    public static void Run(T t)
    {
        TheRule(t);
        Evening(t, print: false);
    }

    /// <summary> Prints the evening frame by frame, as far as who has which hand changes. Run with "owners". </summary>
    public static void Probe()
    {
        var t = new T();
        Evening(t, print: true);
        Console.WriteLine($"{t.Passed} passed, {t.Failed} failed");
    }

    /// <summary>
    /// The one rule, as a table: a use may take a hand when nothing has it, or something later in the order; never
    /// from something earlier, nor while that is still letting go of it.
    /// </summary>
    private static void TheRule(T t)
    {
        t.Check("who has a hand: the order is an act of its player's, placed hand, hug, holding hands, reaching out",
            Enum.GetValues<HandUse>().Where(u => u != HandUse.None).SequenceEqual([HandUse.Act, HandUse.Placed, HandUse.Hug, HandUse.Holding, HandUse.Reach]));

        var uses = new[] { HandUse.Placed, HandUse.Hug, HandUse.Holding, HandUse.Reach };
        var wrong = new List<string>();
        foreach (var owner in new[] { HandUse.None, HandUse.Act, HandUse.Placed, HandUse.Hug, HandUse.Holding, HandUse.Reach })
        {
            var hand = HandOwnedBy(owner);
            var seen = LinkEngine.Owner(hand);
            if (seen != owner)
                wrong.Add($"{owner} seen as {seen}");

            foreach (var use in uses)
            {
                var may = LinkEngine.MayTake(hand, use);
                var should = owner == HandUse.None || owner >= use;
                if (may != should)
                    wrong.Add($"{use} {(may ? "may" : "may not")} take a hand {owner} has");
            }
        }

        t.Check($"who has a hand: each use takes a hand only from nothing or from one later in the order ({(wrong.Count == 0 ? "as it should" : string.Join("; ", wrong))})", wrong.Count == 0);

        // A hug on its way: nothing new takes a free hand meanwhile, a hold that is there goes on.
        var free = HandOwnedBy(HandUse.None);
        free.Owner.HugPending = true;
        var holding = HandOwnedBy(HandUse.Holding);
        holding.Owner.HugPending = true;
        t.Check("who has a hand: while a hug is on its way, no new hold or touch starts, and a hold that is there goes on",
            !LinkEngine.MayTake(free, HandUse.Holding) && !LinkEngine.MayTake(free, HandUse.Reach) && LinkEngine.MayTake(free, HandUse.Hug) && LinkEngine.MayTake(holding, HandUse.Holding));
    }

    /// <summary> A right hand of the game's own, and what has it. </summary>
    private static HandState HandOwnedBy(HandUse owner)
    {
        var me = new Member(CharacterSetup.CreateDefault("Me"), "Me");
        var other = new Member(CharacterSetup.CreateDefault("Other"), "Other");
        me.Sync();
        other.Sync();
        var hand = me.Hands.First(h => h.Setup.End == "j_te_r");
        hand.PrepareNames();
        var place = new SpotState(other, new SpotSetup { Name = "Left shoulder" });
        switch (owner)
        {
            case HandUse.Act:
                hand.Act = new ActRun { Target = other, Spot = place };
                break;
            case HandUse.Placed:
                hand.PinOwner = place;
                break;
            case HandUse.Hug:
                me.HugWanted = other;
                break;
            case HandUse.Holding:
                hand.Partner = other.Hands[0];
                break;
            case HandUse.Reach:
                hand.Spot = place;
                break;
        }

        return hand;
    }

    // ---- an evening ----

    /// <summary> Moves every bone but the root, as an idle animation sways the body; the character itself stays put. </summary>
    private sealed class Sway
    {
        private readonly List<(FakeBone Bone, Vector3 Pos)> rest = new();

        public Sway(FakeCharacter body)
        {
            foreach (var partial in body.Partials)
            {
                foreach (var bone in partial.Bones)
                {
                    if (bone.Name != "n_root")
                        rest.Add((bone, bone.Pos));
                }
            }
        }

        public void Set(Vector3 model)
        {
            foreach (var (bone, pos) in rest)
                bone.Pos = pos + model;
        }
    }

    /// <summary>
    /// Twenty seconds in the field, scripted: the friend walks up and they hug, swaying; the user puts both hands on
    /// her during the hug (a shoulder and the waist), later lifts the one on the shoulder; she steps back, so the hug
    /// ends and the hands are free to hold; then she walks off. Every frame, every hand is checked.
    /// </summary>
    private static void Evening(T t, bool print)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(0f, 0f, 1.0f), 180f, 0.94f);
        var world = new World { HandsEnabled = true };
        var chocola = world.Add(one, "Chocola");
        chocola.IsLocal = true;
        chocola.Setup.Hugs = true;
        chocola.Setup.Plugs = [];
        var right = chocola.Setup.Hands![Right];
        var left = chocola.Setup.Hands[Left];
        right.GrabDistance = 0.6f;
        left.GrabDistance = 0.2f;
        foreach (var hand in chocola.Setup.Hands)
        {
            hand.Touch = true;
            hand.TouchDistance = 0.2f;
        }

        var emi = world.Add(two, "Emi");
        emi.Kin = Kin.Pair;
        emi.Setup.Hugs = true;
        foreach (var id in new[] { PartTemplates.Thighs, PartTemplates.Cheeks, PartTemplates.Head, PartTemplates.Shoulders, PartTemplates.Waist, PartTemplates.Hips })
            PartTemplates.Set(emi.Setup, id, true);
        PartTemplates.Set(chocola.Setup, PartTemplates.Waist, true);
        PartTemplates.Set(chocola.Setup, PartTemplates.Thighs, true);

        var sway = new Sway(two);
        chocola.Sync();
        emi.Sync();
        var hands = chocola.Hands.Concat(emi.Hands).ToList();
        var last = hands.ToDictionary(h => h, _ => HandUse.None);
        var owners = hands.ToDictionary(h => h, _ => HandUse.None);
        var freedAt = hands.ToDictionary(h => h, _ => (Frame: -1000, From: HandUse.None));
        var changes = hands.ToDictionary(h => h, _ => 0);
        var taken = hands.ToDictionary(h => h, _ => new List<(int Frame, HandUse Use)>());
        var endedAt = -1f;
        var twoMovers = 0;
        var tookFromEarlier = new List<string>();
        var grabbedAtOnce = new List<string>();
        var frames = 20 * 60;
        for (var k = 0; k < frames; k++)
        {
            var s = k / 60f;

            // Where she stands: walks up, stays, steps back, walks off.
            var z = s < 2f ? 1.0f - 0.6f * MathF.Min(1f, s / 1.5f)
                : s < 13f ? 0.40f
                : s < 15f ? 0.40f + 0.22f * MathF.Min(1f, (s - 13f) / 0.8f)
                : s < 18f ? 0.62f
                : 0.62f + 1.4f * MathF.Min(1f, (s - 18f) / 1.5f);
            two.Place(new Vector3(0f, 0f, z), 180f, 0.94f);
            sway.Set(new Vector3(0f, 0f, 0.03f * MathF.Sin(2f * MathF.PI * s / 1.83f)));

            // The user puts both hands on her during the hug, and later lifts the one on her shoulder.
            if (k == 6 * 60)
            {
                (right.PinTo, right.PinSpot) = ("Emi", "Left shoulder");
                (left.PinTo, left.PinSpot) = ("Emi", "Right side of the waist");
            }
            else if (k == 10 * 60)
            {
                right.PinTo = right.PinSpot = string.Empty;
            }

            // Who had each hand before this frame, by the rule.
            foreach (var hand in hands)
                owners[hand] = LinkEngine.Owner(hand);
            var partners = hands.ToDictionary(h => h, h => h.Partner);
            var spots = hands.ToDictionary(h => h, h => h.Spot);
            var notes = world.Notes.Count;

            world.Frame();

            foreach (var hand in hands)
            {
                var name = $"{hand.Owner.Label} {hand.Setup.Name}";

                // Moved by one thing at most.
                var movers = (hand.Hugging && hand.Weight > 0f ? 1 : 0) + (hand.Partner != null && hand.Weight > 0f ? 1 : 0) + (hand.Spot != null && hand.Weight > 0f ? 1 : 0);
                if (movers > 1)
                    twoMovers++;

                // A hold or a touch begun this frame: never of a hand something earlier in the order had.
                var took = hand.Partner != null && partners[hand] == null ? HandUse.Holding
                    : hand.Spot != null && spots[hand] == null && !ReferenceEquals(hand.Spot, hand.PinOwner) ? HandUse.Reach
                    : HandUse.None;
                if (took != HandUse.None && owners[hand] != HandUse.None && owners[hand] < took)
                    tookFromEarlier.Add($"{s:F2} s {name}: {took} took it from {owners[hand]}");

                // Let go by something earlier in the order: what comes later waits its moment once the hand is free.
                var use = hand.Use;
                if (use != last[hand])
                {
                    changes[hand]++;
                    if (use == HandUse.None)
                    {
                        freedAt[hand] = (k, last[hand]);
                    }
                    else
                    {
                        taken[hand].Add((k, use));
                        if (use is HandUse.Holding or HandUse.Reach && freedAt[hand].From != HandUse.None && freedAt[hand].From < use
                            && k - freedAt[hand].Frame < (int)(LinkEngine.TakeAfter * 60f) - 1)
                            grabbedAtOnce.Add($"{s:F2} s {name}: {use} {(k - freedAt[hand].Frame) / 60f:F2} s after {freedAt[hand].From} let go");
                    }

                    if (print)
                        Console.WriteLine($"  {s,6:F2} s  {name,-22} {last[hand],-8} -> {use}");
                    last[hand] = use;
                }
            }

            if (print)
            {
                foreach (var note in world.Notes.Skip(notes))
                {
                    if (!note.Contains(" found"))
                        Console.WriteLine($"  {s,6:F2} s    {note}");
                }
            }

            if (world.Notes.Skip(notes).Any(n => n.StartsWith("Chocola lets go of the hug", StringComparison.Ordinal)))
                endedAt = s;
        }

        // What should have happened along the way.
        var notesAll = world.Notes;
        var hugs = notesAll.Count(n => n == "Chocola hugs Emi");
        var ends = notesAll.Count(n => n.StartsWith("Chocola lets go of the hug", StringComparison.Ordinal));
        t.Check($"who has a hand, an evening: one hug, which ends once, when she steps back ({hugs} hugs, {ends} ends, at {endedAt:F2} s)", hugs == 1 && ends == 1 && endedAt > 13f);
        t.Check($"who has a hand, an evening: a hand is moved by one thing at a time ({twoMovers} hand-frames with two)", twoMovers == 0);
        t.Check($"who has a hand, an evening: nothing later in the order takes a hand something earlier has ({(tookFromEarlier.Count == 0 ? "never" : string.Join("; ", tookFromEarlier))})", tookFromEarlier.Count == 0);
        t.Check($"who has a hand, an evening: nothing grabs a hand the moment something earlier lets go ({(grabbedAtOnce.Count == 0 ? "never" : string.Join("; ", grabbedAtOnce))})", grabbedAtOnce.Count == 0);
        // Fighting over a hand: one use taking it back within two seconds of having lost it to another.
        var flips = new List<string>();
        foreach (var (hand, list) in taken)
        {
            for (var i = 2; i < list.Count; i++)
            {
                if (list[i].Use == list[i - 2].Use && list[i - 1].Use != list[i].Use && list[i].Frame - list[i - 2].Frame < 120)
                    flips.Add($"{hand.Owner.Label} {hand.Setup.Name}: {list[i - 2].Use}, {list[i - 1].Use}, {list[i].Use} at {list[i].Frame / 60f:F2} s");
            }
        }

        var most = changes.MaxBy(c => c.Value);
        t.Check($"who has a hand, an evening: no fighting over a hand, nothing takes back a hand it lost a moment ago ({(flips.Count == 0 ? "never" : string.Join("; ", flips))}; at most {most.Value / 2} things one after another for {most.Key.Owner.Label} {most.Key.Setup.Name} in 20 s)",
            flips.Count == 0);
    }
}
