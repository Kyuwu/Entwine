using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using Entwine.Deform;
using Entwine.Pairing;

namespace Entwine.Tests;

/// <summary>
/// What was made cheaper around the engine must still give exactly what it gave: the setup code kept instead of
/// packed again, the kept tags of places, and failures that are said once instead of every frame.
/// </summary>
internal static class AroundTests
{
    public static void Run(T t)
    {
        KeptCodes(t);
        PlaceTags(t);
        FaultsSaidOnce(t);
    }

    /// <summary> The code for pairs as it was always made: the same parts picked out, and packed anew with nothing kept. </summary>
    private static string Plain(CharacterSetup setup, bool adult) => ShareCode.Encode(ShareCode.Trimmed(setup, adult));

    private static void KeptCodes(T t)
    {
        var setup = CharacterSetup.CreateOpen("Kept Codes");
        setup.Sanitize();

        var packedBefore = ShareCode.Packed;
        var first = ShareCode.EncodeForPairs(setup, adult: true);
        var packedOnce = ShareCode.Packed - packedBefore;
        var same = true;
        for (var i = 0; i < 50; i++)
            same &= ReferenceEquals(ShareCode.EncodeForPairs(setup, adult: true), first);
        t.Check($"kept codes: a setup that did not change is packed once and handed out again as it is ({ShareCode.Packed - packedBefore} packed for 51 asks)",
            packedOnce == 1 && same && ShareCode.Packed - packedBefore == 1);

        // The kept code is the code: letter for letter what packing anew gives, which is what went out before codes were kept.
        t.Check("kept codes: the kept code is letter for letter the code packed anew, with adult content on and off",
            first == Plain(setup, true) && ShareCode.EncodeForPairs(setup, adult: false) == Plain(setup, false)
            && ShareCode.EncodeForPairs(Copy(setup), adult: true) == first);

        // Any change at all gives a new code, at once: a slider, a switch, a name of a bone, a part switched off.
        var hand = setup.Hands![0];
        var before = hand.FingerCurl;
        hand.FingerCurl = before + 0.0625f;
        var moved = ShareCode.EncodeForPairs(setup, adult: true);
        t.Check("kept codes: a slider moved gives another code at once", moved != first && Decoded(moved).Hands![0].FingerCurl == hand.FingerCurl);
        hand.FingerCurl = before;
        var packedBack = ShareCode.Packed;
        t.Check("kept codes: moved back, the first code again, not packed anew", ReferenceEquals(ShareCode.EncodeForPairs(setup, adult: true), first) && ShareCode.Packed == packedBack);

        setup.Holding = !setup.Holding;
        var switched = ShareCode.EncodeForPairs(setup, adult: true);
        t.Check("kept codes: a switch flipped gives another code", switched != first && Decoded(switched).Holding == setup.Holding);
        setup.Holding = !setup.Holding;

        var plain = ShareCode.EncodeForPairs(setup, adult: false);
        t.Check("kept codes: adult content off is another code, with no adult part in it",
            plain != first && Decoded(plain).Plugs!.Count == 0 && Decoded(plain).Sockets!.Count == 0 && !Decoded(plain).Adult && Decoded(first).Adult);

        // More setups than are kept, asked for in turn: every answer is still the right one for its setup.
        var many = new List<(CharacterSetup Setup, string Code)>();
        for (var i = 0; i < 9; i++)
        {
            var other = CharacterSetup.CreateOpen($"Somebody {i}");
            other.Sanitize();
            other.Hands![0].FingerCurl = 0.05f * (i + 1);
            many.Add((other, ShareCode.EncodeForPairs(other, adult: true)));
        }

        var right = true;
        for (var round = 0; round < 3; round++)
        {
            foreach (var (other, code) in many)
                right &= ShareCode.EncodeForPairs(other, adult: true) == code && MathF.Abs(Decoded(code).Hands![0].FingerCurl - other.Hands![0].FingerCurl) < 1e-6f;
        }

        t.Check("kept codes: nine setups asked for in turn, more than are kept, each gets its own code every time", right);
        t.Check("kept codes: and the first setup still gets its first code", ShareCode.EncodeForPairs(setup, adult: true) == first);

        // From several threads at once, as a sync plugin's thread and the game's may ask: nobody gets another's code.
        var wrong = 0;
        System.Threading.Tasks.Parallel.For(0, 8, worker =>
        {
            var (mine, code) = many[worker];
            for (var i = 0; i < 200; i++)
            {
                if (ShareCode.EncodeForPairs(mine, adult: true) != code)
                    System.Threading.Interlocked.Increment(ref wrong);
            }
        });
        t.Check("kept codes: eight threads asking at once each get their own code", wrong == 0);

        // The same through a few hundred changes of every sort, each asked for twice: never a code that packing anew would not give.
        var random = new Random(20261207);
        var tried = CharacterSetup.CreateOpen("Changed Often");
        tried.Sanitize();
        var (equal, changes) = (true, 0);
        for (var i = 0; i < 300; i++)
        {
            switch (random.Next(8))
            {
                case 0: tried.Hands![random.Next(tried.Hands.Count)].FingerCurl = random.Next(0, 17) / 16f; break;
                case 1: tried.Hands![random.Next(tried.Hands.Count)].Enabled ^= true; break;
                case 2: tried.Spots![random.Next(tried.Spots.Count)].Enabled ^= true; break;
                case 3: tried.Sockets![random.Next(tried.Sockets.Count)].Enabled ^= true; break;
                case 4: tried.Plugs![0].Reach = 1f + random.Next(0, 9) / 8f; break;
                case 5: tried.Holding ^= true; break;
                case 6: tried.Hugs ^= true; break;
                default: tried.Spots![random.Next(tried.Spots.Count)].Offset = new System.Numerics.Vector3(random.Next(-4, 5) / 256f, 0f, random.Next(-4, 5) / 256f); break;
            }

            var adult = random.Next(4) != 0;
            var kept = ShareCode.EncodeForPairs(tried, adult);
            equal &= kept == Plain(tried, adult) && ShareCode.EncodeForPairs(tried, adult) == kept;
            changes++;
        }

        t.Check($"kept codes: through {changes} changes of every sort, the code is always the one packing anew gives", equal);

        // What the code is made from is the setup alone: the name of the character never goes out.
        t.Check("kept codes: the name is not in the code", Decoded(first).Name.Length == 0);
    }

    private static CharacterSetup Decoded(string code)
    {
        ShareCode.TryDecode(code, out var setup, out _);
        return setup;
    }

    /// <summary> Another setup object with the same contents. </summary>
    private static CharacterSetup Copy(CharacterSetup setup)
    {
        var copy = Decoded(ShareCode.Encode(setup));
        copy.Name = setup.Name;
        return copy;
    }

    private static void PlaceTags(T t)
    {
        static uint Worked(string place) => BinaryPrimitives.ReadUInt32LittleEndian(SHA256.HashData(Encoding.UTF8.GetBytes("entwine/place/v1|" + place)));

        var same = true;
        var count = 0;
        var body = CharacterSetup.CreateOpen("Place Tags");
        body.Sanitize();
        foreach (var spot in body.Spots ?? [])
        {
            count++;
            same &= PairCrypto.PlaceTag(spot.Name) == Worked(spot.Name) && PairCrypto.PlaceTag(spot.Name) == Worked(spot.Name);
        }

        t.Check($"place tags: the tag of every place of a body is what it always was, asked once or again ({count} places)", same && count >= 20);

        // Far more names than are kept (a pair could send any): each still gets its own tag.
        var right = true;
        for (var i = 0; i < 2000; i++)
            right &= PairCrypto.PlaceTag($"made-up place {i}") == Worked($"made-up place {i}");
        for (var i = 0; i < 2000; i += 37)
            right &= PairCrypto.PlaceTag($"made-up place {i}") == Worked($"made-up place {i}");
        t.Check("place tags: two thousand made-up names, more than are kept, each get the right tag", right);
        t.Check("place tags: the empty name has its tag too", PairCrypto.PlaceTag(string.Empty) == Worked(string.Empty));
    }

    private static void FaultsSaidOnce(T t)
    {
        var now = 1_000_000L;
        var faults = new Faults(() => now);

        var first = faults.Due("scene", out var more);
        t.Check("said once: the first time is said", first && more == 0);

        // Every frame for a minute at 144 frames a second: not a word.
        var said = 0;
        for (var frame = 1; frame < 144 * 60; frame++)
        {
            now = 1_000_000L + frame * 1000L / 144;
            if (faults.Due("scene", out _))
                said++;
        }

        t.Check($"said once: coming back every frame for a minute, it is not said again ({said} times)", said == 0);

        now = 1_000_000L + Faults.RepeatAfter;
        var again = faults.Due("scene", out more);
        t.Check($"said once: after a minute it is said once more, with how often it came ({more} times)", again && more == 144 * 60 - 1);
        t.Check("said once: and then not again at once", !faults.Due("scene", out _));

        // Another failure is another matter.
        t.Check("said once: another failure is said the first time, whatever the first one did", faults.Due("pairing", out more) && more == 0);
        t.Check("said once: the words say how often", Faults.Words("It failed.", 0) == "It failed." && Faults.Words("It failed.", 1).Contains("1 more time ") && Faults.Words("It failed.", 12).Contains("12 more times "));
    }
}
