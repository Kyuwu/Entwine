using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Entwine.Deform;
using Entwine.Pairing;
using Entwine.Relay;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Logging;

namespace Entwine.Tests;

/// <summary>
/// Entwine's own pairing: the arithmetic, two plugins pairing through a mailbox, setups travelling between them,
/// people and mailboxes that misbehave, the mailbox server's own rules, one round through the real server, and a
/// server that is no proper mailbox at all.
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

        // The little waits that are there for real people and a real mailbox: off, except where they are what is tried.
        var real = (PairSync.SettleFor, PairSync.SettleAtMost, PairSync.AwaySettleFor, PairSync.AwayGap, PairSync.HoldFor, PairSync.FetchRetryAfter, PairSync.FetchEvery);
        PairSync.SettleFor = PairSync.AwaySettleFor = PairSync.AwayGap = PairSync.HoldFor = PairSync.FetchRetryAfter = TimeSpan.Zero;
        PairSync.FetchEvery = TimeSpan.FromSeconds(20);

        Words(t);
        Arithmetic(t);
        Handshake(t);
        HandshakeGoesWrong(t);
        Requests(t);
        BeingFound(t);
        SomebodyInTheMiddle(t);
        Setups(t);
        ComingAndGoing(t);
        SetupsGoWrong(t);
        ServerRules(t);
        ThroughTheRealServer(t);
        Hostile(t);

        (PairSync.SettleFor, PairSync.SettleAtMost, PairSync.AwaySettleFor, PairSync.AwayGap, PairSync.HoldFor, PairSync.FetchRetryAfter, PairSync.FetchEvery) = real;
        Quickly(t);
        HeldByTheRealServer(t);
        (PairSync.SettleFor, PairSync.SettleAtMost, PairSync.AwaySettleFor, PairSync.AwayGap, PairSync.HoldFor, PairSync.FetchRetryAfter, PairSync.FetchEvery) = real;

        PairingSession.Pause = TimeSpan.FromSeconds(1.5);
        PairingSession.Patience = TimeSpan.FromMinutes(3);
    }

    private static byte[] Device() => RandomNumberGenerator.GetBytes(32);

    // One computer per character, as it is in the game: pairing again comes from the same one.
    private static readonly Dictionary<string, byte[]> Devices = new();

    private static byte[] DeviceOf(string identity) => Devices.TryGetValue(identity, out var device) ? device : Devices[identity] = Device();

    private static bool Wait(Func<bool> until, int milliseconds = 4000)
    {
        var waited = Stopwatch.StartNew();
        while (waited.ElapsedMilliseconds < milliseconds)
        {
            if (until())
                return true;
            Thread.Sleep(10);
        }

        return until();
    }

    /// <summary> Runs an attempt until it ends by itself, for four seconds at most. False when something escaped it. </summary>
    private static bool RunToEnd(PairingSession session)
    {
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(4));
        try
        {
            session.RunAsync(stop.Token).Wait();
            return true;
        }
        catch (AggregateException)
        {
            return false;
        }
    }

    private static void Words(T t)
    {
        t.Check("words: 64 of them, all different", PairWords.List.Length == 64 && PairWords.List.Distinct().Count() == 64);
        t.Check("words: short and plain", PairWords.List.All(word => word.Length is >= 4 and <= 8 && word.All(c => c is >= 'a' and <= 'z')));
        var words = PairWords.From([0x12, 0x34, 0x56, 0x78]);
        t.Check("words: three from the first three bytes, the same every time", words.Length == 3 && words.SequenceEqual(PairWords.From([0x12, 0x34, 0x56, 0x99])));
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

        // Worked out once outside the plugin: plugins of every version have to meet in the same place.
        t.Check("meet: the same four boxes as in every earlier version",
            a == new MeetAddresses("a1f6a6ad000d11f98c6769300f84b8d2", "d039d0f4eecab0a06695de19176a9ffc", "67ae7158a3088671f45299dd88789619", "ba3cff2e1448f0426519d1ce9c34e2a9"));
        t.Check("meet: a key with its nonce, and a promise, fit in a meeting box",
            PairCrypto.PublicKeyLength + PairCrypto.NonceLength <= MailboxStore.DefaultMeet.MaxBytes && PairCrypto.PromiseLength <= MailboxStore.DefaultMeet.MaxBytes);

        // Agreeing: both sides the same answer, anybody else a different one.
        using var keyA = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        using var keyB = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        using var keyC = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var (pubA, pubB, pubC) = (keyA.ExportSubjectPublicKeyInfo(), keyB.ExportSubjectPublicKeyInfo(), keyC.ExportSubjectPublicKeyInfo());
        var (nonceA, nonceB, nonceC) = (RandomNumberGenerator.GetBytes(16), RandomNumberGenerator.GetBytes(16), RandomNumberGenerator.GetBytes(16));
        t.Check("agree: a public key is 91 bytes", pubA.Length == PairCrypto.PublicKeyLength);

        var (secretA, wordsA) = PairCrypto.Agree(PairKey.Of(keyA), pubA, nonceA, pubB, nonceB, Aria, Mira);
        var (secretB, wordsB) = PairCrypto.Agree(PairKey.Of(keyB), pubB, nonceB, pubA, nonceA, Mira, Aria);
        t.Check("agree: both sides get the same secret", secretA.SequenceEqual(secretB) && secretA.Length == 32);
        t.Check("agree: and the same three words", wordsA.SequenceEqual(wordsB));

        var (secretAC, wordsAC) = PairCrypto.Agree(PairKey.Of(keyA), pubA, nonceA, pubC, nonceC, Aria, Mira);
        t.Check("agree: with somebody else's key the secret is another", !secretAC.SequenceEqual(secretA));
        var (secretOther, _) = PairCrypto.Agree(PairKey.Of(keyA), pubA, nonceA, pubB, nonceB, Aria, Nym);
        t.Check("agree: the same keys under other names give another secret", !secretOther.SequenceEqual(secretA));
        _ = wordsAC;
        t.Check("agree: only a key of the same sort is one to agree on, and not its own played back",
            PairCrypto.CanAgree(pubB, pubA) && !PairCrypto.CanAgree(pubA, pubA) && !PairCrypto.CanAgree(RandomNumberGenerator.GetBytes(PairCrypto.PublicKeyLength), pubA)
            && !PairCrypto.CanAgree(pubB[..^1], pubA));

        // The same arithmetic as in every earlier version, from two keys and nonces fixed here, worked out once outside
        // the plugin: plugins of different versions have to agree on the same secret and the same words.
        static ECDiffieHellman Known(string d, string x, string y) => ECDiffieHellman.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            D = Convert.FromHexString(d),
            Q = new ECPoint { X = Convert.FromHexString(x), Y = Convert.FromHexString(y) },
        });

        using var knownA = Known("3559cf303a541226d462851367d41be06699e4a98d9202ca6455f136bed842d1",
            "d1d9c79bd72d5e5d4814812a15bcc720ff56d4bfb9732839239ca7db1678cfe0", "a87f4e83b000a3face711ab1f8e66f69de93a9a86036a1b9b98401cb73b1c61b");
        using var knownB = Known("0e548d7e9d887102f00dad25dac09428669006ce3b9698a7e0100bcbf1c2f129",
            "912baa5c1f4d1238c3f6c6b380eb4ba7ead61a97e4db309072819bfae77a947f", "ad64829174fba6a414921d370f9a56b876663b655a1682bd439f7339fbdd1a18");
        var (knownPubA, knownPubB) = (knownA.ExportSubjectPublicKeyInfo(), knownB.ExportSubjectPublicKeyInfo());
        var (knownNonceA, knownNonceB) = (Convert.FromHexString("000102030405060708090a0b0c0d0e0f"), Convert.FromHexString("101112131415161718191a1b1c1d1e1f"));
        var (knownSecret, knownWords) = PairCrypto.Agree(PairKey.Of(knownA), knownPubA, knownNonceA, knownPubB, knownNonceB, Aria, Mira);
        var (knownSecretB, knownWordsB) = PairCrypto.Agree(PairKey.Of(knownB), knownPubB, knownNonceB, knownPubA, knownNonceA, Mira, Aria);
        t.Check($"agree: the same promise, secret and words as in every earlier version ({string.Join(" ", knownWords)})",
            Convert.ToHexStringLower(PairCrypto.Promise(knownPubA, knownNonceA)) == "ab97fb1a493a4a6174e89ce117ecff28b325784cb7169e43952dc342f9a63aa8"
            && Convert.ToHexStringLower(knownSecret) == "f031703505117e53b79bb9a315aa7b86a85ea674c7f31344d4b9f37bc9e04ef3" && knownSecretB.SequenceEqual(knownSecret)
            && knownWords.SequenceEqual(new[] { "kettle", "sunset", "pebble" }) && knownWordsB.SequenceEqual(knownWords));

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

        // Every place on the body there is, switched on for resting, taking hold and petting, each moved a little, and
        // the owner's limits set: the most a setup can say about where it may be touched.
        foreach (var setup in new[] { everything, full })
        {
            foreach (var place in PartTemplates.Spots)
            {
                PartTemplates.Set(setup, place.Id, true);
                PartTemplates.SetAllow(setup, place.Id, Allow.Grab, true);
                PartTemplates.SetAllow(setup, place.Id, Allow.Pet, true);
            }

            foreach (var spot in setup.Spots!)
                spot.Offset = new Vector3(0.0123f, -0.0456f, 0.0789f);
            (setup.Give, setup.Watched, setup.Hugs) = (1.23f, false, true);
        }

        var room = MailboxStore.DefaultBox.MaxBytes;
        var (sizeNew, sizeEverything, sizeFull) = (Sealed(CharacterSetup.CreateDefault("Someone")), Sealed(everything), Sealed(full));
        t.Check($"box: a new setup fits the mailbox ({sizeNew} of {room} bytes)", sizeNew < room);
        t.Check($"box: so does every ready-made part and every place on the body, each moved and switched on for everything ({sizeEverything} bytes)", everything.Spots!.Count == 30 && sizeEverything < room);
        t.Check($"box: and that with as many own parts on top as there is room for in the windows, with room to spare ({sizeFull} bytes)",
            full.Plugs.Count == 4 && full.Sockets.Count == 8 && full.Hands.Count == 4 && full.Spots!.Count == 30 && sizeFull < room - 512);

        var device = Device();
        t.Check("token: one per box, per computer", PairCrypto.WriteToken(device, boxA) != PairCrypto.WriteToken(device, boxM)
                                                    && PairCrypto.WriteToken(device, boxA) != PairCrypto.WriteToken(Device(), boxA)
                                                    && MailboxStore.IsToken(PairCrypto.WriteToken(device, boxA)));

        // The boxes as in every earlier version, from a secret fixed here: the same addresses and write token, and a
        // box locked once outside the plugin still opens.
        var fixedSecret = Convert.FromHexString("8e8e1885d282b3090b917cb3348bd8fa85362efca0aa219772a6cd8851a4327b");
        var fixedBox = PairCrypto.BoxAddress(fixedSecret, Aria);
        var lockedElsewhere = Convert.FromHexString("01a0a1a2a3a4a5a6a7a8a9aaab5addf5c1ed5d03ad52491acab5b3b1dc3f503be583c96c833b47fbb7cea3d117b71d0ae31ed16db"
                                                    + "0868d7b00965b5244ad1e7f865077b44a3f0988620cd021f414ab6141d868a369b75a700accaeacb004");
        t.Check("box: the same addresses, write token and lock as in every earlier version",
            fixedBox == "f26e03b9808f2463145548252d7b25a5" && PairCrypto.BoxAddress(fixedSecret, Mira) == "9d46586b4d3991928c7d096214853c6e"
            && PairCrypto.WriteToken(Enumerable.Repeat((byte)0x42, 32).ToArray(), fixedBox) == "b18fc0ea0c1544691b977c883d2f95a4b1282cc8b8d076f66c514a28c2bde7d7"
            && PairCrypto.TryOpen(fixedSecret, Aria, fixedBox, lockedElsewhere, out var openedElsewhere) && openedElsewhere == new BoxContent(1000, Aria, SetupA));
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

    private static NearbyPlayer Near(string identity) => new(identity, identity[..identity.IndexOf('@')], "World");

    private static void Step(PairRequests requests) => requests.StepAsync(CancellationToken.None).Wait();

    /// <summary> Starts an attempt in the background and waits until its promise is up, as a request is. </summary>
    private static (PairingSession Session, CancellationTokenSource Stop, Task Run) Asking(IMailbox box, string from, string to)
    {
        var session = new PairingSession(box, DeviceOf(from), from, to, to[..to.IndexOf('@')], "World");
        var stop = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        var run = session.RunAsync(stop.Token);
        Wait(() => session.Stage == PairingStage.WaitingForThem);
        return (session, stop, run);
    }

    private static void Done((PairingSession Session, CancellationTokenSource Stop, Task Run) attempt)
    {
        attempt.Stop.Cancel();
        attempt.Run.Wait(4000);
        attempt.Stop.Dispose();
    }

    /// <summary>
    /// Pair requests: a promise waiting at the place two characters meet is a request, from an older plugin's press
    /// of Pair as much as from the game's menu. Yes is pairing back, no ends the other side's attempt, and an
    /// answer is not asked again.
    /// </summary>
    private static void Requests(T t)
    {
        var real = (PairRequests.LookEvery, PairRequests.MarkEvery, PairRequests.RetryAfter, PairingSession.Patience);
        PairRequests.LookEvery = PairRequests.RetryAfter = TimeSpan.Zero;
        PairingSession.Patience = TimeSpan.FromSeconds(8);
        try
        {
            var box = new MemoryMailbox();
            var mira = new PairRequests(box);
            void Look(bool accept = true, string busyWith = "", params string[] near)
            {
                var players = new List<NearbyPlayer>();
                foreach (var who in near.Length > 0 ? near : [Aria])
                    players.Add(Near(who));
                mira.Update(Mira, DeviceOf(Mira), players, accept, letFind: false, busyWith);
                Step(mira);
            }

            Look();
            t.Check("requests: nobody asked, nothing shown", mira.Requests.Count == 0 && !mira.TakeNews());

            var first = Asking(box, Aria, Mira);
            Look();
            var asked = mira.Requests;
            t.Check("requests: a promise waiting at the meeting place is a request, with who sent it",
                asked.Count == 1 && asked[0].Identity == Aria && asked[0].Name == "Aria Vale" && mira.TakeNews() && !mira.TakeNews());

            Look(accept: false);
            var whileOff = mira.Requests.Count;
            mira.Update(Mira, DeviceOf(Mira), [], acceptRequests: true, letFind: false, busyWith: string.Empty);
            Step(mira);
            var whileAway = mira.Requests.Count;
            Look();
            t.Check("requests: none while requests are off or the one who asked is not near; back once both hold",
                whileOff == 0 && whileAway == 0 && mira.Requests.Count == 1);

            Look(busyWith: Aria);
            var whileBusy = mira.Requests.Count;
            Look();
            t.Check("requests: the promise of somebody the user is pairing with already is no request", whileBusy == 0 && mira.Requests.Count == 1);

            // Yes: pairing back.
            mira.Accept(Aria);
            var back = new PairingSession(box, DeviceOf(Mira), Mira, Aria, "Aria Vale", "World");
            using (var stopBack = new CancellationTokenSource(TimeSpan.FromSeconds(8)))
            {
                var runBack = back.RunAsync(stopBack.Token);
                Wait(() => first.Session.Stage == PairingStage.Compare && back.Stage == PairingStage.Compare);
                t.Check("requests: accepting is pairing back: both sides get the same secret and the same words",
                    first.Session.Secret != null && back.Secret != null && first.Session.Secret.SequenceEqual(back.Secret) && first.Session.Words.SequenceEqual(back.Words));

                Look();
                t.Check("requests: an answered request is not shown again while its promise is still up", mira.Requests.Count == 0);
                first.Session.Confirm();
                back.Confirm();
                stopBack.Cancel();
                runBack.Wait(4000);
            }

            Done(first);

            // No: the other side hears of it at once.
            var second = Asking(box, Aria, Mira);
            Look();
            var askedAgain = mira.Requests.Count == 1;
            mira.Decline(Aria);
            Step(mira);
            Wait(() => second.Session.Stage == PairingStage.Failed);
            t.Check("requests: asking again with a new promise is a new request", askedAgain);
            t.Check("requests: a no ends the other side's attempt at once, and says so",
                second.Session.Stage == PairingStage.Failed && second.Session.Problem.Contains("said no", StringComparison.Ordinal) && mira.NoesWaiting == 0 && mira.Requests.Count == 0);
            Done(second);

            // The one who said no can still ask, and the mark of their no is gone with it.
            var aria = new PairRequests(box);
            aria.Update(Aria, DeviceOf(Aria), [Near(Mira)], acceptRequests: true, letFind: false, busyWith: string.Empty);
            var third = Asking(box, Mira, Aria);
            Step(aria);
            t.Check("requests: after saying no, the one who said it can still send a request themselves",
                aria.Requests is [{ Identity: Mira }]);
            Done(third);

            // Let be: not shown again, and nobody is told no.
            var fourth = Asking(box, Aria, Mira);
            Look();
            var letBe = mira.Requests.Count == 1;
            mira.Ignore(Aria);
            Look();
            Thread.Sleep(100);
            t.Check("requests: a request let be is not shown again, and the one who asked is not told no",
                letBe && mira.Requests.Count == 0 && mira.NoesWaiting == 0 && fourth.Session.Stage == PairingStage.WaitingForThem);
            Done(fourth);

            // A mailbox that does not answer changes nothing, and nothing escapes.
            var fifth = Asking(box, Aria, Mira);
            Look();
            box.Reachable = false;
            var survived = true;
            try
            {
                Look();
            }
            catch (AggregateException)
            {
                survived = false;
            }

            box.Reachable = true;
            t.Check("requests: a mailbox that does not answer leaves the requests as they were", survived && mira.Requests.Count == 1);

            // A second click on Accept, or one after the request went, starts nothing.
            t.Check("requests: a request is accepted once; a second answer finds nothing waiting", mira.Accept(Aria) && !mira.Accept(Aria) && !mira.Decline(Aria));
            Done(fifth);

            // Pairing with somebody after all takes back a no to them that could not be said yet.
            var sixth = Asking(box, Aria, Mira);
            Look();
            box.Reachable = false;
            mira.Decline(Aria);
            Look();
            var owed = mira.NoesWaiting == 1;
            box.Reachable = true;
            Look(busyWith: Aria);
            t.Check("requests: a no still owed is dropped once the user pairs with them after all", owed && mira.NoesWaiting == 0);
            Done(sixth);

            mira.Update(Nym, DeviceOf(Nym), [Near(Aria)], acceptRequests: true, letFind: false, busyWith: string.Empty);
            t.Check("requests: another character logging in starts afresh", mira.Requests.Count == 0);

            // The promise of somebody just paired with stays up a while (an older plugin keeps it while its user
            // compares words). It belonged to that attempt and is no request.
            var paired = new PairRequests(box);
            var seventh = Asking(box, Aria, Mira);
            paired.Update(Mira, DeviceOf(Mira), [Near(Aria)], acceptRequests: true, letFind: false, busyWith: string.Empty);
            paired.Settled(Aria, box.Peek(MailKind.Meet, PairCrypto.Meet(Mira, Aria).PromiseTheirs)!);
            Step(paired);
            t.Check("requests: the promise from an attempt that just ended is not taken for a request", paired.Requests.Count == 0);

            // In a crowd that shifts, a request outlasts its asker dropping out of those looked up for a moment.
            var shifting = new PairRequests(box);
            shifting.Update(Mira, DeviceOf(Mira), [Near(Aria)], acceptRequests: true, letFind: false, busyWith: string.Empty);
            Step(shifting);
            shifting.Update(Mira, DeviceOf(Mira), [Near(Nym)], acceptRequests: true, letFind: false, busyWith: string.Empty);
            var stays = shifting.Requests.Count == 1;
            var grace = PairRequests.NearGrace;
            PairRequests.NearGrace = TimeSpan.Zero;
            Thread.Sleep(30);
            shifting.Update(Mira, DeviceOf(Mira), [Near(Nym)], acceptRequests: true, letFind: false, busyWith: string.Empty);
            PairRequests.NearGrace = grace;
            t.Check("requests: a request outlasts a moment out of sight, and goes once the asker is gone for good", stays && shifting.Requests.Count == 0);
            Done(seventh);
        }
        finally
        {
            (PairRequests.LookEvery, PairRequests.MarkEvery, PairRequests.RetryAfter, PairingSession.Patience) = real;
        }

        Settling(t);
    }

    /// <summary> A mailbox whose answers come late and stale: the other side of a pair that looks less often, or sits further away. </summary>
    private sealed class SlowReads(IMailbox inner, int milliseconds) : IMailbox
    {
        public Task<PutResult> PutAsync(MailKind kind, string address, byte[] data, string token, CancellationToken cancel)
            => inner.PutAsync(kind, address, data, token, cancel);

        public async Task<MailRead?> ReadAsync(MailKind kind, IReadOnlyList<string> addresses, IReadOnlyDictionary<string, string>? have, CancellationToken cancel, TimeSpan hold = default)
        {
            var read = await inner.ReadAsync(kind, addresses, have, cancel, hold).ConfigureAwait(false);
            await Task.Delay(milliseconds, cancel).ConfigureAwait(false);
            return read;
        }
    }

    /// <summary>
    /// One-tap pairing: the side whose keys cross first keeps its boxes up for the settle time before it says yes and
    /// leaves, as PairService does, so a slower side still reads its key, finishes, and sees the yes.
    /// </summary>
    private static void Settling(T t)
    {
        var patience = PairingSession.Patience;
        PairingSession.Patience = TimeSpan.FromSeconds(8);
        var shared = new MemoryMailbox();
        var fast = new PairingSession(shared, Device(), Aria, Mira, "Mira Sol", "World");
        var slow = new PairingSession(new SlowReads(shared, 250), Device(), Mira, Aria, "Aria Vale", "World");
        using var stopFast = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var stopSlow = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var runFast = fast.RunAsync(stopFast.Token);
        var runSlow = slow.RunAsync(stopSlow.Token);

        var crossed = Wait(() => fast.Stage == PairingStage.Compare);
        Thread.Sleep(PairingSession.SettleTime);
        fast.Confirm();
        stopFast.Cancel();
        runFast.Wait(4000);

        var finished = Wait(() => slow.Stage == PairingStage.Failed || (slow.Stage == PairingStage.Compare && slow.TheyAgreed), 3000);
        t.Check("one tap: a side that stays up for the settle time lets a slower side finish, see the yes, and hold the same secret",
            crossed && finished && slow.Stage == PairingStage.Compare && slow.TheyAgreed
            && fast.Secret != null && slow.Secret != null && fast.Secret.SequenceEqual(slow.Secret)
            && fast.TheirPromise is { Length: PairCrypto.PromiseLength });

        stopSlow.Cancel();
        runSlow.Wait(4000);
        PairingSession.Patience = patience;
    }

    /// <summary> Being found: a mark under a character's name, seen by players nearby who can be found too, and taken back when it goes off. </summary>
    private static void BeingFound(T t)
    {
        var real = (PairRequests.LookEvery, PairRequests.MarkEvery, PairRequests.RetryAfter);
        PairRequests.LookEvery = PairRequests.RetryAfter = TimeSpan.Zero;
        PairRequests.MarkEvery = TimeSpan.FromMinutes(1);
        try
        {
            t.Check("found: a mark's address comes from the name alone, and differs per character",
                PairCrypto.Here(Aria) == PairCrypto.Here(Aria) && PairCrypto.Here(Aria) != PairCrypto.Here(Mira) && MailboxStore.IsAddress(PairCrypto.Here(Aria)));

            var box = new MemoryMailbox();
            var aria = new PairRequests(box);
            var mira = new PairRequests(box);
            aria.Update(Aria, DeviceOf(Aria), [Near(Mira)], acceptRequests: true, letFind: true, busyWith: string.Empty);
            mira.Update(Mira, DeviceOf(Mira), [Near(Aria)], acceptRequests: false, letFind: true, busyWith: string.Empty);
            Step(aria);
            Step(mira);
            Step(aria);
            t.Check("found: two players who let themselves be found see each other, and whether each takes requests",
                aria.Found is [{ Identity: Mira, Name: "Mira Sol", TakesRequests: false }] && mira.Found is [{ Identity: Aria, TakesRequests: true }]);

            var shy = new PairRequests(box);
            shy.Update(Nym, DeviceOf(Nym), [Near(Aria), Near(Mira)], acceptRequests: false, letFind: false, busyWith: string.Empty);
            Step(shy);
            t.Check("found: who does not let themselves be found sees nobody and leaves no mark",
                shy.Found.Count == 0 && box.Peek(MailKind.Meet, PairCrypto.Here(Nym)) == null);

            aria.Update(Aria, DeviceOf(Aria), [Near(Mira)], acceptRequests: false, letFind: true, busyWith: string.Empty);
            Step(aria);
            Step(mira);
            t.Check("found: the mark tells at once when requests are switched off, without waiting for its minute",
                mira.Found is [{ Identity: Aria, TakesRequests: false }]);

            mira.Update(Mira, DeviceOf(Mira), [Near(Aria)], acceptRequests: false, letFind: false, busyWith: string.Empty);
            Step(mira);
            Step(aria);
            t.Check("found: switching it off takes the mark back, and the others no longer find you",
                aria.Found.Count == 0 && mira.Found.Count == 0 && box.Peek(MailKind.Meet, PairCrypto.Here(Mira)) is [0]);

            // In a crowd only the nearest are looked up.
            var crowd = new List<NearbyPlayer>();
            for (var i = 0; i < 30; i++)
            {
                var who = $"Crowd Member{i:00}@7";
                crowd.Add(Near(who));
                box.Plant(MailKind.Meet, PairCrypto.Here(who), [1, 1]);
            }

            var busy = new PairRequests(box);
            busy.Update(Nym, DeviceOf(Nym), crowd, acceptRequests: true, letFind: true, busyWith: string.Empty);
            Step(busy);
            var seen = busy.Found;
            t.Check($"found: in a crowd only the nearest {PairRequests.MaxNearby} are looked up, nearest first",
                seen.Count == PairRequests.MaxNearby && seen[0].Identity == crowd[0].Identity && seen[^1].Identity == crowd[PairRequests.MaxNearby - 1].Identity);
        }
        finally
        {
            (PairRequests.LookEvery, PairRequests.MarkEvery, PairRequests.RetryAfter) = real;
        }
    }

    private static void HandshakeGoesWrong(T t)
    {
        // Nobody answers.
        PairingSession.Patience = TimeSpan.FromMilliseconds(250);
        var box = new MemoryMailbox();
        var alone = new PairingSession(box, Device(), Aria, Mira, "Mira Sol", "Twintania");
        alone.RunAsync(CancellationToken.None).Wait();
        t.Check("pairing, alone: gives up when the other never answers, and says who", alone.Stage == PairingStage.Failed && alone.Problem.Contains("No answer from Mira Sol") && alone.Secret == null);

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

        // The mailbox says no to a meeting box for good: said at once, not tried again until time runs out.
        var refusing = new MemoryMailbox { PutAnswer = (kind, _) => kind == MailKind.Meet ? PutResult.Refused : (PutResult?)null };
        var turnedAway = new PairingSession(refusing, Device(), Aria, Mira, "Mira Sol", "Twintania");
        t.Check("pairing, refused: says so at once", RunToEnd(turnedAway) && turnedAway.Stage == PairingStage.Failed && turnedAway.Problem.Contains("refused") && turnedAway.Secret == null);

        // Something nobody thought of goes wrong: the attempt ends as failed instead of hanging, and nothing escapes it.
        var odd = new MemoryMailbox { OnRead = (_, _, _) => throw new InvalidOperationException("Something odd.") };
        odd.Plant(MailKind.Meet, meet.PromiseTheirs, new byte[PairCrypto.PromiseLength]);
        var oddOne = new PairingSession(odd, Device(), Aria, Mira, "Mira Sol", "Twintania");
        t.Check("pairing, something unexpected: ends as failed, and nothing escapes", RunToEnd(oddOne) && oddOne.Stage == PairingStage.Failed && oddOne.Problem.Length > 0 && oddOne.Secret == null);

        // While it waits for the other side, the promise is written again now and then: however late they come, it is still there.
        PairingSession.KeepEvery = TimeSpan.FromMilliseconds(40);
        var quiet = new MemoryMailbox();
        var patient = new PairingSession(quiet, Device(), Aria, Mira, "Mira Sol", "Twintania");
        using (var stopPatient = new CancellationTokenSource())
        {
            var runPatient = patient.RunAsync(stopPatient.Token);
            var waiting = Wait(() => patient.Stage == PairingStage.WaitingForThem);
            var putsBefore = quiet.Puts;
            Thread.Sleep(300);
            var rewritten = quiet.Puts - putsBefore;
            var stillWaiting = patient.Stage == PairingStage.WaitingForThem;
            stopPatient.Cancel();
            runPatient.Wait();
            t.Check($"pairing: while it waits, the promise is written again now and then ({rewritten} times in 300 ms)", waiting && stillWaiting && rewritten >= 2);
        }

        PairingSession.KeepEvery = TimeSpan.FromSeconds(60);

        // The other side presses at the very last moment: the keys still get time to cross, though the wait is over.
        PairingSession.Patience = TimeSpan.FromMilliseconds(300);
        using (var lateKey = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256))
        using (var stopLate = new CancellationTokenSource())
        {
            var latePublic = lateKey.ExportSubjectPublicKeyInfo();
            var lateNonce = RandomNumberGenerator.GetBytes(PairCrypto.NonceLength);
            var lateBox = new MemoryMailbox();
            lateBox.Plant(MailKind.Meet, meet.PromiseTheirs, PairCrypto.Promise(latePublic, lateNonce));
            var late = new PairingSession(lateBox, Device(), Aria, Mira, "Mira Sol", "Twintania");
            var runLate = late.RunAsync(stopLate.Token);
            var exchanging = Wait(() => late.Stage == PairingStage.Exchanging);
            Thread.Sleep(600);
            var stillExchanging = late.Stage == PairingStage.Exchanging;
            lateBox.Plant(MailKind.Meet, meet.KeyTheirs, latePublic.Concat(lateNonce).ToArray());
            var crossed = Wait(() => late.Stage == PairingStage.Compare);
            stopLate.Cancel();
            runLate.Wait();
            t.Check("pairing, they press at the last moment: the keys still get time to cross", exchanging && stillExchanging && crossed);
        }

        PairingSession.Patience = TimeSpan.FromSeconds(8);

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
            var (_, wordsA) = PairCrypto.Agree(PairKey.Of(keyA), pubA, nA, middlePublic, middleNonce, Aria, Mira);
            var (_, wordsB) = PairCrypto.Agree(PairKey.Of(keyB), pubB, nB, middlePublic, middleNonce, Mira, Aria);
            if (wordsA.SequenceEqual(wordsB))
                matches++;
        }

        t.Check($"in the middle: 400 attempts, the words matched {matches} times", matches == 0);

        // Keys that are no keys, left as the other side's together with a promise that fits them.
        PairingSession Against(byte[] key)
        {
            var nonce = RandomNumberGenerator.GetBytes(PairCrypto.NonceLength);
            var planted = new MemoryMailbox();
            planted.Plant(MailKind.Meet, meet.PromiseTheirs, PairCrypto.Promise(key, nonce));
            planted.Plant(MailKind.Meet, meet.KeyTheirs, key.Concat(nonce).ToArray());
            return new PairingSession(planted, Device(), Aria, Mira, "Mira Sol", "Twintania");
        }

        // Junk, or a real key under the name of a curve nobody uses: somebody is in between, and it says so.
        using var genuine = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var otherCurve = genuine.ExportSubjectPublicKeyInfo();
        otherCurve[22] ^= 0x7f;
        var junk = Against(RandomNumberGenerator.GetBytes(PairCrypto.PublicKeyLength));
        var foreign = Against(otherCurve);
        t.Check("in the middle, a key of another sort: refused as somebody in between, and nothing escapes",
            RunToEnd(junk) && RunToEnd(foreign) && new[] { junk, foreign }.All(session => session.Stage == PairingStage.Failed && session.Problem.Contains("interfering") && session.Secret == null));

        // A key of the right sort whose point is not on the curve: the attempt ends, and nothing comes of it. The point
        // is checked before any arithmetic, so it ends the same way on every computer.
        var offCurve = Against(genuine.ExportSubjectPublicKeyInfo()[..^64].Concat(RandomNumberGenerator.GetBytes(64)).ToArray());
        t.Check("in the middle, a key that does not hold together: the attempt ends, and nothing escapes",
            RunToEnd(offCurve) && offCurve.Stage == PairingStage.Failed && offCurve.Problem == "What came back from the mailbox made no sense. Press Pair again." && offCurve.Secret == null);

        // Its own promise and key played back to it as the other side's. Nobody could use what that gives, and still
        // it is refused: somebody is in between.
        var echoing = new MemoryMailbox();
        echoing.Plant(MailKind.Meet, meet.PromiseTheirs, new byte[PairCrypto.PromiseLength]);
        echoing.Plant(MailKind.Meet, meet.KeyTheirs, [0]);
        echoing.OnRead = (kind, address, data) => address == meet.PromiseTheirs ? echoing.Peek(kind, meet.PromiseMine) ?? data
            : address == meet.KeyTheirs ? echoing.Peek(kind, meet.KeyMine) ?? data : data;
        var echoed = new PairingSession(echoing, Device(), Aria, Mira, "Mira Sol", "Twintania");
        t.Check("in the middle, its own key played back to it: refused as somebody in between",
            RunToEnd(echoed) && echoed.Stage == PairingStage.Failed && echoed.Problem.Contains("interfering") && echoed.Secret == null);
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

        // Right after pairing the other side may not have written yet: asked about at the usual pace, no faster.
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

        t.Check($"setups: an empty box is asked about at the usual pace ({looks} looks in three minutes)", looks is >= 9 and <= 10);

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

        // A box locked with the pair's secret, at the right address, that says it comes from somebody else.
        var impostor = new BoxContent(clock.Now + 60_000, Nym, "ENT1:not-from-aria");
        box.Plant(MailKind.Box, ariaBox, PairCrypto.Seal(secret, Aria, ariaBox, impostor), PairCrypto.WriteToken(deviceA, ariaBox));
        Round("ENT1:newer");
        t.Check("faults: a box that says it comes from somebody else is not taken", mira.ReceivedOf(Aria) == "ENT1:newer" && mira.StatusOf(Aria).Problem.Length > 0);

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

        // The mailbox does not take a setup: said on the pair, and tried again a while later, not at once.
        var picky = new MemoryMailbox { PutAnswer = (_, _) => PutResult.Refused };
        var pickyClock = new Clock();
        var turnedAway = new PairSync(picky, pickyClock.Read, pickyClock.Read);
        turnedAway.Update(Aria, SetupA, [Link(Mira, secret)], deviceA, []);
        turnedAway.StepAsync(CancellationToken.None).Wait();
        var said = !turnedAway.StatusOf(Mira).Published && turnedAway.StatusOf(Mira).Problem.Length > 0;
        picky.PutAnswer = null;
        turnedAway.StepAsync(CancellationToken.None).Wait();
        var notAtOnce = !turnedAway.StatusOf(Mira).Published;
        pickyClock.Pass(PairSync.RetryAfter + TimeSpan.FromSeconds(1));
        turnedAway.StepAsync(CancellationToken.None).Wait();
        t.Check("faults: a setup the mailbox does not take is said on the pair, and tried again a while later",
            said && notAtOnce && turnedAway.StatusOf(Mira).Published && turnedAway.StatusOf(Mira).Problem.Length == 0);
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

    /// <summary>
    /// A server at the mailbox's address that is no proper mailbox, as any address a user is talked into could be:
    /// answers far too large, answers that make no sense, a greeting that tells tales, one that sends the plugin
    /// elsewhere, and what each answer to a write means.
    /// </summary>
    private static void Hostile(T t)
    {
        const string asked = "0123456789abcdef0123456789abcdef";
        const string alsoAsked = "11111111111111111111111111111111";
        const string notAsked = "ffffffffffffffffffffffffffffffff";
        const string greeting = "{\"name\":\"entwine-mailbox\",\"version\":1,\"wait\":25}";
        static byte[] Utf8(string text) => System.Text.Encoding.UTF8.GetBytes(text);

        // What it answers next: a status, and a body of a head, so many filler bytes, and a tail.
        var (status, type, head, fill, filler, tail) = (200, "application/json", string.Empty, 0, ' ', string.Empty);
        void Next(int code, string text = "", string kind = "application/json", int pad = 0, char padWith = ' ', string end = "")
            => (status, type, head, fill, filler, tail) = (code, kind, text, pad, padWith, end);

        var elsewhere = 0;
        var builder = WebApplication.CreateBuilder(["--urls", "http://127.0.0.1:0"]);
        builder.Logging.ClearProviders();
        var app = builder.Build();
        app.Run(async context =>
        {
            var response = context.Response;
            if (context.Request.Path.Value == "/elsewhere")
            {
                // Where it sends the plugin: a mailbox in every way, but not the one the user gave.
                Interlocked.Increment(ref elsewhere);
                response.ContentType = "application/json";
                await response.Body.WriteAsync(Utf8(greeting));
                return;
            }

            response.StatusCode = status;
            if (status == 307)
                response.Headers.Location = "/elsewhere";
            response.ContentType = type;
            try
            {
                await response.Body.WriteAsync(Utf8(head), context.RequestAborted);
                var chunk = Utf8(new string(filler, 64 * 1024));
                for (var left = fill; left > 0; left -= chunk.Length)
                    await response.Body.WriteAsync(chunk.AsMemory(0, Math.Min(left, chunk.Length)), context.RequestAborted);
                await response.Body.WriteAsync(Utf8(tail), context.RequestAborted);
            }
            catch (Exception e) when (e is System.IO.IOException or OperationCanceledException)
            {
                // The plugin hung up halfway, as it should on an answer that large.
            }
        });

        app.StartAsync().Wait();
        try
        {
            HttpMailbox.TryParseAddress(app.Urls.First(), out var address);
            using var mailbox = new HttpMailbox(address, "test");
            MailRead? Read() => mailbox.ReadAsync(MailKind.Box, [asked, alsoAsked], null, CancellationToken.None).Result;
            PutResult Put() => mailbox.PutAsync(MailKind.Box, asked, [1, 2, 3], "token-of-the-first-writer", CancellationToken.None).Result;
            bool Hello() => mailbox.HelloAsync(CancellationToken.None).Result;

            // Far larger than any answer a mailbox gives: given up on as it comes in, not kept in the game.
            Next(200, $"{{\"found\":{{\"{asked}\":{{\"etag\":\"x\",\"data\":\"", pad: 5 << 20, padWith: 'A', end: "\"}}}");
            var hugeRead = Read();
            Next(200, greeting, pad: 5 << 20);
            var hugeHello = Hello();
            t.Check("hostile mailbox: an answer far larger than any mailbox gives is given up on", hugeRead == null && !hugeHello && mailbox.Answered == false);

            // Answers that make no sense are no answers; of one that is half right, only what was asked about and can be read counts.
            Next(200, "{\"found\":{");
            var cutShort = Read();
            Next(200, "{\"found\":[]}");
            var wrongShape = Read();
            Next(200, "<html><body>Welcome!</body></html>", "text/html");
            var page = Read();
            var pageGreets = Hello();
            Next(200, $"{{\"found\":{{\"{asked}\":{{\"etag\":\"a\",\"data\":\"AQID\"}},\"{alsoAsked}\":{{\"etag\":\"b\",\"data\":\"not base64!\"}},"
                      + $"\"{notAsked}\":{{\"etag\":\"c\",\"data\":\"AQID\"}}}},\"same\":[\"{alsoAsked}\",\"{notAsked}\",null]}}");
            var mixed = Read();
            t.Check("hostile mailbox: answers that make no sense are none, and of a half-right one only what was asked about and can be read is taken",
                cutShort == null && wrongShape == null && page == null && !pageGreets
                && mixed is { Found.Count: 1 } && mixed.Found[asked].Data.SequenceEqual(new byte[] { 1, 2, 3 }) && mixed.Same.Count == 1 && mixed.Same.Contains(alsoAsked));

            // A greeting that says it can hold a read for ever is believed for a minute at most.
            Next(200, $"{{\"name\":\"entwine-mailbox\",\"version\":1,\"wait\":{int.MaxValue}}}");
            t.Check("hostile mailbox: a greeting that says it holds a read for ever is believed for a minute at most", Hello() && mailbox.HoldsFor == 60);

            // One that sends the plugin elsewhere is not followed: no box and no write token goes anywhere else.
            Next(307);
            var sentAway = Put();
            var greetedAway = Hello();
            t.Check("hostile mailbox: one that sends the plugin elsewhere is not followed there", sentAway == PutResult.Unreachable && !greetedAway && elsewhere == 0);

            // What each answer to a write means. The mailbox's own no is final; being told to wait, or what answers in
            // its place while it restarts, is tried again later.
            var meanings = new (int Status, PutResult Means)[]
            {
                (200, PutResult.Stored), (403, PutResult.NotYours), (400, PutResult.Refused), (413, PutResult.Refused), (507, PutResult.Refused),
                (429, PutResult.Unreachable), (404, PutResult.Unreachable), (502, PutResult.Unreachable), (503, PutResult.Unreachable),
            };
            var misread = new List<int>();
            foreach (var (given, means) in meanings)
            {
                Next(given);
                if (Put() != means)
                    misread.Add(given);
            }

            Next(429);
            var waitIsAnAnswer = Put() == PutResult.Unreachable && mailbox.Answered == true;
            Next(502);
            var standInIsNone = Put() == PutResult.Unreachable && mailbox.Answered == false;
            t.Check($"hostile mailbox: its own no is final, and being told to wait or a stand-in's answer is tried again{(misread.Count > 0 ? $" (misread: {string.Join(", ", misread)})" : string.Empty)}",
                misread.Count == 0 && waitIsAnAnswer && standInIsNone);
        }
        finally
        {
            app.StopAsync().Wait();
            app.DisposeAsync().AsTask().Wait();
        }
    }

    /// <summary> The little waits that make it quick without flooding the mailbox, on a clock that is moved by hand. </summary>
    private static void Quickly(T t)
    {
        var box = new MemoryMailbox();
        var secret = Pair(box, Aria, Mira, out _)!;
        var clock = new Clock();
        var aria = new PairSync(box, clock.Read, clock.Read);
        var toMira = Link(Mira, secret);
        var device = Device();

        void Say(string setup, bool inSight) => aria.Update(Aria, setup, [toMira], device, inSight ? [Mira] : []);
        int Publish()
        {
            var before = box.Puts;
            aria.PublishAsync(CancellationToken.None).Wait();
            return box.Puts - before;
        }

        // In sight: a change goes out once it has stood still for a moment.
        Say("ENT1:one", inSight: true);
        var atOnce = Publish();
        var onItsWay = aria.Activity.Sending;
        clock.Pass(PairSync.SettleFor);
        Say("ENT1:one", inSight: true);
        var settled = Publish();
        var activity = aria.Activity;
        t.Check("quick: a change waits until it stands still for a moment, then goes out", atOnce == 0 && settled == 1);
        t.Check($"quick: the window can tell it is on its way, and then that it went ({activity.SentAfter} ms after the change)",
            onItsWay == 1 && activity.Sending == 0 && activity.SentTo == Mira && activity.SentAt == clock.Now && activity.SentAfter == (long)PairSync.SettleFor.TotalMilliseconds);

        // A slider being dragged: the setup changes every 50 ms for four seconds.
        var during = 0;
        for (var step = 0; step < 80; step++)
        {
            Say($"ENT1:drag-{step}", inSight: true);
            during += Publish();
            clock.Pass(TimeSpan.FromMilliseconds(50));
        }

        clock.Pass(PairSync.SettleFor);
        Say("ENT1:drag-79", inSight: true);
        var letGo = Publish();
        t.Check($"quick: while a slider is dragged it goes out now and then ({during} times in four seconds), and once more when it is let go", during is >= 2 and <= 3 && letGo == 1);

        // The other side: what came in is news, once.
        var mira = new PairSync(box, clock.Read, clock.Read);
        mira.Update(Mira, SetupB, [Link(Aria, secret)], Device(), [Aria]);
        mira.FetchAsync(CancellationToken.None).Wait();
        var news = mira.TakeNews();
        t.Check("quick: what came in is news, once", mira.ReceivedOf(Aria) == "ENT1:drag-79" && news && !mira.TakeNews() && mira.Activity.GotFrom == Aria && mira.Activity.GotAt == clock.Now);
        clock.Pass(PairSync.FetchEvery);
        mira.FetchAsync(CancellationToken.None).Wait();
        t.Check("quick: the same setup again is not news", !mira.TakeNews());

        // Not in sight: no hurry. It goes out once things have stood still for a while.
        Say("ENT1:away-1", inSight: false);
        var hurried = Publish();
        clock.Pass(PairSync.SettleFor + TimeSpan.FromSeconds(1));
        Say("ENT1:away-1", inSight: false);
        hurried += Publish();
        clock.Pass(PairSync.AwaySettleFor);
        Say("ENT1:away-1", inSight: false);
        var later = Publish();
        t.Check("quick: a pair who is not in sight gets a change once it has stood still for a while", hurried == 0 && later == 1 && aria.Activity.SentTo == Mira);

        // ...and without that wait when they walk into sight first.
        Say("ENT1:away-2", inSight: false);
        var before = Publish();
        clock.Pass(PairSync.SettleFor);
        Say("ENT1:away-2", inSight: true);
        var onSight = Publish();
        t.Check("quick: walking into sight brings it right away", before == 0 && onSight == 1);

        // Many pairs who are away: one box after the other, not a burst.
        var crowdBox = new MemoryMailbox();
        var crowd = new PairSync(crowdBox, clock.Read, clock.Read);
        var friends = Enumerable.Range(0, 12).Select(i => Link($"Friend {i}@7", RandomNumberGenerator.GetBytes(PairCrypto.SecretLength))).ToList();
        crowd.Update(Aria, "ENT1:crowd", friends, device, []);
        clock.Pass(PairSync.AwaySettleFor);
        crowd.Update(Aria, "ENT1:crowd", friends, device, []);
        for (var k = 0; k < 10; k++)
        {
            crowd.PublishAsync(CancellationToken.None).Wait();
            clock.Pass(TimeSpan.FromMilliseconds(100));
        }

        var firstSecond = crowdBox.Puts;
        for (var k = 0; k < 120; k++)
        {
            crowd.PublishAsync(CancellationToken.None).Wait();
            clock.Pass(TimeSpan.FromMilliseconds(100));
        }

        t.Check($"quick: twelve pairs who are away are written one after the other ({firstSecond} in the first second, {crowdBox.Puts} in the end)", firstSecond is >= 1 and <= 2 && crowdBox.Puts == 12);

        // A mailbox that does not answer a question is left alone for a moment, not asked again every round.
        var down = new MemoryMailbox();
        var toDown = Link(Mira, Pair(down, Aria, Mira, out _)!);
        var patient = new PairSync(down, clock.Read, clock.Read);
        down.Reachable = false;
        var askedBefore = down.Asked;
        for (var k = 0; k < 100; k++)
        {
            patient.Update(Aria, SetupA, [toDown], device, [Mira]);
            patient.FetchAsync(CancellationToken.None).Wait();
            clock.Pass(TimeSpan.FromMilliseconds(100));
        }

        var asked = down.Asked - askedBefore;
        var wasDown = patient.Reachable == false;
        down.Reachable = true;
        clock.Pass(PairSync.FetchRetryAfter);
        patient.FetchAsync(CancellationToken.None).Wait();
        t.Check($"quick: a mailbox that does not answer is asked again only now and then ({asked} times in ten seconds), and found again when it is back", wasDown && asked is >= 2 and <= 3 && patient.Reachable == true);

        // A mailbox that holds the question: the answer comes the moment the other side writes. Real time from here.
        var holder = new MemoryMailbox { Holds = true };
        var held = Pair(holder, Aria, Mira, out _)!;
        var a = new PairSync(holder);
        var m = new PairSync(holder);
        var (toM, toA) = (Link(Mira, held), Link(Aria, held));
        var (deviceA, deviceM) = (Device(), Device());
        a.Update(Aria, SetupA, [toM], deviceA, [Mira]);
        m.Update(Mira, SetupB, [toA], deviceM, [Aria]);
        var asking = m.FetchAsync(CancellationToken.None);
        var isHeld = Wait(() => holder.Holding == 1, 2000) && !asking.IsCompleted;
        Thread.Sleep(PairSync.SettleFor + TimeSpan.FromMilliseconds(60));
        var watch = Stopwatch.StartNew();
        a.PublishAsync(CancellationToken.None).Wait();
        var came = asking.Wait(2000);
        t.Check($"hold: the question is held, and answered the moment the other side writes ({watch.ElapsedMilliseconds} ms)",
            isHeld && came && watch.ElapsedMilliseconds < 500 && m.ReceivedOf(Aria) == SetupA && m.TakeNews() && holder.LongestHoldAsked == PairSync.HoldFor);

        // While a question is held, the user's own change still goes out.
        PairSync.FetchEvery = TimeSpan.Zero;
        var again = m.FetchAsync(CancellationToken.None);
        var heldAgain = Wait(() => holder.Holding == 1, 2000);
        m.Update(Mira, "ENT1:mine-changed", [toA], deviceM, [Aria]);
        Thread.Sleep(PairSync.SettleFor + TimeSpan.FromMilliseconds(60));
        var wentOut = m.PublishAsync(CancellationToken.None).Wait(2000);
        t.Check("hold: a held question does not keep the user's own change from going out", heldAgain && wentOut && !again.IsCompleted && m.Activity.Sending == 0 && m.Activity.SentTo == Aria);

        // Somebody else comes into sight: the held question ends and is asked anew, for both.
        var third = Pair(holder, Mira, Nym, out _)!;
        var toNym = Link(Nym, third);
        m.Update(Mira, "ENT1:mine-changed", [toA, toNym], deviceM, [Aria, Nym]);
        var dropped = again.Wait(2000);
        t.Check("hold: when somebody else comes into sight the held question ends", dropped && Wait(() => holder.Holding == 0, 1000));
        var both = m.FetchAsync(CancellationToken.None);
        var heldForBoth = Wait(() => holder.Holding == 1, 2000);
        var nym = new PairSync(holder);
        nym.Update(Nym, "ENT1:nym", [Link(Mira, third)], Device(), [Mira]);
        Thread.Sleep(PairSync.SettleFor + TimeSpan.FromMilliseconds(60));
        nym.PublishAsync(CancellationToken.None).Wait();
        t.Check("hold: and the new question covers everybody in sight", heldForBoth && both.Wait(2000) && m.ReceivedOf(Nym) == "ENT1:nym" && m.ReceivedOf(Aria) == SetupA);

        // Switching off ends a held question.
        using var stop = new CancellationTokenSource();
        var last = m.FetchAsync(stop.Token);
        var heldLast = Wait(() => holder.Holding == 1, 2000);
        stop.Cancel();
        bool ended;
        try
        {
            ended = last.Wait(2000) && false;
        }
        catch (AggregateException e) when (e.InnerException is OperationCanceledException)
        {
            ended = true;
        }

        t.Check("hold: switching off ends a held question", heldLast && ended && Wait(() => holder.Holding == 0, 1000));
    }

    /// <summary> The real mailbox server on this computer, holding a read until a box is written. </summary>
    private static void HeldByTheRealServer(T t)
    {
        var store = new MailboxStore();
        var app = RelayApp.Build(["--urls", "http://127.0.0.1:0"], store);
        app.StartAsync().Wait();
        try
        {
            HttpMailbox.TryParseAddress(app.Urls.First(), out var address);
            using var one = new HttpMailbox(address, "test");
            using var two = new HttpMailbox(address, "test");
            t.Check("held, real server: its greeting says for how long it can hold a read", one.HelloAsync(CancellationToken.None).Result && one.HoldsFor == RelayApp.MaxWaitSeconds);

            // A box that is not there yet: held until it is written.
            const string id = "0123456789abcdef0123456789abcdef";
            const string token = "token-of-the-first-writer";
            var asking = two.ReadAsync(MailKind.Box, [id], null, CancellationToken.None, TimeSpan.FromSeconds(10));
            Thread.Sleep(400);
            var stillHeld = !asking.IsCompleted && store.Watching == 1;
            var watch = Stopwatch.StartNew();
            var stored = one.PutAsync(MailKind.Box, id, [1, 2, 3], token, CancellationToken.None).Result == PutResult.Stored;
            var answered = asking.Wait(3000);
            var took = watch.ElapsedMilliseconds;
            t.Check($"held, real server: a read is held until the box is written, then answered at once ({took} ms)", stillHeld && stored && answered && took < 1000 && asking.Result is { Found.Count: 1 });

            // A box that is as the reader has it: held for as long as asked, then "same".
            var tag = asking.Result!.Found[id].Tag;
            var have = new Dictionary<string, string> { [id] = tag };
            watch.Restart();
            var same = two.ReadAsync(MailKind.Box, [id], have, CancellationToken.None, TimeSpan.FromSeconds(1)).Result;
            t.Check($"held, real server: with nothing new it says 'same' after the time asked for ({watch.ElapsedMilliseconds} ms)",
                same is { Found.Count: 0 } && same.Same.Contains(id) && watch.ElapsedMilliseconds is >= 900 and < 3000);

            // Without asking to be held, and when something is new, it answers at once.
            watch.Restart();
            var plain = two.ReadAsync(MailKind.Box, [id], have, CancellationToken.None).Result;
            var fresh = two.ReadAsync(MailKind.Box, [id], null, CancellationToken.None, TimeSpan.FromSeconds(10)).Result;
            t.Check($"held, real server: a plain read, and one with something new in it, are answered at once ({watch.ElapsedMilliseconds} ms)",
                plain is { Same.Count: 1 } && fresh is { Found.Count: 1 } && watch.ElapsedMilliseconds < 1000);

            // A changed box wakes a held read that knew the old one.
            var waiting = two.ReadAsync(MailKind.Box, [id], have, CancellationToken.None, TimeSpan.FromSeconds(10));
            Thread.Sleep(300);
            watch.Restart();
            one.PutAsync(MailKind.Box, id, [4, 5, 6], token, CancellationToken.None).Wait();
            var woke = waiting.Wait(3000);
            t.Check($"held, real server: a changed box wakes the read that knew the old one ({watch.ElapsedMilliseconds} ms)",
                woke && waiting.Result is { Found.Count: 1 } && waiting.Result.Found[id].Data.SequenceEqual(new byte[] { 4, 5, 6 }) && watch.ElapsedMilliseconds < 1000);
            have[id] = waiting.Result!.Found[id].Tag;

            // The reader walks away: the server lets go of the wait.
            using (var stop = new CancellationTokenSource())
            {
                var leaving = two.ReadAsync(MailKind.Box, [id], have, stop.Token, TimeSpan.FromSeconds(10));
                var wasWatching = Wait(() => store.Watching == 1, 2000);
                stop.Cancel();
                bool cancelled;
                try
                {
                    cancelled = leaving.Wait(2000) && false;
                }
                catch (AggregateException e) when (e.InnerException is OperationCanceledException)
                {
                    cancelled = true;
                }

                t.Check("held, real server: a reader who walks away is let go of", wasWatching && cancelled && Wait(() => store.Watching == 0, 3000));
            }

            // One caller cannot hold more than a few reads: the next is answered at once.
            var many = Enumerable.Range(0, 8).Select(_ => two.ReadAsync(MailKind.Box, [id], have, CancellationToken.None, TimeSpan.FromSeconds(10))).ToArray();
            var allHeld = Wait(() => store.Watching == 8, 3000);
            watch.Restart();
            var ninth = two.ReadAsync(MailKind.Box, [id], have, CancellationToken.None, TimeSpan.FromSeconds(10)).Result;
            var ninthTook = watch.ElapsedMilliseconds;
            one.PutAsync(MailKind.Box, id, [7, 8, 9], token, CancellationToken.None).Wait();
            var allWoke = Task.WaitAll(many, 3000);
            t.Check($"held, real server: one caller holds eight reads at most, the ninth is answered at once ({ninthTook} ms), and one write wakes all eight",
                allHeld && ninth is { Same.Count: 1 } && ninthTook < 1000 && allWoke && many.All(read => read.Result is { Found.Count: 1 }) && Wait(() => store.Watching == 0, 2000));

            // Two plugins through it, with the waits as they are in the game: how long a change takes to arrive.
            PairingSession.Pause = TimeSpan.FromMilliseconds(15);
            var a = new PairingSession(one, Device(), Aria, Mira, "Mira Sol", "Twintania");
            var b = new PairingSession(two, Device(), Mira, Aria, "Aria Vale", "Phoenix");
            using var pairingStop = new CancellationTokenSource();
            var runs = new[] { a.RunAsync(pairingStop.Token), b.RunAsync(pairingStop.Token) };
            var paired = Wait(() => a.Stage == PairingStage.Compare && b.Stage == PairingStage.Compare, 8000);
            a.Confirm();
            b.Confirm();
            pairingStop.Cancel();
            Task.WaitAll(runs);
            var secret = a.Secret!;
            var (deviceA, deviceM) = (Device(), Device());
            var (toM, toA) = (Link(Mira, secret), Link(Aria, secret));
            var aria = new PairSync(one);
            var mira = new PairSync(two);
            using var loops = new CancellationTokenSource();
            var setup = "ENT1:first";
            async Task Loop(PairSync sync, bool asking)
            {
                try
                {
                    while (!loops.IsCancellationRequested)
                    {
                        if (asking)
                            await sync.FetchAsync(loops.Token);
                        else
                            await sync.PublishAsync(loops.Token);
                        await Task.Delay(20, loops.Token);
                    }
                }
                catch (OperationCanceledException)
                {
                    // The end of the check.
                }
            }

            aria.Update(Aria, setup, [toM], deviceA, [Mira]);
            mira.Update(Mira, SetupB, [toA], deviceM, [Aria]);
            var work = new[] { Loop(aria, false), Loop(aria, true), Loop(mira, false), Loop(mira, true) };
            var first = Wait(() => mira.ReceivedOf(Aria) == "ENT1:first" && aria.ReceivedOf(Mira) == SetupB, 5000);
            var slowest = 0L;
            var arrived = 0;
            for (var k = 0; k < 5; k++)
            {
                Thread.Sleep(350);
                setup = $"ENT1:change-{k}";
                watch.Restart();
                aria.Update(Aria, setup, [toM], deviceA, [Mira]);
                if (Wait(() => mira.ReceivedOf(Aria) == setup, 5000))
                    arrived++;
                slowest = Math.Max(slowest, watch.ElapsedMilliseconds);
            }

            loops.Cancel();
            Task.WaitAll(work);
            t.Check($"held, real server: two plugins, five changes, each there within a second (slowest {slowest} ms)", paired && first && arrived == 5 && slowest < 1000);
        }
        finally
        {
            app.StopAsync().Wait();
        }
    }
}
