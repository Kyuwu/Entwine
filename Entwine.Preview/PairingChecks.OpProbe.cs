using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Entwine.Companions;
using Entwine.Deform;
using Entwine.Pairing;
using Entwine.Tests;

namespace Entwine.Preview;

/// <summary>
/// A probe, not a check: counts what the real pairing service asks of the mailbox per minute, with the timings the
/// plugin ships with, in a handful of everyday situations. The mailbox is the one in memory, wrapped so every
/// request is counted with the size of what a real request would carry in its body.
/// Run: Entwine.Preview.exe opprobe traffic [seconds]
/// </summary>
internal sealed class CountingMailbox : IMailbox, IOnlineCount, ILiveMail
{
    private readonly MemoryMailbox inner;
    public readonly ConcurrentDictionary<string, long[]> Stats = new(StringComparer.Ordinal);

    public CountingMailbox(MemoryMailbox inner)
    {
        this.inner = inner;
        inner.Holds = true;
        inner.Live = true;
        inner.Online = 0;
        inner.Clock = () => Environment.TickCount64;
    }

    public bool CarriesLive => inner.CarriesLive;
    public bool CountsOnline => inner.CountsOnline;

    private void Add(string what, long up, long down, int ids = 0)
    {
        var row = Stats.GetOrAdd(what, _ => new long[4]);
        lock (row)
        {
            row[0]++;
            row[1] += up;
            row[2] += down;
            row[3] += ids;
        }
    }

    public long Requests => Stats.Values.Sum(row => Interlocked.Read(ref row[0]));

    public Dictionary<string, long[]> Snapshot()
    {
        var copy = new Dictionary<string, long[]>(StringComparer.Ordinal);
        foreach (var (key, row) in Stats)
        {
            lock (row)
                copy[key] = (long[])row.Clone();
        }

        return copy;
    }

    public async Task<int?> OnlineAsync(string token, bool gone, CancellationToken cancel)
    {
        var answer = await inner.OnlineAsync(token, gone, cancel).ConfigureAwait(false);
        Add("POST online", JsonSerializer.SerializeToUtf8Bytes(new { token }).Length, 14);
        return answer;
    }

    public async Task<PutResult> PutAsync(MailKind kind, string address, byte[] data, string token, CancellationToken cancel)
    {
        var result = await inner.PutAsync(kind, address, data, token, cancel).ConfigureAwait(false);
        Add($"PUT {kind}", data.Length, 0);
        return result;
    }

    public async Task<MailRead?> ReadAsync(MailKind kind, IReadOnlyList<string> addresses, IReadOnlyDictionary<string, string>? have, CancellationToken cancel, TimeSpan hold = default)
    {
        var up = JsonSerializer.SerializeToUtf8Bytes(new { ids = addresses, have, wait = (int)hold.TotalSeconds }).Length;
        var began = Stopwatch.GetTimestamp();
        MailRead? read;
        try
        {
            read = await inner.ReadAsync(kind, addresses, have, cancel, hold).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            Add($"READ {kind}{(hold > TimeSpan.Zero ? " (held)" : string.Empty)}", up, 0, addresses.Count);
            throw;
        }

        var down = 24L;
        if (read != null)
        {
            foreach (var (address, box) in read.Found)
                down += address.Length + box.Tag.Length + (box.Data.Length + 2) / 3 * 4 + 40;
            down += read.Same.Sum(address => address.Length + 3);
        }

        var waited = Stopwatch.GetElapsedTime(began).TotalSeconds;
        Add($"READ {kind}{(hold > TimeSpan.Zero ? (waited >= 1 ? " (held)" : " (asked to hold, answered at once)") : string.Empty)}", up, down, addresses.Count);
        return read;
    }
}

internal static partial class PairingChecks
{
    private sealed record Traffic(string Name, Action<FakeGame> Setup, Action<FakeGame>? Event = null, string? EventName = null);

    private static readonly string[] PairNames = ["Mira Sol", "Brio Two", "Nym Tavi", "Tali Moon"];

    private static void Strangers(FakeGame game, int count)
    {
        for (var i = 0; i < count; i++)
        {
            var seen = new Seen(40 + i, (ulong)(5000 + i), $"Stranger Number{(char)('A' + i % 26)}{(char)('a' + i / 26)}", FakeGame.HomeWorld, FakeGame.HomeWorldName, 3f + i, false, FakeGame.AddressAt(40 + i));
            game.Players.Add(seen);
        }
    }

    private static void Pairs(FakeGame game, int inSight)
    {
        for (var i = 0; i < PairNames.Length; i++)
        {
            var theirs = CharacterSetup.CreateOpen(PairNames[i]);
            theirs.Sanitize();
            game.Paired(PairNames[i], FakeGame.HomeWorld, FakeGame.HomeWorldName, theirs);
            if (i < inSight)
                game.Players.Add(new Seen(10 + i, (ulong)(1010 + i), PairNames[i], FakeGame.HomeWorld, FakeGame.HomeWorldName, 2f + i, false, FakeGame.AddressAt(10 + i)));
        }
    }

    private static string GlamourerLike(int seed, int characters = 2340)
    {
        var bytes = new byte[characters * 3 / 4];
        new Random(seed).NextBytes(bytes);
        return Convert.ToBase64String(bytes);
    }

    private static void CompanionOut(FakeGame game, int seed)
    {
        var state = GlamourerLike(seed);
        var look = new GameLook();
        (look.Customize[0], look.Customize[1], look.Customize[2], look.Customize[3], look.Customize[4]) = (4, 1, 1, 50, 8);
        look.Gear[1] = 6017;
        var list = new List<SharedCompanion>
        {
            new() { Name = "Lina Faye", Mode = SharedMode.Following, Look = look, LookHash = LookBox.Hash(state), LookSlot = 0, LookLength = (ushort)state.Length },
        };
        game.Companions.PretendShared = () => list;
        game.Companions.PretendLooks = () => [LookBox.ToBox(state), string.Empty, string.Empty, string.Empty];
    }

    public static void ProbeTraffic(int seconds)
    {
        var scenarios = new List<Traffic>
        {
            new("pairing off", game => game.Config.PairingEnabled = false),
            new("on, no pairs, nobody around (requests on, as a new user has it)", _ => { }),
            new("on, 4 pairs, not logged in (title screen), 40 players would be around", game => { Pairs(game, 2); Strangers(game, 40); game.Config.ActsEnabled = true; game.LogIn(string.Empty); }),
            new("on, no pairs, 40 players around (a city)", game => Strangers(game, 40)),
            new("on, no pairs, 40 players around, pair requests off", game => { Strangers(game, 40); game.Config.AcceptPairRequests = false; }),
            new("on, no pairs, 40 players around, can be found on", game => { Strangers(game, 40); game.Config.Findable = true; }),
            new("4 pairs, none in sight, nobody around", game => Pairs(game, 0)),
            new("4 pairs, 2 in sight, idle, touch with the mouse off", game => Pairs(game, 2),
                game => game.Config.SetupFor("Aria Vale").Give = game.Config.SetupFor("Aria Vale").Give > 0.5f ? 0.3f : 0.8f, "one setting of the user's setup changed"),
            new("4 pairs, 2 in sight, idle, touch with the mouse on", game => { Pairs(game, 2); game.Config.ActsEnabled = true; }),
            new("4 pairs, 2 in sight, idle, touch on, 40 players around", game => { Pairs(game, 2); game.Config.ActsEnabled = true; Strangers(game, 40); }),
            new("4 pairs, 2 in sight, touch on, one companion out with its exact look", game => { Pairs(game, 2); game.Config.ActsEnabled = true; CompanionOut(game, 1); },
                game => CompanionOut(game, 2), "the companion's look changed"),
            new("4 pairs, 2 in sight, touch on, auto-pair on with a sync plugin that syncs both", game =>
            {
                Pairs(game, 2);
                game.Config.ActsEnabled = true;
                game.Config.AutoPair = true;
                game.SyncPlugins["LightlessSync.GetHandledAddresses"] = () => [FakeGame.AddressAt(10), FakeGame.AddressAt(11)];
            }),
            new("no pairs, auto-pair on, a sync plugin syncs 6 players around who are no pairs", game =>
            {
                Strangers(game, 40);
                game.Config.AutoPair = true;
                game.SyncPlugins["LightlessSync.GetHandledAddresses"] = () => [.. Enumerable.Range(40, 6).Select(FakeGame.AddressAt)];
            }),
        };

        Console.WriteLine($"mailbox traffic, the timings the plugin ships with; each situation runs {seconds} s after 20 s to settle; a tick every 16 ms as the game gives");
        Console.WriteLine("sizes are request and answer bodies; every request also carries about 0.3 to 0.8 KB of HTTP headers each way that are not counted");
        var results = new string[scenarios.Count];
        var threads = new List<Thread>();
        for (var index = 0; index < scenarios.Count; index++)
        {
            var at = index;
            var thread = new Thread(() => results[at] = RunTraffic(scenarios[at], seconds)) { IsBackground = true };
            threads.Add(thread);
            thread.Start();
            Thread.Sleep(150);
        }

        foreach (var thread in threads)
            thread.Join();
        foreach (var text in results)
            Console.WriteLine(text);
    }

    private static string RunTraffic(Traffic scenario, int seconds)
    {
        var text = new System.Text.StringBuilder();
        var game = new FakeGame();
        game.LogIn("Aria Vale");
        game.Config.SetupFor("Aria Vale");
        game.Config.PairingEnabled = true;
        var counting = new CountingMailbox(game.Mailbox);
        game.Pairing.MailboxFactory = _ => counting;
        scenario.Setup(game);

        var syncAsked = 0;
        void Live(double forSeconds)
        {
            var clock = Stopwatch.StartNew();
            while (clock.Elapsed.TotalSeconds < forSeconds)
            {
                game.Pairing.Tick();
                Thread.Sleep(15);
            }
        }

        string Table(Dictionary<string, long[]> before, Dictionary<string, long[]> after, double minutes, bool perMinute)
        {
            var rows = new System.Text.StringBuilder();
            long count = 0, up = 0, down = 0;
            foreach (var key in after.Keys.OrderBy(k => k))
            {
                var was = before.TryGetValue(key, out var b) ? b : new long[4];
                var now = after[key];
                var (n, u, d, ids) = (now[0] - was[0], now[1] - was[1], now[2] - was[2], now[3] - was[3]);
                if (n == 0)
                    continue;

                count += n;
                up += u;
                down += d;
                rows.AppendLine(perMinute
                    ? $"      {key,-46} {n / minutes,6:F1}/min  up {u / minutes / 1024,6:F2} KB/min  down {d / minutes / 1024,6:F2} KB/min{(ids > 0 ? $"  ({(double)ids / n:F0} boxes asked about each)" : string.Empty)}"
                    : $"      {key,-46} {n,4}  up {u / 1024.0,6:F2} KB  down {d / 1024.0,6:F2} KB");
            }

            rows.Insert(0, perMinute
                ? $"    total {count / minutes:F1} requests/min, up {up / minutes / 1024:F2} KB/min, down {down / minutes / 1024:F2} KB/min\n"
                : $"    total {count} requests, up {up / 1024.0:F2} KB, down {down / 1024.0:F2} KB\n");
            return rows.ToString();
        }

        var start = counting.Snapshot();
        Live(20);
        var settled = counting.Snapshot();
        syncAsked = game.SyncAsked;
        Live(seconds);
        var steady = counting.Snapshot();
        var asked = game.SyncAsked - syncAsked;

        text.AppendLine($"== {scenario.Name}");
        text.AppendLine("  first 20 s (start-up):");
        text.Append(Table(start, settled, 1, perMinute: false));
        text.AppendLine($"  steady, over {seconds} s:");
        text.Append(Table(settled, steady, seconds / 60.0, perMinute: true));
        if (asked > 0)
            text.AppendLine($"    sync plugins asked over IPC: {asked / (seconds / 60.0):F0} calls/min");

        if (scenario.Event != null)
        {
            scenario.Event(game);
            Live(15);
            var after = counting.Snapshot();
            text.AppendLine($"  then {scenario.EventName}; the 15 s after it (the steady traffic of 15 s is in there too):");
            text.Append(Table(steady, after, 1, perMinute: false));
        }

        game.Config.PairingEnabled = false;
        game.Pairing.Tick();
        game.Pairing.Dispose();
        return text.ToString();
    }
}
