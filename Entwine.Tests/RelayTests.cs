using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using Entwine.Relay;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Logging.Abstractions;

namespace Entwine.Tests;

/// <summary> The mailbox server's own limits, from inside and from outside. </summary>
internal static class RelayTests
{
    private const string Id = "0123456789abcdef0123456789abcdef";
    private const string Token = "token-of-the-first-writer";

    public static void Run(T t)
    {
        Watching(t);
        Full(t);
        BoxFile(t);
        Bodies(t);
        NewBoxes(t);
        Going(t);
        Often(t);
        WhoIsCalling(t);
        Stopping(t);
        Quiet(t);
        LiveBoxes(t);
        Numbers(t);
    }

    /// <summary> Live boxes: small, gone after seconds, never in the file, told with their age, and on an allowance of their own. </summary>
    private static void LiveBoxes(T t)
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
        var file = Path.Combine(Path.GetTempPath(), $"entwine-live-{Guid.NewGuid():N}.bin");
        try
        {
            var store = new MailboxStore(() => now);
            var limit = MailboxStore.DefaultLive.MaxBytes;
            var fits = store.Put(BoxKind.Live, Id, new byte[limit], Token, out _) == PutOutcome.Stored;
            var tooLarge = store.Put(BoxKind.Live, Id, new byte[limit + 1], Token, out _) == PutOutcome.TooLarge;
            var notSetup = !store.TryGet(BoxKind.Box, Id, out _, out _) && store.Count(BoxKind.Box) == 0 && store.Count(BoxKind.Live) == 1;
            t.Check($"live: a live box holds {limit} bytes and no more, and is no setup box", fits && tooLarge && notSetup);

            now += TimeSpan.FromSeconds(3);
            var aged = store.TryGet(BoxKind.Live, Id, out _, out _, out var age) && age == TimeSpan.FromSeconds(3);
            store.Put(BoxKind.Live, Id, [1], Token, out _);
            var young = store.TryGet(BoxKind.Live, Id, out _, out _, out age) && age == TimeSpan.Zero;
            t.Check("live: it says how long ago it was written, and written again it is new again", aged && young);

            store.Put(BoxKind.Box, "11111111111111111111111111111111", [5, 5], Token, out _);
            store.Save(file);
            var back = new MailboxStore(() => now);
            var loaded = back.Load(file);
            t.Check("live: it is never written to the file", loaded == 1 && back.Count(BoxKind.Live) == 0 && back.Count(BoxKind.Box) == 1);

            now += MailboxStore.DefaultLive.Lifetime + TimeSpan.FromSeconds(1);
            var gone = !store.TryGet(BoxKind.Live, Id, out _, out _);
            var swept = store.Sweep();
            t.Check("live: twenty seconds after it was last written it is gone, and swept away, while the setup box stays",
                gone && swept == 1 && store.Count(BoxKind.Live) == 0 && store.Count(BoxKind.Box) == 1);

            var small = new MailboxStore(() => now, null, null, new BoxLimits(16, TimeSpan.FromSeconds(20), 1));
            small.Put(BoxKind.Live, "11111111111111111111111111111111", [1], Token, out _);
            var full = small.Put(BoxKind.Live, "22222222222222222222222222222222", [2], Token, out _) == PutOutcome.Full;
            now += TimeSpan.FromSeconds(30);
            t.Check("live: when there is no room for one more it says so, and there is room again once the old ones ran out",
                full && small.Put(BoxKind.Live, "22222222222222222222222222222222", [2], Token, out _) == PutOutcome.Stored);
        }
        finally
        {
            File.Delete(file);
            File.Delete(file + ".new");
        }

        var app = Start();
        try
        {
            using var http = Client(app);
            using var hello = Get(http, null);
            var greeting = hello.Content.ReadAsStringAsync().Result;
            var put = Status(Put(http, "live", Id, [1, 2, 3]));
            using var read = http.PostAsync("/v1/live/read", Json(new { ids = new[] { Id } })).Result;
            var answer = read.Content.ReadAsStringAsync().Result;
            using var asSetup = http.PostAsync("/v1/box/read", Json(new { ids = new[] { Id } })).Result;
            var setupAnswer = asSetup.Content.ReadAsStringAsync().Result;
            t.Check($"real server: it says it carries live boxes, takes one, and gives it back with its age; it is not among the setups ({answer})",
                greeting.Contains("\"live\":1") && put == 200 && answer.Contains("\"age\":") && answer.Contains(Convert.ToBase64String(new byte[] { 1, 2, 3 }))
                && !setupAnswer.Contains(Id) && !setupAnswer.Contains("\"age\""));
            t.Check("real server: a setup box read back says nothing of an age, as before",
                Status(Put(http, "box", "11111111111111111111111111111111", [7])) == 200
                && !http.PostAsync("/v1/box/read", Json(new { ids = new[] { "11111111111111111111111111111111" } })).Result.Content.ReadAsStringAsync().Result.Contains("\"age\""));

            var live = 0;
            while (live < 1000 && Status(http.PostAsync("/v1/live/read", Json(new { ids = new[] { Id } })).Result) == 200)
                live++;
            var othersStill = Status(Get(http, null)) == 200;
            t.Check($"real server: live boxes have an allowance of their own ({live} at once), and using it up leaves everything else alone",
                live >= RelayApp.LiveBurst - 3 && live <= RelayApp.LiveBurst + 6 && othersStill);
        }
        finally
        {
            Stop(app);
        }

        app = Start();
        try
        {
            using var http = Client(app);
            var asks = Asks(http, null);
            t.Check("real server: and with everything else used up, live boxes still go",
                asks >= RelayApp.Burst && Status(Get(http, null)) == 429 && Status(Put(http, "live", Id, [1])) == 200
                && Status(http.PostAsync("/v1/live/read", Json(new { ids = new[] { Id } })).Result) == 200);
        }
        finally
        {
            Stop(app);
        }
    }

    /// <summary> Readers waiting for boxes: as many as may, then no more, and none left once they are done. </summary>
    private static void Watching(T t)
    {
        var store = new MailboxStore();
        var watches = new List<MailboxStore.Watch>();
        for (var i = 0; i < MailboxStore.MaxWatches; i++)
        {
            if (store.WatchFor(BoxKind.Box, [i.ToString("x32")]) is { } watch)
                watches.Add(watch);
        }

        var all = watches.Count == MailboxStore.MaxWatches && store.Watching == MailboxStore.MaxWatches;
        var oneMore = store.WatchFor(BoxKind.Box, [Id]);
        foreach (var watch in watches)
            watch.Dispose();
        var none = store.Watching == 0;
        if (watches.Count > 0)
            watches[0].Dispose();
        var again = store.WatchFor(BoxKind.Box, [Id]);
        var roomAgain = again != null && store.Watching == 1;
        again?.Dispose();
        t.Check($"store: {MailboxStore.MaxWatches} readers may wait at once, one more is answered at once, and once they are done nobody waits, let go of twice or not",
            all && oneMore == null && none && roomAgain && store.Watching == 0);
    }

    /// <summary> A full mailbox finds room in what has run out by itself, but looks for it at most once a second. </summary>
    private static void Full(T t)
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
        var store = new MailboxStore(() => now, null, new BoxLimits(16, TimeSpan.FromMinutes(1), 2));
        const string one = "11111111111111111111111111111111", two = "22222222222222222222222222222222", three = "33333333333333333333333333333333";
        store.Put(BoxKind.Box, one, [1], Token, out _);
        store.Put(BoxKind.Box, two, [1], Token, out _);

        now = now.AddSeconds(59.5);
        var full = store.Put(BoxKind.Box, three, [1], Token, out _) == PutOutcome.Full;

        now = now.AddSeconds(0.7);
        var stillFull = store.Put(BoxKind.Box, three, [1], Token, out _) == PutOutcome.Full;

        now = now.AddSeconds(0.5);
        t.Check("store: a full mailbox looks for room at most once a second, and finds it in what ran out by itself",
            full && stillFull && store.Put(BoxKind.Box, three, [1], Token, out _) == PutOutcome.Stored && store.Count(BoxKind.Box) == 1);

        const string four = "44444444444444444444444444444444";
        var asked = 0;
        var yes = false;
        Func<bool> mayMake = () =>
        {
            asked++;
            return yes;
        };

        var refused = store.Put(BoxKind.Box, four, [1], Token, out _, mayMake) == PutOutcome.TooMany && asked == 1 && !store.TryGet(BoxKind.Box, four, out _, out _);
        var ownAgain = store.Put(BoxKind.Box, three, [2], Token, out _, mayMake) == PutOutcome.Stored
                       && store.Put(BoxKind.Box, three, [3], "token-of-somebody-else!!", out _, mayMake) == PutOutcome.NotYours && asked == 1;
        yes = true;
        var made = store.Put(BoxKind.Box, four, [1], Token, out _, mayMake) == PutOutcome.Stored && asked == 2;
        var fullFirst = store.Put(BoxKind.Box, "55555555555555555555555555555555", [1], Token, out _, mayMake) == PutOutcome.Full && asked == 2;
        t.Check("store: a box that is not there yet is made only when the writer still may; its own again, somebody else's, and a full mailbox do not count",
            refused && ownAgain && made && fullFirst);
    }

    /// <summary> The box file: written when a setup box changed, and read as far as it can be. </summary>
    private static void BoxFile(T t)
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
        var file = Path.Combine(Path.GetTempPath(), $"entwine-boxes-{Guid.NewGuid():N}.bin");
        try
        {
            var store = new MailboxStore(() => now);
            store.Save(file);
            var nothingYet = !File.Exists(file);
            store.Put(BoxKind.Box, "11111111111111111111111111111111", [1, 1], Token, out _);
            store.Put(BoxKind.Box, "22222222222222222222222222222222", [2, 2], Token, out _);
            store.Put(BoxKind.Box, "33333333333333333333333333333333", [3, 3, 3], Token, out _);
            store.Save(file);
            var written = File.Exists(file);
            File.Delete(file);
            store.Put(BoxKind.Meet, Id, [9], Token, out _);
            store.Save(file);
            t.Check("box file: written when a setup box was written, and only then", nothingYet && written && !File.Exists(file));

            store.Put(BoxKind.Box, "33333333333333333333333333333333", [3, 3, 3], Token, out _);
            store.Save(file);
            File.WriteAllBytes(file, File.ReadAllBytes(file)[..200]);
            var cut = new MailboxStore(() => now);
            var loaded = cut.Load(file, out var problem);
            t.Check($"box file: one cut short gives the boxes before the cut, and says so ({problem})",
                loaded == 2 && problem != null && cut.Count(BoxKind.Box) == 2
                && cut.TryGet(BoxKind.Box, "11111111111111111111111111111111", out var kept, out _) && kept.SequenceEqual(new byte[] { 1, 1 }));

            File.WriteAllBytes(file, [1, 2, 3, 4, 5, 6, 7, 8]);
            var notOne = new MailboxStore().Load(file, out var notOneProblem) == 0 && notOneProblem != null;
            File.Delete(file);
            var noFile = new MailboxStore().Load(file, out var noFileProblem) == 0 && noFileProblem == null;
            t.Check("box file: one that is not a box file is left out, and says so; no file at all is no trouble", notOne && noFile);
        }
        finally
        {
            File.Delete(file);
            File.Delete(file + ".new");
        }
    }

    /// <summary> Bodies too large, malformed, or asking more than a read may, through the real server. </summary>
    private static void Bodies(T t)
    {
        var store = new MailboxStore();
        var app = Start(store);
        try
        {
            using (var box = Begin(app, $"PUT /v1/box/{Id} HTTP/1.1", $"{RelayApp.TokenHeader}: {Token}", "Content-Length: 70000"))
            using (var meet = Begin(app, $"PUT /v1/meet/{Id} HTTP/1.1", $"{RelayApp.TokenHeader}: {Token}", "Content-Length: 300"))
            using (var read = Begin(app, "POST /v1/box/read HTTP/1.1", "Content-Type: application/json", "Content-Length: 70000"))
                t.Check("real server: a box or a read larger than may be is refused before it is read", Answer(box) == 413 && Answer(meet) == 413 && Answer(read) == 413);

            using (var streamed = Begin(app, "POST /v1/box/read HTTP/1.1", "Content-Type: application/json", "Transfer-Encoding: chunked"))
            {
                var size = RelayApp.MaxBodyBytes + 100;
                streamed.GetStream().Write(Encoding.ASCII.GetBytes($"{size:x}\r\n{new string('a', size)}\r\n"));
                t.Check($"real server: a read that turns out larger than {RelayApp.MaxBodyBytes} bytes is refused", Answer(streamed) == 413);
            }

            using var http = Client(app);
            var malformed = Status(http.PostAsync("/v1/box/read", new StringContent("{\"ids\":[", Encoding.UTF8, "application/json")).Result);
            var notJson = Status(http.PostAsync("/v1/box/read", new StringContent($"{{\"ids\":[\"{Id}\"]}}", Encoding.UTF8, "text/plain")).Result);
            var tooMuchHad = Status(http.PostAsync("/v1/box/read",
                Json(new { ids = new[] { Id }, have = Enumerable.Range(0, RelayApp.MaxIdsPerRead + 1).ToDictionary(i => i.ToString("x32"), _ => "0123456789abcdef") })).Result);
            var nothingAsked = Status(http.PostAsync("/v1/box/read", Json(new { ids = Array.Empty<string>() })).Result);
            t.Check($"real server: a read that is no JSON ({malformed}), is not said to be JSON ({notJson}), has more than may be asked ({tooMuchHad}) or asks nothing ({nothingAsked}) is refused",
                malformed == 400 && notJson == 415 && tooMuchHad == 400 && nothingAsked == 400);

            store.Put(BoxKind.Box, Id, [1, 2, 3], Token, out var tag);
            var have = new Dictionary<string, string> { [Id] = tag };
            using var thrice = http.PostAsync("/v1/box/read", Json(new { ids = new[] { Id, Id, Id }, have })).Result;
            var answer = thrice.Content.ReadFromJsonAsync<ReadResponse>().Result;
            var watch = Stopwatch.StartNew();
            var below = Status(http.PostAsync("/v1/box/read", Json(new { ids = new[] { Id }, have, wait = -5 })).Result);
            var took = watch.ElapsedMilliseconds;
            t.Check($"real server: an address asked for three times is answered once, and a wait below nothing is no wait ({took} ms)",
                answer is { Found.Count: 0, Same.Count: 1 } && below == 200 && took < 1000 && store.Watching == 0);
        }
        finally
        {
            Stop(app);
        }
    }

    /// <summary> New boxes come out of an allowance per caller; writing one's own boxes again does not. </summary>
    private static void NewBoxes(T t)
    {
        var app = Start();
        try
        {
            using var http = Client(app);
            var made = 0;
            for (var i = 1; i <= RelayApp.NewMeetingBoxes; i++)
            {
                if (Status(Put(http, "meet", i.ToString("x32"), [1])) == 200)
                    made++;
            }

            var oneMore = Status(Put(http, "meet", 0xffff.ToString("x32"), [1]));
            var ownAgain = Status(Put(http, "meet", 1.ToString("x32"), [2]));
            var setupBox = Status(Put(http, "box", 0xffff.ToString("x32"), [1]));
            t.Check($"real server: one caller makes {RelayApp.NewMeetingBoxes} meeting boxes, then is told to wait ({oneMore}), may still write its own again ({ownAgain}), and setup boxes come out of an allowance of their own ({setupBox})",
                made == RelayApp.NewMeetingBoxes && oneMore == 429 && ownAgain == 200 && setupBox == 200);
        }
        finally
        {
            Stop(app);
        }
    }

    /// <summary> One caller has only so many requests going at once, and an upload given up on stops counting. </summary>
    private static void Going(T t)
    {
        var app = Start();
        var uploads = new List<TcpClient>();
        try
        {
            using var http = Client(app);

            for (var i = 0; i < RelayApp.MaxInFlight; i++)
                uploads.Add(Begin(app, $"PUT /v1/box/{Id} HTTP/1.1", $"{RelayApp.TokenHeader}: {Token}", "Content-Length: 10"));

            var shut = Wait(() => Status(Get(http, null)) == 429);
            foreach (var upload in uploads)
                upload.Dispose();
            uploads.Clear();
            var open = Wait(() => Status(Get(http, null)) == 200);
            t.Check($"real server: one caller has {RelayApp.MaxInFlight} requests going at most, and uploads given up on halfway stop counting", shut && open);
        }
        finally
        {
            foreach (var upload in uploads)
                upload.Dispose();
            Stop(app);
        }
    }

    /// <summary> How often one caller may ask: so many times at once, then a few more every second. </summary>
    private static void Often(T t)
    {
        var app = Start();
        try
        {
            using var http = Client(app);
            var watch = Stopwatch.StartNew();
            var first = Asks(http, null);
            var took = watch.Elapsed.TotalSeconds;
            watch.Restart();
            Thread.Sleep(1000);
            var slept = watch.Elapsed.TotalSeconds;
            var more = Asks(http, null);
            var after = watch.Elapsed.TotalSeconds;
            t.Check($"real server: one caller may ask {RelayApp.Burst} times at once ({first} in {took:F2} s), and {RelayApp.PerSecond} times a second after that ({more} after {slept:F2} s)",
                first >= RelayApp.Burst && first <= RelayApp.Burst + 2 + took * RelayApp.PerSecond
                && more >= (int)(slept * RelayApp.PerSecond) && more <= 2 + after * RelayApp.PerSecond);
        }
        finally
        {
            Stop(app);
        }
    }

    /// <summary> Who counts as one caller: an address, a whole IPv6 /64, and behind a proxy the address it writes down, if it is the proxy. </summary>
    private static void WhoIsCalling(T t)
    {
        static string Key(string address) => RelayApp.CallerKey(IPAddress.Parse(address));
        t.Check("callers: an IPv4 address is one caller, also when it comes in over IPv6", Key("203.0.113.7") == "203.0.113.7" && Key("::ffff:203.0.113.7") == "203.0.113.7");
        t.Check("callers: a whole IPv6 /64 is one caller", Key("2001:db8:1:2::5") == Key("2001:db8:1:2:ffff:eeee:dddd:9") && Key("2001:db8:1:2::5") != Key("2001:db8:1:3::5"));

        static bool Believes(string? setting, string peer) => RelayApp.TrustedProxy(setting, NullLogger.Instance)(IPAddress.Parse(peer));
        t.Check("callers: X-Forwarded-For is believed from the proxy alone, also when it connects over IPv6",
            Believes("172.30.255.254", "172.30.255.254") && Believes("172.30.255.254", "::ffff:172.30.255.254") && !Believes("172.30.255.254", "172.30.0.9"));
        t.Check("callers: from proxies listed by network or address, from anybody with 1, and from nobody without a setting or with one that makes no sense",
            Believes("10.0.0.0/8, 192.0.2.1", "10.1.2.3") && Believes("10.0.0.0/8, 192.0.2.1", "192.0.2.1") && !Believes("10.0.0.0/8, 192.0.2.1", "192.0.2.2")
            && Believes("1", "198.51.100.1") && !Believes(null, "127.0.0.1") && !Believes("yes", "127.0.0.1"));

        var app = Start(trustProxy: "127.0.0.1");
        try
        {
            using var http = Client(app);
            var hammered = Asks(http, "203.0.113.7") < 1000;
            t.Check("real server: behind a proxy it believes, each address the proxy writes down is a caller of its own",
                hammered && Status(Get(http, "::ffff:203.0.113.7")) == 429 && Status(Get(http, "203.0.113.8")) == 200 && Status(Get(http, null)) == 200);
        }
        finally
        {
            Stop(app);
        }

        app = Start(trustProxy: "192.0.2.1");
        try
        {
            using var http = Client(app);
            t.Check("real server: from anybody but the proxy, X-Forwarded-For counts for nothing", Asks(http, "203.0.113.7") < 1000 && Status(Get(http, "203.0.113.8")) == 429);
        }
        finally
        {
            Stop(app);
        }
    }

    /// <summary> Stopping the mailbox does not sit out the reads it holds. </summary>
    private static void Stopping(T t)
    {
        var store = new MailboxStore();
        var app = Start(store);
        using var http = Client(app);
        var asking = http.PostAsync("/v1/box/read", Json(new { ids = new[] { Id }, wait = 20 }));
        var held = Wait(() => store.Watching == 1);
        var watch = Stopwatch.StartNew();
        var stopped = app.StopAsync().Wait(10_000);
        var took = watch.ElapsedMilliseconds;
        bool done;
        try
        {
            done = asking.Wait(3000);
            if (asking.IsCompletedSuccessfully)
                asking.Result.Dispose();
        }
        catch (AggregateException)
        {
            done = true;
        }

        app.DisposeAsync().AsTask().Wait();
        t.Check($"real server: stopping does not sit out a held read ({took} ms)", held && stopped && took < 5000 && done && store.Watching == 0);
    }

    /// <summary> What the mailbox writes in its log: how it started, and nothing of anybody's boxes, even when requests go wrong. </summary>
    private static void Quiet(T t)
    {
        const string setup = "secret-setup-contents";
        var file = Path.Combine(Path.GetTempPath(), $"entwine-boxes-{Guid.NewGuid():N}.bin");
        var before = Console.Out;
        var output = new StringWriter();
        Console.SetOut(TextWriter.Synchronized(output));
        try
        {
            var app = RelayApp.Build(["--urls", "http://127.0.0.1:0"], null, file, "1");
            app.StartAsync().Wait();
            try
            {
                using var http = Client(app);
                Status(Put(http, "box", Id, Encoding.ASCII.GetBytes(setup)));
                Status(http.PostAsync("/v1/box/read", Json(new { ids = new[] { Id }, have = new Dictionary<string, string> { [Id] = "0000000000000000" } })).Result);
                Status(Put(http, "box", Id, [1], "token-of-somebody-else!!"));
                Status(http.PostAsync("/v1/box/read", new StringContent("{\"ids\":[", Encoding.UTF8, "application/json")).Result);
                using (var big = Begin(app, $"PUT /v1/box/{Id} HTTP/1.1", $"{RelayApp.TokenHeader}: {Token}", "Content-Length: 70000"))
                    Answer(big);
                using (var streamed = Begin(app, "POST /v1/box/read HTTP/1.1", "Content-Type: application/json", "Transfer-Encoding: chunked"))
                {
                    var size = RelayApp.MaxBodyBytes + 100;
                    streamed.GetStream().Write(Encoding.ASCII.GetBytes($"{size:x}\r\n{new string('a', size)}\r\n"));
                    Answer(streamed);
                }

                using (var cut = Begin(app, $"PUT /v1/box/{Id} HTTP/1.1", $"{RelayApp.TokenHeader}: {Token}", "Content-Length: 100"))
                {
                    cut.GetStream().Write(new byte[10]);
                    Thread.Sleep(100);
                }

                Asks(http, null);
                Thread.Sleep(200);
            }
            finally
            {
                app.StopAsync().Wait();
                app.DisposeAsync().AsTask().Wait();
            }
        }
        finally
        {
            Console.SetOut(before);
            File.Delete(file);
            File.Delete(file + ".new");
        }

        var log = output.ToString();
        t.Check("quiet: the mailbox says how it started", log.Contains("Mailbox started with 0 boxes"));
        t.Check("quiet: and nothing of anybody's boxes or tokens, and no trouble of its own, while requests go wrong in every way",
            !log.Contains(Id) && !log.Contains(Token) && !log.Contains("token-of-somebody-else") && !log.Contains(setup) && !log.Contains("exception", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary> The mailbox's own numbers: counted, read on their own port only, and with nobody's address, token or content in them. </summary>
    private static void Numbers(T t)
    {
        t.Check("numbers: a request is sorted by what it is for",
            Insights.Sort("GET", "/") == (Route.Hello, -1) && Insights.Sort("POST", "/v1/online") == (Route.Online, -1)
            && Insights.Sort("PUT", $"/v1/live/{Id}") == (Route.Put, (int)BoxKind.Live) && Insights.Sort("POST", "/v1/meet/read") == (Route.Read, (int)BoxKind.Meet)
            && Insights.Sort("GET", $"/v1/box/{Id}") == (Route.Other, -1) && Insights.Sort("PUT", $"/v1/else/{Id}") == (Route.Other, -1)
            && Insights.Sort("PUT", $"/v1/box/{Id}/more") == (Route.Other, -1) && Insights.Sort("GET", "/metrics") == (Route.Other, -1));
        t.Check("numbers: only a plain version number is taken from what a caller calls itself",
            Insights.VersionOf("Entwine/1.3.0.0") == "1.3.0.0" && Insights.VersionOf("Entwine/1.3.0.0 (extra)") == "1.3.0.0" && Insights.VersionOf("Entwine/test") == "other"
            && Insights.VersionOf("Entwine/1..2") == "other" && Insights.VersionOf("Entwine/1.2.3.4.5") == "other" && Insights.VersionOf("Entwine/1.2\"}") == "other"
            && Insights.VersionOf("curl/8.0") == "other" && Insights.VersionOf(null) == "other" && Insights.VersionOf("Entwine/" + new string('1', 40)) == "other");

        long tick = 0;
        var many = new Insights(() => tick);
        for (var i = 0; i < 100; i++)
            many.CheckIn($"Entwine/9.{i}");
        var versions = many.Write(new MailboxStore(), new Presence(), 0).Split('\n').Count(line => line.StartsWith("entwine_checkins_total{", StringComparison.Ordinal));
        t.Check($"numbers: no more than {Insights.MostVersions} versions are told apart, the rest count as other ({versions} lines)", versions == Insights.MostVersions + 1);

        string Counted() => many.Write(new MailboxStore(), new Presence(), 0);
        tick = Insights.SilentMs - 1;
        for (var i = 1; i < Insights.MostVersions; i++)
            many.CheckIn($"Entwine/9.{i}");
        many.CheckIn("Entwine/10.0");
        t.Check("numbers: a new version does not push out one still heard from lately", !Counted().Contains("version=\"10.0\"") && Counted().Contains("version=\"9.0\""));
        tick = Insights.SilentMs;
        many.CheckIn("Entwine/10.0");
        many.CheckIn("Entwine/10.1");
        t.Check("numbers: it takes the place of one gone silent, and only of that one",
            Counted().Contains("version=\"10.0\"") && !Counted().Contains("version=\"9.0\"") && Counted().Contains("version=\"9.1\"") && !Counted().Contains("version=\"10.1\""));

        int port;
        using (var free = new TcpListener(IPAddress.Loopback, 0))
        {
            free.Start();
            port = ((IPEndPoint)free.LocalEndpoint).Port;
        }

        const string setup = "secret-setup-contents";
        const string first = "11111111111111111111111111111111", second = "22222222222222222222222222222222", third = "33333333333333333333333333333333";
        var store = new MailboxStore();
        var app = RelayApp.Build(["--urls", $"http://127.0.0.1:0;http://127.0.0.1:{port}"], store, null, null, insightsPort: port);
        app.StartAsync().Wait();
        try
        {
            using var http = new HttpClient { BaseAddress = new Uri(app.Urls.First(url => new Uri(url).Port != port)) };
            using var numbers = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}") };
            string Read() => numbers.GetStringAsync(RelayApp.InsightsPath).Result;
            int CheckIn(string token, string agent, bool gone = false)
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, "/v1/online") { Content = Json(new { token, gone }) };
                request.Headers.TryAddWithoutValidation("User-Agent", agent);
                return Status(http.SendAsync(request).Result);
            }

            Status(http.GetAsync("/").Result);
            Status(Put(http, "box", Id, Encoding.ASCII.GetBytes(setup)));
            Status(Put(http, "box", Id, [1], "token-of-somebody-else!!"));
            Status(http.PostAsync("/v1/box/read", Json(new { ids = new[] { Id } })).Result);
            CheckIn(first, "Entwine/1.3.0.0");
            CheckIn(second, "Entwine/1.3.0.0");
            CheckIn(third, "Entwine/<b>\"}");
            CheckIn(third, "Entwine/1.3.0.0", gone: true);

            var waiting = http.PostAsync("/v1/live/read", Json(new { ids = new[] { Id }, wait = 20 }));
            var held = Wait(() => store.Watching == 1);
            var during = Read();
            Status(Put(http, "live", Id, new byte[7]));
            var woke = waiting.Wait(3000) && Status(waiting.Result) == 200;
            var waitedOut = Status(http.PostAsync("/v1/meet/read", Json(new { ids = new[] { Id }, wait = 1 })).Result) == 200;

            var text = string.Empty;
            var counted = Wait(() =>
            {
                text = Read();
                return text.Contains("entwine_held_reads_ended_total{kind=\"meet\",why=\"waited\"} 1\n");
            });

            bool Has(string line) => text.Contains(line + "\n", StringComparison.Ordinal);
            t.Check("numbers: who is online, by version, with a made-up version as other and a goodbye not counted",
                counted && Has("entwine_online 2") && Has("entwine_checkins_total{version=\"1.3.0.0\"} 2") && Has("entwine_checkins_total{version=\"other\"} 1"));
            t.Check("numbers: requests by what they were for and how they were answered",
                Has("entwine_requests_total{route=\"hello\",code=\"200\"} 1") && Has("entwine_requests_total{route=\"put\",kind=\"box\",code=\"200\"} 1")
                && Has("entwine_requests_total{route=\"put\",kind=\"box\",code=\"403\"} 1") && Has("entwine_requests_total{route=\"read\",kind=\"box\",code=\"200\"} 1")
                && Has("entwine_requests_total{route=\"online\",code=\"200\"} 4") && Has("entwine_requests_total{route=\"put\",kind=\"live\",code=\"200\"} 1"));
            t.Check("numbers: the boxes held and the bytes in and out",
                Has("entwine_boxes{kind=\"box\"} 1") && Has($"entwine_box_bytes{{kind=\"box\"}} {setup.Length}") && Has($"entwine_bytes_in_total{{kind=\"box\"}} {setup.Length}")
                && Has($"entwine_bytes_out_total{{kind=\"box\"}} {setup.Length}") && Has("entwine_bytes_in_total{kind=\"live\"} 7") && Has("entwine_bytes_out_total{kind=\"live\"} 7")
                && Has($"entwine_boxes_room{{kind=\"box\"}} {MailboxStore.DefaultBox.MaxEntries}"));
            t.Check("numbers: held reads, while one is held and by how each ended, and their time is not counted as a request's",
                held && woke && waitedOut && during.Contains("entwine_held_reads 1\n") && Has("entwine_held_reads 0")
                && Has("entwine_held_reads_ended_total{kind=\"live\",why=\"written\"} 1") && Has("entwine_held_reads_ended_total{kind=\"live\",why=\"waited\"} 0")
                && Has("entwine_request_seconds_count{route=\"read\"} 1") && Has("entwine_request_seconds_bucket{route=\"read\",le=\"+Inf\"} 1"));

            var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries);
            var shape = new System.Text.RegularExpressions.Regex("^[a-z_]+(\\{[a-z]+=\"[A-Za-z0-9.+]*\"(,[a-z]+=\"[A-Za-z0-9.+]*\")*\\})? -?[0-9][0-9.E+-]*$");
            var odd = lines.Where(line => !line.StartsWith("# ", StringComparison.Ordinal) && !shape.IsMatch(line)).ToArray();
            t.Check($"numbers: every line is a name, plain labels and a number ({lines.Length} lines{(odd.Length > 0 ? ", odd: " + odd[0] : string.Empty)})", lines.Length > 60 && odd.Length == 0);
            t.Check("numbers: nobody's address, token, content or internet address is in them",
                !text.Contains(Id) && !text.Contains(Token) && !text.Contains(first) && !text.Contains(third) && !text.Contains(setup) && !text.Contains("127.0.0.1") && !text.Contains("<b>"));

            var before = text;
            Read();
            Read();
            var after = Read();
            string Requests(string all) => string.Join('\n', all.Split('\n').Where(line => line.StartsWith("entwine_requests_total", StringComparison.Ordinal)));
            var outside = Status(http.GetAsync(RelayApp.InsightsPath).Result);
            var mailboxThere = Status(numbers.GetAsync("/").Result);
            var writeThere = Status(Put(numbers, "box", second, [1]));
            t.Check($"numbers: read on their own port only, where nothing else answers, and reading them is not counted ({outside}, {mailboxThere}, {writeThere})",
                outside == 404 && mailboxThere == 404 && writeThere == 404 && Requests(before) == Requests(after) && store.Count(BoxKind.Box) == 1);
        }
        finally
        {
            Stop(app);
        }

        var plain = Start();
        try
        {
            using var http = Client(plain);
            t.Check("numbers: a mailbox that was given no port for them hands them out nowhere", Status(http.GetAsync(RelayApp.InsightsPath).Result) == 404);
        }
        finally
        {
            Stop(plain);
        }
    }

    /// <summary> A new real server on this computer, on a port of its own choosing, with no data file. </summary>
    private static WebApplication Start(MailboxStore? store = null, string? trustProxy = null)
    {
        var app = RelayApp.Build(["--urls", "http://127.0.0.1:0"], store, null, trustProxy);
        app.StartAsync().Wait();
        return app;
    }

    private static void Stop(WebApplication app)
    {
        app.StopAsync().Wait();
        app.DisposeAsync().AsTask().Wait();
    }

    private static HttpClient Client(WebApplication app) => new() { BaseAddress = new Uri(app.Urls.First()) };

    private static int Status(HttpResponseMessage response)
    {
        using (response)
            return (int)response.StatusCode;
    }

    private static StringContent Json(object question) => new(JsonSerializer.Serialize(question), Encoding.UTF8, "application/json");

    private static HttpResponseMessage Put(HttpClient http, string kind, string id, byte[] data, string token = Token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, $"/v1/{kind}/{id}") { Content = new ByteArrayContent(data) };
        request.Headers.Add(RelayApp.TokenHeader, token);
        return http.SendAsync(request).Result;
    }

    /// <summary> The greeting, asked as the address given, as a proxy would write it down. </summary>
    private static HttpResponseMessage Get(HttpClient http, string? forwardedFor)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/");
        if (forwardedFor != null)
            request.Headers.Add("X-Forwarded-For", forwardedFor);
        return http.SendAsync(request).Result;
    }

    /// <summary> Asks for the greeting until told to wait; how many answers came before that. </summary>
    private static int Asks(HttpClient http, string? forwardedFor)
    {
        var answered = 0;
        while (answered < 1000 && Status(Get(http, forwardedFor)) == 200)
            answered++;
        return answered;
    }

    /// <summary> Begins a request by hand, straight down a socket: the request line and headers given, and nothing after. </summary>
    private static TcpClient Begin(WebApplication app, string line, params string[] headers)
    {
        var address = new Uri(app.Urls.First());
        var socket = new TcpClient();
        socket.Connect(address.Host, address.Port);
        var head = new StringBuilder(line).Append("\r\nHost: ").Append(address.Authority).Append("\r\n");
        foreach (var header in headers)
            head.Append(header).Append("\r\n");
        socket.GetStream().Write(Encoding.ASCII.GetBytes(head.Append("\r\n").ToString()));
        return socket;
    }

    /// <summary> The status of the answer to a request begun by hand, or 0 when none came. </summary>
    private static int Answer(TcpClient socket)
    {
        var stream = socket.GetStream();
        stream.ReadTimeout = 5000;
        var answer = new byte[64];
        var got = 0;
        try
        {
            while (got < 12)
            {
                var more = stream.Read(answer, got, answer.Length - got);
                if (more == 0)
                    break;
                got += more;
            }
        }
        catch (IOException)
        {
        }

        var text = Encoding.ASCII.GetString(answer, 0, got);
        return got >= 12 && text.StartsWith("HTTP/1.1 ") && int.TryParse(text.AsSpan(9, 3), out var status) ? status : 0;
    }

    private static bool Wait(Func<bool> until, int milliseconds = 3000)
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
}
