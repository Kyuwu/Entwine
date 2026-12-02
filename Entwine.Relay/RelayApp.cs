using System.Collections.Concurrent;
using System.Net;
using Microsoft.AspNetCore.Server.Kestrel.Core;

namespace Entwine.Relay;

/// <summary> What a client sends to read boxes: their addresses, and for the ones it has, which version. </summary>
public sealed class ReadRequest
{
    public List<string>? Ids { get; set; }
    public Dictionary<string, string>? Have { get; set; }
}

public sealed class FoundBox
{
    public string Etag { get; set; } = string.Empty;
    public string Data { get; set; } = string.Empty;
}

/// <summary> The answer: the boxes that are new to the client, and the ones that are still as it has them. Anything else is not there. </summary>
public sealed class ReadResponse
{
    public Dictionary<string, FoundBox> Found { get; set; } = new();
    public List<string> Same { get; set; } = new();
}

/// <summary>
/// The web face of the mailbox. Three things can be asked of it: who are you, write this box, read these boxes.
/// It keeps no log of addresses or contents.
/// </summary>
public static class RelayApp
{
    public const int MaxIdsPerRead = 64;
    public const string TokenHeader = "X-Write-Token";

    /// <summary> Requests one address may make: this many at once, and this many more every second after. </summary>
    private const double Burst = 90;
    private const double PerSecond = 1.5;

    private sealed class Bucket
    {
        public double Tokens = Burst;
        public long LastTick = Environment.TickCount64;
    }

    public static WebApplication Build(string[] args, MailboxStore? store = null)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.Logging.ClearProviders();
        builder.Logging.AddSimpleConsole(options => options.SingleLine = true);
        builder.Logging.SetMinimumLevel(LogLevel.Warning);
        builder.Services.Configure<KestrelServerOptions>(options =>
        {
            options.Limits.MaxRequestBodySize = 64 * 1024;
            options.AddServerHeader = false;
        });

        store ??= new MailboxStore();
        builder.Services.AddSingleton(store);
        var app = builder.Build();

        // Behind a reverse proxy the caller's address is the last one the proxy wrote down.
        var trustProxy = Environment.GetEnvironmentVariable("ENTWINE_TRUST_PROXY") == "1";
        var buckets = new ConcurrentDictionary<string, Bucket>(StringComparer.Ordinal);

        app.Use(async (context, next) =>
        {
            var caller = Caller(context, trustProxy);
            var bucket = buckets.GetOrAdd(caller, static _ => new Bucket());
            bool allowed;
            lock (bucket)
            {
                var now = Environment.TickCount64;
                bucket.Tokens = Math.Min(Burst, bucket.Tokens + (now - bucket.LastTick) / 1000.0 * PerSecond);
                bucket.LastTick = now;
                allowed = bucket.Tokens >= 1;
                if (allowed)
                    bucket.Tokens -= 1;
            }

            if (!allowed)
            {
                context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                context.Response.Headers.RetryAfter = "5";
                return;
            }

            context.Response.Headers.CacheControl = "no-store";
            context.Response.Headers.XContentTypeOptions = "nosniff";
            await next(context);
        });

        app.MapGet("/", () => Results.Json(new { name = "entwine-mailbox", version = 1 }));

        app.MapPut("/v1/{kind}/{id}", async (string kind, string id, HttpRequest request, MailboxStore boxes) =>
        {
            if (!TryKind(kind, out var which) || !MailboxStore.IsAddress(id))
                return Results.BadRequest();

            var token = request.Headers[TokenHeader].ToString();
            if (!MailboxStore.IsToken(token))
                return Results.BadRequest();

            // One byte more than a box may hold is enough to know it is too much.
            var limit = boxes.Limits(which).MaxBytes;
            var buffer = new byte[limit + 1];
            var read = 0;
            while (read < buffer.Length)
            {
                var got = await request.Body.ReadAsync(buffer.AsMemory(read));
                if (got == 0)
                    break;
                read += got;
            }

            return boxes.Put(which, id, buffer.AsSpan(0, read), token, out var tag) switch
            {
                PutOutcome.Stored => Results.Json(new { etag = tag }),
                PutOutcome.NotYours => Results.StatusCode(StatusCodes.Status403Forbidden),
                PutOutcome.TooLarge => Results.StatusCode(StatusCodes.Status413PayloadTooLarge),
                PutOutcome.Full => Results.StatusCode(StatusCodes.Status507InsufficientStorage),
                _ => Results.BadRequest(),
            };
        });

        app.MapPost("/v1/{kind}/read", (string kind, ReadRequest body, MailboxStore boxes) =>
        {
            if (!TryKind(kind, out var which) || body.Ids is not { Count: > 0 and <= MaxIdsPerRead })
                return Results.BadRequest();

            var answer = new ReadResponse();
            foreach (var id in body.Ids)
            {
                if (!boxes.TryGet(which, id, out var data, out var tag))
                    continue;

                if (body.Have != null && body.Have.TryGetValue(id, out var known) && known == tag)
                    answer.Same.Add(id);
                else
                    answer.Found[id] = new FoundBox { Etag = tag, Data = Convert.ToBase64String(data) };
            }

            return Results.Json(answer);
        });

        // Keeps the place tidy, and the setup boxes on disk when a folder for them is given.
        var dataFile = Environment.GetEnvironmentVariable("ENTWINE_DATA");
        if (!string.IsNullOrWhiteSpace(dataFile))
        {
            var loaded = store.Load(dataFile);
            app.Logger.LogWarning("Mailbox started with {Loaded} boxes from {File}", loaded, dataFile);
        }

        var lifetime = app.Lifetime;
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

                store.Sweep();
                var idle = Environment.TickCount64 - 10 * 60 * 1000;
                foreach (var (caller, bucket) in buckets)
                {
                    if (bucket.LastTick < idle)
                        buckets.TryRemove(caller, out _);
                }

                if (!string.IsNullOrWhiteSpace(dataFile) && ++sinceSave >= 10)
                {
                    sinceSave = 0;
                    TrySave(store, dataFile, app.Logger);
                }
            }
        });

        lifetime.ApplicationStopping.Register(() =>
        {
            if (!string.IsNullOrWhiteSpace(dataFile))
                TrySave(store, dataFile, app.Logger);
        });

        return app;
    }

    private static void TrySave(MailboxStore store, string file, ILogger logger)
    {
        try
        {
            store.Save(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning("Could not write {File}: {Message}", file, e.Message);
        }
    }

    private static bool TryKind(string text, out BoxKind kind)
    {
        kind = text == "meet" ? BoxKind.Meet : BoxKind.Box;
        return text is "meet" or "box";
    }

    private static string Caller(HttpContext context, bool trustProxy)
    {
        if (trustProxy)
        {
            var forwarded = context.Request.Headers["X-Forwarded-For"].ToString();
            var last = forwarded.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault();
            if (IPAddress.TryParse(last, out var parsed))
                return parsed.ToString();
        }

        return context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
    }
}
