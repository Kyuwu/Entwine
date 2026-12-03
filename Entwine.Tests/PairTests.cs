using System;
using System.Collections.Generic;
using System.Linq;
using Entwine.Deform;
using Entwine.Pairs;

namespace Entwine.Tests;

/// <summary>
/// Setups that arrive from other players through a sync plugin: they reach the right character and nobody else,
/// they go when the character goes, and a bad one never sticks.
/// </summary>
internal static class PairTests
{
    public static void Run(T t)
    {
        Sharing(t);
        Receiving(t);
        Leaving(t);
        Limits(t);
    }

    /// <summary> What the user's own setup looks like on its way out. </summary>
    private static void Sharing(T t)
    {
        var mine = CharacterSetup.CreateDefault("My Name");
        mine.Sanitize();
        mine.Sockets![1].Enabled = false;
        mine.Hands![0].Enabled = false;
        mine.Plugs![0].Reach = 2.5f;

        var code = ShareCode.EncodeForPairs(mine);
        t.Check($"pairs: the code to send is one line ({code.Length} characters)", code.StartsWith("ENT1:") && !code.Contains('\n') && code.Length < 2000);
        t.Check("pairs: the code to send reads back", ShareCode.TryDecode(code, out var sent, out _));
        t.Check("pairs: it does not carry the character's name", sent.Name.Length == 0 && !Unpacked(code).Contains("My Name"));
        t.Check("pairs: parts that are off stay home", sent.Plugs!.Count == 1 && sent.Sockets!.Count == 1 && sent.Hands!.Count == 1);
        t.Check("pairs: parts that are on arrive as they are", sent.Plugs[0].Reach == 2.5f && sent.Sockets![0].Template == PartTemplates.Vagina && sent.Hands![0].Template == PartTemplates.LeftHand);
        t.Check("pairs: sending leaves the user's own setup alone", mine.Name == "My Name" && mine.Sockets.Count == 2 && mine.Hands.Count == 2);
        t.Check("pairs: the same setup gives the same code, so a change can be told", code == ShareCode.EncodeForPairs(mine));

        mine.Plugs[0].Reach = 2.6f;
        t.Check("pairs: a changed setup gives another code", code != ShareCode.EncodeForPairs(mine));

        PartTemplates.Apply(mine, SetupPreset.Nothing);
        var nothing = ShareCode.EncodeForPairs(mine);
        t.Check("pairs: everything off still gives a code", nothing.Length > 0 && ShareCode.TryDecode(nothing, out var none, out _)
                                                               && none.Plugs!.Count == 0 && none.Sockets!.Count == 0 && none.Hands!.Count == 0);
    }

    private static void Receiving(T t)
    {
        var world = new Dictionary<int, (ulong Id, string Name)> { [5] = (0x1005, "Pair One"), [9] = (0x1009, "Pair Two") };
        (ulong Id, string Name)? Who(int index) => world.TryGetValue(index, out var who) ? who : null;

        var code = Code(reach: 2f);
        var store = new PairSetups();
        t.Check("pairs: a good code is taken", store.Set(5, code, 0, out var problem) && problem.Length == 0 && store.Count == 1);
        t.Check("pairs: it belongs to nobody until its character is looked at", store.Find(5, 0x1005, "Pair One") == null);

        store.Settle(Who, 10);
        var got = store.Find(5, 0x1005, "Pair One");
        t.Check("pairs: then it belongs to the character at that index", got != null && got.Name == "Pair One" && got.Setup.Plugs![0].Reach == 2f);
        t.Check("pairs: and to nobody else at that index", store.Find(5, 0x9999, "Somebody Else") == null);
        t.Check("pairs: and not to another index", store.Find(9, 0x1009, "Pair Two") == null);
        t.Check("pairs: a GPose copy is found through its original's name", ReferenceEquals(store.Find(204, 0x2004, "Pair One"), got));
        t.Check("pairs: an ordinary character is never found by name alone", store.Find(7, 0x1007, "Pair One") == null);

        // The same code again: nothing is rebuilt, so a link in progress is not disturbed.
        var before = got!.Setup;
        store.Set(5, code, 20, out _);
        store.Settle(Who, 20);
        t.Check("pairs: the same code again keeps the same setup", ReferenceEquals(store.Find(5, 0x1005, "Pair One")?.Setup, before));
        t.Check("pairs: and is no news, though it did arrive", store.Find(5, 0x1005, "Pair One") is { ChangedAt: 0, ReceivedAt: 20 });

        store.Set(5, Code(reach: 3f), 30, out _);
        store.Settle(Who, 30);
        var changed = store.Find(5, 0x1005, "Pair One");
        t.Check("pairs: a new code replaces the setup", changed != null && !ReferenceEquals(changed.Setup, before) && changed.Setup.Plugs![0].Reach == 3f);
        t.Check("pairs: and is news from the moment it came", changed is { ChangedAt: 30, ReceivedAt: 30 });

        // What cannot be read never sticks, and takes away what was there: it is no longer known to be right.
        var version = store.Version;
        t.Check("pairs: a damaged code is refused", !store.Set(5, "ENT1:!!!", 40, out problem) && problem.Length > 0);
        t.Check("pairs: and leaves the character without one", store.Find(5, 0x1005, "Pair One") == null && store.Count == 0);
        t.Check("pairs: a change is noted for whoever watches", store.Version != version);

        store.Set(5, code, 50, out _);
        store.Settle(Who, 50);
        t.Check("pairs: an empty code takes the setup away", store.Set(5, "  ", 60, out _) && store.Count == 0);

        store.Set(5, code, 70, out _);
        store.Set(9, code, 70, out _);
        store.Settle(Who, 70);
        t.Check("pairs: clearing one leaves the other", store.Clear(5) && store.Find(5, 0x1005, "Pair One") == null && store.Find(9, 0x1009, "Pair Two") != null);
        t.Check("pairs: clearing what is not there is fine", !store.Clear(5) && !store.Clear(700));

        // A hostile setup comes out as tame as a pasted one.
        t.Check("pairs: a setup with absurd values is taken", store.Set(5, Code(reach: 1e30f), 80, out _));
        store.Settle(Who, 80);
        t.Check("pairs: and is forced into range", store.Find(5, 0x1005, "Pair One")!.Setup.Plugs![0].Reach == 4f);
    }

    /// <summary> A setup must never outlive its character, or end up on whoever takes the index over. </summary>
    private static void Leaving(T t)
    {
        var world = new Dictionary<int, (ulong Id, string Name)> { [5] = (0x1005, "Pair One") };
        (ulong Id, string Name)? Who(int index) => world.TryGetValue(index, out var who) ? who : null;

        var store = new PairSetups();
        store.Set(5, Code(2f), 0, out _);
        store.Settle(Who, 0);

        // Somebody else takes the index over before anything was cleared.
        world[5] = (0x7777, "A Stranger");
        t.Check("pairs: a stranger at the same index gets nothing, even before the next look", store.Find(5, 0x7777, "A Stranger") == null);
        store.Settle(Who, 1000);
        t.Check("pairs: and the old setup is dropped at the next look", store.Count == 0);

        world[5] = (0x1005, "Pair One");
        store.Set(5, Code(2f), 2000, out _);
        store.Settle(Who, 2000);
        world.Remove(5);
        store.Settle(Who, 3000);
        t.Check("pairs: the setup goes when the character goes", store.Count == 0);

        // Handed over a moment before the character is there: it waits a little, then gives up.
        store.Set(6, Code(2f), 10_000, out _);
        store.Settle(Who, 10_100);
        t.Check("pairs: a setup waits a moment for its character", store.Count == 1);
        store.Settle(Who, 10_000 + PairSetups.WaitForCharacterMs + 1);
        t.Check("pairs: but not for long", store.Count == 0);

        store.Set(6, Code(2f), 20_000, out _);
        world[6] = (0x1006, "Late Arrival");
        store.Settle(Who, 21_000);
        t.Check("pairs: a character that shows up in time gets it", store.Find(6, 0x1006, "Late Arrival") != null);

        // The sender may mean a new character at an index it used before.
        world[6] = (0x2006, "New Arrival");
        t.Check("pairs: handing over again", store.Set(6, Code(2f), 22_000, out _));
        store.Settle(Who, 22_000);
        t.Check("pairs: ties the setup to whoever is there now", store.Find(6, 0x2006, "New Arrival") != null && store.Find(6, 0x1006, "Late Arrival") == null);

        store.ClearAll();
        t.Check("pairs: everything can be dropped at once", store.Count == 0 && !store.All.Any());
    }

    private static void Limits(T t)
    {
        var store = new PairSetups();
        t.Check("pairs: a negative index is refused", !store.Set(-1, Code(2f), 0, out var problem) && problem.Length > 0);
        t.Check("pairs: an index past the table is refused", !store.Set(PairSetups.MaxObjectIndex + 1, Code(2f), 0, out _) && store.Count == 0);

        var code = Code(2f);
        var taken = 0;
        for (var i = 0; i < PairSetups.MaxEntries + 20; i++)
        {
            if (store.Set(i, code, 0, out _))
                taken++;
        }

        t.Check($"pairs: at most {PairSetups.MaxEntries} setups are held", taken == PairSetups.MaxEntries && store.Count == PairSetups.MaxEntries);
        t.Check("pairs: one that is held can still be replaced when full", store.Set(0, Code(3f), 0, out _));
    }

    private static string Code(float reach)
    {
        var setup = CharacterSetup.CreateDefault("Whoever");
        setup.Plugs![0].Reach = reach;
        return ShareCode.EncodeForPairs(setup);
    }

    private static string Unpacked(string code)
    {
        var packed = Convert.FromBase64String(code["ENT1:".Length..]);
        using var input = new System.IO.Compression.DeflateStream(new System.IO.MemoryStream(packed), System.IO.Compression.CompressionMode.Decompress);
        using var reader = new System.IO.StreamReader(input);
        return reader.ReadToEnd();
    }
}
