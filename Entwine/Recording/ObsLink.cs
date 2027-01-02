using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Entwine.Recording;

/// <summary> How the connection to OBS stands. </summary>
internal enum ObsState
{
    /// <summary> Not wanted: no connection is made. </summary>
    Off,
    Connecting,
    Connected,

    /// <summary> Nothing answers: OBS is not running, or its WebSocket server is not switched on. </summary>
    NotRunning,

    /// <summary> OBS asks for a password and there is none, or it is another one. A wrong one is not tried again until the user types it anew (<see cref="ObsLink.Again"/>). </summary>
    Password,

    /// <summary> Something answered, but not as OBS does. </summary>
    Problem,
}

/// <summary> OBS said no to what it was asked. </summary>
internal sealed class ObsRefused(string request, int code, string words) : Exception($"{request}: {code} {words}")
{
    /// <summary> The codes of OBS's protocol that Entwine acts on. </summary>
    public const int OutputRuns = 500, NotRunning = 501, NotThere = 600, ThereAlready = 601;

    public int Code { get; } = code;
}

/// <summary> OBS is gone, or did not answer in time. </summary>
internal sealed class ObsGone(string words) : Exception(words);

/// <summary> Whoever asks OBS something. </summary>
internal interface IObs
{
    ObsState State { get; }

    /// <summary> What OBS answers; <see cref="ObsRefused"/> or <see cref="ObsGone"/> where it does not. </summary>
    Task<JsonElement> Ask(string request, object? data = null, CancellationToken cancel = default);
}

/// <summary> A small client for the WebSocket server that OBS Studio has built in since version 28 (protocol 5). It talks to this computer only. </summary>
internal sealed class ObsLink : IObs, IDisposable
{
    /// <summary> Where OBS listens when nobody changed it. </summary>
    public const int DefaultPort = 4455;

    /// <summary> How long to wait before trying again, and for an answer. </summary>
    public static TimeSpan RetryAfter { get; set; } = TimeSpan.FromSeconds(3);
    public static TimeSpan AnswerWithin { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary> The protocol's numbers: its messages, that a password was wrong, and the two kinds of news that are asked for (general, and about what OBS records). </summary>
    private const int Hello = 0, Identify = 1, Identified = 2, Event = 5, Request = 6, Response = 7, WrongPassword = 4009, News = 1 | 1 << 6;

    /// <summary> No answer of OBS is longer than this, in bytes. </summary>
    private const int Longest = 8 * 1024 * 1024;

    /// <summary> One connection that is wanted, from <see cref="Start"/> to <see cref="Stop"/>: one that is over changes nothing of the next. </summary>
    private sealed class Session(int port, string password)
    {
        public readonly int Port = port;
        public readonly string Password = password;
        public readonly CancellationTokenSource Stop = new();
        public readonly SemaphoreSlim Sending = new(1, 1);
        public readonly ConcurrentDictionary<string, TaskCompletionSource<JsonElement>> Asked = new();
        public volatile ClientWebSocket? Socket;
        public volatile ObsState State = ObsState.Connecting;
    }

    private volatile Session? now;
    private long nextId;

    public ObsState State => now?.State ?? ObsState.Off;

    /// <summary> The version of OBS that answered; empty while none did. </summary>
    public string Version { get; private set; } = string.Empty;

    /// <summary> Connects, and keeps trying while OBS does not answer. The same again changes nothing. </summary>
    public void Start(int at, string with)
    {
        if (now is { } same && same.Port == at && same.Password == with)
            return;

        Stop();
        var next = new Session(at, with);
        now = next;
        Task.Run(() => RunAsync(next, new Uri($"ws://127.0.0.1:{at}"), next.Stop.Token));
    }

    public void Stop()
    {
        var was = now;
        now = null;
        was?.Stop.Cancel();
    }

    public void Dispose() => Stop();

    /// <summary> The password was typed, if only the same once more, or OBS may have another one now: it is tried anew. </summary>
    public void Again()
    {
        if (State == ObsState.Password)
            Stop();
    }

    /// <summary> What proves the password without sending it, as OBS's protocol has it. </summary>
    public static string Proof(string password, string salt, string challenge)
    {
        static string Hash(string of) => Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(of)));
        return Hash(Hash(password + salt) + challenge);
    }

    /// <inheritdoc/>
    public async Task<JsonElement> Ask(string request, object? data = null, CancellationToken cancel = default)
    {
        cancel.ThrowIfCancellationRequested();
        if (now is not { State: ObsState.Connected } to)
            throw new ObsGone("OBS is not connected");

        var id = Interlocked.Increment(ref nextId).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var answer = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        to.Asked[id] = answer;
        try
        {
            // Once it is sent OBS does it: its answer is waited for, also where that was called off meanwhile, or nobody knows how OBS is.
            await SendAsync(to, Request, new Dictionary<string, object?> { ["requestType"] = request, ["requestId"] = id, ["requestData"] = data ?? new object() }, CancellationToken.None).ConfigureAwait(false);

            // Gone between the first look and this: nobody is left to answer.
            if (to.State != ObsState.Connected)
                throw new ObsGone("OBS closed the connection");
            return await answer.Task.WaitAsync(AnswerWithin).ConfigureAwait(false);
        }
        catch (Exception e) when (e is TimeoutException or WebSocketException or ObjectDisposedException or InvalidOperationException)
        {
            throw new ObsGone($"OBS did not answer to {request}");
        }
        finally
        {
            to.Asked.TryRemove(id, out _);
        }
    }

    private static async Task SendAsync(Session of, int kind, object data, CancellationToken cancel)
    {
        if (of.Socket is not { State: WebSocketState.Open } to)
            throw new ObsGone("OBS is not connected");

        var bytes = JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, object> { ["op"] = kind, ["d"] = data });
        await of.Sending.WaitAsync(cancel).ConfigureAwait(false);
        try
        {
            await to.SendAsync(bytes, WebSocketMessageType.Text, true, cancel).ConfigureAwait(false);
        }
        finally
        {
            of.Sending.Release();
        }
    }

    private async Task RunAsync(Session of, Uri uri, CancellationToken cancel)
    {
        while (!cancel.IsCancellationRequested)
        {
            using var ws = new ClientWebSocket();

            // Straight to this computer, whatever proxy the user has for the internet.
            ws.Options.Proxy = null;
            var ends = ObsState.NotRunning;
            try
            {
                using (var connect = CancellationTokenSource.CreateLinkedTokenSource(cancel))
                {
                    connect.CancelAfter(AnswerWithin);
                    await ws.ConnectAsync(uri, connect.Token).ConfigureAwait(false);
                }

                of.Socket = ws;
                ends = await ReceiveAsync(of, ws, cancel).ConfigureAwait(false);
            }
            catch (Exception e) when (e is WebSocketException or OperationCanceledException or System.Net.Http.HttpRequestException or ObsGone)
            {
                ends = ObsState.NotRunning;
            }
            catch (Exception)
            {
                ends = ObsState.Problem;
            }

            // Let go of at once: OBS may be closing and wait for it.
            ws.Abort();
            (of.Socket, of.State) = (null, cancel.IsCancellationRequested ? ObsState.Off : ends);
            foreach (var (_, waits) in of.Asked)
                waits.TrySetException(new ObsGone("OBS closed the connection"));
            // With no password nothing was refused yet: OBS may want none the next time.
            if (of.State == ObsState.Off || of.State == ObsState.Password && of.Password.Length > 0)
                return;

            try
            {
                await Task.Delay(RetryAfter, cancel).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                of.State = ObsState.Off;
                return;
            }
        }
    }

    /// <summary> Listens until the connection is over; how it stands then. </summary>
    private async Task<ObsState> ReceiveAsync(Session of, ClientWebSocket ws, CancellationToken cancel)
    {
        var buffer = new byte[16 * 1024];
        using var message = new System.IO.MemoryStream();
        while (true)
        {
            var got = await ws.ReceiveAsync(buffer, cancel).ConfigureAwait(false);
            if (got.MessageType == WebSocketMessageType.Close)
                return (int?)ws.CloseStatus == WrongPassword ? ObsState.Password : of.State == ObsState.Connected ? ObsState.NotRunning : ObsState.Problem;

            message.Write(buffer, 0, got.Count);
            if (message.Length > Longest)
                return ObsState.Problem;
            if (!got.EndOfMessage)
                continue;

            using var read = JsonDocument.Parse(message.GetBuffer().AsMemory(0, (int)message.Length));
            message.SetLength(0);
            if (read.RootElement.ValueKind != JsonValueKind.Object || !read.RootElement.TryGetProperty("op", out var op) || !read.RootElement.TryGetProperty("d", out var data) || data.ValueKind != JsonValueKind.Object)
                continue;

            switch (op.GetInt32())
            {
                case Hello:
                    Version = data.Text("obsStudioVersion");
                    var says = new Dictionary<string, object> { ["rpcVersion"] = 1, ["eventSubscriptions"] = News };
                    if (data.TryGetProperty("authentication", out var asks) && asks.ValueKind == JsonValueKind.Object)
                    {
                        if (of.Password.Length == 0)
                            return ObsState.Password;
                        says["authentication"] = Proof(of.Password, asks.Text("salt"), asks.Text("challenge"));
                    }

                    await SendAsync(of, Identify, says, cancel).ConfigureAwait(false);
                    break;

                case Identified:
                    of.State = ObsState.Connected;
                    break;

                case Response:
                    if (of.Asked.TryRemove(data.Text("requestId"), out var waits))
                        Answer(waits, data);
                    break;

                case Event when data.Text("eventType") == "ExitStarted":
                    return ObsState.NotRunning;
            }
        }
    }

    private static void Answer(TaskCompletionSource<JsonElement> waits, JsonElement data)
    {
        var status = data.TryGetProperty("requestStatus", out var told) ? told : default;
        if (status.ValueKind == JsonValueKind.Object && status.TryGetProperty("result", out var well) && well.ValueKind == JsonValueKind.True)
            waits.TrySetResult(data.TryGetProperty("responseData", out var answer) ? answer.Clone() : default);
        else
            waits.TrySetException(new ObsRefused(data.Text("requestType"), (int)status.Number("code"), status.Text("comment")));
    }
}

/// <summary> Reads what OBS answers: nothing of it is missing or of another kind for these, only empty. </summary>
internal static class ObsRead
{
    private static bool Has(JsonElement of, string name, JsonValueKind kind, out JsonElement value)
    {
        value = default;
        return of.ValueKind == JsonValueKind.Object && of.TryGetProperty(name, out value) && value.ValueKind == kind;
    }

    public static string Text(this JsonElement of, string name) => Has(of, name, JsonValueKind.String, out var value) ? value.GetString() ?? string.Empty : string.Empty;

    public static double Number(this JsonElement of, string name) => Has(of, name, JsonValueKind.Number, out var value) ? value.GetDouble() : 0.0;

    public static bool True(this JsonElement of, string name) => Has(of, name, JsonValueKind.True, out _);

    public static IEnumerable<JsonElement> List(this JsonElement of, string name) => Has(of, name, JsonValueKind.Array, out var value) ? value.EnumerateArray() : [];
}
