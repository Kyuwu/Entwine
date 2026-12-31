using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using System.Threading;
using Entwine.Deform;
using Entwine.Pairing;
using Entwine.Pairs;
using Entwine.Tests;

namespace Entwine.Preview;

internal static partial class PairingChecks
{
    /// <summary> Two plugins that see the same two bodies: each its own, and the other's across the mailbox. </summary>
    private sealed class Two : IDisposable
    {
        public readonly FakeGame Aria = new();
        public readonly FakeGame Mira;
        public readonly Body AriaHers, AriaMira, MiraHers, MiraAria;
        private readonly List<FakeCharacter> bodies = new();
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private long frames;
        private int serial = 100;

        public Two()
        {
            Aria.LogIn("Aria Vale");
            Mira = new FakeGame { Mailbox = Aria.Mailbox };
            Mira.LogIn("Mira Sol");

            Aria.Mailbox.Live = true;
            Aria.Mailbox.Holds = true;
            Aria.Mailbox.Clock = () => Environment.TickCount64;
            foreach (var game in new[] { Aria, Mira })
            {
                game.Config.DebugSetups = false;
                game.Config.Enabled = true;
                game.Config.PairingEnabled = true;
                game.Config.HandsEnabled = true;
            }

            FakeCharacter Made(bool soft)
            {
                var made = soft ? FakeCharacter.Soft(new Vector3(0f, 0f, 0.45f), 180f) : FakeCharacter.WithPlug(Vector3.Zero, 0f, feet: true);
                bodies.Add(made);
                return made;
            }

            AriaHers = Aria.Add("Aria Vale", Made(false), SetupSource.Mine);
            AriaMira = Aria.Add("Mira Sol", Made(true), SetupSource.None);
            MiraHers = Mira.Add("Mira Sol", Made(true), SetupSource.Mine);
            MiraAria = Mira.Add("Aria Vale", Made(false), SetupSource.None);
            Aria.Seat(AriaHers, 0, 1);
            Aria.Seat(AriaMira, MiraAt, 1000 + MiraAt);
            Mira.Seat(MiraHers, 0, 1);
            Mira.Seat(MiraAria, AriaAt, 1000 + AriaAt);
            Aria.Target = Aria.Player("Mira Sol", MiraAt);
            Mira.Target = Mira.Player("Aria Vale", AriaAt);
        }

        /// <summary> Both plugins live on, sixty frames a second by the clock on the wall, until something is true or the time is up. </summary>
        public bool Until(Func<bool> done, int milliseconds, Action? everyFrame = null)
        {
            var end = clock.ElapsedMilliseconds + milliseconds;
            while (clock.ElapsedMilliseconds < end)
            {
                var due = clock.ElapsedMilliseconds * 60 / 1000;
                if (frames >= due)
                {
                    Thread.Sleep(2);
                    continue;
                }

                frames = Math.Max(frames + 1, due - 3);
                foreach (var game in new[] { Aria, Mira })
                {
                    if (frames % 12 == 0)
                    {
                        game.PairingTick();
                        game.AssignFromLinks();
                    }
                    else
                    {
                        game.Pairing.Tick();
                    }

                    game.Frame();
                }

                everyFrame?.Invoke();
                if (done())
                    return true;
            }

            return done();
        }

        public void Live(int milliseconds, Action? everyFrame = null) => Until(() => false, milliseconds, everyFrame);

        public int Next() => ++serial;

        public void Dispose()
        {
            Aria.Pairing.Dispose();
            Mira.Pairing.Dispose();
            foreach (var body in bodies)
                body.Dispose();
        }
    }

    /// <summary> Only the checks of what hands do, for when nothing else is being looked at. </summary>
    public static int RunActs()
    {
        var (pause, round, fetch, settle, away) = (PairingSession.Pause, PairService.RoundEvery, PairSync.FetchEvery, PairSync.SettleFor, PairSync.AwaySettleFor);
        PairingSession.Pause = TimeSpan.FromMilliseconds(15);
        PairService.RoundEvery = TimeSpan.FromMilliseconds(20);
        PairSync.FetchEvery = TimeSpan.FromMilliseconds(60);
        PairSync.SettleFor = TimeSpan.FromMilliseconds(20);
        PairSync.AwaySettleFor = TimeSpan.FromMilliseconds(40);
        try
        {
            ActScenario();
            StrokeScenario();
        }
        finally
        {
            (PairingSession.Pause, PairService.RoundEvery, PairSync.FetchEvery, PairSync.SettleFor, PairSync.AwaySettleFor) = (pause, round, fetch, settle, away);
        }

        Console.WriteLine($"acts, whole plugin twice: {passed} passed, {failed} failed");
        return failed;
    }

    /// <summary> A mailbox a little way off: every write and every answer takes a while to cross. </summary>
    private sealed class FarMailbox(MemoryMailbox inner, int putMs, int readMs) : IMailbox, ILiveMail, IOnlineCount
    {
        public bool CarriesLive => inner.CarriesLive;

        public bool CountsOnline => inner.CountsOnline;

        public System.Threading.Tasks.Task<int?> OnlineAsync(string token, bool gone, CancellationToken cancel) => inner.OnlineAsync(token, gone, cancel);

        public async System.Threading.Tasks.Task<PutResult> PutAsync(MailKind kind, string address, byte[] data, string token, CancellationToken cancel)
        {
            await System.Threading.Tasks.Task.Delay(putMs / 2, cancel).ConfigureAwait(false);
            var result = await inner.PutAsync(kind, address, data, token, cancel).ConfigureAwait(false);
            await System.Threading.Tasks.Task.Delay(putMs / 2, cancel).ConfigureAwait(false);
            return result;
        }

        public async System.Threading.Tasks.Task<MailRead?> ReadAsync(MailKind kind, IReadOnlyList<string> addresses, IReadOnlyDictionary<string, string>? have, CancellationToken cancel, TimeSpan hold = default)
        {
            await System.Threading.Tasks.Task.Delay(readMs / 2, cancel).ConfigureAwait(false);
            var result = await inner.ReadAsync(kind, addresses, have, cancel, hold).ConfigureAwait(false);
            await System.Threading.Tasks.Task.Delay(readMs / 2, cancel).ConfigureAwait(false);
            return result;
        }
    }

    /// <summary> Probe, not a check: an evening of clicking, flicking and holding as in the field, and how much of each kind gets across. </summary>
    public static void ProbeActs(int putMs, int readMs, bool holds)
    {
        var (pause, round, fetch, settle, away) = (PairingSession.Pause, PairService.RoundEvery, PairSync.FetchEvery, PairSync.SettleFor, PairSync.AwaySettleFor);
        (PairingSession.Pause, PairSync.FetchEvery, PairSync.SettleFor, PairSync.AwaySettleFor) = (TimeSpan.FromMilliseconds(15), TimeSpan.FromMilliseconds(60), TimeSpan.FromMilliseconds(20), TimeSpan.FromMilliseconds(40));
        try
        {
            ActProbe(putMs, readMs, holds);
        }
        finally
        {
            (PairingSession.Pause, PairService.RoundEvery, PairSync.FetchEvery, PairSync.SettleFor, PairSync.AwaySettleFor) = (pause, round, fetch, settle, away);
        }
    }

    private static void ActProbe(int putMs, int readMs, bool holds)
    {
        using var two = new Two();
        var (aria, mira) = (two.Aria, two.Mira);
        aria.Mailbox.Holds = holds;
        if (putMs > 0 || readMs > 0)
        {
            aria.Pairing.MailboxFactory = _ => new FarMailbox(aria.Mailbox, putMs, readMs);
            mira.Pairing.MailboxFactory = _ => new FarMailbox(aria.Mailbox, putMs, readMs);
        }

        two.Live(300);
        var paired = aria.Pairing.StartPairing() & mira.Pairing.StartPairing();
        if (!paired || !two.Until(() => two.AriaMira.Member.Source == SetupSource.Pair && two.MiraAria.Member.Source == SetupSource.Pair, 15000))
        {
            Console.WriteLine("probe: the two did not pair");
            return;
        }

        two.Live(500);
        var random = new Random(7);
        var places = new[] { "Left shoulder", "Right shoulder", "Head", "Left cheek", "Left side of the chest", "Right side of the chest" };
        var sent = new int[3];
        for (var round = 0; round < 60; round++)
        {
            var kind = random.Next(3) == 2 ? ActKind.Hold : ActKind.Tap;
            var place = places[random.Next(places.Length)];
            var right = random.Next(2) == 0;
            var id = two.Next();
            if (kind == ActKind.Hold)
            {
                aria.Deformer.AskAct(two.AriaHers.Member, right, two.AriaMira.Member, place, kind, id, Vector2.Zero, 0f, Vector2.Zero, Vector3.Zero);
                var pull = Vector3.Zero;
                two.Live(random.Next(3) == 0 ? random.Next(40, 250) : random.Next(400, 2500), () =>
                {
                    pull += new Vector3(0.0005f, 0.0003f, 0f);
                    aria.Deformer.HoldOn(two.AriaHers.Member, right, id, Vector2.Zero, pull);
                });
                aria.Deformer.LetGo(two.AriaHers.Member, right, id);
            }
            else
            {
                aria.Deformer.AskAct(two.AriaHers.Member, right, two.AriaMira.Member, place, kind, id, Vector2.Zero, 0.25f, Vector2.Zero, Vector3.Zero);
            }

            two.Live(random.Next(3) == 0 ? random.Next(120, 300) : random.Next(400, 1500));
        }

        two.Live(1500);
        (ActKind Kind, string Words)[] kinds = [(ActKind.Tap, " pets Mira Sol"), (ActKind.Hold, " takes hold of Mira Sol")];
        Console.WriteLine($"probe (write {putMs} ms, read {readMs} ms, held reads {holds}):");
        foreach (var (kind, words) in kinds)
            Console.WriteLine($"  {kind,-5} done by Aria in her plugin: {aria.Notes.Count(n => n.StartsWith("Aria Vale", StringComparison.Ordinal) && n.Contains(words, StringComparison.Ordinal)),3}   shown in Mira's: {mira.Notes.Count(n => n.StartsWith("Aria Vale", StringComparison.Ordinal) && n.Contains(words, StringComparison.Ordinal)),3}");
        Console.WriteLine($"  misses in Mira's plugin: {mira.Notes.Count(n => n.Contains("does not get", StringComparison.Ordinal))}");
    }

    private static int Count(List<string> notes, string text, int from = 0) => notes.Skip(from).Count(note => note.Contains(text, StringComparison.Ordinal));

    /// <summary> A pet and a hold with a foot, played on both sides as a foot. </summary>
    private static void FootActs(Two two)
    {
        var (aria, mira) = (two.Aria, two.Mira);
        var place = "Left thigh";
        var (ariaNotes, miraNotes) = (aria.Notes.Count, mira.Notes.Count);
        var asked = aria.Deformer.AskAct(two.AriaHers.Member, false, two.AriaMira.Member, place, ActKind.Tap, two.Next(), Vector2.Zero, 0.25f, Vector2.Zero, Vector3.Zero, foot: true);
        var here = two.Until(() => Count(aria.Notes, $"\"Left foot\" pets Mira Sol \"{place}\"", ariaNotes) > 0, 2500);
        var there = two.Until(() => Count(mira.Notes, $"Aria Vale \"Left foot\" pets Mira Sol \"{place}\"", miraNotes) > 0, 2500);
        var footThere = (Func<HandState?>)(() => two.MiraAria.Member.Runtime.Feet.FirstOrDefault(f => !f.IsRight));
        var strokedThere = two.Until(() => footThere()?.Act is { Kind: ActKind.Tap, Phase: ActPhase.Stroke }, 2500);
        var noHandThere = !two.MiraAria.Member.Runtime.Hands.Any(h => h.Act != null);
        Check($"acts: a pet with a foot plays in the plugin of whoever does it ({asked}, {here})", asked && here);
        Check($"acts: and in the other's as a foot, never a hand ({there}, strokes {strokedThere}, no hand {noHandThere})", there && strokedThere && noHandThere);
        two.Live(3000);

        (ariaNotes, miraNotes) = (aria.Notes.Count, mira.Notes.Count);
        var hold = two.Next();
        asked = aria.Deformer.AskAct(two.AriaHers.Member, false, two.AriaMira.Member, place, ActKind.Hold, hold, Vector2.Zero, 0f, Vector2.Zero, Vector3.Zero, foot: true);
        var heldThere = false;
        var leftThere = (Func<HandState?>)(() => two.MiraAria.Member.Runtime.Feet.FirstOrDefault(f => !f.IsRight));
        two.Live(1500, () =>
        {
            aria.Deformer.HoldOn(two.AriaHers.Member, false, hold, Vector2.Zero, Vector3.Zero, foot: true);
            heldThere |= leftThere()?.Act is { Kind: ActKind.Hold, Phase: ActPhase.Held };
        });
        Check($"acts: a hold with a foot goes on in the other's plugin while it lasts ({heldThere})",
            asked && heldThere && Count(mira.Notes, "Aria Vale \"Left foot\" takes hold of Mira Sol", miraNotes) > 0);
        aria.Deformer.LetGo(two.AriaHers.Member, false, hold, foot: true);
        Check("acts: let go, the foot's hold is over in both", two.Until(() => Count(mira.Notes, "Aria Vale \"Left foot\" lets go of Mira Sol", miraNotes) > 0, 2500)
                                                              && Count(aria.Notes, "\"Left foot\" lets go of Mira Sol", ariaNotes) > 0);
        two.Live(1500);
    }

    /// <summary> Aria's hand on her own body: Mira's screen shows it on Aria's, at the same place, while it lasts; an everyday place, and one for adults only while Mira has those on too. </summary>
    private static void SelfActs(Two two)
    {
        var (aria, mira) = (two.Aria, two.Mira);
        var (hers, there) = (two.AriaHers.Member, two.MiraAria.Member);
        var saved = aria.Config.SavedSetup("Aria Vale")!;
        var was = (aria.Config.ActsOnSelf, mira.Config.ActsOnSelf, Aria: aria.Config.AdultContent, Mira: mira.Config.AdultContent);
        (aria.Config.ActsOnSelf, mira.Config.ActsOnSelf) = (true, false);
        aria.Config.AdultContent = mira.Config.AdultContent = true;
        PartTemplates.Set(saved, PartTemplates.Waist, true);
        PartTemplates.Set(saved, PartTemplates.Chest, true);
        aria.Config.Save();
        var known = two.Until(() => there.Runtime.Spots.Any(s => s.Setup.Name == "Right side of the chest") && hers.Runtime.Spots.Any(s => s.Setup.Name == "Right side of the chest"), 6000);
        two.Live(400);
        Check($"acts: with places on, Mira has them for Aria's body ({known})", known);

        foreach (var place in new[] { "Right side of the chest", "Left side of the waist" })
        {
            var right = place.StartsWith("Right", StringComparison.Ordinal);
            var (ariaNotes, miraNotes) = (aria.Notes.Count, mira.Notes.Count);
            var hold = two.Next();
            var asked = aria.Deformer.AskAct(hers, right, hers, place, ActKind.Hold, hold, Vector2.Zero, 0f, Vector2.Zero, Vector3.Zero);
            var held = 0;
            two.Live(2500, () =>
            {
                aria.Deformer.HoldOn(hers, right, hold, Vector2.Zero, Vector3.Zero);
                held += there.Runtime.Hands.Exists(h => h.Standard && h.IsRight == right && h.Act is { Kind: ActKind.Hold, Phase: ActPhase.Held } act && ReferenceEquals(act.Target, there.Runtime)) ? 1 : 0;
            });
            var apart = Vector3.Distance(hers.Runtime.Hands.First(h => h.Standard && h.IsRight == right).ShownGripWorld, there.Runtime.Hands.First(h => h.Standard && h.IsRight == right).ShownGripWorld);
            aria.Deformer.LetGo(hers, right, hold);
            var over = two.Until(() => Count(mira.Notes, $"lets go of Aria Vale \"{place}\"", miraNotes) > 0, 2500);
            Check($"acts: Aria holds her own \"{place}\", and Mira sees it with her own Touch myself off ({asked}, {held} frames, the hands {apart * 100f:F1} cm apart), until Aria lets go ({over})",
                asked && held > 30 && apart < 0.02f && over && Count(mira.Notes, $"takes hold of Aria Vale \"{place}\"", miraNotes) == 1 && Count(aria.Notes, "takes hold of Aria Vale", ariaNotes) == 1);
            two.Live(1200);
        }

        var petNotes = mira.Notes.Count;
        aria.Deformer.AskAct(hers, false, hers, "Left side of the waist", ActKind.Tap, two.Next(), Vector2.Zero, 0.25f, Vector2.Zero, Vector3.Zero);
        Check("acts: a pet on her own body is seen too", two.Until(() => Count(mira.Notes, "pets Aria Vale \"Left side of the waist\"", petNotes) > 0, 2500));
        two.Live(2500);

        // At a place that is off for others, which so did not come to Mira: it shows all the same, from there onto one that is on, and Mira has it no longer than the hand is there.
        PartTemplates.SetOffered(saved, PartTemplates.Belly, false);
        aria.Config.Save();
        two.Until(() => !there.Runtime.Spots.Any(s => s.Setup.Name == "Belly"), 6000);
        two.Live(400);
        var before = mira.Notes.Count;
        var dragged = two.Next();
        aria.Deformer.AskAct(hers, false, hers, "Belly", ActKind.Hold, dragged, Vector2.Zero, 0f, Vector2.Zero, Vector3.Zero);
        two.Live(900, () => aria.Deformer.HoldOn(hers, false, dragged, Vector2.Zero, Vector3.Zero));
        var (begun, shows) = (hers.Runtime.Hands.Exists(h => h.Standard && !h.IsRight && h.Act is { Kind: ActKind.Hold } on && on.Spot.Setup.Name == "Belly"), Count(mira.Notes, "takes hold of Aria Vale \"Belly\"", before) == 1);
        var seen = two.Until(() => there.Runtime.Hands.Exists(h => h.Standard && !h.IsRight && h.Act is { Kind: ActKind.Hold, Phase: ActPhase.Held } on && on.Spot.Setup.Name == "Left side of the waist"), 2500,
            () => aria.Deformer.HoldOn(hers, false, dragged, Vector2.Zero, Vector3.Zero, "Left side of the waist"));
        aria.Deformer.LetGo(hers, false, dragged);
        two.Live(1200);
        var left = there.Runtime.Spots.Exists(s => s.Setup.Name == "Belly");
        Check($"acts: her hand at a place of hers that is off for others shows ({begun}, {shows}), and dragged onto one that is on ({seen}); after it Mira does not have that place ({!left})", begun && shows && seen && !left);

        // How close others may get below intimate, so her chest is nobody's but hers: from her own face, which is on, down to her chest, held there and let go.
        PartTemplates.Set(saved, PartTemplates.Cheeks, true);
        PartTemplates.SetOffered(saved, PartTemplates.Chest, false);
        aria.Config.Save();
        two.Until(() => !there.Runtime.Spots.Any(s => s.Setup.Name == "Right side of the chest") && there.Runtime.Spots.Any(s => s.Setup.Name == "Right cheek"), 6000);
        two.Live(400);
        before = mira.Notes.Count;
        var down = two.Next();
        aria.Deformer.AskAct(hers, true, hers, "Right cheek", ActKind.Hold, down, Vector2.Zero, 0f, Vector2.Zero, Vector3.Zero);
        two.Live(1200, () => aria.Deformer.HoldOn(hers, true, down, Vector2.Zero, Vector3.Zero));
        var (frames, off) = (0, 0f);
        two.Live(3000, () =>
        {
            aria.Deformer.HoldOn(hers, true, down, Vector2.Zero, Vector3.Zero, "Right side of the chest");
            if (there.Runtime.Hands.First(h => h.Standard && h.IsRight) is { Act: { Kind: ActKind.Hold, Phase: ActPhase.Held } act } && act.Spot.Setup.Name == "Right side of the chest")
                (frames, off) = (frames + 1, Vector3.Distance(hers.Runtime.Hands.First(h => h.Standard && h.IsRight).ShownGripWorld, there.Runtime.Hands.First(h => h.Standard && h.IsRight).ShownGripWorld));
        });
        aria.Deformer.LetGo(hers, true, down);
        two.Live(1500);
        Check($"acts: with how close others may get below intimate, her hand from her cheek down to her own chest shows there ({frames} frames, {off * 100f:F1} cm apart at the end, heard {Count(mira.Notes, "takes hold of Aria Vale \"Right cheek\"", before)}), and nobody may touch her there after it ({!there.Runtime.Spots.Exists(s => s.Setup.Name == "Right side of the chest")})",
            frames > 30 && off < 0.02f && Count(mira.Notes, "takes hold of Aria Vale \"Right cheek\"", before) == 1 && !there.Runtime.Spots.Exists(s => s.Setup.Name == "Right side of the chest"));
        PartTemplates.Set(saved, PartTemplates.Cheeks, false);
        SelfActsGoOn(two, saved);

        mira.Config.AdultContent = false;
        two.Live(600);
        var (from, fromAria) = (mira.Notes.Count, aria.Notes.Count);
        var hidden = two.Next();
        aria.Deformer.AskAct(hers, true, hers, "Right side of the chest", ActKind.Hold, hidden, Vector2.Zero, 0f, Vector2.Zero, Vector3.Zero);
        two.Live(1500, () => aria.Deformer.HoldOn(hers, true, hidden, Vector2.Zero, Vector3.Zero));
        aria.Deformer.LetGo(hers, true, hidden);
        Check("acts: with Mira's adult content off, a hand on Aria's own chest does not show there", Count(aria.Notes, "takes hold of Aria Vale", fromAria) == 1 && Count(mira.Notes, "takes hold of Aria Vale", from) == 0);
        two.Live(1200);

        PartTemplates.Set(saved, PartTemplates.Waist, false);
        PartTemplates.Set(saved, PartTemplates.Chest, false);
        (aria.Config.ActsOnSelf, mira.Config.ActsOnSelf, aria.Config.AdultContent, mira.Config.AdultContent) = was;
        aria.Config.Save();
        two.Live(600);
    }

    /// <summary> Aria's hand stays on her own chest, which is nobody's but hers, while things change round it: Mira's screen has it there for as long as it is. </summary>
    private static void SelfActsGoOn(Two two, CharacterSetup saved)
    {
        var (aria, mira, hers, there) = (two.Aria, two.Mira, two.AriaHers.Member, two.MiraAria.Member);
        const string chest = "Right side of the chest";
        var hand = two.Next();
        bool StayUntil(Func<bool> done, int milliseconds, string place = chest) => two.Until(done, milliseconds, () => aria.Deformer.HoldOn(hers, true, hand, Vector2.Zero, Vector3.Zero, place));
        void Stay(int milliseconds) => StayUntil(() => false, milliseconds);
        bool Shows(string place = chest) => there.Runtime.Hands.Exists(h => h.Standard && h.IsRight && h.Act is { Kind: ActKind.Hold, Phase: ActPhase.Held } act && act.Spot.Setup.Name == place);
        float Apart() => Vector3.Distance(hers.Runtime.Hands.First(h => h.Standard && h.IsRight).ShownGripWorld, there.Runtime.Hands.First(h => h.Standard && h.IsRight).ShownGripWorld);

        // Told of while her character is not there yet, as when she comes into sight like this, and never moved since.
        mira.Seat(two.MiraAria, AriaAt, 7);
        two.Live(100);
        aria.Deformer.AskAct(hers, true, hers, chest, ActKind.Hold, hand, Vector2.Zero, 0f, Vector2.Zero, Vector3.Zero);
        Stay(1200);
        var none = !Shows();
        mira.Seat(two.MiraAria, AriaAt, 1000 + AriaAt);
        var shows = StayUntil(() => Shows(), 4000);
        Check($"acts: a hand on herself that Mira hears of before she has her character shows once she has ({none}, {shows})", none && shows);

        // Drawn anew over there, as whenever a sync plugin gives her other clothes.
        two.MiraAria.Member.Present = false;
        var gone = StayUntil(() => !Shows(), 2000);
        Stay(200);
        two.MiraAria.Member.Present = true;
        shows = StayUntil(() => Shows() && Apart() < 0.02f, 6000);
        Check($"acts: with her drawn anew on Mira's screen it goes back there ({gone}, {shows}, {Apart() * 100f:F1} cm apart)", gone && shows);

        // Mira's own hand gets nothing by it, nor does Aria's foot, whatever a changed Entwine may send.
        var from = mira.Notes.Count;
        mira.Deformer.AskAct(two.MiraHers.Member, true, there, chest, ActKind.Hold, two.Next(), Vector2.Zero, 0f, Vector2.Zero, Vector3.Zero);
        Stay(300);
        mira.Deformer.LetGoAll(two.MiraHers.Member);
        var (index, id, taken) = (there.Slot.ObjectIndex, there.Slot.GameObjectId, 0);
        for (var k = 0; k < 2000; k++)
            taken += mira.Deformer.AskFrom(index, id, k % 2 == 0, false, index, id, k % 4 < 2 ? (uint)k * 7919u : PairCrypto.PlaceTag(chest), ActKind.Hold, 500_000 + k, Vector2.Zero, 0f, Vector2.Zero, Vector3.Zero, false, 0, out _, foot: k % 4 >= 2) ? 1 : 0;
        Check($"acts: meanwhile the place is still closed to Mira, and neither a tag no place has nor a foot comes to anything ({taken} taken)",
            Count(mira.Notes, "Mira Sol \"Right hand\" does not take hold of Aria Vale", from) == 1 && taken == 0 && Shows());

        // The belly is off too, and was moved before that: that did not come to Mira, and the hand lies there all the same.
        foreach (var spot in saved.Spots!.Where(spot => spot.Template == PartTemplates.Belly))
            spot.Offset = new Vector3(0.03f, 0.04f, 0f);
        aria.Config.Save();
        shows = StayUntil(() => Shows("Belly") && Apart() < 0.015f, 6000, "Belly");
        Check($"acts: on to a place she once moved and then switched off, it lies there as at home ({shows}, {Apart() * 100f:F1} cm apart)", shows);
        foreach (var spot in saved.Spots!.Where(spot => spot.Template == PartTemplates.Belly))
            spot.Offset = Vector3.Zero;
        aria.Config.Save();
        aria.Deformer.LetGo(hers, true, hand);
        two.Live(1500);
    }

    /// <summary> A changed Entwine of Aria's says ten holds of her one right hand on herself at once, and ten others in every next box: on Mira's screen the hand has one of them, and the two do not write a book about it. </summary>
    private static void SelfActsForged(Two two)
    {
        var (aria, mira) = (two.Aria, two.Mira);
        var link = mira.Config.Links!.First(l => l.Identity == aria.Identity);
        var secret = link.SecretBytes()!;
        var address = PairCrypto.LiveAddress(secret, aria.Identity);
        var places = PartTemplates.Spots.SelectMany(template => PartTemplates.NewSpots(template.Id)).Select(spot => PairCrypto.PlaceTag(spot.Name)).ToArray();
        var hand = two.MiraAria.Member.Runtime.Hands.First(h => h.Standard && h.IsRight);
        var (serial, before, last, taken, due) = (900_001u, mira.Notes.Count, 0, 0, 0L);
        two.Live(2000, () =>
        {
            if (hand.Act is { Phase: ActPhase.Held } act && act.Serial != last)
                (last, taken) = (act.Serial, taken + 1);
            if (Environment.TickCount64 < due)
                return;

            due = Environment.TickCount64 + 500;
            var plain = new byte[PairCrypto.LiveBytes];
            BinaryPrimitives.WriteUInt64LittleEndian(plain, 77);
            BinaryPrimitives.WriteInt64LittleEndian(plain.AsSpan(8), DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            plain[16] = 10;
            for (var k = 0; k < 10; k++, serial++)
            {
                var record = plain.AsSpan(17 + k * 30, 30);
                BinaryPrimitives.WriteUInt32LittleEndian(record, serial);
                (record[4], record[5]) = ((byte)ActKind.Hold, 1);
                BinaryPrimitives.WriteUInt32LittleEndian(record[6..], PairCrypto.TargetTag(secret, aria.Identity));
                BinaryPrimitives.WriteUInt32LittleEndian(record[10..], places[serial % places.Length]);
            }

            aria.Mailbox.Plant(MailKind.Live, address, PairCrypto.SealLive(secret, aria.Identity, address, plain));
        });
        var said = mira.Notes.Count - before;
        Check($"acts: ten holds of one hand in every box: it takes one at a time ({taken} in two seconds), and the log stays short ({said} lines)", taken is > 0 and < 12 && said < 40);
    }

    /// <summary> A foot put on the floor by the one who plays it: on the other's screen the same foot stands there and the hips go after it; let go, it is over there too. </summary>
    private static void ThingActs(Two two)
    {
        var (aria, mira) = (two.Aria, two.Mira);

        // Away from the middle of the world and turned, on both screens: the place goes in her body's own terms, so this is where that shows.
        foreach (var body in new[] { two.AriaHers, two.MiraAria })
            body.Character.Place(new Vector3(1.2f, 0f, -0.8f), 70f, 1f);
        two.Live(600);
        var (ariaNotes, miraNotes) = (aria.Notes.Count, mira.Notes.Count);
        var mine = two.AriaHers.Member.Runtime.Feet.First(f => f.IsRight);
        var target = mine.GripWorld + new Vector3(-0.15f, 0f, 0f);
        var place = new WorldPlace(target, Vector3.UnitY, Vector3.Zero);
        var serial = two.Next();
        var asked = aria.Deformer.AskThing(two.AriaHers.Member, true, true, serial, place);
        var theirs = (Func<HandState?>)(() => two.MiraAria.Member.Runtime.Feet.FirstOrDefault(f => f.IsRight));
        var there = two.Until(() => Count(mira.Notes, "Aria Vale \"Right foot\" takes hold of the world", miraNotes) > 0, 2500,
            () => aria.Deformer.HoldOnThing(two.AriaHers.Member, true, true, serial, place));
        two.Live(1500, () => aria.Deformer.HoldOnThing(two.AriaHers.Member, true, true, serial, place));
        var off = theirs() is { } foot ? Vector3.Distance(foot.ShownGripWorld, target) : float.MaxValue;
        var (asideHere, asideThere) = (two.AriaHers.Member.Runtime.StanceAside, two.MiraAria.Member.Runtime.StanceAside);
        Check($"acts: a foot put on the floor stands there on the other's screen too ({asked}, {there}, {off * 100f:F1} cm off where it was put), and the hips do as they do at home ({Vector3.Distance(asideHere, asideThere) * 100f:F1} cm apart)",
            asked && there && off < 0.02f && Vector3.Distance(asideHere, asideThere) < 0.01f);

        aria.Deformer.LetGo(two.AriaHers.Member, true, serial, foot: true);
        var over = two.Until(() => Count(mira.Notes, "Aria Vale \"Right foot\" lets go of the world", miraNotes) > 0, 2500);
        two.Live(1500);
        Check($"acts: let go, it is over on the other's screen too ({over}), and the hips are back ({two.MiraAria.Member.Runtime.StanceAside.Length() * 1000f:F1} mm)",
            over && two.MiraAria.Member.Runtime.StanceAside == Vector3.Zero && Count(aria.Notes, "\"Right foot\" lets go of the world", ariaNotes) > 0);

        // A hand down on a low bench, for which the whole body goes along: with Lean over off, and once more the teasing way. Both screens show the same body.
        var saved = aria.Config.SavedSetup("Aria Vale")!;
        var (leans, bends) = (saved.LeanOver, saved.Bend);
        foreach (var bend in new[] { BendPose.Neutral, BendPose.Teasing })
        {
            (saved.LeanOver, saved.Bend) = (false, bend);
            aria.Config.Save();
            var heard = two.Until(() => two.MiraAria.Member.Runtime.Setup is { LeanOver: false } theirsNow && theirsNow.Bend == bend, 4000);
            var hand = two.AriaHers.Member.Runtime.Hands.First(h => h.Standard && h.IsRight);
            var bench = new WorldPlace(two.AriaHers.Character.World(new Vector3(-0.18f, 0.45f, 0.5f)), Vector3.UnitY, Vector3.Zero);
            (serial, miraNotes) = (two.Next(), mira.Notes.Count);
            asked = aria.Deformer.AskThing(two.AriaHers.Member, true, false, serial, bench);
            there = two.Until(() => Count(mira.Notes, "Aria Vale \"Right hand\" takes hold of the world", miraNotes) > 0, 2500, () => aria.Deformer.HoldOnThing(two.AriaHers.Member, true, false, serial, bench));
            two.Live(2200, () => aria.Deformer.HoldOnThing(two.AriaHers.Member, true, false, serial, bench));
            var same = two.MiraAria.Member.Runtime.Hands.First(h => h.Standard && h.IsRight);
            var (bowHere, bowThere) = (two.AriaHers.Member.Runtime.StanceBow * 57.3f, two.MiraAria.Member.Runtime.StanceBow * 57.3f);
            var apart = Vector3.Distance(hand.ShownGripWorld, same.ShownGripWorld);
            Check($"acts: a hand on a low bench, {bend}, Lean over off: the other's screen has the same body for it ({heard}, {asked}, {there}; the hands {apart * 100f:F1} cm apart, bowed {bowHere:F0} and {bowThere:F0} degrees)",
                heard && asked && there && apart < 0.02f && bowHere > 20f && MathF.Abs(bowHere - bowThere) < 3f);
            aria.Deformer.LetGo(two.AriaHers.Member, true, serial);
            two.Live(1600);
        }

        (saved.LeanOver, saved.Bend) = (leans, bends);
        aria.Config.Save();

        foreach (var body in new[] { two.AriaHers, two.MiraAria })
            body.Character.Place(Vector3.Zero, 0f, 1f);
        two.Live(600);
    }

    private static void ActScenario()
    {
        using var two = new Two();
        var (aria, mira) = (two.Aria, two.Mira);
        two.Live(300);
        var paired = aria.Pairing.StartPairing() & mira.Pairing.StartPairing();
        Check("acts: the two pair", paired && two.Until(() => aria.Pairing.JustPaired.Length > 0 && mira.Pairing.JustPaired.Length > 0, 6000));
        Check("acts: each plugin uses the other's setup for the other's body",
            two.Until(() => two.AriaMira.Member.Source == SetupSource.Pair && two.MiraAria.Member.Source == SetupSource.Pair, 6000)
            && aria.Pairing.LiveCarried && mira.Pairing.LiveCarried);
        two.Live(400);

        var (ariaNotes, miraNotes) = (aria.Notes.Count, mira.Notes.Count);
        var asked = aria.Deformer.AskAct(two.AriaHers.Member, true, two.AriaMira.Member, "Left shoulder", ActKind.Tap, two.Next(), Vector2.Zero, 0.25f, Vector2.Zero, Vector3.Zero);
        var here = two.Until(() => Count(aria.Notes, "\"Right hand\" pets Mira Sol \"Left shoulder\"", ariaNotes) > 0, 2500);
        var there = two.Until(() => Count(mira.Notes, "Aria Vale \"Right hand\" pets Mira Sol \"Left shoulder\"", miraNotes) > 0, 2500);
        var theirs = (Func<HandState?>)(() => two.MiraAria.Member.Runtime.Hands.FirstOrDefault(h => h.Standard && h.IsRight));
        var strokedThere = two.Until(() => theirs()?.Act is { Kind: ActKind.Tap, Phase: ActPhase.Stroke, Strokes: LinkEngine.PetStrokes }, 1500);
        Check("acts: a pet plays in the plugin of whoever does it", asked && here);
        Check("acts: and in the plugin of whoever it is done to, where the hand strokes as often", there && strokedThere);
        two.Live(2500);

        (ariaNotes, miraNotes) = (aria.Notes.Count, mira.Notes.Count);
        asked = aria.Deformer.AskAct(two.AriaHers.Member, true, two.AriaMira.Member, "Left shoulder", ActKind.Tap, two.Next(), Vector2.Zero, 0.25f, Vector2.Zero, Vector3.Zero, strokes: 1);
        Check("acts: a short pat is a short pat in both", asked && two.Until(() => Count(aria.Notes, "\"Right hand\" pats Mira Sol \"Left shoulder\"", ariaNotes) > 0, 2500)
                                                        && two.Until(() => Count(mira.Notes, "Aria Vale \"Right hand\" pats Mira Sol \"Left shoulder\"", miraNotes) > 0, 2500));
        two.Live(2000);

        (ariaNotes, miraNotes) = (aria.Notes.Count, mira.Notes.Count);
        asked = aria.Deformer.AskAct(two.AriaHers.Member, true, two.AriaMira.Member, "Left shoulder", ActKind.Slap, two.Next(), Vector2.Zero, 0.6f, new Vector2(1f, 0f), Vector3.Zero);
        var slapping = aria.Config.AdultContent && mira.Config.AdultContent;
        here = two.Until(() => Count(aria.Notes, $"\"Right hand\" {(slapping ? "slaps" : "pets")} Mira Sol \"Left shoulder\"", ariaNotes) > 0, 2500);
        there = two.Until(() => Count(mira.Notes, $"Aria Vale \"Right hand\" {(slapping ? "slaps" : "pats")} Mira Sol \"Left shoulder\"", miraNotes) > 0, 2500);
        Check($"acts: a slap is one in the plugin of whoever does it and in the other's with adult content on in both, else a pet (adult {(slapping ? "on" : "off")}, {here}, {there})", asked && here && there);
        two.Live(2500);

        (ariaNotes, miraNotes) = (aria.Notes.Count, mira.Notes.Count);
        var hold = two.Next();
        asked = aria.Deformer.AskAct(two.AriaHers.Member, true, two.AriaMira.Member, "Left shoulder", ActKind.Hold, hold, Vector2.Zero, 0f, Vector2.Zero, Vector3.Zero);
        var heldThere = false;
        var miraHand = (Func<HandState?>)(() => two.MiraAria.Member.Runtime.Hands.FirstOrDefault(h => h.Standard && h.IsRight));
        two.Live(1500, () =>
        {
            aria.Deformer.HoldOn(two.AriaHers.Member, true, hold, Vector2.Zero, Vector3.Zero);
            heldThere |= miraHand()?.Act is { Kind: ActKind.Hold, Phase: ActPhase.Held };
        });
        here = Count(aria.Notes, "\"Right hand\" takes hold of Mira Sol \"Left shoulder\"", ariaNotes) > 0;
        Check("acts: a hold begins in the plugin of whoever does it", asked && here);
        Check("acts: and in the plugin of whoever it is done to, where the hand is on the place while it lasts",
            Count(mira.Notes, "Aria Vale \"Right hand\" takes hold of Mira Sol \"Left shoulder\"", miraNotes) > 0 && heldThere);

        var wrist = (Func<Vector3>)(() => two.MiraAria.Character.WorldNow("j_te_r"));
        var (lastWrist, worstStep) = (wrist(), 0f);
        var movedThere = false;
        two.Live(2500, () =>
        {
            aria.Deformer.HoldOn(two.AriaHers.Member, true, hold, new Vector2(0f, 0.02f), Vector3.Zero, "Left upper arm");
            movedThere |= miraHand()?.Act is { Kind: ActKind.Hold, Phase: ActPhase.Held } act && act.Spot.Setup.Name == "Left upper arm";
            worstStep = MathF.Max(worstStep, Vector3.Distance(wrist(), lastWrist));
            lastWrist = wrist();
        });
        Check($"acts: a held hand moved on to another place goes there in the other plugin too, in the same hold and without a jump ({worstStep * 100f:F1} cm in a frame at the most)",
            movedThere && worstStep < 0.03f && Count(mira.Notes, "Aria Vale \"Right hand\" takes hold of Mira Sol", miraNotes) == 1
            && Count(aria.Notes, "\"Right hand\" takes hold of Mira Sol", ariaNotes) == 1);
        aria.Deformer.LetGo(two.AriaHers.Member, true, hold);
        Check("acts: let go, it is over in both", two.Until(() => Count(mira.Notes, "Aria Vale \"Right hand\" lets go of Mira Sol \"Left upper arm\"", miraNotes) > 0, 2500)
                                                  && Count(aria.Notes, "lets go of Mira Sol \"Left upper arm\"", ariaNotes) > 0);
        two.Live(800);

        FootActs(two);
        ThingActs(two);
        SelfActs(two);

        two.MiraAria.Character.Place(new Vector3(0f, 0f, -1.6f), 0f, 1f);
        two.Live(300);
        (ariaNotes, miraNotes) = (aria.Notes.Count, mira.Notes.Count);
        aria.Deformer.AskAct(two.AriaHers.Member, true, two.AriaMira.Member, "Left shoulder", ActKind.Tap, two.Next(), Vector2.Zero, 0.25f, Vector2.Zero, Vector3.Zero);
        var told = two.Until(() => Count(mira.Notes, "Aria Vale \"Right hand\" does not pet Mira Sol \"Left shoulder\" (out of reach)", miraNotes) > 0, 2500);
        var done = two.Until(() => Count(aria.Notes, "\"Right hand\" pets Mira Sol \"Left shoulder\"", ariaNotes) > 0, 2500);
        two.Live(600);
        Check("acts: a pet that cannot be played on the other side is not, and that side's log says why", told && done && Count(mira.Notes, " pets Mira Sol", miraNotes) == 0);
        two.MiraAria.Character.Place(Vector3.Zero, 0f, 1f);
        two.Live(1500);
        SelfActsForged(two);

        if (failed > 0)
        {
            Console.WriteLine("  -- Aria's plugin noted:");
            foreach (var note in aria.Notes.TakeLast(14))
                Console.WriteLine($"     {note}");
            Console.WriteLine("  -- Mira's plugin noted:");
            foreach (var note in mira.Notes.TakeLast(14))
                Console.WriteLine($"     {note}");
        }
    }
}
