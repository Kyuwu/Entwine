using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace Entwine.Relay;

/// <summary> What a request is for, as far as the numbers go. </summary>
public enum Route
{
    Hello,
    Online,
    Put,
    Read,
    Other,
}

/// <summary> How a held read ended. </summary>
public enum HeldEnd
{
    Written,
    WaitedOut,
    Left,
}

/// <summary> The mailbox's own numbers: how much it does, never for whom. No address, token or caller goes in. </summary>
public sealed class Insights
{
    private const string OtherVersion = "other";

    /// <summary> The most Entwine versions told apart; any more count as "other". </summary>
    public const int MostVersions = 48;

    /// <summary> A version nobody checked in with for this long gives up its place when a new one needs it. </summary>
    public const long SilentMs = 60 * 60 * 1000;

    /// <summary> The steps a request's time is sorted into, in seconds. </summary>
    private static readonly double[] Steps = [0.001, 0.005, 0.025, 0.1, 0.5, 2.5];

    private static readonly Route[] Routes = Enum.GetValues<Route>();
    private static readonly BoxKind[] Kinds = Enum.GetValues<BoxKind>();
    private static readonly HeldEnd[] Ends = Enum.GetValues<HeldEnd>();

    private sealed class Count
    {
        public long Value;
        public long LastTick;
    }

    private readonly ConcurrentDictionary<(Route Route, int Kind, int Code), Count> requests = new();
    private readonly ConcurrentDictionary<string, Count> checkIns = new(StringComparer.Ordinal);
    private readonly long[][] times = Routes.Select(_ => new long[Steps.Length + 1]).ToArray();
    private readonly long[] timeTicks = new long[Routes.Length];
    private readonly long[] bytesIn = new long[Kinds.Length];
    private readonly long[] bytesOut = new long[Kinds.Length];
    private readonly long[][] heldEnds = Kinds.Select(_ => new long[Ends.Length]).ToArray();
    private readonly double started = Now();
    private readonly Func<long> ticks;
    private readonly Lock newVersion = new();
    private long ranOut;
    private long saves;
    private long savesFailed;
    private long savedAt;
    private long loaded;

    public Insights(Func<long>? ticks = null) => this.ticks = ticks ?? (() => Environment.TickCount64);

    private static double Now() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0;

    /// <summary> Which sort of request this is, and for which sort of box (-1 for none). </summary>
    public static (Route Route, int Kind) Sort(string method, string? path)
    {
        path ??= string.Empty;
        if (path == "/")
            return (method == "GET" ? Route.Hello : Route.Other, -1);
        if (path == "/v1/online")
            return (method == "POST" ? Route.Online : Route.Other, -1);
        if (!path.StartsWith("/v1/", StringComparison.Ordinal))
            return (Route.Other, -1);

        var rest = path.AsSpan(4);
        var slash = rest.IndexOf('/');
        if (slash <= 0)
            return (Route.Other, -1);

        var kind = rest[..slash] switch
        {
            "meet" => (int)BoxKind.Meet,
            "box" => (int)BoxKind.Box,
            "live" => (int)BoxKind.Live,
            _ => -1,
        };
        var tail = rest[(slash + 1)..];
        if (kind < 0 || tail.IsEmpty || tail.Contains('/'))
            return (Route.Other, -1);
        if (method == "POST" && tail is "read")
            return (Route.Read, kind);
        return method == "PUT" ? (Route.Put, kind) : (Route.Other, -1);
    }

    /// <summary> The Entwine version a User-Agent names, or "other". </summary>
    public static string VersionOf(string? userAgent)
    {
        const string Lead = "Entwine/";
        if (userAgent == null || !userAgent.StartsWith(Lead, StringComparison.Ordinal))
            return "other";

        var text = userAgent.AsSpan(Lead.Length);
        var space = text.IndexOf(' ');
        if (space >= 0)
            text = text[..space];
        if (text.Length is < 3 or > 23 || !char.IsAsciiDigit(text[0]) || !char.IsAsciiDigit(text[^1]))
            return "other";

        var dots = 0;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '.')
            {
                if (text[i - 1] == '.')
                    return "other";
                dots++;
            }
            else if (!char.IsAsciiDigit(text[i]))
            {
                return "other";
            }
        }

        return dots is >= 1 and <= 3 ? text.ToString() : "other";
    }

    /// <summary> A request is over: what it was, how it was answered, and how long it took (not for a read that was held). </summary>
    public void Request(Route route, int kind, int code, TimeSpan took, bool held)
    {
        Interlocked.Increment(ref requests.GetOrAdd((route, kind, code), static _ => new Count()).Value);
        if (held)
            return;

        var seconds = took.TotalSeconds;
        var step = 0;
        while (step < Steps.Length && seconds > Steps[step])
            step++;
        Interlocked.Increment(ref times[(int)route][step]);
        Interlocked.Add(ref timeTicks[(int)route], took.Ticks);
    }

    /// <summary> A plugin checked in as online. </summary>
    public void CheckIn(string? userAgent)
    {
        var version = VersionOf(userAgent);
        if (!checkIns.TryGetValue(version, out var count))
            count = Place(version);
        Interlocked.Exchange(ref count.LastTick, ticks());
        Interlocked.Increment(ref count.Value);
    }

    /// <summary> A count for a version not seen before: a free place, else that of the longest silent one, else "other". </summary>
    private Count Place(string version)
    {
        lock (newVersion)
        {
            if (checkIns.TryGetValue(version, out var known))
                return known;

            var now = ticks();
            var named = checkIns.Where(pair => pair.Key != OtherVersion).ToArray();
            if (version != OtherVersion && named.Length >= MostVersions)
            {
                var oldest = named.MinBy(pair => Interlocked.Read(ref pair.Value.LastTick));
                if (now - Interlocked.Read(ref oldest.Value.LastTick) >= SilentMs)
                    checkIns.TryRemove(oldest.Key, out _);
                else
                    version = OtherVersion;
            }

            return checkIns.GetOrAdd(version, static (_, tick) => new Count { LastTick = tick }, now);
        }
    }

    public void In(BoxKind kind, int bytes) => Interlocked.Add(ref bytesIn[(int)kind], bytes);

    public void Out(BoxKind kind, long bytes) => Interlocked.Add(ref bytesOut[(int)kind], bytes);

    public void Held(BoxKind kind, HeldEnd end) => Interlocked.Increment(ref heldEnds[(int)kind][(int)end]);

    public void RanOut(int boxes) => Interlocked.Add(ref ranOut, boxes);

    public void Loaded(int boxes) => Interlocked.Exchange(ref loaded, boxes);

    public void Saved(bool worked)
    {
        if (worked)
        {
            Interlocked.Increment(ref saves);
            Interlocked.Exchange(ref savedAt, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        }
        else
        {
            Interlocked.Increment(ref savesFailed);
        }
    }

    private static string Name(BoxKind kind) => kind switch { BoxKind.Meet => "meet", BoxKind.Live => "live", _ => "box" };

    private static string Name(Route route) => route switch { Route.Hello => "hello", Route.Online => "online", Route.Put => "put", Route.Read => "read", _ => "other" };

    private static string Name(HeldEnd end) => end switch { HeldEnd.Written => "written", HeldEnd.WaitedOut => "waited", _ => "left" };

    /// <summary> Everything, as Prometheus reads it. </summary>
    public string Write(MailboxStore store, Presence presence, int callers)
    {
        var text = new StringBuilder(4096);
        void Head(string name, string type, string help) => text.Append("# HELP ").Append(name).Append(' ').Append(help).Append('\n').Append("# TYPE ").Append(name).Append(' ').Append(type).Append('\n');
        void Line(string name, string labels, double value)
        {
            text.Append(name);
            if (labels.Length > 0)
                text.Append('{').Append(labels).Append('}');
            text.Append(' ').Append(value.ToString("R", CultureInfo.InvariantCulture)).Append('\n');
        }

        Head("entwine_online", "gauge", "Plugins with pairing on that checked in lately.");
        Line("entwine_online", "", presence.Count);

        Head("entwine_checkins_total", "counter", "Check-ins as online, about one a minute per plugin, by Entwine version.");
        foreach (var (version, count) in checkIns.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            Line("entwine_checkins_total", $"version=\"{version}\"", Interlocked.Read(ref count.Value));

        Head("entwine_callers", "gauge", "Internet addresses with a request going or an allowance in use.");
        Line("entwine_callers", "", callers);

        Head("entwine_boxes", "gauge", "Boxes held right now.");
        foreach (var kind in Kinds)
            Line("entwine_boxes", $"kind=\"{Name(kind)}\"", store.Count(kind));
        Line("entwine_boxes", "kind=\"brief\"", store.Briefs);
        Head("entwine_boxes_room", "gauge", "The most boxes it may hold.");
        foreach (var kind in Kinds)
            Line("entwine_boxes_room", $"kind=\"{Name(kind)}\"", store.Limits(kind).MaxEntries);
        Line("entwine_boxes_room", "kind=\"brief\"", store.BriefLimits.MaxEntries);
        Head("entwine_box_bytes", "gauge", "Bytes in the boxes held right now.");
        foreach (var kind in Kinds)
            Line("entwine_box_bytes", $"kind=\"{Name(kind)}\"", store.Bytes(kind));
        Head("entwine_boxes_run_out_total", "counter", "Boxes thrown away because nobody wrote them again in time.");
        Line("entwine_boxes_run_out_total", "", Interlocked.Read(ref ranOut));

        Head("entwine_requests_total", "counter", "Requests answered, by what they were for and the answer's status (499: the caller left first).");
        foreach (var (key, count) in requests.OrderBy(pair => pair.Key))
        {
            var kind = key.Kind >= 0 ? $",kind=\"{Name((BoxKind)key.Kind)}\"" : string.Empty;
            Line("entwine_requests_total", $"route=\"{Name(key.Route)}\"{kind},code=\"{key.Code}\"", Interlocked.Read(ref count.Value));
        }

        Head("entwine_request_seconds", "histogram", "How long a request took. Reads that were held are left out.");
        foreach (var route in Routes)
        {
            var label = $"route=\"{Name(route)}\"";
            long sum = 0;
            for (var step = 0; step <= Steps.Length; step++)
            {
                sum += Interlocked.Read(ref times[(int)route][step]);
                var upTo = step < Steps.Length ? Steps[step].ToString("R", CultureInfo.InvariantCulture) : "+Inf";
                Line("entwine_request_seconds_bucket", $"{label},le=\"{upTo}\"", sum);
            }

            Line("entwine_request_seconds_sum", label, TimeSpan.FromTicks(Interlocked.Read(ref timeTicks[(int)route])).TotalSeconds);
            Line("entwine_request_seconds_count", label, sum);
        }

        Head("entwine_held_reads", "gauge", "Reads held right now, waiting for a box to be written.");
        Line("entwine_held_reads", "", store.Watching);
        Head("entwine_held_reads_ended_total", "counter", "Held reads that ended: a box was written, the wait ran out, or the caller left.");
        foreach (var kind in Kinds)
        {
            foreach (var end in Ends)
                Line("entwine_held_reads_ended_total", $"kind=\"{Name(kind)}\",why=\"{Name(end)}\"", Interlocked.Read(ref heldEnds[(int)kind][(int)end]));
        }

        Head("entwine_bytes_in_total", "counter", "Bytes written into boxes.");
        foreach (var kind in Kinds)
            Line("entwine_bytes_in_total", $"kind=\"{Name(kind)}\"", Interlocked.Read(ref bytesIn[(int)kind]));
        Head("entwine_bytes_out_total", "counter", "Bytes of boxes handed out.");
        foreach (var kind in Kinds)
            Line("entwine_bytes_out_total", $"kind=\"{Name(kind)}\"", Interlocked.Read(ref bytesOut[(int)kind]));

        Head("entwine_boxes_loaded", "gauge", "Setup boxes read from the file at the start.");
        Line("entwine_boxes_loaded", "", Interlocked.Read(ref loaded));
        Head("entwine_saves_total", "counter", "Times the setup boxes were written to the file.");
        Line("entwine_saves_total", "", Interlocked.Read(ref saves));
        Head("entwine_saves_failed_total", "counter", "Times that could not be done.");
        Line("entwine_saves_failed_total", "", Interlocked.Read(ref savesFailed));
        Head("entwine_saved_time_seconds", "gauge", "When the file was last written, as Unix time; 0 for never.");
        Line("entwine_saved_time_seconds", "", Interlocked.Read(ref savedAt));

        Head("process_start_time_seconds", "gauge", "When the mailbox started, as Unix time.");
        Line("process_start_time_seconds", "", started);
        Head("process_resident_memory_bytes", "gauge", "Memory the mailbox takes.");
        Line("process_resident_memory_bytes", "", Environment.WorkingSet);
        Head("process_cpu_seconds_total", "counter", "Processor time the mailbox has used.");
        using (var process = Process.GetCurrentProcess())
            Line("process_cpu_seconds_total", "", process.TotalProcessorTime.TotalSeconds);
        Head("entwine_heap_bytes", "gauge", "Memory in use by what the mailbox holds.");
        Line("entwine_heap_bytes", "", GC.GetTotalMemory(false));
        Head("entwine_threads", "gauge", "Threads in the pool.");
        Line("entwine_threads", "", ThreadPool.ThreadCount);
        Head("entwine_work_waiting", "gauge", "Pieces of work waiting for a thread.");
        Line("entwine_work_waiting", "", ThreadPool.PendingWorkItemCount);

        return text.ToString();
    }
}
