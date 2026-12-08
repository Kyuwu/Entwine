using System;
using System.Linq;
using System.Numerics;
using Entwine.Deform;
using Entwine.Pairing;
using Entwine.Pairs;

namespace Entwine.Preview;

// Pairing as a Linux player pairs, with the whole plugin twice: first one plugin on Entwine's own keys and the other
// on the system's, then both on Entwine's own keys and box lock, as two players under Wine.
internal static partial class PairingChecks
{
    private static void WineScenario()
    {
        foreach (var (ariaOwnKeys, allOwn, what) in new[] { (true, false, "Aria on Entwine's own keys, Mira on the system's"), (false, true, "both on Entwine's own keys and lock") })
        {
            SystemCrypto.ForceOwn = allOwn;
            try
            {
                using var two = new Two();
                var (aria, mira) = (two.Aria, two.Mira);
                aria.Pairing.OwnKeys = ariaOwnKeys;
                two.Live(300);

                // Which keys each attempt made, seen while it runs: the attempt is gone once the pair is made.
                var (ariaOwn, miraOwn) = (false, false);
                void Watch()
                {
                    ariaOwn |= aria.Pairing.Session?.UsedOwnKeys == true;
                    miraOwn |= mira.Pairing.Session?.UsedOwnKeys == true;
                }

                var paired = aria.Pairing.StartPairing() & mira.Pairing.StartPairing();
                paired = paired && two.Until(() => aria.Pairing.JustPaired.Length > 0 && mira.Pairing.JustPaired.Length > 0, 6000, Watch);
                Check($"wine, {what}: the two pair, with the same three words ({string.Join(" ", aria.Pairing.JustPairedWords)})",
                    paired && aria.Pairing.JustPairedWords.Length == 3 && aria.Pairing.JustPairedWords.SequenceEqual(mira.Pairing.JustPairedWords));
                Check($"wine, {what}: each attempt used the keys it was meant to", ariaOwn && miraOwn == allOwn);
                Check($"wine, {what}: and the same secret", aria.Config.Links!.Single().Secret == mira.Config.Links!.Single().Secret);
                Check($"wine, {what}: each plugin opens the other's setup box",
                    two.Until(() => two.AriaMira.Member.Source == SetupSource.Pair && two.MiraAria.Member.Source == SetupSource.Pair, 6000) && aria.Pairing.LiveCarried && mira.Pairing.LiveCarried);
                two.Live(400);

                // A pat each way: the live boxes open on the other side.
                var (ariaNotes, miraNotes) = (aria.Notes.Count, mira.Notes.Count);
                var fromAria = aria.Deformer.AskAct(two.AriaHers.Member, true, two.AriaMira.Member, "Left shoulder", ActKind.Tap, two.Next(), Vector2.Zero, 0.25f, Vector2.Zero, Vector3.Zero, strokes: 1);
                Check($"wine, {what}: a pat by Aria plays in Mira's plugin",
                    fromAria && two.Until(() => Count(mira.Notes, "Aria Vale \"Right hand\" pats Mira Sol \"Left shoulder\"", miraNotes) > 0, 2500));
                two.Live(1500);
                var fromMira = mira.Deformer.AskAct(two.MiraHers.Member, true, two.MiraAria.Member, "Left shoulder", ActKind.Tap, two.Next(), Vector2.Zero, 0.25f, Vector2.Zero, Vector3.Zero, strokes: 1);
                Check($"wine, {what}: and a pat by Mira in Aria's",
                    fromMira && two.Until(() => Count(aria.Notes, "Mira Sol \"Right hand\" pats Aria Vale \"Left shoulder\"", ariaNotes) > 0, 2500));
                two.Live(1000);
            }
            finally
            {
                SystemCrypto.ForceOwn = false;
            }
        }
    }
}
