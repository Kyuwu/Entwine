using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using Entwine.Pairing;

namespace Entwine.Tests;

/// <summary>
/// Auto-pairing's parts underneath: asking the sync plugins (missing, throwing, the wrong signature), and the marks
/// two plugins put up for each other through a mailbox in memory. The whole of it, with the pairing itself, is
/// checked by the preview, which puts two whole plugins together.
/// </summary>
internal static class AutoPairTests
{
    private const string Aria = "Aria Vale@73";
    private const string Mira = "Mira Sol@42";
    private const string Nym = "Nym Tavi@73";

    public static void Run(T t)
    {
        AskingSyncPlugins(t);
        Marks(t);
        MarksGoWrong(t);
    }

    private static void AskingSyncPlugins(T t)
    {
        var now = 0L;
        var asked = 0;
        var answers = new Dictionary<string, Func<IReadOnlyList<nint>?>>
        {
            ["LightlessSync.GetHandledAddresses"] = () => new List<nint> { 0x1000, 0x2000, 0 },
            ["Snowcloak.GetHandledAddresses"] = () => throw new InvalidOperationException("it broke"),

            // A plugin whose function has another signature: Dalamud says so by throwing.
            ["PlayerSync.GetHandledAddresses"] = () => throw new InvalidCastException("another signature"),
            ["MareSempiterne.GetHandledAddresses"] = () => Enumerable.Range(1, SyncPlugins.MostAddresses + 1).Select(i => (nint)i).ToList(),
        };

        IReadOnlyList<nint>? Ask(string function)
        {
            asked++;

            // Not there at all: no answer.
            return answers.TryGetValue(function, out var answer) ? answer() : null;
        }

        var sync = new SyncPlugins(Ask, () => now);
        sync.Poll();
        t.Check("sync plugins: the one that answers counts, the missing one, the one that throws, the one with another signature and the one with far too many do not",
            sync.Found.SequenceEqual(["Lightless"]) && sync.Count == 2 && sync.Handles(0x1000) && sync.Handles(0x2000) && !sync.Handles(0x3000) && !sync.Handles(0));
        t.Check("sync plugins: every one of the five is asked", asked == SyncPlugins.Known.Length && SyncPlugins.Known.Length == 5);

        // At a calm pace: not again before it is due.
        asked = 0;
        now += 1000;
        sync.Poll();
        var tooSoon = asked;
        now += (long)SyncPlugins.AskEvery.TotalMilliseconds;
        sync.Poll();
        t.Check("sync plugins: asked a few seconds apart, not every frame", tooSoon == 0 && asked == SyncPlugins.Known.Length);

        // Lightless goes away: nobody is synced any more.
        answers.Remove("LightlessSync.GetHandledAddresses");
        sync.Poll(now: true);
        t.Check("sync plugins: one that went away syncs nobody", sync.Found.Count == 0 && sync.Count == 0 && !sync.Handles(0x1000));

        // Each answer stands on its own: two plugins add up, one throwing spoils nothing of the other.
        answers["LightlessSync.GetHandledAddresses"] = () => new List<nint> { 0x1000 };
        answers["MareSynchronos.GetHandledAddresses"] = () => new List<nint> { 0x2000, 0x1000 };
        sync.Poll(now: true);
        t.Check("sync plugins: two that answer add up, the others still do not", sync.Found.SequenceEqual(["Lightless", "Mare Synchronos"]) && sync.Count == 2);

        sync.Clear();
        t.Check("sync plugins: cleared, nobody is synced until they are asked again", sync.Count == 0 && sync.Found.Count == 0);

        // Not one asked plugin can make it throw.
        var hostile = new SyncPlugins(_ => throw new StackOverflowException("not really"));
        var threw = false;
        try
        {
            hostile.Poll();
        }
        catch (Exception)
        {
            threw = true;
        }

        t.Check("sync plugins: whatever a plugin throws stays with it", !threw && hostile.Count == 0);
    }

    private static void Step(AutoPairs autos) => autos.StepAsync(CancellationToken.None).Wait();

    private static void Marks(T t)
    {
        var (look, idle, mark) = (AutoPairs.LookEvery, AutoPairs.LookIdleEvery, AutoPairs.MarkEvery);
        AutoPairs.LookEvery = AutoPairs.LookIdleEvery = TimeSpan.Zero;
        try
        {
            t.Check("who asks: the same answer on both sides, and only one of the two asks",
                AutoPairs.Asks(Aria, Mira) != AutoPairs.Asks(Mira, Aria) && AutoPairs.Asks(Mira, Nym) != AutoPairs.Asks(Nym, Mira));
            var (mine, theirs) = PairCrypto.AutoMark(Aria, Mira);
            var meet = PairCrypto.Meet(Aria, Mira);
            t.Check("marks: each side has its own box at the place the two meet, and it is not a promise or key box",
                PairCrypto.AutoMark(Mira, Aria) == (theirs, mine) && mine != theirs
                && new[] { meet.PromiseMine, meet.PromiseTheirs, meet.KeyMine, meet.KeyTheirs }.All(box => box != mine && box != theirs));

            var box = new MemoryMailbox();
            var now = 0L;
            var aria = new AutoPairs(box, () => now);
            var mira = new AutoPairs(box, () => now);
            var ariaDevice = RandomNumberGenerator.GetBytes(32);
            var miraDevice = RandomNumberGenerator.GetBytes(32);

            // Only Aria wants it so far: her mark is up, Mira sees it; Aria sees none from Mira.
            aria.Update(Aria, ariaDevice, [Mira], [Mira]);
            mira.Update(Mira, miraDevice, [Aria], []);
            Step(aria);
            Step(mira);
            Step(aria);
            t.Check("marks: only one side wants it: the other sees that, and the one sees no mark back",
                mira.TheirMark(Aria) == true && aria.TheirMark(Mira) == false && aria.MarksUp == 1 && mira.MarksUp == 0);

            // Both want it.
            mira.Update(Mira, miraDevice, [Aria], [Aria]);
            Step(mira);
            Step(aria);
            t.Check("marks: both want it: each sees the other's", aria.TheirMark(Mira) == true && mira.TheirMark(Aria) == true);

            // A promise at the meeting place is seen too: that is the other side starting.
            box.Plant(MailKind.Meet, PairCrypto.Meet(Aria, Mira).PromiseMine, new byte[PairCrypto.PromiseLength]);
            Step(mira);
            t.Check("marks: the promise of the one who asks is seen", mira.TheirPromise(Aria) && !aria.TheirPromise(Mira));

            // Nobody is looked up who is not watched, and nothing is known of them.
            var reads = box.Reads;
            aria.Update(Aria, ariaDevice, [], []);
            Step(aria);
            t.Check("marks: nobody watched: nobody looked up, and the mark comes down",
                box.Reads == reads && aria.TheirMark(Mira) == null && aria.MarksUp == 0 && box.Peek(MailKind.Meet, mine)!.SequenceEqual(AutoPairs.Off));
            Step(mira);
            t.Check("marks: the other side sees it come down", mira.TheirMark(Aria) == false);

            // Watched but no longer wanted: the mark comes down, the other side is still looked at.
            aria.Update(Aria, ariaDevice, [Mira], [Mira]);
            Step(aria);
            var upAgain = box.Peek(MailKind.Meet, mine)!.SequenceEqual(AutoPairs.On);
            aria.Update(Aria, ariaDevice, [Mira], []);
            reads = box.Reads;
            Step(aria);
            t.Check("marks: watched but not wanted: the mark comes down, and the other side's is still looked at",
                upAgain && box.Peek(MailKind.Meet, mine)!.SequenceEqual(AutoPairs.Off) && box.Reads > reads && aria.TheirMark(Mira) == true);

            // A mark is written again every minute, not every round.
            AutoPairs.MarkEvery = TimeSpan.FromSeconds(60);
            aria.Update(Aria, ariaDevice, [Mira], [Mira]);
            Step(aria);
            var puts = box.Puts;
            now += 30_000;
            Step(aria);
            var quiet = box.Puts == puts;
            now += 31_000;
            Step(aria);
            t.Check("marks: written again every minute, not every round", quiet && box.Puts == puts + 1);

            // Another character logs in: what was seen goes, and the old character's mark comes down.
            aria.Update("Tessa Rill@73", ariaDevice, [Mira], []);
            Step(aria);
            t.Check("marks: another character: the old mark comes down, and what was seen belongs to the one before",
                box.Peek(MailKind.Meet, mine)!.SequenceEqual(AutoPairs.Off) && aria.MarksUp == 0);

            // Switched off: every mark comes down.
            aria.Update(Aria, ariaDevice, [Mira, Nym], [Mira, Nym]);
            Step(aria);
            var two = aria.MarksUp == 2;
            aria.FinishAsync(CancellationToken.None).Wait();
            t.Check("marks: switched off, every mark comes down", two && aria.MarksUp == 0
                && box.Peek(MailKind.Meet, PairCrypto.AutoMark(Aria, Nym).Mine)!.SequenceEqual(AutoPairs.Off)
                && box.Peek(MailKind.Meet, mine)!.SequenceEqual(AutoPairs.Off));

            // Past the most watched, the rest are left out: one read stays under the mailbox's 64 boxes.
            var many = Enumerable.Range(0, 40).Select(i => $"Player {i}@73").ToList();
            var asked = 0;
            box.OnRead = (_, _, data) => data;
            var counting = new CountingMailbox(box, count => asked = Math.Max(asked, count));
            var crowd = new AutoPairs(counting, () => now);
            crowd.Update(Aria, ariaDevice, many, many);
            crowd.StepAsync(CancellationToken.None).Wait();
            t.Check($"marks: in a crowd at most {AutoPairs.MaxWatched} are watched, in one read of at most 64 boxes ({asked})",
                crowd.MarksUp == AutoPairs.MaxWatched && asked <= 64 && asked == AutoPairs.MaxWatched * 2);
        }
        finally
        {
            (AutoPairs.LookEvery, AutoPairs.LookIdleEvery, AutoPairs.MarkEvery) = (look, idle, mark);
        }
    }

    private static void MarksGoWrong(T t)
    {
        var (look, idle) = (AutoPairs.LookEvery, AutoPairs.LookIdleEvery);
        AutoPairs.LookEvery = AutoPairs.LookIdleEvery = TimeSpan.Zero;
        try
        {
            var box = new MemoryMailbox();
            var now = 0L;
            var aria = new AutoPairs(box, () => now);
            var device = RandomNumberGenerator.GetBytes(32);
            var (mine, theirs) = PairCrypto.AutoMark(Aria, Mira);

            // Somebody else wrote Aria's mark box first: it is not fought over, and not tried every round.
            box.Plant(MailKind.Meet, mine, AutoPairs.Off);
            aria.Update(Aria, device, [Mira], [Mira]);
            Step(aria);
            var puts = box.Puts;
            Step(aria);
            t.Check("marks: a box somebody else holds is not written every round", box.Puts == puts && aria.MarksUp == 1);

            // Only a mark that says yes is one: anything else in the box is none.
            foreach (var junk in new[] { new byte[] { 2 }, new byte[] { 1, 1 }, Array.Empty<byte>(), new byte[PairCrypto.PromiseLength] })
            {
                box.Plant(MailKind.Meet, theirs, junk);
                Step(aria);
                if (aria.TheirMark(Mira) != false)
                    t.Check($"marks: {junk.Length} bytes of something else are no mark", false);
            }

            box.Plant(MailKind.Meet, theirs, AutoPairs.On);
            Step(aria);
            t.Check("marks: only a 1 is a mark", aria.TheirMark(Mira) == true);

            // The mailbox goes silent: what was seen stays as it was, and it is left alone for a while.
            box.Reachable = false;
            var asked = box.Asked;
            Step(aria);
            Step(aria);
            var once = box.Asked - asked;
            box.Reachable = true;
            t.Check("marks: a silent mailbox is left alone for a while, and what was seen stays", once <= 1 && aria.TheirMark(Mira) == true);
            now += (long)AutoPairs.RetryAfter.TotalMilliseconds + 1;
            box.Plant(MailKind.Meet, theirs, AutoPairs.Off);
            Step(aria);
            t.Check("marks: and asked again after", aria.TheirMark(Mira) == false);
        }
        finally
        {
            (AutoPairs.LookEvery, AutoPairs.LookIdleEvery) = (look, idle);
        }
    }

    /// <summary> Passes everything on to a mailbox, and tells how many boxes each read asked for. </summary>
    private sealed class CountingMailbox(IMailbox inner, Action<int> asked) : IMailbox
    {
        public System.Threading.Tasks.Task<PutResult> PutAsync(MailKind kind, string address, byte[] data, string token, CancellationToken cancel)
            => inner.PutAsync(kind, address, data, token, cancel);

        public System.Threading.Tasks.Task<MailRead?> ReadAsync(MailKind kind, IReadOnlyList<string> addresses, IReadOnlyDictionary<string, string>? have, CancellationToken cancel, TimeSpan hold = default)
        {
            asked(addresses.Count);
            return inner.ReadAsync(kind, addresses, have, cancel, hold);
        }
    }
}
