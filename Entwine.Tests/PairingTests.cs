using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Entwine.Deform;
using Entwine.Pairing;
using Entwine.Relay;

namespace Entwine.Tests;

/// <summary>
/// Entwine's own pairing: the arithmetic, two plugins pairing through a mailbox, setups travelling between them,
/// people and mailboxes that misbehave, the mailbox server's own rules, and one round through the real server.
/// </summary>
internal static class PairingTests
{
    private const string Aria = "Aria Vale@73";
    private const string Mira = "Mira Sol@42";
    private const string Nym = "Nym Tavi@73";
    private const string SetupA = "ENT1:first-setup";
    private const string SetupB = "ENT1:second-setup";

    public static void Run(T t)
    {
        PairingSession.Pause = TimeSpan.FromMilliseconds(15);

        Words(t);
        Arithmetic(t);
        Handshake(t);
        HandshakeGoesWrong(t);
        SomebodyInTheMiddle(t);
        Setups(t);
        ComingAndGoing(t);
        SetupsGoWrong(t);
        ServerRules(t);
        ThroughTheRealServer(t);

        PairingSession.Pause = TimeSpan.FromSeconds(1.5);
        PairingSession.Patience = TimeSpan.FromMinutes(3);
    }

    private static byte[] Device() => RandomNumberGenerator.GetBytes(32);

    // One computer per character, as it is in the game: pairing again comes from the same one.
    private static readonly Dictionary<string, byte[]> Devices = new();

    private static byte[] DeviceOf(string identity) => Devices.TryGetValue(identity, out var device) ? device : Devices[identity] = Device();

    private static bool Wait(Func<bool> until, int milliseconds = 4000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(milliseconds);
        while (DateTime.UtcNow < deadline)
        {
            if (until())
                return true;
            Thread.Sleep(10);
        }

        return until();
    }

    private static void Words(T t)
    {
        t.Check("words: 64 of them, all different", PairWords.List.Length == 64 && PairWords.List.Distinct().Count() == 64);
        t.Check("words: short and plain", PairWords.List.All(word => word.Length is >= 4 and <= 8 && word.All(c => c is >= 'a' and <= 'z')));
        var words = PairWords.From([0x12, 0x34, 0x56, 0x78]);
        t.Check("words: three from four bytes, the same every time", words.Length == 3 && words.SequenceEqual(PairWords.From([0x12, 0x34, 0x56, 0x99])));
        t.Check("words: other bytes give other words", !words.SequenceEqual(PairWords.From([0x12, 0x35, 0x56, 0x78])));
    }

    private static void Arithmetic(T t)
    {
        t.Check("identity: name and home world", PairCrypto.Identity("Aria Vale", 73) == Aria);

        // The meeting place: the same four boxes seen from either side, crossed over.
        var a = PairCrypto.Meet(Aria, Mira);
        var b = PairCrypto.Meet(Mira, Aria);
        t.Check("meet: one side's promise box is where the other looks for it", a.PromiseMine == b.PromiseTheirs && b.PromiseMine == a.PromiseTheirs);
        t.Check("meet: the same for the key boxes", a.KeyMine == b.KeyTheirs && b.KeyMine == a.KeyTheirs);
        t.Check("meet: four different boxes", new[] { a.PromiseMine, a.PromiseTheirs, a.KeyMine, a.KeyTheirs }.Distinct().Count() == 4);
        t.Check("meet: addresses are 32 hex digits", MailboxStore.IsAddress(a.PromiseMine) && MailboxStore.IsAddress(a.KeyTheirs));
        t.Check("meet: another pair of characters meets somewhere else", PairCrypto.Meet(Aria, Nym).PromiseMine != a.PromiseMine);
        t.Check("meet: exactly one of the two goes first", a.IAmFirst != b.IAmFirst);

        // Agreeing: both sides the same answer, anybody else a different one.
        using var keyA = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        using var keyB = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        using var keyC = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var (pubA, pubB, pubC) = (keyA.ExportSubjectPublicKeyInfo(), keyB.ExportSubjectPublicKeyInfo(), keyC.ExportSubjectPublicKeyInfo());
        var (nonceA, nonceB, nonceC) = (RandomNumberGenerator.GetBytes(16), RandomNumberGenerator.GetBytes(16), RandomNumberGenerator.GetBytes(16));
        t.Check("agree: a public key is 91 bytes", pubA.Length == PairCrypto.PublicKeyLength);

        var (secretA, wordsA) = PairCrypto.Agree(keyA, pubA, nonceA, pubB, nonceB, Aria, Mira);
        var (secretB, wordsB) = PairCrypto.Agree(keyB, pubB, nonceB, pubA, nonceA, Mira, Aria);
        t.Check("agree: both sides get the same secret", secretA.SequenceEqual(secretB) && secretA.Length == 32);
        t.Check("agree: and the same three words", wordsA.SequenceEqual(wordsB));

        var (secretAC, wordsAC) = PairCrypto.Agree(keyA, pubA, nonceA, pubC, nonceC, Aria, Mira);
        t.Check("agree: with somebody else's key the secret is another", !secretAC.SequenceEqual(secretA));
        var (secretOther, _) = PairCrypto.Agree(keyA, pubA, nonceA, pubB, nonceB, Aria, Nym);
        t.Check("agree: the same keys under other names give another secret", !secretOther.SequenceEqual(secretA));
        _ = wordsAC;

        var promise = PairCrypto.Promise(pubA, nonceA);
        t.Check("promise: 32 bytes, tied to key and nonce", promise.Length == 32 && !promise.SequenceEqual(PairCrypto.Promise(pubA, nonceB)) && !promise.SequenceEqual(PairCrypto.Promise(pubB, nonceA)));

        // Boxes: an address and a lock per direction.
        var boxA = PairCrypto.BoxAddress(secretA, Aria);
        var boxM = PairCrypto.BoxAddress(secretA, Mira);
        t.Check("box: each side of a pair has its own", boxA != boxM && MailboxStore.IsAddress(boxA));
        t.Check("box: another pair's boxes are elsewhere", PairCrypto.BoxAddress(secretAC, Aria) != boxA);

        var blob = PairCrypto.Seal(secretA, Aria, boxA, new BoxContent(1000, Aria, SetupA));
        t.Check("box: the pair can open it", PairCrypto.TryOpen(secretB, Aria, boxA, blob, out var opened) && opened == new BoxContent(1000, Aria, SetupA));
        t.Check("box: nobody else can", !PairCrypto.TryOpen(secretAC, Aria, boxA, blob, out _));
        t.Check("box: not as if the other side had written it", !PairCrypto.TryOpen(secretA, Mira, boxA, blob, out _));
        t.Check("box: not when moved to another address", !PairCrypto.TryOpen(secretA, Aria, boxM, blob, out _));
        var bent = (byte[])blob.Clone();
        bent[^20] ^= 1;
        t.Check("box: not when one bit was changed on the way", !PairCrypto.TryOpen(secretA, Aria, boxA, bent, out _));
        t.Check("box: junk is refused quietly", !PairCrypto.TryOpen(secretA, Aria, boxA, [1, 2, 3], out _) && !PairCrypto.TryOpen(secretA, Aria, boxA, [], out _));
        t.Check("box: the same setup never looks the same twice", !blob.SequenceEqual(PairCrypto.Seal(secretA, Aria, boxA, new BoxContent(1000, Aria, SetupA))));
        t.Check($"box: a 500-character setup fits the mailbox ({PairCrypto.Seal(secretA, Aria, boxA, new BoxContent(1, Aria, new string('x', 500))).Length} bytes)",
            PairCrypto.Seal(secretA, Aria, boxA, new BoxContent(1, Aria, new string('x', 2500))).Length < MailboxStore.DefaultBox.MaxBytes);

        // Real setups, not stand-ins: a new one, one with every ready-made part on and every spot moved, and one
        // with as many parts of the user's own on top as the windows let anybody make.
        int Sealed(CharacterSetup setup)
        {
            setup.Sanitize();
            var content = new BoxContent(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), "A Character With A Long Name@1234", ShareCode.EncodeForPairs(setup));
            return PairCrypto.Seal(secretA, Aria, boxA, content).Length;
        }

        var everything = CharacterSetup.CreateDefault("Someone");
        PartTemplates.Apply(everything, SetupPreset.Everything);
        foreach (var socket in everything.Sockets!)
            socket.Offset = new Vector3(0.0123f, -0.0456f, 0.0789f);
        foreach (var hand in everything.Hands!)
            hand.Offset = new Vector3(-0.0321f, 0.0654f, -0.0987f);

        var full = CharacterSetup.CreateDefault("Someone");
        PartTemplates.Apply(full, SetupPreset.Everything);
        for (var n = 0; full.Plugs!.Count < 4; n++)
            full.Plugs.Add(new PlugSetup { Name = $"Own plug number {n}", Bones = string.Join(", ", Enumerable.Range(0, 8).Select(i => $"j_own_chain{n}_bone_{i}")), Reach = 1.37f + n, Softness = 0.41f });
        for (var n = 0; full.Sockets!.Count < 8; n++)
        {
            var own = PartTemplates.SocketOn($"j_own_socket_bone_{n}", $"Own socket number {n}");
            own.Offset = new Vector3(0.0111f * n, -0.0222f, 0.0333f);
            full.Sockets.Add(own);
        }

        for (var n = 0; full.Hands!.Count < 4; n++)
            full.Hands.Add(new HandSetup { Name = $"Own hand number {n}", Upper = $"j_own_upper_{n}", Lower = $"j_own_lower_{n}", End = $"j_own_end_{n}", Grip = $"j_own_grip_{n}", Offset = new Vector3(0.01f, 0.02f * n, -0.03f) });

        var room = MailboxStore.DefaultBox.MaxBytes;
        var (sizeNew, sizeEverything, sizeFull) = (Sealed(CharacterSetup.CreateDefault("Someone")), Sealed(everything), Sealed(full));
        t.Check($"box: a new setup fits the mailbox ({sizeNew} of {room} bytes)", sizeNew < room);
        t.Check($"box: so does every ready-made part with its spot moved ({sizeEverything} bytes)", sizeEverything < room);
        t.Check($"box: and that with as many own parts on top as there is room for in the windows ({sizeFull} bytes)", full.Plugs.Count == 4 && full.Sockets.Count == 8 && full.Hands.Count == 4 && sizeFull < room);

        var device = Device();
        t.Check("token: one per box, per computer", PairCrypto.WriteToken(device, boxA) != PairCrypto.WriteToken(device, boxM)
                                                    && PairCrypto.WriteToken(device, boxA) != PairCrypto.WriteToken(Device(), boxA)
                                                    && MailboxStore.IsToken(PairCrypto.WriteToken(device, boxA)));
    }

    /// <summary> Two plugins pair. Returns the secret they agreed on. </summary>
    private static byte[]? Pair(IMailbox box, string one, string two, out string[] words)
    {
        var a = new PairingSession(box, DeviceOf(one), one, two, "two", "World");
        var b = new PairingSession(box, DeviceOf(two), two, one, "one", "World");
        using var stopA = new CancellationTokenSource();
        using var stopB = new CancellationTokenSource();
        var runA = a.RunAsync(stopA.Token);
        var runB = b.RunAsync(stopB.Token);
        Wait(() => a.Stage == PairingStage.Compare && b.Stage == PairingStage.Compare);
        words = a.Words;
        var secret = a.Stage == PairingStage.Compare && b.Stage == PairingStage.Compare && a.Secret!.SequenceEqual(b.Secret!) ? a.Secret : null;
        a.Confirm();
        b.Confirm();
        stopA.Cancel();
        stopB.Cancel();
        Task.WaitAll(runA, runB);
        return secret;
    }

    private static void Handshake(T t)
    {
        var box = new MemoryMailbox();
        var a = new PairingSession(box, DeviceOf(Aria), Aria, Mira, "Mira Sol", "Twintania");
        var b = new PairingSession(box, DeviceOf(Mira), Mira, Aria, "Aria Vale", "Phoenix");
        using var stopA = new CancellationTokenSource();
        using var stopB = new CancellationTokenSource();

        // One presses first and waits.
        var runA = a.RunAsync(stopA.Token);
        t.Check("pairing: the first one waits for the other", Wait(() => a.Stage == PairingStage.WaitingForThem) && a.Secret == null);
        var meet = PairCrypto.Meet(Aria, Mira);
        t.Check("pairing: only a promise is at the meeting place so far", box.Peek(MailKind.Meet, meet.PromiseMine) is { Length: 32 } && box.Peek(MailKind.Meet, meet.KeyMine) is { Length: 1 });

        // The other presses: both get to the words.
        var runB = b.RunAsync(stopB.Token);
        t.Check("pairing: both get to the words", Wait(() => a.Stage == PairingStage.Compare && b.Stage == PairingStage.Compare));
        t.Check("pairing: the same secret on both sides", a.Secret != null && b.Secret != null && a.Secret.SequenceEqual(b.Secret));
        t.Check($"pairing: the same three words ({string.Join(" ", a.Words)})", a.Words.Length == 3 && a.Words.SequenceEqual(b.Words));
        t.Check("pairing: nothing in the mailbox is the secret", !Contains(box, a.Secret!));

        // One says yes and leaves; the other can still say yes.
        a.Confirm();
        stopA.Cancel();
        runA.Wait();
        Thread.Sleep(120);
        t.Check("pairing: after one said yes the other still has the words", b.Stage == PairingStage.Compare && b.Problem.Length == 0);
        b.Confirm();
        stopB.Cancel();
        runB.Wait();
        t.Check("pairing: both leave the meeting place clean", box.Peek(MailKind.Meet, meet.PromiseMine) is { Length: 1 } && box.Peek(MailKind.Meet, meet.KeyMine) is { Length: 1 }
                                                              && box.Peek(MailKind.Meet, meet.PromiseTheirs) is { Length: 1 } && box.Peek(MailKind.Meet, meet.KeyTheirs) is { Length: 1 });

        // Pairing again right away works, and gives another secret.
        var first = a.Secret!;
        var again = Pair(box, Aria, Mira, out _);
        t.Check("pairing: doing it again right away works, with a new secret", again != null && !again.SequenceEqual(first));

        // From another computer the same two names are refused while the meeting place is still held.
        var elsewhere = new PairingSession(box, Device(), Aria, Mira, "Mira Sol", "Twintania");
        elsewhere.RunAsync(CancellationToken.None).Wait();
        t.Check("pairing: another computer cannot step in under the same name", elsewhere.Stage == PairingStage.Failed && elsewhere.Secret == null);

        // Two other people pairing at the same time do not get in the way.
        var other = Pair(box, Aria, Nym, out _);
        t.Check("pairing: another pair goes its own way", other != null && !other.SequenceEqual(again!));
    }

    private static bool Contains(MemoryMailbox box, byte[] needle)
    {
        var meet = PairCrypto.Meet(Aria, Mira);
        foreach (var address in new[] { meet.PromiseMine, meet.PromiseTheirs, meet.KeyMine, meet.KeyTheirs })
        {
            var data = box.Peek(MailKind.Meet, address) ?? [];
            for (var i = 0; i + needle.Length <= data.Length; i++)
            {
                if (data.AsSpan(i, needle.Length).SequenceEqual(needle))
                    return true;
            }
        }

        return false;
    }

    private static void HandshakeGoesWrong(T t)
    {
        // Nobody answers.
        PairingSession.Patience = TimeSpan.FromMilliseconds(250);
        var box = new MemoryMailbox();
        var alone = new PairingSession(box, Device(), Aria, Mira, "Mira Sol", "Twintania");
        alone.RunAsync(CancellationToken.None).Wait();
        t.Check("pairing, alone: gives up when the other never presses", alone.Stage == PairingStage.Failed && alone.Problem.Contains("did not press") && alone.Secret == null);

        // The mailbox cannot be reached.
        var dead = new MemoryMailbox { Reachable = false };
        var offline = new PairingSession(dead, Device(), Aria, Mira, "Mira Sol", "Twintania");
        offline.RunAsync(CancellationToken.None).Wait();
        t.Check("pairing, no mailbox: says so", offline.Stage == PairingStage.Failed && offline.Problem.Contains("cannot be reached"));
        PairingSession.Patience = TimeSpan.FromSeconds(8);

        // Somebody else already holds this character's promise box for this meeting.
        var taken = new MemoryMailbox();
        var meet = PairCrypto.Meet(Aria, Mira);
        taken.Plant(MailKind.Meet, meet.PromiseMine, new byte[32]);
        var blocked = new PairingSession(taken, Device(), Aria, Mira, "Mira Sol", "Twintania");
        blocked.RunAsync(CancellationToken.None).Wait();
        t.Check("pairing, name taken: refuses instead of pairing with whoever sits there", blocked.Stage == PairingStage.Failed && blocked.Problem.Contains("Somebody else"));

        // The other one walks away while the words are up.
        var shared = new MemoryMailbox();
        var a = new PairingSession(shared, Device(), Aria, Mira, "Mira Sol", "Twintania");
        var b = new PairingSession(shared, Device(), Mira, Aria, "Aria Vale", "Phoenix");
        using var stopB = new CancellationTokenSource();
        var runA = a.RunAsync(CancellationToken.None);
        var runB = b.RunAsync(stopB.Token);
        Wait(() => a.Stage == PairingStage.Compare && b.Stage == PairingStage.Compare);
        stopB.Cancel();
        runB.Wait();
        t.Check("pairing, walked away: the one left behind is told", Wait(() => a.Stage == PairingStage.Failed) && a.Problem.Contains("cancelled or started again"));
        runA.Wait();

        // The other one starts over while the words are up: the old words must not be trusted.
        var a2 = new PairingSession(shared, Device(), Aria, Mira, "Mira Sol", "Twintania");
        var deviceB = Device();
        var b2 = new PairingSession(shared, deviceB, Mira, Aria, "Aria Vale", "Phoenix");
        using var stopB2 = new CancellationTokenSource();
        var runA2 = a2.RunAsync(CancellationToken.None);
        var runB2 = b2.RunAsync(stopB2.Token);
        Wait(() => a2.Stage == PairingStage.Compare && b2.Stage == PairingStage.Compare);
        var b3 = new PairingSession(shared, deviceB, Mira, Aria, "Aria Vale", "Phoenix");
        using var stopB3 = new CancellationTokenSource();
        var runB3 = b3.RunAsync(stopB3.Token);
        t.Check("pairing, started over: the words that were up are withdrawn", Wait(() => a2.Stage == PairingStage.Failed));
        stopB2.Cancel();
        stopB3.Cancel();
        Task.WaitAll(runA2, runB2, runB3);
    }

    private static void SomebodyInTheMiddle(T t)
    {
        var meet = PairCrypto.Meet(Aria, Mira);

        // A mailbox that hands out its own key in place of the real one, after the promises were made.
        using var thief = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var forged = thief.ExportSubjectPublicKeyInfo().Concat(RandomNumberGenerator.GetBytes(16)).ToArray();
        var swapping = new MemoryMailbox
        {
            OnRead = (kind, address, data) => kind == MailKind.Meet && data.Length == forged.Length && (address == meet.KeyMine || address == meet.KeyTheirs) ? forged : data,
        };
        var a = new PairingSession(swapping, Device(), Aria, Mira, "Mira Sol", "Twintania");
        var b = new PairingSession(swapping, Device(), Mira, Aria, "Aria Vale", "Phoenix");
        Task.WaitAll(a.RunAsync(CancellationToken.None), b.RunAsync(CancellationToken.None));
        t.Check("in the middle, swapped key: both sides notice and stop", a.Stage == PairingStage.Failed && b.Stage == PairingStage.Failed
                                                                          && a.Problem.Contains("not the one that was promised") && a.Secret == null && b.Secret == null);

        // A mailbox that plays each side against itself from the start: its own promise and its own key to both.
        // Each side then holds a secret shared with the mailbox, not with the other. The words give it away.
        using var middleKey = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var middlePublic = middleKey.ExportSubjectPublicKeyInfo();
        var middleNonce = RandomNumberGenerator.GetBytes(16);
        var middlePromise = PairCrypto.Promise(middlePublic, middleNonce);
        var middleReveal = middlePublic.Concat(middleNonce).ToArray();
        var playing = new MemoryMailbox
        {
            OnRead = (kind, _, data) => kind != MailKind.Meet ? data : data.Length == 32 ? middlePromise : data.Length == middleReveal.Length ? middleReveal : data,
        };
        var a2 = new PairingSession(playing, Device(), Aria, Mira, "Mira Sol", "Twintania");
        var b2 = new PairingSession(playing, Device(), Mira, Aria, "Aria Vale", "Phoenix");
        using var stop = new CancellationTokenSource();
        var runs = new[] { a2.RunAsync(stop.Token), b2.RunAsync(stop.Token) };
        var both = Wait(() => a2.Stage == PairingStage.Compare && b2.Stage == PairingStage.Compare);
        t.Check("in the middle, from the start: both sides do get words", both);
        t.Check($"in the middle, from the start: but not the same words ({string.Join(" ", a2.Words)} / {string.Join(" ", b2.Words)})",
            both && !a2.Words.SequenceEqual(b2.Words) && !a2.Secret!.SequenceEqual(b2.Secret!));
        stop.Cancel();
        Task.WaitAll(runs);

        // The words cannot be steered: over many tries the mailbox never gets the two sides to match.
        var matches = 0;
        for (var k = 0; k < 400; k++)
        {
            using var keyA = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
            using var keyB = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
            var (pubA, pubB) = (keyA.ExportSubjectPublicKeyInfo(), keyB.ExportSubjectPublicKeyInfo());
            var (nA, nB) = (RandomNumberGenerator.GetBytes(16), RandomNumberGenerator.GetBytes(16));
            var (_, wordsA) = PairCrypto.Agree(keyA, pubA, nA, middlePublic, middleNonce, Aria, Mira);
            var (_, wordsB) = PairCrypto.Agree(keyB, pubB, nB, middlePublic, middleNonce, Mira, Aria);
            if (wordsA.SequenceEqual(wordsB))
                matches++;
        }

        t.Check($"in the middle: 400 attempts, the words matched {matches} times", matches == 0);
    }

    private sealed class Clock
    {
        public long Now = 1_000_000;

        public long Read() => Now;

        public void Pass(TimeSpan time) => Now += (long)time.TotalMilliseconds;
    }

    private static PairLink Link(string identity, byte[] secret) => new() { Identity = identity, Name = identity.Split('@')[0], World = "World", Secret = Convert.ToBase64String(secret) };

    private static void Setups(T t)
    {
        var box = new MemoryMailbox();
        var secret = Pair(box, Aria, Mira, out _)!;
        var clock = new Clock();
        var aria = new PairSync(box, clock.Read, clock.Read);
        var mira = new PairSync(box, clock.Read, clock.Read);
        var toMira = Link(Mira, secret);
        var toAria = Link(Aria, secret);
        var (deviceA, deviceM) = (Device(), Device());

        void Round(string ariaSetup, string miraSetup, bool together)
        {
            aria.Update(Aria, ariaSetup, [toMira], deviceA, together ? [Mira] : []);
            mira.Update(Mira, miraSetup, [toAria], deviceM, together ? [Aria] : []);
            aria.StepAsync(CancellationToken.None).Wait();
            mira.StepAsync(CancellationToken.None).Wait();
        }

        // Apart: each writes its own box, nobody reads.
        var readsBefore = box.Reads;
        Round(SetupA, SetupB, together: false);
        t.Check("setups: each side has written its box", aria.StatusOf(Mira).Published && mira.StatusOf(Aria).Published && aria.Reachable == true);
        t.Check("setups: nobody looks into a box while the other is not nearby", box.Reads == readsBefore && aria.ReceivedOf(Mira) == null);
        t.Check("setups: what lies in the mailbox is not readable", !Readable(box.Peek(MailKind.Box, PairCrypto.BoxAddress(secret, Aria))!, SetupA));

        // Together: each gets the other's.
        Round(SetupA, SetupB, together: true);
        t.Check("setups: nearby, each gets the other's setup", aria.ReceivedOf(Mira) == SetupB && mira.ReceivedOf(Aria) == SetupA);

        // Right after pairing the other side may not have written yet: looked for a little more often, for a minute.
        var early = new MemoryMailbox();
        var earlyClock = new Clock();
        var lonely = new PairSync(early, earlyClock.Read, earlyClock.Read);
        var looks = 0;
        for (var second = 0; second < 180; second++)
        {
            lonely.Update(Aria, SetupA, [toMira], deviceA, [Mira]);
            var before = early.Reads;
            lonely.StepAsync(CancellationToken.None).Wait();
            looks += early.Reads - before;
            earlyClock.Pass(TimeSpan.FromSeconds(1));
        }

        t.Check($"setups: an empty box is looked into more often at first, then at the usual pace ({looks} looks in three minutes)", looks is >= 16 and <= 20);

        // Nothing changes: nothing is sent, and looking again waits its turn.
        var (puts, reads) = (box.Puts, box.Reads);
        for (var k = 0; k < 20; k++)
            Round(SetupA, SetupB, together: true);
        t.Check($"setups: twenty quiet rounds cost nothing ({box.Puts - puts} writes, {box.Reads - reads} reads)", box.Puts == puts && box.Reads == reads);

        clock.Pass(PairSync.FetchEvery + TimeSpan.FromSeconds(1));
        Round(SetupA, SetupB, together: true);
        t.Check("setups: after a while each looks again, once", box.Reads == reads + 2 && box.Puts == puts && aria.ReceivedOf(Mira) == SetupB);

        // A change travels.
        Round("ENT1:changed", SetupB, together: true);
        clock.Pass(PairSync.FetchEvery + TimeSpan.FromSeconds(1));
        Round("ENT1:changed", SetupB, together: true);
        t.Check("setups: a change arrives at the next look", mira.ReceivedOf(Aria) == "ENT1:changed");

        // Sharing switched off for this pair: they are told to drop it.
        toMira.Share = false;
        Round("ENT1:changed", SetupB, together: true);
        clock.Pass(PairSync.FetchEvery + TimeSpan.FromSeconds(1));
        Round("ENT1:changed", SetupB, together: true);
        t.Check("setups: sharing off reaches the other side as an empty setup", mira.ReceivedOf(Aria) == string.Empty && aria.ReceivedOf(Mira) == SetupB);
        toMira.Share = true;

        // Boxes are written again now and then so they do not run out.
        puts = box.Puts;
        clock.Pass(PairSync.RepublishEvery + TimeSpan.FromSeconds(1));
        Round("ENT1:changed", SetupB, together: false);
        t.Check("setups: boxes are kept alive", box.Puts == puts + 2);

        // Walking off and coming back: looked into at once, without waiting for the turn.
        Round("ENT1:back", SetupB, together: false);
        reads = box.Reads;
        Round("ENT1:back", SetupB, together: true);
        t.Check("setups: on meeting again the box is looked into at once", box.Reads == reads + 2 && mira.ReceivedOf(Aria) == "ENT1:back");

        // Unpaired: forgotten.
        mira.Update(Mira, SetupB, [], deviceM, [Aria]);
        t.Check("setups: removing a pair forgets what they sent", mira.ReceivedOf(Aria) == null && mira.StatusOf(Aria) == PairStatus.Nothing);

        // Somebody paired with one of them cannot see the other pair's boxes.
        var other = Pair(box, Aria, Nym, out _)!;
        var nym = new PairSync(box, clock.Read, clock.Read);
        nym.Update(Nym, "ENT1:nym", [Link(Aria, other)], Device(), [Aria]);
        nym.StepAsync(CancellationToken.None).Wait();
        t.Check("setups: a third person gets nothing meant for another pair", nym.ReceivedOf(Aria) == null);
        t.Check("setups: and could not open it with their own secret",
            !PairCrypto.TryOpen(other, Aria, PairCrypto.BoxAddress(secret, Aria), box.Peek(MailKind.Box, PairCrypto.BoxAddress(secret, Aria))!, out _));
    }

    /// <summary> Pairs being removed, the user changing areas, and the user logging in on another character. </summary>
    private static void ComingAndGoing(T t)
    {
        var box = new MemoryMailbox();
        var secret = Pair(box, Aria, Mira, out _)!;
        var clock = new Clock();
        var aria = new PairSync(box, clock.Read, clock.Read);
        var mira = new PairSync(box, clock.Read, clock.Read);
        var (deviceA, deviceM) = (Device(), Device());
        var toMira = Link(Mira, secret);
        toMira.Mine = Aria;
        var toAria = Link(Aria, secret);
        toAria.Mine = Mira;

        void Meet(IReadOnlyList<PairLink> ariaPairs, string ariaIs = Aria)
        {
            clock.Pass(PairSync.FetchEvery + TimeSpan.FromSeconds(1));
            aria.Update(ariaIs, SetupA, ariaPairs, deviceA, ariaIs == Aria ? [Mira] : []);
            mira.Update(Mira, SetupB, [toAria], deviceM, [Aria]);
            aria.StepAsync(CancellationToken.None).Wait();
            mira.StepAsync(CancellationToken.None).Wait();
        }

        Meet([toMira]);
        Meet([toMira]);
        t.Check("coming and going: first, both have each other's setup", aria.ReceivedOf(Mira) == SetupB && mira.ReceivedOf(Aria) == SetupA);

        // Between two areas nobody is logged in for a moment. Nothing is written again because of it.
        var puts = box.Puts;
        Meet([toMira], ariaIs: string.Empty);
        Meet([toMira]);
        t.Check("coming and going: changing areas writes nothing again and forgets nothing", box.Puts == puts && aria.ReceivedOf(Mira) == SetupB && aria.GoodbyesWaiting == 0);

        // The user logs in on another character: this pair is not that character's.
        puts = box.Puts;
        Meet([toMira], ariaIs: Nym);
        t.Check("coming and going: on another character the pair is left alone", box.Puts == puts && aria.ReceivedOf(Mira) == null && aria.GoodbyesWaiting == 0);
        t.Check("coming and going: and the pair still has what was sent before", mira.ReceivedOf(Aria) == SetupA);
        Meet([toMira]);
        Meet([toMira]);
        t.Check("coming and going: back on the first character it carries on", aria.ReceivedOf(Mira) == SetupB && mira.ReceivedOf(Aria) == SetupA);

        // The user removes the pair: their box is emptied as a last word, and they stop using the setup.
        Meet([]);
        t.Check("coming and going: removing a pair leaves a last word in their box", aria.GoodbyesWaiting == 0);
        Meet([]);
        t.Check("coming and going: so the other side stops using the setup", mira.ReceivedOf(Aria) == string.Empty);
        puts = box.Puts;
        Meet([]);
        t.Check("coming and going: the last word is said once", box.Puts == puts);

        // Pairing again gives a new secret and new boxes: the setup goes into the new one at once, and the old one is emptied.
        var renewed = Pair(box, Aria, Mira, out _)!;
        var toMiraAgain = Link(Mira, renewed);
        toMiraAgain.Mine = Aria;
        var toAriaAgain = Link(Aria, renewed);
        toAriaAgain.Mine = Mira;
        aria.Update(Aria, SetupA, [toMira], deviceA, [Mira]);
        aria.StepAsync(CancellationToken.None).Wait();
        aria.Update(Aria, SetupA, [toMiraAgain], deviceA, [Mira]);
        aria.StepAsync(CancellationToken.None).Wait();
        mira.Update(Mira, SetupB, [toAriaAgain], deviceM, [Aria]);
        mira.StepAsync(CancellationToken.None).Wait();
        mira.StepAsync(CancellationToken.None).Wait();
        t.Check("coming and going: after pairing again the setup is in the new box at once", mira.ReceivedOf(Aria) == SetupA);
        t.Check("coming and going: and the old box was emptied", aria.GoodbyesWaiting == 0
            && PairCrypto.TryOpen(secret, Aria, PairCrypto.BoxAddress(secret, Aria), box.Peek(MailKind.Box, PairCrypto.BoxAddress(secret, Aria))!, out var last) && last.Setup.Length == 0);

        // With the mailbox away the last word waits, and is said when it is back.
        var other = Pair(box, Aria, Nym, out _)!;
        var toNym = Link(Nym, other);
        toNym.Mine = Aria;
        var nym = new PairSync(box, clock.Read, clock.Read);
        var toAriaFromNym = Link(Aria, other);
        aria.Update(Aria, SetupA, [toNym], deviceA, []);
        aria.StepAsync(CancellationToken.None).Wait();
        box.Reachable = false;
        aria.Update(Aria, SetupA, [], deviceA, []);
        aria.StepAsync(CancellationToken.None).Wait();
        t.Check("coming and going: with the mailbox away the last word waits", aria.GoodbyesWaiting == 1);
        box.Reachable = true;
        clock.Pass(PairSync.RetryAfter + TimeSpan.FromSeconds(1));
        aria.StepAsync(CancellationToken.None).Wait();
        nym.Update(Nym, "ENT1:nym", [toAriaFromNym], Device(), [Aria]);
        nym.StepAsync(CancellationToken.None).Wait();
        t.Check("coming and going: and is said once it is back", aria.GoodbyesWaiting == 0 && nym.ReceivedOf(Aria) == string.Empty);
    }

    private static bool Readable(byte[] blob, string text)
    {
        var needle = System.Text.Encoding.UTF8.GetBytes(text);
        for (var i = 0; i + needle.Length <= blob.Length; i++)
        {
            if (blob.AsSpan(i, needle.Length).SequenceEqual(needle))
                return true;
        }

        return false;
    }

    private static void SetupsGoWrong(T t)
    {
        var box = new MemoryMailbox();
        var secret = Pair(box, Aria, Mira, out _)!;
        var clock = new Clock();
        var aria = new PairSync(box, clock.Read, clock.Read);
        var mira = new PairSync(box, clock.Read, clock.Read);
        var (deviceA, deviceM) = (Device(), Device());
        var ariaBox = PairCrypto.BoxAddress(secret, Aria);

        void Round(string ariaSetup)
        {
            aria.Update(Aria, ariaSetup, [Link(Mira, secret)], deviceA, [Mira]);
            mira.Update(Mira, SetupB, [Link(Aria, secret)], deviceM, [Aria]);
            aria.StepAsync(CancellationToken.None).Wait();
            mira.StepAsync(CancellationToken.None).Wait();
            clock.Pass(PairSync.FetchEvery + TimeSpan.FromSeconds(1));
        }

        Round(SetupA);
        Round(SetupA);
        var old = box.Peek(MailKind.Box, ariaBox)!;
        t.Check("faults: first, it works", mira.ReceivedOf(Aria) == SetupA);

        // The mailbox plays an old box back.
        clock.Pass(TimeSpan.FromMinutes(1));
        Round("ENT1:newer");
        Round("ENT1:newer");
        t.Check("faults: the newer setup arrived", mira.ReceivedOf(Aria) == "ENT1:newer");
        box.Plant(MailKind.Box, ariaBox, old, PairCrypto.WriteToken(deviceA, ariaBox));
        Round("ENT1:newer");
        t.Check("faults: an old box played back is not taken for news", mira.ReceivedOf(Aria) == "ENT1:newer");

        // The mailbox changes a box.
        Round("ENT1:third");
        var bent = (byte[])box.Peek(MailKind.Box, ariaBox)!.Clone();
        bent[^5] ^= 4;
        box.Plant(MailKind.Box, ariaBox, bent, PairCrypto.WriteToken(deviceA, ariaBox));
        Round("ENT1:third");
        t.Check("faults: a changed box is refused, and what was there stays", mira.ReceivedOf(Aria) is "ENT1:newer" or "ENT1:third" && mira.StatusOf(Aria).Problem.Contains("could not be opened"));

        // The mailbox goes away and comes back.
        box.Reachable = false;
        Round("ENT1:while-away");
        t.Check("faults: with the mailbox gone, what was received stays in use", mira.Reachable == false && mira.ReceivedOf(Aria) != null);
        box.Reachable = true;
        clock.Pass(PairSync.RetryAfter + TimeSpan.FromSeconds(1));
        Round("ENT1:while-away");
        Round("ENT1:while-away");
        t.Check("faults: once it is back, the setup made meanwhile arrives", mira.Reachable == true && mira.ReceivedOf(Aria) == "ENT1:while-away" && mira.StatusOf(Aria).Problem.Length == 0);

        // The box disappears (it ran out): the setup goes with it.
        box.Remove(MailKind.Box, ariaBox);
        aria.Update(Aria, "ENT1:while-away", [], deviceA, []);
        mira.Update(Mira, SetupB, [Link(Aria, secret)], deviceM, [Aria]);
        mira.StepAsync(CancellationToken.None).Wait();
        t.Check("faults: a box that ran out takes its setup with it", mira.ReceivedOf(Aria) == null);

        // Another computer holds the box (same pair copied elsewhere): said plainly, nothing breaks.
        var squat = new MemoryMailbox();
        squat.Plant(MailKind.Box, ariaBox, [1, 2, 3]);
        var held = new PairSync(squat, clock.Read, clock.Read);
        held.Update(Aria, SetupA, [Link(Mira, secret)], deviceA, []);
        held.StepAsync(CancellationToken.None).Wait();
        t.Check("faults: a box held by somebody else is reported", !held.StatusOf(Mira).Published && held.StatusOf(Mira).Problem.Contains("held by another computer"));

        // Not logged in: nothing at all is sent.
        var quiet = new MemoryMailbox();
        var nobody = new PairSync(quiet, clock.Read, clock.Read);
        nobody.Update(string.Empty, SetupA, [Link(Mira, secret)], deviceA, [Mira]);
        nobody.StepAsync(CancellationToken.None).Wait();
        t.Check("faults: while nobody is logged in nothing is sent", quiet.Puts == 0 && quiet.Reads == 0);

        // A saved pair whose secret is damaged is skipped.
        var broken = new PairSync(quiet, clock.Read, clock.Read);
        broken.Update(Aria, SetupA, [new PairLink { Identity = Mira, Secret = "not base64!" }], deviceA, [Mira]);
        broken.StepAsync(CancellationToken.None).Wait();
        t.Check("faults: a pair with a damaged secret is left alone", quiet.Puts == 0 && quiet.Reads == 0);
    }

    private static void ServerRules(T t)
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
        var store = new MailboxStore(() => now, new BoxLimits(64, TimeSpan.FromMinutes(3), 3), new BoxLimits(128, TimeSpan.FromDays(30), 3));
        const string id = "0123456789abcdef0123456789abcdef";
        const string mine = "token-of-the-first-writer";
        const string theirs = "token-of-somebody-else!!";

        t.Check("server: stores a box", store.Put(BoxKind.Box, id, [1, 2, 3], mine, out var tag) == PutOutcome.Stored && tag.Length == 16);
        t.Check("server: hands it back", store.TryGet(BoxKind.Box, id, out var data, out var sameTag) && data.SequenceEqual(new byte[] { 1, 2, 3 }) && sameTag == tag);
        t.Check("server: the two sorts of box are separate", !store.TryGet(BoxKind.Meet, id, out _, out _));
        t.Check("server: only the first writer may write it again", store.Put(BoxKind.Box, id, [9], theirs, out _) == PutOutcome.NotYours
                                                                    && store.Put(BoxKind.Box, id, [4, 5], mine, out var newTag) == PutOutcome.Stored && newTag != tag);
        t.Check("server: too much is refused", store.Put(BoxKind.Box, id, new byte[129], mine, out _) == PutOutcome.TooLarge && store.Put(BoxKind.Meet, id, new byte[65], mine, out _) == PutOutcome.TooLarge);
        t.Check("server: an address that is no address is refused", store.Put(BoxKind.Box, "nope", [1], mine, out _) == PutOutcome.Invalid
                                                                    && store.Put(BoxKind.Box, id.ToUpperInvariant(), [1], mine, out _) == PutOutcome.Invalid
                                                                    && store.Put(BoxKind.Box, "../../etc/passwd0123456789abcdef", [1], mine, out _) == PutOutcome.Invalid);
        t.Check("server: a token that is too short, or nothing to store, is refused", store.Put(BoxKind.Box, id, [1], "short", out _) == PutOutcome.Invalid && store.Put(BoxKind.Box, id, [], mine, out _) == PutOutcome.Invalid);

        // Full is full, until something runs out.
        store.Put(BoxKind.Box, "11111111111111111111111111111111", [1], mine, out _);
        store.Put(BoxKind.Box, "22222222222222222222222222222222", [1], mine, out _);
        t.Check("server: full is full", store.Put(BoxKind.Box, "33333333333333333333333333333333", [1], mine, out _) == PutOutcome.Full && store.Count(BoxKind.Box) == 3);

        // Meeting boxes last minutes; after that anybody may use the address.
        store.Put(BoxKind.Meet, id, [7], mine, out _);
        now = now.AddMinutes(2);
        t.Check("server: a meeting box is there for a few minutes", store.TryGet(BoxKind.Meet, id, out _, out _) && store.Put(BoxKind.Meet, id, [8], theirs, out _) == PutOutcome.NotYours);
        now = now.AddMinutes(2);
        t.Check("server: then it is gone, and the address is free", !store.TryGet(BoxKind.Meet, id, out _, out _) && store.Put(BoxKind.Meet, id, [8], theirs, out _) == PutOutcome.Stored);

        // Setup boxes last a month.
        now = now.AddDays(29);
        t.Check("server: a setup box is still there after 29 days", store.TryGet(BoxKind.Box, id, out _, out _));
        now = now.AddDays(2);
        t.Check("server: and gone after a month", !store.TryGet(BoxKind.Box, id, out _, out _));
        t.Check("server: tidying up removes what ran out", store.Sweep() >= 3 && store.Count(BoxKind.Box) == 0);
        t.Check("server: which makes room again", store.Put(BoxKind.Box, "33333333333333333333333333333333", [1], mine, out _) == PutOutcome.Stored);

        // Kept across a restart.
        var file = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"entwine-boxes-{Guid.NewGuid():N}.bin");
        try
        {
            store.Put(BoxKind.Box, id, [5, 6, 7], mine, out _);
            store.Save(file);
            var after = new MailboxStore(() => now, null, new BoxLimits(128, TimeSpan.FromDays(30), 3));
            t.Check("server: boxes survive a restart", after.Load(file) == 2 && after.TryGet(BoxKind.Box, id, out var kept, out _) && kept.SequenceEqual(new byte[] { 5, 6, 7 }));
            t.Check("server: and so does who may write them", after.Put(BoxKind.Box, id, [1], theirs, out _) == PutOutcome.NotYours && after.Put(BoxKind.Box, id, [1], mine, out _) == PutOutcome.Stored);
            System.IO.File.WriteAllBytes(file, [1, 2, 3, 4, 5]);
            t.Check("server: a damaged file is ignored", new MailboxStore().Load(file) == 0);
        }
        finally
        {
            System.IO.File.Delete(file);
        }
    }

    private static void ThroughTheRealServer(T t)
    {
        t.Check("address: https is taken", HttpMailbox.TryParseAddress("https://relay.example.org", out var https) && https.ToString() == "https://relay.example.org/");
        t.Check("address: plain http only on this computer", !HttpMailbox.TryParseAddress("http://relay.example.org", out _) && HttpMailbox.TryParseAddress("http://127.0.0.1:5000/", out _)
                                                             && HttpMailbox.TryParseAddress("http://localhost:5000", out _));
        t.Check("address: nonsense is refused", !HttpMailbox.TryParseAddress("relay", out _) && !HttpMailbox.TryParseAddress("", out _) && !HttpMailbox.TryParseAddress("ftp://x", out _)
                                                && !HttpMailbox.TryParseAddress("https://user:pw@x.org", out _) && !HttpMailbox.TryParseAddress("https://x.org/?a=b", out _));
        t.Check("address: the default is one", HttpMailbox.TryParseAddress(HttpMailbox.DefaultAddress, out _));

        // The real server, on this computer, on a port of its own choosing.
        var app = RelayApp.Build(["--urls", "http://127.0.0.1:0"]);
        app.StartAsync().Wait();
        try
        {
            var url = app.Urls.First();
            HttpMailbox.TryParseAddress(url, out var address);
            using var one = new HttpMailbox(address, "test");
            using var two = new HttpMailbox(address, "test");

            // Pair through it.
            var a = new PairingSession(one, Device(), Aria, Mira, "Mira Sol", "Twintania");
            var b = new PairingSession(two, Device(), Mira, Aria, "Aria Vale", "Phoenix");
            using var stop = new CancellationTokenSource();
            var runs = new[] { a.RunAsync(stop.Token), b.RunAsync(stop.Token) };
            var paired = Wait(() => a.Stage == PairingStage.Compare && b.Stage == PairingStage.Compare, 8000);
            t.Check($"real server: two plugins pair through it ({string.Join(" ", a.Words)})", paired && a.Words.SequenceEqual(b.Words) && a.Secret!.SequenceEqual(b.Secret!));
            a.Confirm();
            b.Confirm();
            stop.Cancel();
            Task.WaitAll(runs);
            var secret = a.Secret!;

            // Setups through it.
            var aria = new PairSync(one);
            var mira = new PairSync(two);
            aria.Update(Aria, SetupA, [Link(Mira, secret)], Device(), [Mira]);
            mira.Update(Mira, SetupB, [Link(Aria, secret)], Device(), [Aria]);
            aria.StepAsync(CancellationToken.None).Wait();
            mira.StepAsync(CancellationToken.None).Wait();
            PairSync.FetchEvery = TimeSpan.Zero;
            aria.StepAsync(CancellationToken.None).Wait();
            mira.StepAsync(CancellationToken.None).Wait();
            t.Check("real server: each gets the other's setup", aria.ReceivedOf(Mira) == SetupB && mira.ReceivedOf(Aria) == SetupA && aria.Reachable == true);

            // Asking again for a box that has not changed costs no data.
            var boxAddress = PairCrypto.BoxAddress(secret, Aria);
            var first = two.ReadAsync(MailKind.Box, [boxAddress], null, CancellationToken.None).Result!;
            var again = two.ReadAsync(MailKind.Box, [boxAddress], new Dictionary<string, string> { [boxAddress] = first.Found[boxAddress].Tag }, CancellationToken.None).Result!;
            t.Check("real server: an unchanged box is answered with 'same'", first.Found.Count == 1 && again.Found.Count == 0 && again.Same.Contains(boxAddress));
            t.Check("real server: a box that does not exist is simply not there", two.ReadAsync(MailKind.Box, ["ffffffffffffffffffffffffffffffff"], null, CancellationToken.None).Result is { Found.Count: 0, Same.Count: 0 });

            // Its rules, seen from outside.
            t.Check("real server: somebody else cannot write a box that is taken", two.PutAsync(MailKind.Box, boxAddress, [1, 2, 3], "token-of-somebody-else!!", CancellationToken.None).Result == PutResult.NotYours);
            t.Check("real server: too much is refused", one.PutAsync(MailKind.Box, "abcdefabcdefabcdefabcdefabcdefab", new byte[5000], "token-of-the-first-writer", CancellationToken.None).Result == PutResult.Refused);
            t.Check("real server: a bad address is refused", one.PutAsync(MailKind.Box, "not-an-address", [1], "token-of-the-first-writer", CancellationToken.None).Result == PutResult.Refused);
            t.Check("real server: so is reading too many boxes at once",
                two.ReadAsync(MailKind.Box, Enumerable.Range(0, 65).Select(i => i.ToString("x32")).ToList(), null, CancellationToken.None).Result == null);

            // Hammering it gets the door shut for a moment.
            var shut = false;
            for (var k = 0; k < 140 && !shut; k++)
                shut = two.ReadAsync(MailKind.Box, [boxAddress], null, CancellationToken.None).Result == null;
            t.Check("real server: a caller who hammers it is told to wait", shut);
        }
        finally
        {
            PairSync.FetchEvery = TimeSpan.FromSeconds(20);
            app.StopAsync().Wait();
        }

        // And with no server at all.
        HttpMailbox.TryParseAddress("http://127.0.0.1:9", out var nowhere);
        using var lost = new HttpMailbox(nowhere, "test");
        t.Check("no server: writing says unreachable", lost.PutAsync(MailKind.Box, "abcdefabcdefabcdefabcdefabcdefab", [1], "token-of-the-first-writer", CancellationToken.None).Result == PutResult.Unreachable);
        t.Check("no server: reading says unreachable", lost.ReadAsync(MailKind.Box, ["abcdefabcdefabcdefabcdefabcdefab"], null, CancellationToken.None).Result == null);
    }
}
