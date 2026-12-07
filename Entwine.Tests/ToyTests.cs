using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Entwine.Toys;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Entwine.Tests;

/// <summary>
/// The toy link: how what is felt turns into a strength, and the client against a made-up Intiface Central that
/// answers as the real one does and writes down everything it is sent.
/// </summary>
internal static class ToyTests
{
    public static void Run(T t)
    {
        Mapping(t);
        Addresses(t);
        AgainstIntiface(t);
        NobodyThere(t);
    }

    private static void Mapping(T t)
    {
        var setting = new ToySetting { Name = "Toy", Min = 0.2f, Max = 0.8f, Curve = ToyCurve.Even };
        var deep = new ToyFeel(1f, 0f, 0f, 0f, 0f, 0f, 0f);
        var half = new ToyFeel(0.5f, 0f, 0f, 0f, 0f, 0f, 0f);
        t.Check("toys: nothing felt, nothing runs", ToyMapping.Strength(setting, ToyFeel.Nothing, 1f) == 0f);
        t.Check($"toys: halfway in is halfway between start and most ({ToyMapping.Strength(setting, half, 1f):F2})", MathF.Abs(ToyMapping.Strength(setting, half, 1f) - 0.5f) < 1e-4f);
        t.Check("toys: and the ceiling holds whatever the toy's own most", MathF.Abs(ToyMapping.Strength(setting, deep, 0.3f) - 0.3f) < 1e-4f);

        setting.Curve = ToyCurve.Gentle;
        var gentle = ToyMapping.Strength(setting, half, 1f);
        setting.Curve = ToyCurve.Strong;
        var strong = ToyMapping.Strength(setting, half, 1f);
        t.Check($"toys: gently rises slower, quickly faster ({gentle:F2} and {strong:F2} halfway)", gentle < 0.5f && strong > 0.5f);

        setting.Curve = ToyCurve.Even;
        setting.Source = ToySource.Holding;
        t.Check("toys: a toy that follows holding hands ignores the rest", ToyMapping.Strength(setting, deep, 1f) == 0f
            && ToyMapping.Strength(setting, new ToyFeel(0f, 0f, 0f, 0f, 0f, 1f, 0f), 1f) > 0.79f);

        setting.Source = ToySource.Everything;
        var held = ToyMapping.Felt(ToySource.Everything, new ToyFeel(0f, 0f, 0f, 0f, 0f, 1f, 0f), false);
        t.Check($"toys: in everything, a held hand counts for less than being entered ({held:F2})", held < 0.5f && ToyMapping.Felt(ToySource.Everything, deep, false) == 1f);

        var still = ToyMapping.Felt(ToySource.BeingEntered, new ToyFeel(0.5f, 0f, 0f, 0f, 0f, 0f, 0f), true);
        var moving = ToyMapping.Felt(ToySource.BeingEntered, new ToyFeel(0.5f, 1.2f, 0f, 0f, 0f, 0f, 0f), true);
        t.Check($"toys: following movement, a thrust is felt more than holding still ({still:F2} and {moving:F2})", moving > still + 0.3f);

        // The two that came later: a hand that has taken hold, and a pet as it lands.
        var grabbed = new ToyFeel(0f, 0f, 0f, 0f, 0f, 0f, 0f, Grabbed: 0.8f);
        var petted = new ToyFeel(0f, 0f, 0f, 0f, 0f, 0f, 0f, Petted: 0.7f);
        setting.Source = ToySource.Grabbed;
        var followsGrab = ToyMapping.Strength(setting, grabbed, 1f) > 0.6f && ToyMapping.Strength(setting, petted, 1f) == 0f && ToyMapping.Strength(setting, deep, 1f) == 0f;
        setting.Source = ToySource.Petted;
        var followsPet = ToyMapping.Strength(setting, petted, 1f) > 0.55f && ToyMapping.Strength(setting, grabbed, 1f) == 0f;
        t.Check("toys: a toy that follows being held runs for a hold and nothing else, and one that follows pets for a pet alone", followsGrab && followsPet);
        t.Check($"toys: in everything, a pet counts as a resting hand and a hold for a little more ({ToyMapping.Felt(ToySource.Everything, petted, false):F2}, {ToyMapping.Felt(ToySource.Everything, grabbed, false):F2})",
            MathF.Abs(ToyMapping.Felt(ToySource.Everything, petted, false) - 0.35f) < 1e-5f && MathF.Abs(ToyMapping.Felt(ToySource.Everything, grabbed, false) - 0.48f) < 1e-5f);
        t.Check("toys: the sources keep the numbers settings saved them by, the new ones after the old; the one slaps had is the pets' now",
            (int)ToySource.Everything == 0 && (int)ToySource.Hugged == 5 && (int)ToySource.Grabbed == 6 && (int)ToySource.Petted == 7);
        setting.Source = (ToySource)99;
        setting.Sanitize();
        t.Check("toys: a source nobody knows becomes everything", setting.Source == ToySource.Everything);

        setting.Enabled = false;
        t.Check("toys: a toy switched off stays still", ToyMapping.Strength(setting, deep, 1f) == 0f);

        t.Check("toys: a toy's name is cleaned the same way every time, so its settings are found again",
            ToySetting.CleanName("  Lush 3  ") == "Lush 3" && ToySetting.CleanName(ToySetting.CleanName(new string('a', 63) + "  b")) == ToySetting.CleanName(new string('a', 63) + "  b"));

        var hostile = new ToySetting { Min = float.NaN, Max = -4f, Source = (ToySource)99, Curve = (ToyCurve)99, Name = new string('x', 300) };
        hostile.Sanitize();
        t.Check("toys: settings with absurd values are forced into range", hostile.Min == 0.1f && hostile.Max >= hostile.Min && hostile.Source == ToySource.Everything && hostile.Name.Length == 64);
    }

    private static void Addresses(T t)
    {
        t.Check("toys: the address must be on this computer",
            ToyLink.TryParse("ws://127.0.0.1:12345", out _) && ToyLink.TryParse("ws://localhost:12345", out _)
            && !ToyLink.TryParse("ws://example.com:12345", out _) && !ToyLink.TryParse("wss://127.0.0.1:12345", out _)
            && !ToyLink.TryParse("http://127.0.0.1:12345", out _) && !ToyLink.TryParse("ws://192.168.1.5:12345", out _));

        using var link = new ToyLink();
        link.Start("ws://example.com:12345");
        t.Check("toys: and anything else is refused without a connection", link.State == ToyState.Problem && link.Problem.Length > 0);
    }

    private static void AgainstIntiface(T t)
    {
        var retry = ToyLink.RetryAfter;
        ToyLink.RetryAfter = TimeSpan.FromMilliseconds(100);
        using var intiface = FakeIntiface.Start();
        using var link = new ToyLink();
        try
        {
            link.Start(intiface.Address);
            var ready = Until(() => link.State == ToyState.Connected && link.Devices.Count == 1);
            var device = link.Devices.FirstOrDefault();
            t.Check($"toys: finds the toy through Intiface Central ({device?.Name ?? "none"})", ready && device is { Name: "Test Toy", Index: 3 });
            t.Check("toys: drives only its motors that run, not the one that squeezes", device is { Motors: [0], MotorKinds: ["Vibrate"] });
            t.Check("toys: says hello as a version 3 client, asks for the toys and looks for more",
                intiface.Saw("RequestServerInfo", "\"MessageVersion\":3") && intiface.Saw("RequestDeviceList") && intiface.Saw("StartScanning"));

            link.Set(3, 0.5f);
            t.Check("toys: a strength reaches the toy", Until(() => intiface.Count("ScalarCmd") == 1) && intiface.Saw("ScalarCmd", "\"Scalar\":0.5", "\"ActuatorType\":\"Vibrate\"", "\"DeviceIndex\":3"));

            link.Set(3, 0.502f);
            link.Set(3, 0.5f);
            Thread.Sleep(150);
            t.Check($"toys: the same strength again is not sent again ({intiface.Count("ScalarCmd")} sent)", intiface.Count("ScalarCmd") == 1);

            link.Set(3, 0f);
            t.Check("toys: and nothing felt stops it", Until(() => intiface.Count("ScalarCmd") == 2) && intiface.Saw("ScalarCmd", "\"Scalar\":0"));

            link.Set(3, 0.7f);
            Until(() => intiface.Count("ScalarCmd") == 3);
            link.Stop();
            t.Check("toys: switched off, every toy is stopped before the connection closes", intiface.Saw("StopAllDevices") && link.State == ToyState.Off && link.Devices.Count == 0);

            // Intiface Central goes away and comes back: the link finds it again by itself.
            link.Start(intiface.Address);
            Until(() => link.State == ToyState.Connected && link.Devices.Count == 1);
            intiface.DropEveryone();
            var lost = Until(() => link.Devices.Count == 0);
            var back = Until(() => link.State == ToyState.Connected && link.Devices.Count == 1, 3000);
            t.Check("toys: when Intiface Central goes away the toys are forgotten, and found again when it is back", lost && back);
        }
        finally
        {
            link.Stop();
            ToyLink.RetryAfter = retry;
        }
    }

    private static void NobodyThere(T t)
    {
        using var link = new ToyLink();
        link.Start("ws://127.0.0.1:9");
        var said = Until(() => link.State == ToyState.NotRunning, 6000);
        link.Set(0, 1f);
        t.Check($"toys: with nothing listening it says Intiface Central is not running ({link.State})", said && link.Problem.Contains("Intiface"));
        link.Stop();
        t.Check("toys: and switching off is quiet", link.State == ToyState.Off);
    }

    private static bool Until(Func<bool> done, int milliseconds = 2000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(milliseconds);
        while (DateTime.UtcNow < deadline)
        {
            if (done())
                return true;
            Thread.Sleep(10);
        }

        return done();
    }

    /// <summary> A made-up Intiface Central on this computer, with one toy that vibrates and squeezes. </summary>
    private sealed class FakeIntiface : IDisposable
    {
        private readonly List<string> received = new();
        private readonly List<WebSocket> sockets = new();
        private WebApplication app = null!;

        public string Address { get; private set; } = string.Empty;

        public static FakeIntiface Start()
        {
            var fake = new FakeIntiface();
            var builder = WebApplication.CreateBuilder(["--urls", "http://127.0.0.1:0"]);
            builder.Logging.ClearProviders();
            fake.app = builder.Build();
            fake.app.UseWebSockets();
            fake.app.Map("/", async (HttpContext context) =>
            {
                if (!context.WebSockets.IsWebSocketRequest)
                {
                    context.Response.StatusCode = 400;
                    return;
                }

                using var ws = await context.WebSockets.AcceptWebSocketAsync();
                lock (fake.sockets)
                    fake.sockets.Add(ws);
                await fake.ServeAsync(ws);
            });
            fake.app.StartAsync().Wait();
            fake.Address = fake.app.Urls.First().Replace("http://", "ws://");
            return fake;
        }

        public int Count(string kind)
        {
            lock (received)
                return received.Count(m => m.StartsWith(kind + " ", StringComparison.Ordinal));
        }

        public bool Saw(string kind, params string[] parts)
        {
            lock (received)
                return received.Any(m => m.StartsWith(kind + " ", StringComparison.Ordinal) && parts.All(m.Contains));
        }

        public void DropEveryone()
        {
            lock (sockets)
            {
                foreach (var ws in sockets)
                    ws.Abort();
                sockets.Clear();
            }
        }

        private async Task ServeAsync(WebSocket ws)
        {
            var buffer = new byte[8192];
            try
            {
                while (ws.State == WebSocketState.Open)
                {
                    var got = await ws.ReceiveAsync(buffer, CancellationToken.None);
                    if (got.MessageType == WebSocketMessageType.Close)
                        return;

                    using var document = JsonDocument.Parse(Encoding.UTF8.GetString(buffer, 0, got.Count));
                    foreach (var item in document.RootElement.EnumerateArray())
                    {
                        foreach (var member in item.EnumerateObject())
                        {
                            lock (received)
                                received.Add(member.Name + " " + member.Value.GetRawText());

                            var id = member.Value.GetProperty("Id").GetInt32();
                            var answer = member.Name switch
                            {
                                "RequestServerInfo" => $"[{{\"ServerInfo\":{{\"Id\":{id},\"ServerName\":\"Fake\",\"MessageVersion\":3,\"MaxPingTime\":0}}}}]",
                                "RequestDeviceList" => $"[{{\"DeviceList\":{{\"Id\":{id},\"Devices\":[{{\"DeviceName\":\"Test Toy\",\"DeviceIndex\":3,\"DeviceMessages\":{{\"ScalarCmd\":[{{\"StepCount\":20,\"FeatureDescriptor\":\"\",\"ActuatorType\":\"Vibrate\"}},{{\"StepCount\":10,\"FeatureDescriptor\":\"\",\"ActuatorType\":\"Constrict\"}}],\"StopDeviceCmd\":{{}}}}}}]}}}}]",
                                _ => $"[{{\"Ok\":{{\"Id\":{id}}}}}]",
                            };
                            await ws.SendAsync(Encoding.UTF8.GetBytes(answer), WebSocketMessageType.Text, true, CancellationToken.None);
                        }
                    }
                }
            }
            catch (Exception)
            {
                // Dropped on purpose, or the test is over.
            }
        }

        public void Dispose()
        {
            DropEveryone();
            app.StopAsync().Wait();
            app.DisposeAsync().AsTask().Wait();
        }
    }
}
