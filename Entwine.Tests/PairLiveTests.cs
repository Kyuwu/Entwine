using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Entwine.Deform;
using Entwine.Pairing;

namespace Entwine.Tests;

/// <summary> Telling pairs what one's hands are doing right now, through live boxes on a mailbox in memory with a clock the test moves. </summary>
internal static partial class PairLiveTests
{
    private const string Aria = "Aria Vale@73";
    private const string Mira = "Mira Sol@42";
    private const string Brio = "Brio Two@42";
    private static readonly string[] Everyone = [Aria, Mira, Brio];

    private sealed class Clock
    {
        public long Now = 1_800_000_000_000;

        public long Read() => Now;

        public void Pass(double milliseconds) => Now += (long)milliseconds;
    }

    private sealed class Scene
    {
        public readonly Clock Clock = new();
        public readonly MemoryMailbox Box;
        public readonly byte[] AriaMira = RandomNumberGenerator.GetBytes(32), AriaBrio = RandomNumberGenerator.GetBytes(32), MiraBrio = RandomNumberGenerator.GetBytes(32);
        public PairLive A, M, B;
        public readonly byte[] DeviceA = RandomNumberGenerator.GetBytes(32), DeviceM = RandomNumberGenerator.GetBytes(32), DeviceB = RandomNumberGenerator.GetBytes(32);

        public Scene(bool live = true)
        {
            Box = new MemoryMailbox { Live = live, Clock = Clock.Read };
            A = new PairLive(Box, Clock.Read, Clock.Read);
            M = new PairLive(Box, Clock.Read, Clock.Read);
            B = new PairLive(Box, Clock.Read, Clock.Read);
            Meet();
        }

        /// <summary> Everybody sees everybody, and tells and hears every pair of theirs. </summary>
        public void Meet()
        {
            A.Update(Aria, DeviceA, [Link(Mira, AriaMira), Link(Brio, AriaBrio)], [Link(Mira, AriaMira), Link(Brio, AriaBrio)], Everyone);
            M.Update(Mira, DeviceM, [Link(Aria, AriaMira), Link(Brio, MiraBrio)], [Link(Aria, AriaMira), Link(Brio, MiraBrio)], Everyone);
            B.Update(Brio, DeviceB, [Link(Aria, AriaBrio), Link(Mira, MiraBrio)], [Link(Aria, AriaBrio), Link(Mira, MiraBrio)], Everyone);
        }

        /// <summary> Aria writes what is due, then the other two read and say what came in for them. </summary>
        public (List<LiveIn> Mira, List<LiveIn> Brio) Round()
        {
            A.WriteAsync(default).Wait();
            return (Hear(M), Hear(B));
        }

        private readonly Dictionary<PairLive, int> askedAt = new();

        /// <summary> What came in for somebody. </summary>
        public List<LiveIn> Hear(PairLive who)
        {
            if (!askedAt.TryGetValue(who, out var last) || last != Box.LivePuts)
            {
                var before = Box.LiveReads;
                who.ReadAsync(default).Wait();
                if (Box.LiveReads != before)
                    askedAt[who] = Box.LivePuts;
            }

            var got = new List<LiveIn>();
            who.Take(got);
            return got;
        }

        /// <summary> A moment later: long enough for what was just done to be written, read and played. </summary>
        public (List<LiveIn> Mira, List<LiveIn> Brio) Soon() => Run(300);

        /// <summary> Lets time pass in small steps, so everything that is due meanwhile happens when it is. </summary>
        public (List<LiveIn> Mira, List<LiveIn> Brio) Run(double milliseconds, Action? each = null)
        {
            var (mira, brio) = (new List<LiveIn>(), new List<LiveIn>());
            for (var passed = 0.0; passed < milliseconds; passed += 50)
            {
                Clock.Pass(50);
                each?.Invoke();
                var (m, b) = Round();
                mira.AddRange(m);
                brio.AddRange(b);
            }

            return (mira, brio);
        }
    }

    private static PairLink Link(string identity, byte[] secret) => new() { Identity = identity, Name = identity.Split('@')[0], World = "World", Secret = Convert.ToBase64String(secret) };

    private static LiveOut Pet(int local, string target, bool watched = true, float strength = 0.25f)
        => new(local, true, ActKind.Tap, target, "Left buttock", new Vector2(0.01f, -0.02f), strength, new Vector2(0.6f, 0.8f), Vector3.Zero, watched);

    private static LiveOut Hold(int local, string target, bool watched = true)
        => new(local, false, ActKind.Hold, target, "Left side of the chest", Vector2.Zero, 0f, Vector2.Zero, new Vector3(0.01f, 0.02f, 0f), watched);

    public static void Run(T t)
    {
        Everyday(t);
        Sealed(t);
        APetArrives(t);
        Slaps(t);
        NeverLateNeverTwice(t);
        NothingIsLost(t);
        AHoldGoesOnAndEnds(t);
        WithAFoot(t);
        APetAndAMovingHand(t);
        WhoGetsToSee(t);
        AnotherSession(t);
        AMailboxThatLies(t);
        HowOften(t);
        AnOlderMailbox(t);
        Intimate(t);
        Notes(t);
        Pulls(t);
    }

    private static void Sealed(T t)
    {
        var secret = RandomNumberGenerator.GetBytes(32);
        var address = PairCrypto.LiveAddress(secret, Aria);
        var little = PairCrypto.SealLive(secret, Aria, address, [1, 2, 3]);
        var much = PairCrypto.SealLive(secret, Aria, address, Enumerable.Repeat((byte)7, PairCrypto.LiveBytes).ToArray());
        t.Check($"live box: it is the same size whatever it says ({little.Length} bytes), and fits a live box on the mailbox",
            little.Length == much.Length && little.Length <= Relay.MailboxStore.DefaultLive.MaxBytes);
        t.Check("live box: the pair can open it, and reads what was written, filled up",
            PairCrypto.TryOpenLive(secret, Aria, address, little, out var read) && read.Length == PairCrypto.LiveBytes && read[0] == 1 && read[2] == 3 && read[3] == 0);
        var changed = (byte[])little.Clone();
        changed[40] ^= 1;
        t.Check("live box: not when changed on the way, moved to another address, written as somebody else, or by another pair",
            !PairCrypto.TryOpenLive(secret, Aria, address, changed, out _) && !PairCrypto.TryOpenLive(secret, Aria, PairCrypto.LiveAddress(secret, Mira), little, out _)
            && !PairCrypto.TryOpenLive(secret, Mira, address, little, out _) && !PairCrypto.TryOpenLive(RandomNumberGenerator.GetBytes(32), Aria, address, little, out _));
        t.Check("live box: it is no setup box, and a setup box is no live box: neither opens as the other, and they are at different addresses",
            !PairCrypto.TryOpen(secret, Aria, address, little, out _) && address != PairCrypto.BoxAddress(secret, Aria)
            && !PairCrypto.TryOpenLive(secret, Aria, address, PairCrypto.Seal(secret, Aria, address, new BoxContent(1, Aria, "x")), out _));
        t.Check("live box: it goes to the mailbox's own place for live boxes, never among the setups",
            HttpMailbox.PathOf(MailKind.Live, address) == $"v1/live/{address}" && HttpMailbox.PathOf(MailKind.Box, address) == $"v1/box/{address}" && HttpMailbox.PathOf(MailKind.Meet, address) == $"v1/meet/{address}");
        t.Check("live box: a third character is named so that only the pair can tell who is meant, and never as \"you\"",
            PairCrypto.TargetTag(secret, Mira) != PairCrypto.TargetTag(RandomNumberGenerator.GetBytes(32), Mira) && PairCrypto.TargetTag(secret, Mira) != PairCrypto.TargetTag(secret, Brio) && PairCrypto.TargetTag(secret, Mira) != 0);
    }

    private static void APetArrives(T t)
    {
        var scene = new Scene();
        scene.A.Did(Pet(1, Mira));
        scene.Clock.Pass(30);
        var (mira, brio) = scene.Round();
        var got = mira.Count == 1 ? mira[0] : default;
        t.Check("pet: it arrives at the one petted, as it was: who, which hand, where, how firm, which way",
            mira.Count == 1 && got.From == Aria && got.Target == Mira && got.Kind == ActKind.Tap && got.Right && !got.Ended && got.Place == PairCrypto.PlaceTag("Left buttock")
            && MathF.Abs(got.Strength - 0.25f) < 0.005f && Vector2.Distance(got.On, new Vector2(0.01f, -0.02f)) < 1e-4f && Vector2.Distance(got.Way, new Vector2(0.6f, 0.8f)) < 0.01f);
        t.Check("pet: the one who watches hears of it too, and of whom", brio is [{ From: Aria, Target: Mira, Kind: ActKind.Tap }] && scene.Run(600).Brio.Count == 0);

        scene.A.Did(Pet(2, Mira));
        var (again, _) = scene.Run(1000);
        t.Check("pet: a second one is one more, and the first is not played again with it", again.Count == 1 && again[0].Serial != got.Serial);
    }

    /// <summary> A slap goes out as one and comes in as one; older plugins read it as a short pat, by its strokes. </summary>
    private static void Slaps(T t)
    {
        var scene = new Scene();
        scene.A.Did(Pet(1, Mira, strength: 0.9f) with { Kind = ActKind.Slap, Strokes = 1 });
        scene.A.WriteAsync(default).Wait();
        var address = PairCrypto.LiveAddress(scene.AriaMira, Aria);
        var written = PairCrypto.TryOpenLive(scene.AriaMira, Aria, address, scene.Box.Peek(MailKind.Live, address)!, out var plain);
        var kinds = new List<byte>();
        for (var i = 0; written && i < plain[16]; i++)
            kinds.Add(plain[17 + i * 30 + 4]);
        t.Check("slaps: one goes out as a slap, with the one stroke older plugins make a short pat of", written && kinds is [(byte)ActKind.Slap] && plain[17 + 29] == 1);

        var older = new Scene();
        older.A.Did(Pet(1, Mira, strength: 0.9f));
        older.A.WriteAsync(default).Wait();
        address = PairCrypto.LiveAddress(older.AriaMira, Aria);
        PairCrypto.TryOpenLive(older.AriaMira, Aria, address, older.Box.Peek(MailKind.Live, address)!, out plain);
        plain[17 + 4] = (byte)ActKind.Slap;
        older.Box.Plant(MailKind.Live, address, PairCrypto.SealLive(older.AriaMira, Aria, address, plain));
        older.Clock.Pass(30);
        var heard = older.Hear(older.M);
        t.Check("slaps: it arrives as a slap, as hard as it was and where it was asked for",
            heard is [{ Kind: ActKind.Slap, Ended: false, Strength: > 0.89f and < 0.91f }] && heard[0].Place == PairCrypto.PlaceTag("Left buttock") && Vector2.Distance(heard[0].On, new Vector2(0.01f, -0.02f)) < 1e-4f);
    }

    private static void NeverLateNeverTwice(T t)
    {
        var scene = new Scene();
        scene.A.Did(Pet(1, Mira));
        scene.A.WriteAsync(default).Wait();

        scene.Clock.Pass(1000);
        var late = scene.Hear(scene.M);
        t.Check("stale: a pet read a second after it happened is not played", late.Count == 0);
        scene.A.Did(Pet(2, Mira));
        var (next, _) = scene.Soon();
        t.Check("stale: and the next one is, alone", next.Count == 1);

        var before = new Scene();
        before.M.Update(Mira, before.DeviceM, [], [], Everyone);
        before.A.Did(Pet(1, Mira));
        before.A.Did(Hold(2, Mira));
        before.A.WriteAsync(default).Wait();
        before.Clock.Pass(5000);
        before.Meet();
        var met = before.Hear(before.M);
        t.Check("stale: what a box said before the two met is not played, and an old hold in it is not taken up", met.Count == 0);
    }

    private static void NothingIsLost(T t)
    {
        var scene = new Scene();
        scene.A.Did(Pet(1, Mira));
        scene.A.WriteAsync(default).Wait();
        scene.Clock.Pass(150);
        scene.A.Did(Pet(2, Mira, strength: 0.4f));
        scene.A.WriteAsync(default).Wait();
        scene.Clock.Pass(20);
        var first = scene.Hear(scene.M);
        scene.Clock.Pass(100);
        var soon = new List<LiveIn>();
        scene.M.Take(soon);
        scene.Clock.Pass(100);
        var later = new List<LiveIn>();
        scene.M.Take(later);
        t.Check($"overwritten: a box written over before it was read loses nothing, and the two pets keep their distance in time ({first.Count} at once, {soon.Count} soon after, {later.Count} after that)",
            first.Count == 1 && MathF.Abs(first[0].Strength - 0.25f) < 0.01f && soon.Count + later.Count == 1 && MathF.Abs(soon.Concat(later).First().Strength - 0.4f) < 0.01f);
    }

    private static void WithAFoot(T t)
    {
        var scene = new Scene();
        scene.A.Did(Pet(1, Mira) with { Foot = true });
        scene.Clock.Pass(30);
        var (mira, _) = scene.Round();
        t.Check("feet: a pet with a foot arrives as one with a foot, the rest as it was",
            mira is [{ Kind: ActKind.Tap, Foot: true, Right: true, Ended: false }] && mira[0].Place == PairCrypto.PlaceTag("Left buttock") && MathF.Abs(mira[0].Strength - 0.25f) < 0.005f);

        scene.A.Did(Pet(2, Mira));
        var (hand, _) = scene.Run(1000);
        t.Check("feet: one with a hand after it arrives as one with a hand", hand is [{ Foot: false, Kind: ActKind.Tap }]);

        scene.A.Did(Hold(3, Mira));
        scene.A.Did(Hold(4, Mira) with { Foot = true });
        var (both, _) = scene.Run(3000);
        t.Check("feet: a hold with a foot goes on beside one with the hand of the same side", both.Count == 2 && both.Count(b => b.Foot) == 1 && both.All(b => b.Kind == ActKind.Hold && !b.Ended));

        scene.A.LetGo(4, false);
        var (ended, _) = scene.Soon();
        t.Check("feet: let go, the foot's hold is over and the hand's goes on", ended is [{ Ended: true, Foot: true }]);

        // Every limb holds, and pets come on top: the pets give way, the holds never.
        var full = new Scene();
        for (var limb = 0; limb < 4; limb++)
            full.A.Did(Hold(10 + limb, Mira) with { Right = limb % 2 == 0, Foot = limb > 1 });
        for (var pet = 0; pet < 8; pet++)
            full.A.Did(Pet(20 + pet, Mira));
        var (all, _) = full.Run(6000);
        var held = all.Where(b => b.Kind == ActKind.Hold).ToList();
        t.Check($"feet: both hands and both feet hold at once with pets on top: {held.Count(b => !b.Ended)} holds arrive, {held.Count(b => b.Ended)} end by themselves, {all.Count(b => b.Kind != ActKind.Hold)} of the 8 pets show",
            held.Count == 4 && held.All(b => !b.Ended) && held.Select(b => (b.Right, b.Foot)).Distinct().Count() == 4);
        t.Check("feet: on its way a foot's pet or hold has a kind that versions from before feet leave out", PairLive.FootKind > (byte)ActKind.Hold && PairLive.FootKind + (byte)ActKind.Hold < IntimateWire.Kind);
    }

    private static void AHoldGoesOnAndEnds(T t)
    {
        var scene = new Scene();
        scene.A.Did(Hold(7, Mira));
        scene.Clock.Pass(20);
        var (began, _) = scene.Round();
        t.Check("hold: it arrives as it begins, with where it pulls", began is [{ Kind: ActKind.Hold, Ended: false, Right: false }] && Vector3.Distance(began[0].Pull, new Vector3(0.01f, 0.02f, 0f)) < 1e-4f);

        var pull = 0.02f;
        var (dragged, _) = scene.Run(2000, () => scene.A.HoldOn(7, false, Vector2.Zero, new Vector3(0.01f, pull += 0.001f, 0f)));
        t.Check($"hold: dragged, it is said again as it goes, a few times a second ({dragged.Count} in 2 s), each time with the same number",
            dragged.Count is >= 5 and <= 9 && dragged.All(d => d.Kind == ActKind.Hold && !d.Ended && d.Serial == began[0].Serial) && dragged[^1].Pull.Y > 0.05f);

        scene.Soon();
        var puts = scene.Box.LivePuts;
        var (still, _) = scene.Run(3000);
        var written = scene.Box.LivePuts - puts;
        t.Check($"hold: held still, nothing new is played, and its box is written again about once a second per pair told ({written} writes in 3 s)", still.Count == 0 && written is >= 4 and <= 8);

        scene.A.LetGo(7, false);
        var (ended, watcher) = scene.Soon();
        t.Check("hold: let go, both the one held and the one who watches are told that it is over", ended is [{ Ended: true }] && ended[0].Serial == began[0].Serial && watcher.Any(w => w.Ended));

        scene.A.Did(Hold(8, Mira));
        scene.Soon();
        var quiet = new List<LiveIn>();
        for (var k = 0; k < 80; k++)
        {
            scene.Clock.Pass(50);
            quiet.AddRange(scene.Hear(scene.M));
        }

        t.Check("hold: one nothing is heard of any more is over after a few seconds", quiet is [{ Ended: true, Kind: ActKind.Hold }]);

        scene.Meet();
        scene.A.Did(Hold(9, Mira));
        var (holding, _) = scene.Soon();
        scene.A.Update(Aria, scene.DeviceA, [Link(Brio, scene.AriaBrio)], [Link(Brio, scene.AriaBrio)], Everyone);
        var (told, _) = scene.Soon();
        t.Check("hold: a pair no longer told mid-hold gets one last box without it, and lets go at once", holding is [{ Ended: false }] && told is [{ Ended: true }]);
    }

    private static void APetAndAMovingHand(T t)
    {
        var scene = new Scene();
        scene.A.Did(new LiveOut(1, true, ActKind.Tap, Mira, "Head", new Vector2(0.02f, -0.01f), 0.25f, new Vector2(0f, -1f), Vector3.Zero, true, Strokes: 4));
        scene.Clock.Pass(30);
        var (pet, _) = scene.Round();
        scene = new Scene();
        scene.A.Did(new LiveOut(2, true, ActKind.Tap, Mira, "Head", Vector2.Zero, 0.25f, Vector2.Zero, Vector3.Zero, true, Strokes: 1));
        scene.Clock.Pass(30);
        var (pat, _) = scene.Round();
        t.Check("pet: how often it strokes and which way arrive with it, and a short pat arrives as one",
            pet is [{ Kind: ActKind.Tap, Strokes: 4 }] && Vector2.Distance(pet[0].Way, new Vector2(0f, -1f)) < 0.01f && Vector2.Distance(pet[0].On, new Vector2(0.02f, -0.01f)) < 1e-4f
            && pat is [{ Kind: ActKind.Tap, Strokes: 1 }]);

        scene = new Scene();
        scene.A.Did(new LiveOut(3, false, ActKind.Tap, Mira, "Left shoulder", new Vector2(0.03f, 0f), 0.25f, Vector2.Zero, Vector3.Zero, true));
        scene.Clock.Pass(30);
        var (older, _) = scene.Round();
        t.Check("pet: a tap from a plugin that does not say arrives as it always did, with nothing said about strokes",
            older is [{ Kind: ActKind.Tap, Strokes: 0, Right: false }] && older[0].Place == PairCrypto.PlaceTag("Left shoulder") && Vector2.Distance(older[0].On, new Vector2(0.03f, 0f)) < 1e-4f);

        scene = new Scene();
        scene.A.Did(Hold(4, Mira) with { Strokes = 7 });
        scene.Clock.Pass(30);
        var (hold, _) = scene.Round();
        t.Check("pet: strokes are a pet's alone", hold is [{ Kind: ActKind.Hold, Strokes: 0 }]);

        scene = new Scene();
        scene.A.Did(new LiveOut(5, false, ActKind.Hold, Mira, "Left shoulder", Vector2.Zero, 0f, Vector2.Zero, Vector3.Zero, true));
        scene.Clock.Pass(20);
        var (began, _) = scene.Round();
        var far = 0f;
        var (moved, watched) = scene.Run(2000, () =>
        {
            far = MathF.Min(far + 0.012f, 0.3f);
            if (far < 0.12f)
                scene.A.HoldOn(5, false, new Vector2(far, 0f), Vector3.Zero, "Left shoulder");
            else
                scene.A.HoldOn(5, false, new Vector2(0.24f - far, 0.01f), Vector3.Zero, "Left upper arm");
        });
        var arm = PairCrypto.PlaceTag("Left upper arm");
        t.Check($"moving hand: a held hand moved over the body is said again as it goes ({moved.Count} times in 2 s), with the same number, and with the place it is on by now",
            began is [{ Kind: ActKind.Hold, Ended: false }] && began[0].Place == PairCrypto.PlaceTag("Left shoulder") && moved.Count is >= 5 and <= 9
            && moved.All(m => m.Kind == ActKind.Hold && !m.Ended && m.Serial == began[0].Serial) && moved[0].Place == began[0].Place && moved[^1].Place == arm
            && watched.Count > 0 && watched[^1].Place == arm);
        t.Check($"moving hand: where on the place it is fits what is sent, to a tenth of a millimetre, out to {SkinMap.OnMost * 100f:F0} cm from the middle",
            Vector2.Distance(moved[^1].On, new Vector2(0.24f - 0.3f, 0.01f)) < 1e-4f && SkinMap.OnMost * 100_000f < short.MaxValue);

        scene.A.LetGo(5, false);
        var (ended, _) = scene.Run(1500);
        t.Check("moving hand: let go, it is over for the one held, wherever it had got to", ended.Count > 0 && ended[^1].Ended && ended[^1].Serial == began[0].Serial);
    }

    private static void WhoGetsToSee(T t)
    {
        var scene = new Scene();
        scene.A.Did(Pet(1, Mira, watched: false));
        scene.A.Did(Hold(2, Mira, watched: false));
        var (mira, brio) = scene.Run(1500);
        var brioBox = scene.Box.Peek(MailKind.Live, PairCrypto.LiveAddress(scene.AriaBrio, Aria));
        t.Check("who sees: with watching off for that body, the one touched is told and nobody else, not even that anything happened",
            mira.Count == 2 && brio.Count == 0 && brioBox == null);

        var apart = new Scene();
        apart.B.Update(Brio, apart.DeviceB, [Link(Aria, apart.AriaBrio)], [Link(Aria, apart.AriaBrio)], [Aria, Brio]);
        apart.A.Did(Pet(1, Mira));
        var (_, unseen) = apart.Run(1500);
        t.Check("who sees: a watcher who cannot see the one touched plays nothing", unseen.Count == 0);

        var third = new Scene();
        third.A.Did(Pet(1, Brio));
        var (watching, touched) = third.Run(1500);
        t.Check("who sees: the one who watches is told whom it is, the one touched is told \"you\"",
            watching is [{ Target: Brio }] && touched is [{ Target: Brio }]);
    }

    private static void AnotherSession(T t)
    {
        var scene = new Scene();
        for (var k = 1; k <= 5; k++)
        {
            scene.A.Did(Pet(k, Mira));
            scene.Run(300);
        }

        scene.A = new PairLive(scene.Box, scene.Clock.Read, scene.Clock.Read);
        scene.Meet();
        scene.A.Did(Pet(1, Mira));
        var (fresh, _) = scene.Soon();
        t.Check("session: after the other side's plugin started anew, its numbers start over and its first pet is played", fresh.Count == 1);

        scene.A.Did(Hold(2, Mira));
        scene.Soon();
        scene.M.Update("Somebody Else@42", scene.DeviceM, [], [], Everyone);
        var over = new List<LiveIn>();
        scene.M.Take(over);
        t.Check("session: another character logging in ends whatever was going on for the one before", over is [{ Ended: true }]);
    }

    private static void AMailboxThatLies(T t)
    {
        var scene = new Scene();
        scene.A.Did(Pet(1, Mira));
        scene.Soon();
        var address = PairCrypto.LiveAddress(scene.AriaMira, Aria);
        var old = scene.Box.Peek(MailKind.Live, address)!;
        scene.A.Did(Pet(2, Mira));
        scene.Soon();
        scene.Clock.Pass(5000);
        scene.Box.AgeTold = (_, _) => 0;
        scene.Box.Plant(MailKind.Live, address, old);
        var replayed = scene.Hear(scene.M);
        t.Check("lying mailbox: a box played back to somebody who has seen it shows nothing again", replayed.Count == 0);

        var far = new Scene();
        far.M = new PairLive(far.Box, far.Clock.Read, () => far.Clock.Read() + 120_000);
        far.Meet();
        far.A.Did(Pet(1, Mira));
        far.A.Did(Hold(2, Mira));
        var (none, _) = far.Soon();
        t.Check("lying mailbox: a box whose own time is minutes off is not believed at all", none.Count == 0);

        var held = new Scene();
        held.M.Update(Mira, held.DeviceM, [], [], Everyone);
        held.A.Did(Hold(1, Mira));
        held.A.WriteAsync(default).Wait();
        held.Clock.Pass(10_000);
        held.Box.AgeTold = (_, _) => 0;
        held.Meet();
        var shown = held.Hear(held.M);
        var gone = new List<LiveIn>();
        for (var k = 0; k < 80; k++)
        {
            held.Clock.Pass(50);
            held.M.Take(gone);
        }

        t.Check("lying mailbox: at the worst an old hold shows, and is over again within a few seconds", shown is [{ Ended: false }] && gone is [{ Ended: true }]);

        var junk = new Scene();
        junk.Box.Plant(MailKind.Live, PairCrypto.LiveAddress(junk.AriaMira, Aria), PairCrypto.SealLive(RandomNumberGenerator.GetBytes(32), Aria, PairCrypto.LiveAddress(junk.AriaMira, Aria), [1]));
        t.Check("lying mailbox: a box it made up itself says nothing", junk.Hear(junk.M).Count == 0);
    }

    private static void HowOften(T t)
    {
        var clock = new Clock();
        var box = new MemoryMailbox { Live = true, Clock = clock.Read };
        string[] names = ["One A@1", "Two B@1", "Three C@1", "Four D@1"];
        var secrets = new Dictionary<(int, int), byte[]>();
        for (var i = 0; i < 4; i++)
            for (var j = i + 1; j < 4; j++)
                secrets[(i, j)] = RandomNumberGenerator.GetBytes(32);
        var lives = new PairLive[4];
        for (var i = 0; i < 4; i++)
        {
            lives[i] = new PairLive(box, clock.Read, clock.Read);
            var links = new List<PairLink>();
            for (var j = 0; j < 4; j++)
            {
                if (j != i)
                    links.Add(Link(names[j], secrets[(Math.Min(i, j), Math.Max(i, j))]));
            }

            lives[i].Update(names[i], RandomNumberGenerator.GetBytes(32), links, links, names);
            lives[i].Did(new LiveOut(1, true, ActKind.Hold, names[(i + 1) % 4], "Left side of the waist", Vector2.Zero, 0f, Vector2.Zero, Vector3.Zero, true));
        }

        var least = double.MaxValue;
        var heard = 0;
        var pull = 0f;
        var askedAt = new int[4];
        for (var step = 0; step < 30 * 20; step++)
        {
            clock.Pass(50);
            pull += 0.0003f;
            var got = new List<LiveIn>();
            for (var i = 0; i < 4; i++)
            {
                lives[i].HoldOn(1, true, Vector2.Zero, new Vector3(pull, 0f, 0f));
                lives[i].WriteAsync(default).Wait();

                if (askedAt[i] != box.LivePuts)
                {
                    var reads = box.LiveReads;
                    lives[i].ReadAsync(default).Wait();
                    if (box.LiveReads != reads)
                        askedAt[i] = box.LivePuts;
                }

                lives[i].Take(got);
                least = Math.Min(least, lives[i].Budget);
            }

            heard += got.Count(g => !g.Ended);
        }

        var perSecond = (box.LivePuts + box.LiveReads) / 30.0 / 4.0;
        t.Check($"pace: four players in sight, all dragging a hold for half a minute, each make {perSecond:F1} requests a second, under the {Relay.RelayApp.LivePerSecond} the mailbox allows, and never run out (least left: {least:F0})",
            perSecond < Relay.RelayApp.LivePerSecond && least > 3 && heard > 4 * 30 * 3);

        ACrowd(t);
        HeldInACrowd(t);
        var scene = new Scene();
        scene.A.Did(Hold(1, Mira));
        scene.Run(500);
        var y = 0f;
        var (touched, watching) = scene.Run(5000, () => scene.A.HoldOn(1, false, Vector2.Zero, new Vector3(0f, y += 0.0005f, 0f)));
        t.Check($"pace: the one touched hears of a drag {touched.Count / 5.0:F1} times a second, the one who watches {watching.Count / 5.0:F1} times",
            touched.Count is >= 15 and <= 21 && watching.Count is >= 4 and <= 6);

        var down = new Scene();
        down.A.Did(Hold(1, Mira));
        down.Run(300);
        down.Box.Reachable = false;
        var asked = down.Box.Asked;
        for (var k = 0; k < 600; k++)
        {
            down.Clock.Pass(50);
            down.M.ReadAsync(default).Wait();
        }

        t.Check($"pace: a mailbox that does not answer is asked again only now and then ({down.Box.Asked - asked} times in half a minute)", down.Box.Asked - asked is >= 2 and <= 4);
    }

    /// <summary> Quick petting with nine in sight: the one petted hears as many pets as with nobody watching; and boxes go out a few at a time, never one by one nor all. </summary>
    private static void ACrowd(T t)
    {
        var (alone, _, _, _) = Petting(1);
        var (crowded, pets, least, slow) = Petting(9);
        t.Check($"pace: four pets a second for twenty seconds with nine in sight: the one petted hears {crowded} of {pets}, with nobody watching {alone}, and the budget never runs dry ({least:F0} left at the least)",
            alone > 30 && crowded >= alone - 1 && least > 1);

        // A limb put on a thing tells all nine: eight on their way at once, the ninth when they are there.
        var (me, clock, mail) = slow;
        clock.Pass(10_000);
        var hold = new TaskCompletionSource();
        (mail.Until, mail.Most) = (hold, 0);
        me.HoldOnThing(900, new ThingSaid(ThingWire.RightBit, 900, new Vector3(0.3f, 1f, 0.3f), Vector3.UnitY, Vector3.UnitZ));
        var round = me.WriteAsync(default);
        var (waiting, over) = (mail.Under, round.IsCompleted);
        hold.SetResult();
        round.Wait();
        t.Check($"pace: a hand put on a wall with nine in sight: {waiting} boxes are on their way at once, never more than eight ({mail.Most})", waiting == 8 && !over && mail.Most == 8 && mail.Under == 0);
    }

    /// <summary> Sixteen in sight and a hold on the one paired last: with little budget theirs still goes out in time, and somebody gone for a blink keeps what they were told. </summary>
    private static void HeldInACrowd(T t)
    {
        const int sight = 16;
        var clock = new Clock();
        var box = new MemoryMailbox { Live = true, Clock = clock.Read };
        var names = Enumerable.Range(0, sight + 1).Select(i => $"Number {(char)('A' + i)}@1").ToArray();
        var secrets = names.Select(_ => RandomNumberGenerator.GetBytes(32)).ToArray();
        var device = RandomNumberGenerator.GetBytes(32);
        var me = new PairLive(box, clock.Read, clock.Read);
        var links = Enumerable.Range(1, sight).Select(i => Link(names[i], secrets[i])).ToList();
        me.Update(names[0], device, links, links, names);
        var last = new PairLive(box, clock.Read, clock.Read);
        last.Update(names[sight], RandomNumberGenerator.GetBytes(32), [Link(names[0], secrets[sight])], [Link(names[0], secrets[sight])], names);
        me.Did(Hold(1, names[sight]));
        var (ended, seen, least) = (0, 0, double.MaxValue);
        for (var step = 0; step < 40 * 20; step++)
        {
            clock.Pass(50);
            me.HoldOn(1, false, Vector2.Zero, new Vector3(0.01f, 0.02f, 0f));
            if (step % 2 == 0)
                me.WriteAsync(default).Wait();
            if (step % 4 == 0)
                last.ReadAsync(default).Wait();
            var got = new List<LiveIn>();
            last.Take(got);
            (ended, seen, least) = (ended + got.Count(g => g.Ended), seen + got.Count(g => !g.Ended), Math.Min(least, me.Budget));
        }

        // Out of sight for one look at the player list, and back before anything was written.
        me.Update(names[0], device, links, links, names[..sight]);
        me.Update(names[0], device, [.. links.Take(sight - 1)], links, names);
        me.Update(names[0], device, links, links, names);
        me.WriteAsync(default).Wait();
        clock.Pass(300);
        last.ReadAsync(default).Wait();
        var after = new List<LiveIn>();
        last.Take(after);
        t.Check($"pace: a hold on the one paired last of sixteen in sight goes on for them all the time (seen {seen} times in 40 s, let go {ended} times, {least:F0} budget left at the least), also after they were out of sight for a blink (let go {after.Count(g => g.Ended)} times)",
            seen > 0 && ended == 0 && after.All(g => !g.Ended));
    }

    /// <summary> Twenty seconds of quick petting of one pair with this many in sight: how many pets that one hears, of how many, and the least budget left. </summary>
    private static (int Heard, int Pets, double Least, (PairLive Me, Clock Clock, WaitingMailbox Mail) Scene) Petting(int sight)
    {
        var clock = new Clock();
        var box = new MemoryMailbox { Live = true, Clock = clock.Read };
        var mail = new WaitingMailbox(box);
        var names = Enumerable.Range(0, sight + 1).Select(i => $"Number {(char)('A' + i)}@1").ToArray();
        var secrets = names.Select(_ => RandomNumberGenerator.GetBytes(32)).ToArray();
        var me = new PairLive(mail, clock.Read, clock.Read);
        var links = Enumerable.Range(1, sight).Select(i => Link(names[i], secrets[i])).ToList();
        me.Update(names[0], RandomNumberGenerator.GetBytes(32), links, links, names);
        var other = new PairLive(box, clock.Read, clock.Read);
        other.Update(names[1], RandomNumberGenerator.GetBytes(32), [Link(names[0], secrets[1])], [Link(names[0], secrets[1])], names);

        var (pets, heard, least) = (0, 0, double.MaxValue);
        for (var step = 0; step < 20 * 20; step++)
        {
            clock.Pass(50);
            if (step % 5 == 0 && step < 20 * 20 - 10)
                me.Did(Pet(++pets, names[1]));
            me.WriteAsync(default).Wait();
            if (step % 2 == 0)
                other.ReadAsync(default).Wait();
            var got = new List<LiveIn>();
            other.Take(got);
            heard += got.Count(g => g.Kind == ActKind.Tap && !g.Ended);
            least = Math.Min(least, me.Budget);
        }

        return (heard, pets, least, (me, clock, mail));
    }

    /// <summary> Passes everything on to a mailbox, each write only once the test lets it. </summary>
    private sealed class WaitingMailbox(IMailbox inner) : IMailbox, ILiveMail
    {
        /// <summary> Writes wait for this, where there is one; how many do now, and the most there were at once. </summary>
        public TaskCompletionSource? Until;
        public int Under, Most;

        public bool CarriesLive => inner is ILiveMail { CarriesLive: true };

        public async Task<PutResult> PutAsync(MailKind kind, string address, byte[] data, string token, System.Threading.CancellationToken cancel)
        {
            Most = Math.Max(Most, ++Under);
            if (Until is { } waits)
                await waits.Task;
            Under--;
            return await inner.PutAsync(kind, address, data, token, cancel);
        }

        public Task<MailRead?> ReadAsync(MailKind kind, IReadOnlyList<string> addresses, IReadOnlyDictionary<string, string>? have, System.Threading.CancellationToken cancel, TimeSpan hold = default)
            => inner.ReadAsync(kind, addresses, have, cancel, hold);
    }

    private static void AnOlderMailbox(T t)
    {
        var scene = new Scene(live: false);
        scene.A.Did(Pet(1, Mira));
        scene.A.Did(Hold(2, Mira));
        var (mira, brio) = scene.Run(2000);
        t.Check("older mailbox: one that does not carry live boxes is never written to or asked for any", mira.Count == 0 && brio.Count == 0 && scene.Box.Puts == 0 && scene.Box.Asked == 0);
    }
}
