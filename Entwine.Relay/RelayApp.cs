using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Microsoft.AspNetCore.Server.Kestrel.Core;

namespace Entwine.Relay;

/// <summary> What a client sends to read boxes: their addresses, and for the ones it has, which version. </summary>
public sealed class ReadRequest
{
    public List<string>? Ids { get; set; }
    public Dictionary<string, string>? Have { get; set; }

    /// <summary> How many seconds the mailbox may hold the answer while none of the boxes is new to the client. </summary>
    public int Wait { get; set; }
}

public sealed class FoundBox
{
    public string Etag { get; set; } = string.Empty;
    public string Data { get; set; } = string.Empty;

    /// <summary> For a live box only: how many milliseconds ago it was last written. </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? Age { get; set; }
}

/// <summary> The answer: the boxes that are new to the client, and the ones that are still as it has them. </summary>
public sealed class ReadResponse
{
    public Dictionary<string, FoundBox> Found { get; set; } = new();
    public List<string> Same { get; set; } = new();
}

/// <summary> What a plugin with pairing on sends about once a minute: its random token, or that it is going. </summary>
public sealed class OnlineRequest
{
    public string? Token { get; set; }
    public bool Gone { get; set; }
}

/// <summary> The web face of the mailbox. </summary>
public static class RelayApp
{
    public const int MaxIdsPerRead = 64;
    public const string TokenHeader = "X-Write-Token";

    /// <summary> The longest a read is held, in seconds. </summary>
    public const int MaxWaitSeconds = 25;

    /// <summary> The most any request may carry. </summary>
    public const int MaxBodyBytes = 16 * 1024;

    /// <summary> How many reads of one address may be held at the same time; one more is answered at once. </summary>
    private const int MaxWaitsPerCaller = 8;

    /// <summary> Requests one address may make: this many at once, and this many more every second after. </summary>
    public const double Burst = 120;
    public const double PerSecond = 3;

    /// <summary> The same for live boxes, which have an allowance of their own. </summary>
    public const double LiveBurst = 60;
    public const double LivePerSecond = 15;

    /// <summary> Requests one address may have going at the same time, held reads included. </summary>
    public const int MaxInFlight = 32;

    /// <summary> New boxes one address may make, as opposed to writing its own again: this many at once, and as many again over a day (setup boxes) or three minutes (meeting boxes). </summary>
    public const int NewSetupBoxes = 256;
    public const int NewMeetingBoxes = 64;
    private const double SetupBoxesRefillMs = 24 * 60 * 60 * 1000.0;
    private const double MeetingBoxesRefillMs = 3 * 60 * 1000.0;

    /// <summary> New live boxes one address may make: this many at once, and as many again over ten minutes. </summary>
    public const int NewLiveBoxes = 256;
    private const double LiveBoxesRefillMs = 10 * 60 * 1000.0;

    /// <summary> New brief boxes a caller may make in ten minutes: a few for each stranger met in a crowd. </summary>
    public const int NewBriefBoxes = 600;
    private const double BriefBoxesRefillMs = 10 * 60 * 1000.0;

    /// <summary> The mailbox's own lines in the log: how it started, and when it is full. </summary>
    private const string LogCategory = "Entwine.Relay";

    /// <summary> How often, at most, it says that it is full. </summary>
    private const long FullSaidEveryMs = 60 * 60 * 1000;

    private static readonly object CallerItem = new();
    private static readonly object CallerKeyItem = new();
    private static readonly object LiveItem = new();
    private static readonly object HeldItem = new();

    /// <summary> Where the numbers are read, on their own port only. </summary>
    public const string InsightsPath = "/metrics";

    /// <summary> The most a check-in may carry: a token and a word. </summary>
    private const int MaxOnlineBytes = 256;

    /// <summary> What one caller may still do. </summary>
    private sealed class Bucket
    {
        public double Tokens = Burst;
        public double LiveTokens = LiveBurst;
        public double SetupBoxes = NewSetupBoxes;
        public double MeetingBoxes = NewMeetingBoxes;
        public double LiveBoxes = NewLiveBoxes;
        public double BriefBoxes = NewBriefBoxes;
        public long LastTick = Environment.TickCount64;

        /// <summary> Requests going right now, and how many of them are held reads. </summary>
        public int InFlight;
        public int Holding;

        /// <summary> Tops the allowances up for the time since the last time. </summary>
        public void Refill()
        {
            var now = Environment.TickCount64;
            var elapsed = now - LastTick;
            LastTick = now;
            Tokens = Math.Min(Burst, Tokens + elapsed * (PerSecond / 1000));
            LiveTokens = Math.Min(LiveBurst, LiveTokens + elapsed * (LivePerSecond / 1000));
            LiveBoxes = Math.Min(NewLiveBoxes, LiveBoxes + elapsed * (NewLiveBoxes / LiveBoxesRefillMs));
            BriefBoxes = Math.Min(NewBriefBoxes, BriefBoxes + elapsed * (NewBriefBoxes / BriefBoxesRefillMs));
            SetupBoxes = Math.Min(NewSetupBoxes, SetupBoxes + elapsed * (NewSetupBoxes / SetupBoxesRefillMs));
            MeetingBoxes = Math.Min(NewMeetingBoxes, MeetingBoxes + elapsed * (NewMeetingBoxes / MeetingBoxesRefillMs));
        }

        /// <summary> Full again in every way, with nothing going: no different from a new one. </summary>
        public bool AsGoodAsNew => InFlight == 0 && Tokens >= Burst && LiveTokens >= LiveBurst && SetupBoxes >= NewSetupBoxes && MeetingBoxes >= NewMeetingBoxes && LiveBoxes >= NewLiveBoxes
                                    && BriefBoxes >= NewBriefBoxes;

        /// <summary> Takes one new box of the kind out of the allowance; false when none is left. </summary>
        public bool TryMake(BoxKind kind, bool brief = false)
        {
            lock (this)
            {
                Refill();
                if (kind == BoxKind.Meet)
                {
                    if (MeetingBoxes < 1)
                        return false;
                    MeetingBoxes -= 1;
                }
                else if (kind == BoxKind.Live)
                {
                    if (LiveBoxes < 1)
                        return false;
                    LiveBoxes -= 1;
                }
                else if (brief)
                {
                    if (BriefBoxes < 1)
                        return false;
                    BriefBoxes -= 1;
                }
                else
                {
                    if (SetupBoxes < 1)
                        return false;
                    SetupBoxes -= 1;
                }

                return true;
            }
        }
    }

    /// <summary> Sets the mailbox up. </summary>
    public static WebApplication Build(string[] args, MailboxStore? store = null, string? dataFile = null, string? trustProxy = null, Presence? presence = null, Insights? insights = null, int insightsPort = 0)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.Logging.ClearProviders();
        builder.Logging.AddSimpleConsole(options => options.SingleLine = true);
        builder.Logging.SetMinimumLevel(LogLevel.Warning);

        builder.Logging.AddFilter(LogCategory, LogLevel.Information);
        builder.Services.Configure<KestrelServerOptions>(options =>
        {
            options.Limits.MaxRequestBodySize = MaxBodyBytes;
            options.AddServerHeader = false;
        });

        store ??= new MailboxStore();
        presence ??= new Presence();
        insights ??= new Insights();
        builder.Services.AddSingleton(store);
        var app = builder.Build();
        var log = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger(LogCategory);
        var lifetime = app.Lifetime;

        var believed = TrustedProxy(trustProxy, log);
        var buckets = new ConcurrentDictionary<string, Bucket>(StringComparer.Ordinal);

        if (insightsPort > 0)
        {
            log.LogInformation("The mailbox's numbers are read at port {Port}, {Path}", insightsPort, InsightsPath);
            app.Use(async (context, next) =>
            {
                if (context.Connection.LocalPort != insightsPort)
                {
                    await next(context);
                    return;
                }

                if (!HttpMethods.IsGet(context.Request.Method) || context.Request.Path.Value != InsightsPath)
                {
                    context.Response.StatusCode = StatusCodes.Status404NotFound;
                    return;
                }

                context.Response.ContentType = "text/plain; version=0.0.4; charset=utf-8";
                context.Response.Headers.CacheControl = "no-store";
                await context.Response.WriteAsync(insights.Write(store, presence, buckets.Count), context.RequestAborted);
            });
        }

        app.Use(async (context, next) =>
        {
            var began = System.Diagnostics.Stopwatch.GetTimestamp();
            var (route, sort) = Insights.Sort(context.Request.Method, context.Request.Path.Value);
            var caller = Caller(context, believed);
            var bucket = buckets.GetOrAdd(caller, static _ => new Bucket());

            var live = context.Request.Path.StartsWithSegments("/v1/live", StringComparison.Ordinal);
            bool allowed;
            lock (bucket)
            {
                bucket.Refill();
                allowed = (live ? bucket.LiveTokens : bucket.Tokens) >= 1 && bucket.InFlight < MaxInFlight;
                if (allowed)
                {
                    if (live)
                        bucket.LiveTokens -= 1;
                    else
                        bucket.Tokens -= 1;
                    bucket.InFlight++;
                }
            }

            if (!allowed)
            {
                context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                context.Response.Headers.RetryAfter = "5";
                insights.Request(route, sort, StatusCodes.Status429TooManyRequests, System.Diagnostics.Stopwatch.GetElapsedTime(began), held: false);
                return;
            }

            context.Items[CallerItem] = bucket;
            context.Items[CallerKeyItem] = caller;
            context.Items[LiveItem] = live;
            context.Response.Headers.CacheControl = "no-store";
            context.Response.Headers.XContentTypeOptions = "nosniff";
            var failed = false;
            try
            {
                await next(context);
            }
            catch
            {
                failed = true;
                throw;
            }
            finally
            {
                lock (bucket)
                    bucket.InFlight--;

                var code = context.RequestAborted.IsCancellationRequested ? 499 : failed ? StatusCodes.Status500InternalServerError : context.Response.StatusCode;
                insights.Request(route, sort, code, System.Diagnostics.Stopwatch.GetElapsedTime(began), held: context.Items.ContainsKey(HeldItem));
            }
        });

        app.MapGet("/", () => Results.Json(new { name = "entwine-mailbox", version = 1, wait = MaxWaitSeconds, online = 1, live = 1, brief = 1 }));

        app.MapPost("/v1/online", async (HttpRequest request) =>
        {
            if (!request.HasJsonContentType())
                return Results.StatusCode(StatusCodes.Status415UnsupportedMediaType);
            if (request.ContentLength > MaxOnlineBytes)
                return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);

            var buffer = new byte[MaxOnlineBytes + 1];
            var (read, failed) = await ReadBodyAsync(request, buffer);
            if (failed is { } refusal)
                return refusal;
            if (read > MaxOnlineBytes)
                return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);

            OnlineRequest? body;
            try
            {
                body = JsonSerializer.Deserialize<OnlineRequest>(buffer.AsSpan(0, read), JsonSerializerOptions.Web);
            }
            catch (JsonException)
            {
                return Results.BadRequest();
            }

            if (body?.Token is not { } token || !MailboxStore.IsAddress(token))
                return Results.BadRequest();

            var caller = request.HttpContext.Items.TryGetValue(CallerKeyItem, out var key) && key is string name ? name : "unknown";
            var online = body.Gone ? presence.Gone(token, caller) : presence.Seen(token, caller);
            if (!body.Gone)
                insights.CheckIn(request.Headers.UserAgent.ToString());
            return Results.Json(new { online });
        });

        var saidFullAt = -FullSaidEveryMs;
        void SayFull(BoxKind which, bool brief)
        {
            var now = Environment.TickCount64;
            var last = Interlocked.Read(ref saidFullAt);
            if (now - last >= FullSaidEveryMs && Interlocked.CompareExchange(ref saidFullAt, now, last) == last)
                log.LogWarning("The mailbox is full: it holds as many {Kind} boxes as it may, and turns new ones away", which switch { BoxKind.Meet => "meeting", BoxKind.Live => "live", _ => brief ? "brief" : "setup" });
        }

        app.MapPut("/v1/{kind}/{id}", async (string kind, string id, HttpRequest request, MailboxStore boxes) =>
        {
            if (!TryKind(kind, out var which) || !MailboxStore.IsAddress(id) || !LetInAs(request.HttpContext, which))
                return Results.BadRequest();

            var token = request.Headers[TokenHeader].ToString();
            if (!MailboxStore.IsToken(token))
                return Results.BadRequest();

            var limit = boxes.Limits(which).MaxBytes;
            if (request.ContentLength > limit)
                return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);

            var buffer = new byte[limit + 1];
            var (read, failed) = await ReadBodyAsync(request, buffer);
            if (failed is { } refusal)
                return refusal;

            var bucket = BucketOf(request.HttpContext);
            var brief = which == BoxKind.Box && request.Query["brief"] == "1";
            var outcome = boxes.Put(which, id, buffer.AsSpan(0, read), token, out var tag, () => bucket.TryMake(which, brief), brief);
            if (outcome == PutOutcome.Full)
                SayFull(which, brief);
            if (outcome == PutOutcome.Stored)
                insights.In(which, read);

            return outcome switch
            {
                PutOutcome.Stored => Results.Json(new { etag = tag }),
                PutOutcome.NotYours => Results.StatusCode(StatusCodes.Status403Forbidden),
                PutOutcome.TooLarge => Results.StatusCode(StatusCodes.Status413PayloadTooLarge),
                PutOutcome.Full => Results.StatusCode(StatusCodes.Status507InsufficientStorage),
                PutOutcome.TooMany => Results.StatusCode(StatusCodes.Status429TooManyRequests),
                _ => Results.BadRequest(),
            };
        });

        app.MapPost("/v1/{kind}/read", async (string kind, HttpRequest request, MailboxStore boxes) =>
        {
            if (!TryKind(kind, out var which) || !LetInAs(request.HttpContext, which))
                return Results.BadRequest();

            var (body, failed) = await ReadQuestionAsync(request);
            if (failed is { } refusal)
                return refusal;
            if (body == null || body.Ids is not { Count: > 0 and <= MaxIdsPerRead } || body.Have is { Count: > MaxIdsPerRead })
                return Results.BadRequest();

            var ids = body.Ids.Where(MailboxStore.IsAddress).Distinct(StringComparer.Ordinal).ToArray();
            var have = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var id in ids)
            {
                if (body.Have != null && body.Have.TryGetValue(id, out var known) && known != null)
                    have[id] = known;
            }

            var wait = Math.Clamp(body.Wait, 0, MaxWaitSeconds);
            if (wait == 0)
                return Results.Json(Look(boxes, which, ids, have, insights));

            var bucket = BucketOf(request.HttpContext);
            bool holds;
            lock (bucket)
            {
                holds = bucket.Holding < MaxWaitsPerCaller;
                if (holds)
                    bucket.Holding++;
            }

            if (!holds)
                return Results.Json(Look(boxes, which, ids, have, insights));

            try
            {
                using var watch = boxes.WatchFor(which, ids);
                var answer = Look(boxes, which, ids, have, insights);
                if (answer.Found.Count > 0 || watch == null)
                    return Results.Json(answer);

                request.HttpContext.Items[HeldItem] = true;
                var end = HeldEnd.Written;
                using var ending = CancellationTokenSource.CreateLinkedTokenSource(request.HttpContext.RequestAborted, lifetime.ApplicationStopping);
                try
                {
                    await watch.Written.WaitAsync(TimeSpan.FromSeconds(wait), ending.Token);
                }
                catch (TimeoutException)
                {
                    end = HeldEnd.WaitedOut;
                }
                catch (OperationCanceledException)
                {
                    end = HeldEnd.Left;
                    if (request.HttpContext.RequestAborted.IsCancellationRequested)
                        return Results.Empty;
                }
                finally
                {
                    insights.Held(which, end);
                }

                return Results.Json(Look(boxes, which, ids, have, insights));
            }
            finally
            {
                lock (bucket)
                    bucket.Holding--;
            }
        });

        if (!string.IsNullOrWhiteSpace(dataFile))
        {
            var loaded = store.Load(dataFile, out var problem);
            insights.Loaded(loaded);
            if (problem == null)
                log.LogInformation("Mailbox started with {Loaded} boxes from {File}", loaded, dataFile);
            else
                log.LogWarning("Mailbox started with {Loaded} boxes from {File}; the rest of it could not be read: {Problem}", loaded, dataFile, problem);
        }

        _ = Task.Run(async () =>
        {
            var sinceSave = 0;
            while (!lifetime.ApplicationStopping.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(30), lifetime.ApplicationStopping);
                }
                catch (OperationCanceledException)
                {
                    break;
                }

                try
                {
                    insights.RanOut(store.Sweep());
                    presence.Sweep();

                    foreach (var (caller, bucket) in buckets)
                    {
                        lock (bucket)
                        {
                            bucket.Refill();
                            if (bucket.AsGoodAsNew)
                                buckets.TryRemove(caller, out _);
                        }
                    }

                    if (!string.IsNullOrWhiteSpace(dataFile) && ++sinceSave >= 10)
                    {
                        sinceSave = 0;
                        TrySave(store, dataFile, log, insights);
                    }
                }
                catch (Exception e)
                {
                    log.LogWarning("Tidying up went wrong: {Trouble}", e.GetType().Name);
                }
            }
        });

        lifetime.ApplicationStopping.Register(() =>
        {
            if (!string.IsNullOrWhiteSpace(dataFile))
                TrySave(store, dataFile, log, insights);
        });

        return app;
    }

    /// <summary> Looks into the boxes a read asks for: what is new to the client, and what is as it has it. </summary>
    private static ReadResponse Look(MailboxStore boxes, BoxKind which, string[] ids, Dictionary<string, string> have, Insights insights)
    {
        var answer = new ReadResponse();
        long bytes = 0;
        foreach (var id in ids)
        {
            if (!boxes.TryGet(which, id, out var data, out var tag, out var age))
                continue;

            if (have.TryGetValue(id, out var known) && known == tag)
                answer.Same.Add(id);
            else
            {
                answer.Found[id] = new FoundBox { Etag = tag, Data = Convert.ToBase64String(data), Age = which == BoxKind.Live ? (int)Math.Min(age.TotalMilliseconds, int.MaxValue) : null };
                bytes += data.Length;
            }
        }

        if (bytes > 0)
            insights.Out(which, bytes);
        return answer;
    }

    /// <summary> Reads what a read asks: the whole body first, and only then what it says, so nothing is built from a body that is still on its way. </summary>
    private static async Task<(ReadRequest? Body, IResult? Failed)> ReadQuestionAsync(HttpRequest request)
    {
        if (!request.HasJsonContentType())
            return (null, Results.StatusCode(StatusCodes.Status415UnsupportedMediaType));
        if (request.ContentLength > MaxBodyBytes)
            return (null, Results.StatusCode(StatusCodes.Status413PayloadTooLarge));

        var buffer = new byte[MaxBodyBytes + 1];
        var (read, failed) = await ReadBodyAsync(request, buffer);
        if (failed != null)
            return (null, failed);
        if (read > MaxBodyBytes)
            return (null, Results.StatusCode(StatusCodes.Status413PayloadTooLarge));

        try
        {
            var body = JsonSerializer.Deserialize<ReadRequest>(buffer.AsSpan(0, read), JsonSerializerOptions.Web);
            if (body == null)
                return (null, Results.BadRequest());
            return (body, null);
        }
        catch (JsonException)
        {
            return (null, Results.BadRequest());
        }
    }

    /// <summary> Reads a request's body into the buffer, to its end or until the buffer is full, so a buffer one byte larger than allowed tells a body that is too large. </summary>
    private static async Task<(int Read, IResult? Failed)> ReadBodyAsync(HttpRequest request, byte[] buffer)
    {
        var read = 0;
        try
        {
            while (read < buffer.Length)
            {
                var got = await request.Body.ReadAsync(buffer.AsMemory(read), request.HttpContext.RequestAborted);
                if (got == 0)
                    break;
                read += got;
            }

            return (read, null);
        }
        catch (Microsoft.AspNetCore.Http.BadHttpRequestException e)
        {
            return (read, Results.StatusCode(e.StatusCode));
        }
        catch (Exception e) when (e is IOException or OperationCanceledException)
        {
            return (read, Results.Empty);
        }
    }

    private static void TrySave(MailboxStore store, string file, ILogger logger, Insights insights)
    {
        try
        {
            if (store.Save(file))
                insights.Saved(worked: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            insights.Saved(worked: false);
            logger.LogWarning("Could not write {File}: {Message}", file, e.Message);
        }
    }

    private static bool TryKind(string text, out BoxKind kind)
    {
        kind = text switch { "meet" => BoxKind.Meet, "live" => BoxKind.Live, _ => BoxKind.Box };
        return text is "meet" or "box" or "live";
    }

    /// <summary> True when the door let this request in on the allowance that goes with the sort of box it turns out to be for. </summary>
    private static bool LetInAs(HttpContext context, BoxKind kind)
        => (kind == BoxKind.Live) == (context.Items.TryGetValue(LiveItem, out var live) && live is true);

    /// <summary> The caller the door let in, kept with the request. </summary>
    private static Bucket BucketOf(HttpContext context)
        => context.Items.TryGetValue(CallerItem, out var found) && found is Bucket bucket ? bucket : new Bucket();

    /// <summary> Who is asking, as far as the limits go. </summary>
    private static string Caller(HttpContext context, Func<IPAddress, bool> believed)
    {
        var peer = context.Connection.RemoteIpAddress;
        if (peer != null && believed(peer))
        {
            var forwarded = context.Request.Headers["X-Forwarded-For"].ToString();
            var last = forwarded.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault();
            if (IPAddress.TryParse(last, out var parsed))
                return CallerKey(parsed);
        }

        return peer != null ? CallerKey(peer) : "unknown";
    }

    /// <summary> The name one caller's limits go under: its IPv4 address, also when that came in over IPv6. </summary>
    internal static string CallerKey(IPAddress address)
    {
        address = Plain(address);
        if (address.AddressFamily != AddressFamily.InterNetworkV6)
            return address.ToString();

        var bytes = address.GetAddressBytes();
        Array.Clear(bytes, 8, 8);
        return $"{new IPAddress(bytes)}/64";
    }

    /// <summary> Which peers are believed when they write down a caller's address in X-Forwarded-For: with "1" any peer, for a mailbox nobody can reach but through its proxy. </summary>
    internal static Func<IPAddress, bool> TrustedProxy(string? setting, ILogger log)
    {
        if (string.IsNullOrWhiteSpace(setting))
            return static _ => false;
        if (setting.Trim() == "1")
            return static _ => true;

        var proxies = new List<IPNetwork>();
        foreach (var entry in setting.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (IPNetwork.TryParse(entry, out var network))
            {
                proxies.Add(network);
            }
            else if (IPAddress.TryParse(entry, out var address))
            {
                var plain = Plain(address);
                proxies.Add(new IPNetwork(plain, plain.AddressFamily == AddressFamily.InterNetwork ? 32 : 128));
            }
            else
            {
                log.LogWarning("ENTWINE_TRUST_PROXY: {Entry} is neither an address nor a network, and is left out", entry);
            }
        }

        return peer =>
        {
            var plain = Plain(peer);
            foreach (var proxy in proxies)
            {
                if (proxy.Contains(plain))
                    return true;
            }

            return false;
        };
    }

    /// <summary> An IPv4 address that came in over IPv6 (::ffff:a.b.c.d), as the IPv4 address it is. </summary>
    private static IPAddress Plain(IPAddress address) => address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
}
