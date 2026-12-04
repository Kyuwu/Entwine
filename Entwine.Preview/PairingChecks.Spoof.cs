using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Entwine.Pairing;

namespace Entwine.Preview;

/// <summary>
/// A stranger who only knows two names poses as a synced player: Mira has auto-pair on and Lightless syncs her with
/// a player who need not even run Entwine. The stranger puts up that player's mark first (the first writer owns a
/// box) and asks as them. Mira must never end up paired, or paired anew, without her own click, whichever of the two
/// names comes first; with a click on the request it pairs, exactly as a plain request from a stranger posing as
/// somebody would.
/// </summary>
internal static partial class PairingChecks
{
    /// <summary> The player Lightless syncs Mira with: one whose name comes before hers (she is asked), one after (she asks). </summary>
    private static readonly string[] SyncedNames = ["Aria Vale", "Zara Vale"];

    private static void SpoofScenario()
    {
        var mira = new FakeGame();
        mira.LogIn("Mira Sol");
        var box = mira.Mailbox;
        var ariaSeen = mira.Player("Aria Vale", AriaAt);
        mira.SyncPlugins[Lightless] = () => new List<nint> { ariaSeen.Address };
        mira.Config.PairingEnabled = true;

        // Plain pair requests off: the auto-pair request still shows, and is still never answered by itself.
        mira.Config.AcceptPairRequests = false;
        mira.Config.SetupFor("Mira Sol");
        mira.Pairing.SetAutoPair(true);

        var aria = PairCrypto.Identity("Aria Vale", FakeGame.HomeWorld);
        var stranger = RandomNumberGenerator.GetBytes(32);
        var mark = PairCrypto.AutoMark(aria, mira.Identity).Mine;
        var put = box.PutAsync(MailKind.Meet, mark, AutoPairs.On, PairCrypto.WriteToken(stranger, mark), CancellationToken.None).Result;

        var session = new PairingSession(box, stranger, aria, mira.Identity, "Mira Sol", FakeGame.HomeWorldName);
        using var cancel = new CancellationTokenSource();
        var run = Task.Run(() => session.RunAsync(cancel.Token));
        bool Paired() => (mira.Config.Links ?? []).Any(link => link.Identity == aria);

        // The request shows, with plain requests off, and waits; nothing is paired, the stranger gets no secret.
        var asked = UntilAll([mira], () => mira.Pairing.Requests is [{ Auto: true, Via: "Lightless" } request] && request.Identity == aria, 6000);
        var pairedAnyway = UntilAll([mira], Paired, 2500);
        Check("spoof: a stranger posing as a synced player only gets an auto-pair request shown",
            put == PutResult.Stored && asked && mira.Pairing.Requests.Count == 1 && mira.Pairing.Session == null);
        Check("spoof: without a click nothing is paired, and the stranger holds no secret",
            !pairedAnyway && !Paired() && session.Secret == null && session.Stage == PairingStage.WaitingForThem);

        // A click on Accept pairs, as for any request: whoever answers under a name is who you pair with.
        var accepted = mira.Pairing.Accept(aria);
        var made = UntilAll([mira], () =>
        {
            if (session.Secret != null)
                session.Confirm();
            return Paired();
        }, 8000);
        var link = (mira.Config.Links ?? []).FirstOrDefault(one => one.Identity == aria);
        Check("spoof: with a click on Accept it pairs, as a plain request does",
            accepted && made && link is { Auto: true } && session.Secret != null && link.Secret == Convert.ToBase64String(session.Secret));

        cancel.Cancel();
        try
        {
            run.Wait(3000);
        }
        catch (AggregateException)
        {
            // Cancelled; nothing more to see.
        }

        mira.Pairing.Dispose();

        foreach (var synced in SyncedNames)
            SpoofVariants(synced);
        TakeoverScenario();
    }

    /// <summary> Somebody posing as a player: puts up their mark, and asks under their name. </summary>
    private sealed class Stranger : IDisposable
    {
        public readonly byte[] Device = RandomNumberGenerator.GetBytes(32);
        public PairingSession? Session;
        private CancellationTokenSource? cancel;
        private Task? run;

        public PutResult Mark(FakeGame victim, string posingAs)
        {
            var mark = PairCrypto.AutoMark(posingAs, victim.Identity).Mine;
            return victim.Mailbox.PutAsync(MailKind.Meet, mark, AutoPairs.On, PairCrypto.WriteToken(Device, mark), CancellationToken.None).Result;
        }

        public void Ask(FakeGame victim, string posingAs)
        {
            Stop();
            var session = Session = new PairingSession(victim.Mailbox, Device, posingAs, victim.Identity, victim.LocalName, FakeGame.HomeWorldName);
            var stop = cancel = new CancellationTokenSource();
            run = Task.Run(() => session.RunAsync(stop.Token));
        }

        /// <summary> Says yes as soon as the keys have crossed, as a stranger would. </summary>
        public void Agree()
        {
            if (Session is { Stage: PairingStage.Compare, Secret: not null } session)
                session.Confirm();
        }

        public bool HasSecret => Session?.Secret != null;

        private void Stop()
        {
            cancel?.Cancel();
            try
            {
                run?.Wait(3000);
            }
            catch (AggregateException)
            {
                // Cancelled.
            }

            cancel?.Dispose();
            cancel = null;
        }

        public void Dispose() => Stop();
    }

    /// <summary> Mira, with auto-pair on (or off), synced through Lightless (or not) with one player in sight. </summary>
    private static (FakeGame Mira, string Synced) Victim(string synced, bool autoOn = true, bool handled = true, bool acceptRequests = false)
    {
        var mira = new FakeGame();
        mira.LogIn("Mira Sol");
        var seen = mira.Player(synced, AriaAt);
        mira.SyncPlugins[Lightless] = () => handled ? new List<nint> { seen.Address } : new List<nint>();
        mira.Config.PairingEnabled = true;
        mira.Config.AcceptPairRequests = acceptRequests;
        mira.Config.SetupFor("Mira Sol");
        if (autoOn)
            mira.Pairing.SetAutoPair(true);
        return (mira, PairCrypto.Identity(synced, FakeGame.HomeWorld));
    }

    /// <summary> Whether this side's own auto-pair mark for that player is up right now. </summary>
    private static bool MarkUp(FakeGame from, string toward)
        => from.Mailbox.Peek(MailKind.Meet, PairCrypto.AutoMark(from.Identity, toward).Mine) is { } data && data.SequenceEqual(AutoPairs.On);

    private static bool AutoAsked(FakeGame game, string about) => game.Pairing.Requests is [{ Auto: true, Via: "Lightless" } request] && request.Identity == about;

    private static int LinkCount(FakeGame game) => (game.Config.Links ?? []).Count;

    private static void SpoofVariants(string syncedName)
    {
        var order = string.CompareOrdinal("Mira Sol", syncedName) < 0 ? "Mira asks" : "Mira is asked";
        var asks = order == "Mira asks";

        // The stranger posts the mark and asks; nobody clicks. Mira is asked about it, and nothing more.
        {
            var (mira, synced) = Victim(syncedName);
            using var s = new Stranger();
            var put = s.Mark(mira, synced);
            s.Ask(mira, synced);
            var asked = UntilAll([mira], () => AutoAsked(mira, synced), 6000);
            var paired = UntilAll([mira], () =>
            {
                s.Agree();
                return LinkCount(mira) > 0;
            }, 2500);
            Check($"spoof ({order}): the stranger first gets only a toast shown, never a pair, and Mira starts nothing by herself",
                put == PutResult.Stored && asked && !paired && LinkCount(mira) == 0 && !s.HasSecret && mira.Pairing.Session == null);

            // With her click it pairs: whoever answers under a name is who you pair with, as with any request.
            var accepted = mira.Pairing.Accept(synced);
            var made = UntilAll([mira], () =>
            {
                s.Agree();
                return LinkCount(mira) > 0;
            }, 8000);
            var link = (mira.Config.Links ?? []).FirstOrDefault(one => one.Identity == synced);
            Check($"spoof ({order}): with her click on Accept it pairs, as a plain request does",
                accepted && made && link is { Auto: true } && s.Session!.Secret is { } secret && link.Secret == Convert.ToBase64String(secret));
            mira.Pairing.Dispose();
        }

        // Her switch off: nothing shows, nothing is paired.
        {
            var (mira, synced) = Victim(syncedName, autoOn: false);
            using var s = new Stranger();
            s.Mark(mira, synced);
            s.Ask(mira, synced);
            LiveAll([mira], 1500);
            Check($"spoof ({order}): auto-pair off, nothing shows and nothing is paired",
                mira.Pairing.Requests.Count == 0 && LinkCount(mira) == 0 && !s.HasSecret && mira.Pairing.Session == null);
            mira.Pairing.Dispose();
        }

        // Her sync plugin does not sync her with that player: nothing shows.
        {
            var (mira, synced) = Victim(syncedName, handled: false);
            using var s = new Stranger();
            s.Mark(mira, synced);
            s.Ask(mira, synced);
            LiveAll([mira], 1500);
            Check($"spoof ({order}): somebody her sync plugin does not sync her with gets nothing shown",
                mira.Pairing.Requests.Count == 0 && LinkCount(mira) == 0 && !s.HasSecret && mira.Pairing.Session == null && !MarkUp(mira, synced));
            mira.Pairing.Dispose();
        }

        // Posing as somebody not even in sight: nothing shows.
        {
            var (mira, _) = Victim(syncedName);
            var ghost = PairCrypto.Identity("Ghost Nobody", FakeGame.HomeWorld);
            using var s = new Stranger();
            s.Mark(mira, ghost);
            s.Ask(mira, ghost);
            LiveAll([mira], 1500);
            Check($"spoof ({order}): posing as somebody not in sight gets nothing shown",
                mira.Pairing.Requests.Count == 0 && LinkCount(mira) == 0 && mira.Pairing.Session == null);
            mira.Pairing.Dispose();
        }

        // Not synced, plain requests on: it shows as a plain request, never as an auto-pair one, and waits for a click.
        {
            var (mira, synced) = Victim(syncedName, handled: false, acceptRequests: true);
            using var s = new Stranger();
            s.Mark(mira, synced);
            s.Ask(mira, synced);
            LiveAll([mira], 1500);
            Check($"spoof ({order}): not synced, with pair requests on, it is only a plain request",
                mira.Pairing.Requests.All(request => !request.Auto) && LinkCount(mira) == 0 && !s.HasSecret);
            mira.Pairing.Dispose();
        }

        // A mark alone: on the side that is asked nothing shows; on the side that asks it is a question, nothing more.
        // A promise alone: nothing shows on either side.
        {
            var (mira, synced) = Victim(syncedName);
            using var s = new Stranger();
            s.Mark(mira, synced);
            LiveAll([mira], 1500);
            var markOnly = mira.Pairing.Requests.Count(request => request.Auto);
            var started = mira.Pairing.Session != null;
            mira.Pairing.Dispose();

            var (mira2, _) = Victim(syncedName);
            using var s2 = new Stranger();
            s2.Ask(mira2, synced);
            LiveAll([mira2], 1500);
            var promiseOnly = mira2.Pairing.Requests.Count;
            Check($"spoof ({order}): a mark alone shows {(asks ? "only the question" : "nothing")} and starts nothing; a promise alone shows nothing",
                markOnly == (asks ? 1 : 0) && !started && promiseOnly == 0 && LinkCount(mira2) == 0 && mira2.Pairing.Session == null);
            mira2.Pairing.Dispose();
        }

        // Declined once: the stranger's next try is not shown again, and her mark for that player comes down.
        {
            var (mira, synced) = Victim(syncedName);
            using var s = new Stranger();
            s.Mark(mira, synced);
            s.Ask(mira, synced);
            var asked = UntilAll([mira], () => AutoAsked(mira, synced), 6000);
            mira.Pairing.Decline(synced);
            s.Ask(mira, synced);
            LiveAll([mira], 1500);
            Check($"spoof ({order}): declined, the next try is not shown again and her mark comes down",
                asked && mira.Pairing.Requests.Count == 0 && LinkCount(mira) == 0 && !s.HasSecret && mira.Pairing.Session == null && !MarkUp(mira, synced));
            mira.Pairing.Dispose();
        }

        // Left to run out: the same.
        {
            var (mira, synced) = Victim(syncedName);
            using var s = new Stranger();
            s.Mark(mira, synced);
            s.Ask(mira, synced);
            var asked = UntilAll([mira], () => AutoAsked(mira, synced), 6000);
            mira.Pairing.Ignore(synced);
            s.Ask(mira, synced);
            LiveAll([mira], 1500);
            Check($"spoof ({order}): left to run out, the next try is not shown again",
                asked && mira.Pairing.Requests.Count == 0 && LinkCount(mira) == 0 && !s.HasSecret && mira.Pairing.Session == null);
            mira.Pairing.Dispose();
        }

        // The real player is there too, with Entwine and auto-pair on, and the stranger wrote their mark first.
        // Without a click nothing is paired anywhere, and nobody starts.
        {
            var (mira, synced) = Victim(syncedName);
            var real = new FakeGame { Mailbox = mira.Mailbox };
            real.LogIn(syncedName);
            var miraSeen = real.Player("Mira Sol", MiraAt);
            real.SyncPlugins[Lightless] = () => new List<nint> { miraSeen.Address };
            real.Config.PairingEnabled = true;
            real.Config.SetupFor(syncedName);
            using var s = new Stranger();
            var put = s.Mark(mira, synced);
            s.Ask(mira, synced);
            real.Pairing.SetAutoPair(true);
            var anyPair = UntilAll([mira, real], () =>
            {
                s.Agree();
                return LinkCount(mira) + LinkCount(real) > 0;
            }, 2500);
            Check($"spoof ({order}): the real player on too, the stranger first: without a click nothing is paired and nobody starts",
                put == PutResult.Stored && !anyPair && !s.HasSecret && mira.Pairing.Session == null && real.Pairing.Session == null);
            mira.Pairing.Dispose();
            real.Pairing.Dispose();
        }
    }

    /// <summary>
    /// A pair Mira already holds is never made again by itself, whoever posts marks and asks: not one that stands
    /// (auto or made by asking), and one that came apart only after her click on a fresh toast.
    /// </summary>
    private static void TakeoverScenario()
    {
        foreach (var syncedName in SyncedNames)
        {
            var order = string.CompareOrdinal("Mira Sol", syncedName) < 0 ? "Mira asks" : "Mira is asked";
            foreach (var auto in new[] { true, false })
            {
                var kind = auto ? "auto-pair" : "pair made by asking";
                var (mira, synced) = Victim(syncedName);
                var old = mira.Paired(syncedName, FakeGame.HomeWorld, FakeGame.HomeWorldName);
                old.Auto = auto;
                mira.Config.Save();
                using var s = new Stranger();
                s.Mark(mira, synced);
                s.Ask(mira, synced);
                var replaced = UntilAll([mira], () =>
                {
                    s.Agree();
                    return (mira.Config.Links ?? []).Any(link => link.Identity == synced && link.Secret != old.Secret);
                }, 2500);
                Check($"takeover ({order}, {kind} that stands): not replaced, nothing shown, no mark and no attempt toward them",
                    !replaced && LinkCount(mira) == 1 && !mira.Pairing.Requests.Any(request => request.Auto) && !MarkUp(mira, synced)
                    && mira.Pairing.Session == null && !s.HasSecret);
                mira.Pairing.Dispose();
            }

            // An auto-pair that came apart (their last word was an empty setup): she is asked again, and it is only
            // made anew with her click.
            {
                var (mira, synced) = Victim(syncedName);
                var old = mira.Paired(syncedName, FakeGame.HomeWorld, FakeGame.HomeWorldName);
                old.Auto = true;
                var secret = old.SecretBytes()!;
                var address = PairCrypto.BoxAddress(secret, synced);
                mira.Mailbox.Plant(MailKind.Box, address, PairCrypto.Seal(secret, synced, address, new BoxContent(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), synced, string.Empty)));
                mira.Config.Save();
                using var s = new Stranger();
                s.Mark(mira, synced);
                s.Ask(mira, synced);
                var asked = UntilAll([mira], () => AutoAsked(mira, synced), 6000);
                var replaced = UntilAll([mira], () =>
                {
                    s.Agree();
                    return (mira.Config.Links ?? []).Any(link => link.Identity == synced && link.Secret != old.Secret);
                }, 2500);
                Check($"takeover ({order}, auto-pair that came apart): asked again, and not replaced without her click",
                    asked && !replaced && LinkCount(mira) == 1 && mira.Pairing.Session == null && !s.HasSecret);
                mira.Pairing.Dispose();
            }
        }
    }
}
