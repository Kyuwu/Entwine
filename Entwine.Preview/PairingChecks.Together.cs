using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using Entwine.Deform;
using Entwine.Pairing;
using Entwine.Pairs;

namespace Entwine.Preview;

// Sync and Line up together between two whole plugins, Aria's and Mira's, paired through the mailbox in memory, with
// pets and holds off: first with adult content and intimate mode off (the press rides in its own record beside the
// line-up's), then lined up face to face until the plug goes in and intimate mode starts on both screens by itself
// (the press rides in intimate mode's record beside the line-up's), then the mode ends and the line-up stays. Each
// plugin has its own made-up animation clocks for the two bodies as it draws them.
internal static partial class PairingChecks
{
    /// <summary> Only the checks of Sync and Line up together between two whole plugins. Returns how many checks failed. </summary>
    public static int RunTogether()
    {
        var (passedBefore, failedBefore) = (passed, failed);
        var (pause, round, fetch, settle, away) = (PairingSession.Pause, PairService.RoundEvery, PairSync.FetchEvery, PairSync.SettleFor, PairSync.AwaySettleFor);
        PairingSession.Pause = TimeSpan.FromMilliseconds(15);
        PairService.RoundEvery = TimeSpan.FromMilliseconds(20);
        PairSync.FetchEvery = TimeSpan.FromMilliseconds(60);
        PairSync.SettleFor = TimeSpan.FromMilliseconds(20);
        PairSync.AwaySettleFor = TimeSpan.FromMilliseconds(40);
        Windows.Theme.Snap(Windows.Palette.Entwine);
        Windows.Theme.Snap(true);
        try
        {
            TogetherTwoScreens();
        }
        finally
        {
            (PairingSession.Pause, PairService.RoundEvery, PairSync.FetchEvery, PairSync.SettleFor, PairSync.AwaySettleFor) = (pause, round, fetch, settle, away);
            Windows.Theme.Snap(Windows.Palette.Entwine);
            Windows.Theme.Snap(true);
        }

        Console.WriteLine($"sync and line up together, whole plugin twice: {passed - passedBefore} passed, {failed - failedBefore} failed");
        return failed - failedBefore;
    }

    /// <summary> One record of a box as read: its kind, the press in it (number and age), and whether bytes 0-3 and 27-28 are 0. </summary>
    private readonly record struct RecordSeen(byte Kind, byte Press, int PressAge, bool Clean);

    private static unsafe void TogetherTwoScreens()
    {
        using var two = new Lovers();
        var (aria, mira) = (two.Aria, two.Mira);
        foreach (var game in new[] { aria, mira })
        {
            game.Config.ActsEnabled = false;
            game.Config.AdultContent = false;
            game.Config.IntimateMode = false;
        }

        // Each screen's clocks for the two bodies as it draws them: the user's own at place 0, the other's where the game has them.
        var (loopsA, loopsM) = (new SyncChecks.Loops(), new SyncChecks.Loops());
        foreach (var (body, index, loops, time) in new[] { (two.AriaHers, 0, loopsA, 1.0f), (two.AriaMira, MiraAt, loopsA, 2.2f), (two.MiraHers, 0, loopsM, 3.1f), (two.MiraAria, AriaAt, loopsM, 0.4f) })
        {
            body.Member.Address = FakeGame.AddressAt(index);
            body.Member.Looping = true;
            loops.Add(body.Member.Address, time);
        }

        aria.Plugin.Tools.LoopGame = loopsA;
        mira.Plugin.Tools.LoopGame = loopsM;
        two.BeforeFrame = game => (ReferenceEquals(game, aria) ? loopsA : loopsM).Step(1f / 60f);
        var (ariaOwn, ariaSeesMira) = (FakeGame.AddressAt(0), FakeGame.AddressAt(MiraAt));
        var (miraOwn, miraSeesAria) = (FakeGame.AddressAt(0), FakeGame.AddressAt(AriaAt));

        // Every box Aria's plugin wrote for Mira, as Mira's plugin read it: its records.
        var boxes = new List<RecordSeen[]>();
        aria.Mailbox.OnRead = (kind, address, data) =>
        {
            var secret = (aria.Config.Links ?? []).FirstOrDefault(l => l.Identity == mira.Identity)?.SecretBytes() ?? [];
            if (kind == MailKind.Live && secret.Length > 0 && PairCrypto.TryOpenLive(secret, aria.Identity, address, data, out var plain))
            {
                var records = new RecordSeen[plain[16]];
                for (var i = 0; i < records.Length; i++)
                {
                    var record = plain.AsSpan(17 + i * 30, 30);
                    var clean = BinaryPrimitives.ReadUInt32LittleEndian(record) == 0 && record[27] == 0 && record[28] == 0;
                    records[i] = new RecordSeen(record[4], record[14], BinaryPrimitives.ReadUInt16LittleEndian(record[6..]), clean);
                }

                lock (boxes)
                    boxes.Add(records);
            }

            return data;
        };

        // The boxes read since a count of them: their kinds, as one list a box.
        List<RecordSeen[]> Since(int from)
        {
            lock (boxes)
                return boxes.Skip(from).ToList();
        }

        int Read()
        {
            lock (boxes)
                return boxes.Count;
        }

        static string KindsOf(IEnumerable<RecordSeen[]> seen) => string.Join(" ", seen.Select(box => $"[{string.Join(",", box.Select(r => r.Kind))}]").Distinct());

        two.Live(300);
        var paired = aria.Pairing.StartPairing() & mira.Pairing.StartPairing();
        var ready = paired && two.Until(() => two.AriaMira.Member.Source == SetupSource.Pair && two.MiraAria.Member.Source == SetupSource.Pair && aria.Pairing.LiveCarried && mira.Pairing.LiveCarried, 8000);
        var (ta, tm) = (aria.Plugin.Tools, mira.Plugin.Tools);

        // Before anything is pressed, nothing is written to a live box, and each tooltip ends "with Entwine 1.0 or newer".
        two.Live(1500);
        var knows = ta.ViewOf(ta.Who()) is { LineUp.Maybe: true, SyncTip: var a } && a.EndsWith(Entwine.Intimate.PartnerTools.ReachMaybe, StringComparison.Ordinal)
                    && tm.ViewOf(tm.Who()) is { LineUp.Maybe: true, SyncTip: var m } && m.EndsWith(Entwine.Intimate.PartnerTools.ReachMaybe, StringComparison.Ordinal);
        Check($"together, two screens, adult content off: before anything is pressed no live box was written ({aria.Mailbox.LivePuts}) and each card says theirs too with Entwine 1.0 or newer, for Sync and Line up ({ready}, {knows})",
            ready && knows && aria.Mailbox.LivePuts == 0 && loopsA.Bodies.Values.Sum(l => l.Writes) + loopsM.Bodies.Values.Sum(l => l.Writes) == 0);

        // Aria presses Line up and Sync on her card in the same moment.
        var before = Read();
        var ariaCard = ta.ViewOf(ta.Who());
        ariaCard.LineUp.Toggle!();
        ariaCard.Sync!();
        var both = two.Until(() => tm.LineUpWith("Aria Vale") is { On: true, Weight: 1f } && loopsM.Bodies[miraSeesAria].Writes > 0 && loopsA.Bodies[ariaSeesMira].Writes > 0, 6000);
        two.Live(200);
        var outOfMode = Since(before);
        var sharedBox = outOfMode.Any(box => box.Any(r => r.Kind == LineUpWire.Kind) && box.Any(r => r.Kind == ToolsWire.PressKind));
        Check($"together, two screens: Aria presses Line up and Sync; Mira's screen lines up and moves Aria's loop to Mira's ({loopsM.Apart(miraOwn, miraSeesAria) * 1000f:F3} ms), Aria's moves Mira's ({loopsA.Apart(ariaOwn, ariaSeesMira) * 1000f:F3} ms)",
            both && loopsM.Apart(miraOwn, miraSeesAria) < 1e-3f && loopsA.Apart(ariaOwn, ariaSeesMira) < 1e-3f && tm.ViewOf(tm.Who()).Status() == "lined up with Aria");
        Check($"together, two screens: one box carried the line-up's record and the press record side by side (boxes {KindsOf(outOfMode)}), no intimate record, bytes 0-3 and 27-28 of every record 0",
            sharedBox && outOfMode.All(box => box.All(r => r.Kind != IntimateWire.Kind && r.Clean)));

        // Face to face on Aria's card: 12 cm ahead, turned round, 5 cm up. Both screens draw the same.
        for (var k = 0; k < 12; k++)
        {
            ariaCard.LineUp.Nudge!(LineUpAxis.Forward, 1, false);
            ariaCard.LineUp.Nudge!(LineUpAxis.Turn, 1, true);
        }

        ariaCard.LineUp.Nudge!(LineUpAxis.Up, 1, true);
        var heard = two.Until(() => tm.LineUpWith("Aria Vale") is { View: var v } && MathF.Abs(MathF.Abs(v.Turn) - 180f) < 0.01f && MathF.Abs(v.Up + 0.05f) < 1e-4f && MathF.Abs(v.Forward - 0.12f) < 1e-4f, 6000);
        Check($"together, two screens: Aria's nudges reach Mira's screen the mirror way ({LineUpMath.Describe(tm.LineUpWith("Aria Vale")?.View ?? default)})", heard);

        // Adult content and intimate mode on, on both: the plug goes in on each screen's drawn bodies, and the mode starts by itself.
        foreach (var game in new[] { aria, mira })
        {
            game.Config.AdultContent = true;
            game.Config.IntimateMode = true;
        }

        var began = two.Until(() => aria.Plugin.Intimate.State.Active && mira.Plugin.Intimate.State.Active && aria.Plugin.Intimate.View.InStep && mira.Plugin.Intimate.View.InStep, 10000);
        two.Live(300);
        Check($"together, two screens: lined up face to face, the plug goes in and intimate mode starts on both screens by itself, in step, both still lined up ({began})",
            began && ta.LineUpWith("Mira Sol") is { On: true } && tm.LineUpWith("Aria Vale") is { On: true } && ReferenceEquals(aria.Plugin.Intimate.View.Tools, ta.ViewOf(ta.Who("Mira Sol"))));

        // Sync in Aria's menu: the press rides in intimate mode's record, beside the line-up's.
        loopsM.Bodies[miraSeesAria].Time = LoopMath.Wrap(loopsM.Bodies[miraSeesAria].Time + 1.3f, 4f);
        var writes = loopsM.Bodies[miraSeesAria].Writes;
        before = Read();
        aria.Plugin.Intimate.View.Tools.Sync!();
        var followed = two.Until(() => loopsM.Bodies[miraSeesAria].Writes > writes, 3000);
        two.Live(200);
        var inMode = Since(before);
        var rides = inMode.Any(box => box.Any(r => r.Kind == IntimateWire.Kind && r.Press != 0) && box.Any(r => r.Kind == LineUpWire.Kind));
        Check($"together, two screens: Sync in Aria's menu moves Aria's loop on Mira's screen ({loopsM.Apart(miraOwn, miraSeesAria) * 1000f:F3} ms); the press rode in intimate mode's record beside the line-up's (boxes {KindsOf(inMode)}), no press record",
            followed && loopsM.Apart(miraOwn, miraSeesAria) < 1e-3f && rides && inMode.All(box => box.All(r => r.Kind != ToolsWire.PressKind && r.Clean)));

        // Intimate mode ends on both: the line-up stays, and its record goes on alone.
        foreach (var game in new[] { aria, mira })
            game.Config.IntimateMode = false;
        var ended = two.Until(() => !aria.Plugin.Intimate.State.Active && !mira.Plugin.Intimate.State.Active, 8000);
        two.Live(4500);
        before = Read();
        two.Live(1500);
        var after = Since(before);
        Check($"together, two screens: intimate mode ends on both; both stay lined up, and the boxes carry the line-up's record alone (boxes {KindsOf(after)})",
            ended && ta.LineUpWith("Mira Sol") is { On: true } && tm.LineUpWith("Aria Vale") is { On: true } && after.Count > 0 && after.All(box => box.Length == 1 && box[0].Kind == LineUpWire.Kind && box[0].Clean));
        Check($"together, two screens: neither plugin wrote its own user's clock ({loopsA.Bodies[ariaOwn].Writes}, {loopsM.Bodies[miraOwn].Writes}), nor drew its own user anywhere else ({two.AriaHers.Editor.DrawnAtCount}, {two.MiraHers.Editor.DrawnAtCount})",
            loopsA.Bodies[ariaOwn].Writes == 0 && loopsM.Bodies[miraOwn].Writes == 0 && two.AriaHers.Editor.DrawnAtCount == 0 && two.MiraHers.Editor.DrawnAtCount == 0);
    }
}
