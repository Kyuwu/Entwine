using System;
using System.Collections.Generic;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Entwine.Toys;

/// <summary> How the connection to Intiface Central stands. </summary>
public enum ToyState
{
    /// <summary> Not wanted: no connection is made. </summary>
    Off,
    Connecting,
    Connected,

    /// <summary> Nothing answers at the address: Intiface Central is not running, or its server is not started. </summary>
    NotRunning,

    /// <summary> Something answered, but not as Intiface Central does. </summary>
    Problem,
}

/// <summary> One toy Intiface Central knows, and which of its motors take a strength from 0 to 1. </summary>
public sealed record ToyDevice(int Index, string Name, int[] Motors, string[] MotorKinds);

/// <summary>
/// A small client for Intiface Central, the app that talks to toys. It speaks version 3 of the Buttplug messages
/// over a WebSocket to an address on this computer, and nothing else: it finds the toys, sets how strongly each
/// one runs, and stops them. Strengths are only sent when they change. Everything about the game stays outside.
/// </summary>
public sealed class ToyLink : IDisposable
{
    public const string DefaultAddress = "ws://127.0.0.1:12345";

    /// <summary> How long to wait before trying again after Intiface Central did not answer. </summary>
    public static TimeSpan RetryAfter { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary> How long to wait for an answer to the first message. </summary>
    public static TimeSpan AnswerWithin { get; set; } = TimeSpan.FromSeconds(5);

    // The motors a strength is sent to: the ones that run, not the ones that move to a position.
    private static readonly HashSet<string> Driven = new(StringComparer.Ordinal) { "Vibrate", "Oscillate" };

    private readonly object gate = new();
    private readonly SemaphoreSlim sending = new(1, 1);
    private readonly Dictionary<int, ToyDevice> devices = new();
    private readonly Dictionary<int, float> sent = new();

    private CancellationTokenSource? stop;
    private Task? running;
    private ClientWebSocket? socket;
    private string address = string.Empty;
    private int nextId;
    private int pingEvery;

    public ToyState State { get; private set; } = ToyState.Off;

    /// <summary> What went wrong last, in words; empty when nothing did. </summary>
    public string Problem { get; private set; } = string.Empty;

    /// <summary> The toys known right now. </summary>
    public List<ToyDevice> Devices
    {
        get
        {
            lock (gate)
                return new List<ToyDevice>(devices.Values);
        }
    }

    /// <summary> What was last sent to a toy, 0 to 1; 0 when nothing was. </summary>
    public float LastSent(int index)
    {
        lock (gate)
            return sent.TryGetValue(index, out var value) ? value : 0f;
    }

    /// <summary> Connects to Intiface Central at an address, and keeps trying while it does not answer. Calling it again with the same address does nothing. </summary>
    public void Start(string at)
    {
        lock (gate)
        {
            at = (at ?? string.Empty).Trim();
            if (running != null && at == address)
                return;
        }

        Stop();
        if (!TryParse(at, out var uri))
        {
            lock (gate)
            {
                State = ToyState.Problem;
                Problem = "The address has to be a ws:// address on this computer, such as " + DefaultAddress + ".";
                address = at;
            }

            return;
        }

        lock (gate)
        {
            address = at;
            stop = new CancellationTokenSource();
            State = ToyState.Connecting;
            Problem = string.Empty;
            var token = stop.Token;
            running = Task.Run(() => RunAsync(uri, token));
        }
    }

    /// <summary> Stops every toy, closes the connection and makes no more. </summary>
    public void Stop()
    {
        Task? was;
        CancellationTokenSource? cancel;
        lock (gate)
        {
            was = running;
            cancel = stop;
            running = null;
            stop = null;
        }

        if (was == null)
        {
            lock (gate)
            {
                if (State != ToyState.Problem)
                    State = ToyState.Off;
            }

            return;
        }

        // The toys first, and only then the connection: a toy left running is the one thing that must not happen.
        try
        {
            StopAllAsync().Wait(TimeSpan.FromSeconds(1));
        }
        catch (Exception)
        {
            // Nothing more can be done from here; Intiface Central stops toys whose client goes away.
        }

        cancel?.Cancel();
        try
        {
            was.Wait(TimeSpan.FromSeconds(2));
        }
        catch (Exception)
        {
            // Ended by the cancel.
        }

        cancel?.Dispose();
        lock (gate)
        {
            devices.Clear();
            sent.Clear();
            State = ToyState.Off;
        }
    }

    /// <summary> How strongly a toy runs, 0 to 1. Sent only when it differs from what the toy was last told. Any thread. </summary>
    public void Set(int index, float strength)
    {
        strength = float.IsFinite(strength) ? Math.Clamp(strength, 0f, 1f) : 0f;
        ToyDevice? device;
        lock (gate)
        {
            if (State != ToyState.Connected || !devices.TryGetValue(index, out device))
                return;

            var before = sent.TryGetValue(index, out var last) ? last : 0f;
            var changed = MathF.Abs(before - strength) >= 0.01f || (strength == 0f && before != 0f) || (strength > 0f && before == 0f);
            if (!changed)
                return;

            sent[index] = strength;
        }

        var scalars = new List<object>();
        for (var i = 0; i < device.Motors.Length; i++)
            scalars.Add(new { Index = device.Motors[i], Scalar = Math.Round(strength, 3), ActuatorType = device.MotorKinds[i] });

        _ = SendAsync("ScalarCmd", id => new { Id = id, DeviceIndex = index, Scalars = scalars });
    }

    /// <summary> Stops every toy at once. Any thread. </summary>
    public void StopAll() => _ = StopAllAsync();

    private Task StopAllAsync()
    {
        lock (gate)
        {
            foreach (var index in new List<int>(sent.Keys))
                sent[index] = 0f;
        }

        return SendAsync("StopAllDevices", id => new { Id = id });
    }

    public void Dispose()
    {
        Stop();
        sending.Dispose();
    }

    /// <summary> True for a ws:// address on this computer; the toy link talks to nothing else. </summary>
    public static bool TryParse(string? text, out Uri uri)
    {
        uri = null!;
        if (!Uri.TryCreate((text ?? string.Empty).Trim(), UriKind.Absolute, out var parsed) || parsed.Scheme != "ws")
            return false;

        var host = parsed.Host;
        if (host != "127.0.0.1" && host != "localhost" && host != "[::1]" && host != "::1")
            return false;

        uri = parsed;
        return true;
    }

    // ---- the connection ----

    private async Task RunAsync(Uri uri, CancellationToken cancel)
    {
        while (!cancel.IsCancellationRequested)
        {
            using var ws = new ClientWebSocket();
            try
            {
                SetState(ToyState.Connecting, string.Empty);
                using (var connect = CancellationTokenSource.CreateLinkedTokenSource(cancel))
                {
                    connect.CancelAfter(AnswerWithin);
                    await ws.ConnectAsync(uri, connect.Token).ConfigureAwait(false);
                }

                lock (gate)
                    socket = ws;

                await SendAsync("RequestServerInfo", id => new { Id = id, ClientName = "Entwine", MessageVersion = 3 }).ConfigureAwait(false);
                await ReceiveAsync(ws, cancel).ConfigureAwait(false);
                if (!cancel.IsCancellationRequested)
                    SetState(ToyState.NotRunning, "Intiface Central closed the connection.");
            }
            catch (OperationCanceledException) when (cancel.IsCancellationRequested)
            {
                break;
            }
            catch (Exception e) when (e is WebSocketException or OperationCanceledException or System.Net.Http.HttpRequestException)
            {
                SetState(ToyState.NotRunning, "Intiface Central does not answer. Is it running, with its server started?");
            }
            catch (Exception e)
            {
                SetState(ToyState.Problem, $"The toy link stopped: {e.GetType().Name}.");
            }
            finally
            {
                lock (gate)
                {
                    socket = null;
                    devices.Clear();
                    sent.Clear();
                }
            }

            try
            {
                await Task.Delay(RetryAfter, cancel).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task ReceiveAsync(ClientWebSocket ws, CancellationToken cancel)
    {
        var buffer = new byte[16 * 1024];
        var message = new List<byte>();
        Task? pinging = null;
        using var pingStop = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        try
        {
            while (ws.State == WebSocketState.Open && !cancel.IsCancellationRequested)
            {
                var got = await ws.ReceiveAsync(buffer, cancel).ConfigureAwait(false);
                if (got.MessageType == WebSocketMessageType.Close)
                    return;

                message.AddRange(new ArraySegment<byte>(buffer, 0, got.Count));
                if (message.Count > 1024 * 1024)
                    throw new InvalidOperationException("message too large");
                if (!got.EndOfMessage)
                    continue;

                var text = Encoding.UTF8.GetString(message.ToArray());
                message.Clear();
                Handle(text);

                if (pinging == null && State == ToyState.Connected && pingEvery > 0)
                    pinging = PingAsync(pingEvery, pingStop.Token);
            }
        }
        finally
        {
            pingStop.Cancel();
            if (pinging != null)
            {
                try
                {
                    await pinging.ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    // Stopped with the connection.
                }
            }
        }
    }

    private async Task PingAsync(int maxPing, CancellationToken cancel)
    {
        var every = TimeSpan.FromMilliseconds(Math.Max(100, maxPing / 2));
        while (!cancel.IsCancellationRequested)
        {
            await Task.Delay(every, cancel).ConfigureAwait(false);
            await SendAsync("Ping", id => new { Id = id }).ConfigureAwait(false);
        }
    }

    /// <summary> One message from Intiface Central: an array of messages, each an object with one named member. </summary>
    private void Handle(string text)
    {
        using var document = JsonDocument.Parse(text);
        if (document.RootElement.ValueKind != JsonValueKind.Array)
            return;

        foreach (var item in document.RootElement.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object)
                continue;

            foreach (var member in item.EnumerateObject())
            {
                switch (member.Name)
                {
                    case "ServerInfo":
                        pingEvery = member.Value.TryGetProperty("MaxPingTime", out var ping) && ping.TryGetInt32(out var ms) ? ms : 0;
                        SetState(ToyState.Connected, string.Empty);
                        _ = SendAsync("RequestDeviceList", id => new { Id = id });
                        _ = SendAsync("StartScanning", id => new { Id = id });
                        break;

                    case "DeviceList":
                        if (member.Value.TryGetProperty("Devices", out var list) && list.ValueKind == JsonValueKind.Array)
                        {
                            foreach (var device in list.EnumerateArray())
                                AddDevice(device);
                        }

                        break;

                    case "DeviceAdded":
                        AddDevice(member.Value);
                        break;

                    case "DeviceRemoved":
                        if (member.Value.TryGetProperty("DeviceIndex", out var gone) && gone.TryGetInt32(out var index))
                        {
                            lock (gate)
                            {
                                devices.Remove(index);
                                sent.Remove(index);
                            }
                        }

                        break;

                    case "Error":
                        var said = member.Value.TryGetProperty("ErrorMessage", out var error) ? error.GetString() ?? string.Empty : string.Empty;
                        lock (gate)
                            Problem = said.Length > 160 ? said[..160] : said;
                        break;
                }
            }
        }
    }

    private void AddDevice(JsonElement device)
    {
        if (!device.TryGetProperty("DeviceIndex", out var indexElement) || !indexElement.TryGetInt32(out var index))
            return;

        var name = device.TryGetProperty("DeviceName", out var nameElement) ? nameElement.GetString() ?? "Toy" : "Toy";
        var motors = new List<int>();
        var kinds = new List<string>();
        if (device.TryGetProperty("DeviceMessages", out var messages)
            && messages.TryGetProperty("ScalarCmd", out var scalar) && scalar.ValueKind == JsonValueKind.Array)
        {
            var i = 0;
            foreach (var actuator in scalar.EnumerateArray())
            {
                var kind = actuator.TryGetProperty("ActuatorType", out var type) ? type.GetString() ?? string.Empty : string.Empty;
                if (Driven.Contains(kind))
                {
                    motors.Add(i);
                    kinds.Add(kind);
                }

                i++;
            }
        }

        // A toy with nothing that runs, only parts that move to a place, is left alone.
        if (motors.Count == 0)
            return;

        name = ToySetting.CleanName(name);
        lock (gate)
            devices[index] = new ToyDevice(index, name.Length > 0 ? name : "Toy", motors.ToArray(), kinds.ToArray());
    }

    private async Task SendAsync(string kind, Func<int, object> body)
    {
        ClientWebSocket? ws;
        int id;
        lock (gate)
        {
            ws = socket;
            id = ++nextId;
        }

        if (ws == null || ws.State != WebSocketState.Open)
            return;

        var json = JsonSerializer.Serialize(new object[] { new Dictionary<string, object> { [kind] = body(id) } });
        var bytes = Encoding.UTF8.GetBytes(json);
        await sending.WaitAsync().ConfigureAwait(false);
        try
        {
            if (ws.State == WebSocketState.Open)
                await ws.SendAsync(bytes, WebSocketMessageType.Text, true, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // The receiving side notices a broken connection and starts over.
        }
        finally
        {
            sending.Release();
        }
    }

    private void SetState(ToyState state, string problem)
    {
        lock (gate)
        {
            State = state;
            Problem = problem;
        }
    }

    /// <summary> For the preview's pictures only: as if connected with these toys. </summary>
    internal void Pretend(ToyState state, IEnumerable<ToyDevice> known)
    {
        lock (gate)
        {
            State = state;
            devices.Clear();
            foreach (var device in known)
                devices[device.Index] = device;
        }
    }
}
