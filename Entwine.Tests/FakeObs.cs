using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Entwine.Tests;

/// <summary> A made-up OBS Studio on this computer, which answers as obs-websocket 5 does (read in its public source, January 2027).
/// It knows what it has open and what it records, and what it says no to. </summary>
internal sealed class FakeObs : IDisposable
{
    private sealed class Item
    {
        public int Id;
        public string Source = string.Empty;
        public JsonObject Place = new();
    }

    private sealed class Scene
    {
        public readonly List<Item> Items = new();
        public string? Transition;
        public int? Duration;
    }

    private readonly object gate = new();
    private readonly List<WebSocket> sockets = new();
    private readonly SortedDictionary<string, Scene> scenes = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, string> inputs = new(StringComparer.Ordinal);
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private WebApplication? app;
    private int nextItem = 100, port;
    private long seenSince = -1, records = -1;

    public string Password = "a password with spaces é";
    public string Collection = "Untitled", Profile = "Untitled", Program = "My game";
    public int BaseWide = 1920, BaseHigh = 1080, OutWide = 1280, OutHigh = 720;
    public bool Streams, Studio, OtherRuns, NoFade, NotWindows, NeverStarts, Camera, NoCamera;

    /// <summary> What is set in the profile, by category and name; nothing for what never was. </summary>
    public readonly Dictionary<string, string> Set = new() { ["Output/Mode"] = "Simple", ["AdvOut/RecEncoder"] = "none" };

    /// <summary> How long another size takes, while everything else is answered with the old one, in milliseconds. </summary>
    public int ResizesAfter;

    /// <summary> How often a scene was switched while the last fade still ran: then OBS leaves out the fade set on the scene, or gets stuck. </summary>
    public int Jumps;
    private long fadesUntil;

    /// <summary> How long it takes to see the game and to begin a video, and how long a video takes to be finished, in milliseconds. </summary>
    public int SeesAfter = 120, StartsAfter = 80, EndsAfter = 100;
    public bool NeverSees;

    /// <summary> How long the name of something that was taken away is not free yet, as while a transition still holds it, in milliseconds. </summary>
    public int FreesAfter;
    private readonly Dictionary<string, long> freeAt = new();
    public readonly List<string> Collections = ["Untitled", "Another"], Profiles = ["Untitled", "Another"];
    public int GameWide = 1920, GameHigh = 1080;

    /// <summary> What was asked for, and how often somebody connected. </summary>
    public readonly List<string> Asked = new();
    public int Connections;

    /// <summary> The video so far: when, in milliseconds from its beginning, which scene began to show, how long the fade there took, and how large the video is. </summary>
    public readonly List<(long At, string Scene, int Fade, int Wide, int High)> Video = new();
    public long VideoFor;
    private long endsAt = -1;

    public FakeObs()
    {
        scenes["My game"] = new Scene { Items = { new Item { Id = 1, Source = "Mine" } } };
        scenes["Break"] = new Scene { Transition = "Cut", Duration = 300 };
        inputs["Mine"] = "game_capture";
    }

    public int Port => port;
    public bool Recording { get { lock (gate) return Active; } }
    private bool Active => records >= 0 && (endsAt < 0 || clock.ElapsedMilliseconds < endsAt);

    /// <summary> Everything of the user's that Entwine has to leave as it was. </summary>
    public string Looks()
    {
        lock (gate)
            return $"{Program}; {BaseWide}x{BaseHigh} {OutWide}x{OutHigh}; {string.Join(", ", inputs.Select(i => $"{i.Key}={i.Value}"))}; "
                   + string.Join(", ", scenes.Select(s => $"{s.Key}({s.Value.Transition} {s.Value.Duration}: {string.Join(" ", s.Value.Items.Select(i => $"{i.Id} {i.Source} {i.Place.ToJsonString()}"))})"));
    }

    /// <summary> How a source lies in a scene, as it was set. </summary>
    public JsonObject? PlaceIn(string scene, string source)
    {
        lock (gate)
            return scenes.TryGetValue(scene, out var has) ? has.Items.FirstOrDefault(i => i.Source == source)?.Place : null;
    }

    /// <summary> The user does something in OBS themselves. </summary>
    public void By(Action<FakeObs> does)
    {
        lock (gate)
            does(this);
    }

    public FakeObs Open()
    {
        var builder = WebApplication.CreateBuilder(["--urls", $"http://127.0.0.1:{port}"]);
        builder.Logging.ClearProviders();
        app = builder.Build();
        app.UseWebSockets();
        app.Map("/", async (HttpContext context) =>
        {
            if (!context.WebSockets.IsWebSocketRequest)
            {
                context.Response.StatusCode = 400;
                return;
            }

            using var ws = await context.WebSockets.AcceptWebSocketAsync();
            lock (sockets)
            {
                sockets.Add(ws);
                Connections++;
            }

            await ServeAsync(ws);
        });
        app.StartAsync().Wait();
        port = new Uri(app.Urls.First()).Port;
        return this;
    }

    /// <summary> OBS is closed: a video it makes ends with that, and what is open in it is saved. </summary>
    public void Close()
    {
        lock (sockets)
        {
            foreach (var ws in sockets)
                ws.Abort();
            sockets.Clear();
        }

        lock (gate)
            records = -1;
        app?.StopAsync().Wait();
        app?.DisposeAsync().AsTask().Wait();
        app = null;
    }

    public void Dispose() => Close();

    private static string Hash(string of) => Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(of)));

    private async Task ServeAsync(WebSocket ws)
    {
        using var one = new SemaphoreSlim(1, 1);
        async Task Say(int op, JsonObject data)
        {
            await one.WaitAsync();
            try
            {
                await ws.SendAsync(Encoding.UTF8.GetBytes(new JsonObject { ["op"] = op, ["d"] = data }.ToJsonString()), WebSocketMessageType.Text, true, CancellationToken.None);
            }
            finally
            {
                one.Release();
            }
        }

        var (salt, challenge, known) = (Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)), Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)), false);
        try
        {
            var hello = new JsonObject { ["obsStudioVersion"] = "32.0.1", ["obsWebSocketVersion"] = "5.7.0", ["rpcVersion"] = 1 };
            if (Password.Length > 0)
                hello["authentication"] = new JsonObject { ["challenge"] = challenge, ["salt"] = salt };
            await Say(0, hello);

            var buffer = new byte[64 * 1024];
            while (ws.State == WebSocketState.Open)
            {
                var got = await ws.ReceiveAsync(buffer, CancellationToken.None);
                if (got.MessageType == WebSocketMessageType.Close)
                    return;

                var message = JsonNode.Parse(Encoding.UTF8.GetString(buffer, 0, got.Count))!;
                var (op, data) = (message["op"]!.GetValue<int>(), message["d"]!.AsObject());
                if (op == 1 && !known)
                {
                    if (Password.Length > 0 && data["authentication"]?.GetValue<string>() != Hash(Hash(Password + salt) + challenge))
                    {
                        await ws.CloseAsync((WebSocketCloseStatus)4009, "Authentication failed.", CancellationToken.None);
                        return;
                    }

                    known = true;
                    await Say(2, new JsonObject { ["negotiatedRpcVersion"] = 1 });
                    continue;
                }

                if (op != 6 || !known)
                {
                    await ws.CloseAsync((WebSocketCloseStatus)4007, "Not identified.", CancellationToken.None);
                    return;
                }

                // Each request is a job of its own there, so a slow one does not hold up the next.
                if (ResizesAfter > 0 && data["requestType"]!.GetValue<string>() == "SetVideoSettings")
                    _ = Task.Run(async () =>
                    {
                        await Task.Delay(ResizesAfter);
                        await Answers(data);
                    });
                else
                    await Answers(data);
            }

            async Task Answers(JsonObject data)
            {
                var type = data["requestType"]!.GetValue<string>();
                JsonObject? answer = null;
                var (code, words) = (100, string.Empty);
                lock (gate)
                {
                    Asked.Add(type);
                    try
                    {
                        answer = Do(type, data["requestData"]?.AsObject() ?? new JsonObject());
                    }
                    catch (No e)
                    {
                        (code, words) = (e.Code, e.Message);
                    }
                }

                var status = new JsonObject { ["result"] = code == 100, ["code"] = code };
                if (code != 100)
                    status["comment"] = words;
                var reply = new JsonObject { ["requestType"] = type, ["requestId"] = data["requestId"]!.GetValue<string>(), ["requestStatus"] = status };
                if (answer != null)
                    reply["responseData"] = answer;
                await Say(7, reply);
            }
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException or ObjectDisposedException or System.IO.IOException or InvalidOperationException)
        {
            // Whoever was there is gone.
        }
    }

    private sealed class No(int code, string words) : Exception(words)
    {
        public int Code { get; } = code;
    }

    private Scene SceneOf(JsonObject data) => scenes.TryGetValue(data["sceneName"]!.GetValue<string>(), out var scene) ? scene : throw new No(600, "No source was found by that name.");

    private Item ItemOf(JsonObject data) => SceneOf(data).Items.Find(i => i.Id == data["sceneItemId"]!.GetValue<int>()) ?? throw new No(600, "No scene items were found by that ID.");

    /// <summary> It looks at the game only while a source for that is in the scene that shows. </summary>
    private void See()
    {
        var shows = scenes.TryGetValue(Program, out var scene) && scene.Items.Any(i => inputs.GetValueOrDefault(i.Source) == "game_capture");
        seenSince = !shows ? -1 : seenSince < 0 ? clock.ElapsedMilliseconds : seenSince;
    }

    private void Films(int fade)
    {
        if (records >= 0)
            Video.Add((Math.Max(0, clock.ElapsedMilliseconds - records), Program, fade, OutWide, OutHigh));
    }

    private JsonObject? Do(string type, JsonObject data)
    {
        string Text(string name) => data[name]!.GetValue<string>();
        static JsonArray List(IEnumerable<JsonNode?> of) => new(of.ToArray());
        See();
        switch (type)
        {
            case "GetSceneCollectionList":
                return new JsonObject { ["currentSceneCollectionName"] = Collection, ["sceneCollections"] = List(Collections.Select(c => (JsonNode)c)) };
            case "GetProfileList":
                return new JsonObject { ["currentProfileName"] = Profile, ["profiles"] = List(Profiles.Select(p => (JsonNode)p)) };
            case "GetProfileParameter":
                var (category, name) = (Text("parameterCategory"), Text("parameterName"));
                return new JsonObject { ["parameterValue"] = Set.GetValueOrDefault($"{category}/{name}"), ["defaultParameterValue"] = null };
            case "GetSceneList":
                return new JsonObject { ["currentProgramSceneName"] = Program, ["currentPreviewSceneName"] = null, ["scenes"] = List(scenes.Keys.Select((s, i) => (JsonNode)new JsonObject { ["sceneIndex"] = i, ["sceneName"] = s })) };
            case "GetStudioModeEnabled":
                return new JsonObject { ["studioModeEnabled"] = Studio };
            case "GetStreamStatus":
                return new JsonObject { ["outputActive"] = Streams };
            case "GetVirtualCamStatus":
                return NoCamera ? throw new No(604, "VirtualCam is not available.") : new JsonObject { ["outputActive"] = Camera };
            case "GetInputKindList":
                return new JsonObject { ["inputKinds"] = List(NotWindows ? ["xshm_input", "color_source_v3"] : ["color_source_v3", "game_capture", "window_capture"]) };
            case "GetSceneTransitionList":
                var has = new List<JsonNode?> { new JsonObject { ["transitionName"] = "Harter Schnitt", ["transitionKind"] = "cut_transition" } };
                if (!NoFade)
                    has.Add(new JsonObject { ["transitionName"] = "Überblenden", ["transitionKind"] = "fade_transition" });
                return new JsonObject { ["currentSceneTransitionName"] = "Harter Schnitt", ["transitions"] = List(has) };
            case "GetVideoSettings":
                return new JsonObject { ["fpsNumerator"] = 60, ["fpsDenominator"] = 1, ["baseWidth"] = BaseWide, ["baseHeight"] = BaseHigh, ["outputWidth"] = OutWide, ["outputHeight"] = OutHigh };
            case "SetVideoSettings":
                if (Active || Streams || OtherRuns || Camera)
                    throw new No(500, "Video settings cannot be changed while an output is active.");
                foreach (var side in (string[])["baseWidth", "baseHeight", "outputWidth", "outputHeight"])
                    if (data[side]!.GetValue<int>() is < 8 or > 4096)
                        throw new No(402, side);
                (BaseWide, BaseHigh, OutWide, OutHigh) = (data["baseWidth"]!.GetValue<int>(), data["baseHeight"]!.GetValue<int>(), data["outputWidth"]!.GetValue<int>(), data["outputHeight"]!.GetValue<int>());
                return null;
            case "CreateScene":
                if (scenes.ContainsKey(Text("sceneName")) || inputs.ContainsKey(Text("sceneName")) || Held(Text("sceneName")))
                    throw new No(601, "A source already exists by that scene name.");
                scenes[Text("sceneName")] = new Scene();
                return new JsonObject { ["sceneUuid"] = Guid.NewGuid().ToString() };
            case "RemoveScene":
                SceneOf(data);
                if (scenes.Count < 2)
                    throw new No(603, "You cannot remove the last scene in the collection.");
                scenes.Remove(Text("sceneName"));
                freeAt[Text("sceneName")] = clock.ElapsedMilliseconds + FreesAfter;
                if (Program == Text("sceneName"))
                    Program = scenes.Keys.First();
                return null;
            case "CreateInput":
                if (inputs.ContainsKey(Text("inputName")) || Held(Text("inputName")))
                    throw new No(601, "A source already exists by that input name.");
                inputs[Text("inputName")] = Text("inputKind");
                return new JsonObject { ["inputUuid"] = Guid.NewGuid().ToString(), ["sceneItemId"] = Put(SceneOf(data), Text("inputName")) };
            case "RemoveInput":
                if (!inputs.Remove(Text("inputName")))
                    throw new No(600, "No source was found by that name.");
                freeAt[Text("inputName")] = clock.ElapsedMilliseconds + FreesAfter;
                foreach (var scene in scenes.Values)
                    scene.Items.RemoveAll(i => i.Source == Text("inputName"));
                return null;
            case "CreateSceneItem":
                if (!inputs.ContainsKey(Text("sourceName")))
                    throw new No(600, "No source was found by that name.");
                return new JsonObject { ["sceneItemId"] = Put(SceneOf(data), Text("sourceName")) };
            case "GetSceneItemTransform":
                var seen = !NeverSees && seenSince >= 0 && clock.ElapsedMilliseconds - seenSince >= SeesAfter;
                var place = (JsonObject)ItemOf(data).Place.DeepClone();
                (place["sourceWidth"], place["sourceHeight"]) = (seen ? GameWide : 0.0, seen ? GameHigh : 0.0);
                return new JsonObject { ["sceneItemTransform"] = place };
            case "SetSceneItemTransform":
                var item = ItemOf(data);
                foreach (var (side, value) in data["sceneItemTransform"]!.AsObject())
                {
                    var odd = side.StartsWith("crop", StringComparison.Ordinal) && side != "cropToBounds" && value!.GetValue<double>() is < 0 or > 100_000
                              || side is "boundsWidth" or "boundsHeight" && value!.GetValue<double>() is < 1 or > 90_001 || side is "positionX" or "positionY" && Math.Abs(value!.GetValue<double>()) > 90_001
                              || side == "boundsType" && !value!.GetValue<string>().StartsWith("OBS_BOUNDS_", StringComparison.Ordinal);
                    if (odd)
                        throw new No(402, side);
                    item.Place[side] = value!.DeepClone();
                }

                return null;
            case "SetSceneSceneTransitionOverride":
                var of = SceneOf(data);
                if (Text("transitionName") is var to && to != "Harter Schnitt" && (to != "Überblenden" || NoFade))
                    throw new No(600, "No scene transition was found by that name.");
                if (data["transitionDuration"]!.GetValue<int>() is var time && time is < 50 or > 20_000)
                    throw new No(402, "transitionDuration");
                (of.Transition, of.Duration) = (to, time);
                return null;
            case "SetCurrentProgramScene":
                var next = SceneOf(data);
                Program = Text("sceneName");
                var jumps = clock.ElapsedMilliseconds < fadesUntil;
                Jumps += jumps ? 1 : 0;
                var takes = next.Transition == "Überblenden" && !jumps ? next.Duration ?? 300 : 0;
                fadesUntil = clock.ElapsedMilliseconds + takes + (takes > 0 ? 60 : 0);
                Films(takes);
                See();
                return null;
            case "GetRecordStatus":
                var runs = Active && !NeverStarts && clock.ElapsedMilliseconds >= records;
                return new JsonObject { ["outputActive"] = runs, ["outputPaused"] = false, ["outputDuration"] = runs ? clock.ElapsedMilliseconds - records + 1 : 0, ["outputBytes"] = 0 };
            case "StartRecord":
                if (Active)
                    throw new No(500, "An output is running and cannot be in order to perform the request.");
                if (NeverStarts)
                    return null;
                (records, endsAt) = (clock.ElapsedMilliseconds + StartsAfter, -1);
                Video.Clear();
                Films(0);
                return null;
            case "StopRecord":
                if (!Active || endsAt >= 0)
                    throw new No(501, "An output is not running and should be.");
                endsAt = clock.ElapsedMilliseconds + EndsAfter;
                VideoFor = Math.Max(0, clock.ElapsedMilliseconds - records);
                return new JsonObject { ["outputPath"] = "C:/Videos/2027-01-01 20-15-00.mkv" };
            default:
                throw new No(204, "Your request type is not valid.");
        }
    }

    private bool Held(string name) => freeAt.TryGetValue(name, out var at) && clock.ElapsedMilliseconds < at;

    private int Put(Scene scene, string source)
    {
        scene.Items.Add(new Item { Id = ++nextItem, Source = source });
        return nextItem;
    }

    /// <summary> Another scene collection is opened, with scenes of its own; the one before is kept as it is. </summary>
    public void Opens(string collection)
    {
        shut[Collection] = (scenes.ToList(), inputs.ToList(), Program);
        scenes.Clear();
        inputs.Clear();
        (Collection, Program) = (collection, "Scene");
        if (shut.Remove(collection, out var was))
        {
            foreach (var (name, scene) in was.Scenes)
                scenes[name] = scene;
            foreach (var (name, kind) in was.Inputs)
                inputs[name] = kind;
            Program = was.Program;
        }
        else
        {
            scenes["Scene"] = new Scene();
        }
    }

    private readonly Dictionary<string, (List<KeyValuePair<string, Scene>> Scenes, List<KeyValuePair<string, string>> Inputs, string Program)> shut = new();

    /// <summary> A recording of the user's own goes on; and whatever is recorded ends by itself. </summary>
    public void Records() => (records, endsAt) = (clock.ElapsedMilliseconds, -1);
    public void StopsByItself() => records = -1;

    /// <summary> A scene of the user's own by a name of Entwine's, as a crash before anything was written down would leave it. </summary>
    public void Leaves(string scene) => scenes[scene] = new Scene();
}
