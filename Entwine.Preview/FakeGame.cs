using System;
using System.Collections;
using System.Collections.Generic;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Entwine.Bones;
using Entwine.Deform;
using Entwine.Interop;
using Entwine.Pairing;
using Entwine.Pairs;
using Entwine.Tests;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary>
/// Stands in for one of the game's services. Every call answers with nothing (false, zero, empty text, null)
/// unless the preview has something better to say.
/// </summary>
internal class Stand : DispatchProxy
{
    public Func<MethodInfo, object?[]?, object?>? Answer;

    protected override object? Invoke(MethodInfo? method, object?[]? args)
    {
        if (method == null)
            return null;

        var answer = Answer?.Invoke(method, args);
        if (answer != null)
            return answer;

        var type = method.ReturnType;
        if (type == typeof(void))
            return null;
        if (type == typeof(string))
            return string.Empty;
        if (type == typeof((int, int)))
            return (1, 0);
        // A list that is asked for is an empty one.
        if (type == typeof(IEnumerator))
            return Array.Empty<object>().GetEnumerator();
        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IEnumerator<>))
        {
            var item = type.GetGenericArguments()[0];
            var empty = Array.CreateInstance(item, 0);
            return typeof(IEnumerable<>).MakeGenericType(item).GetMethod(nameof(IEnumerable<object>.GetEnumerator))!.Invoke(empty, null);
        }

        // A service handed out by a service is another stand-in.
        if (type.IsInterface && type.Namespace != null && type.Namespace.StartsWith("Dalamud.Plugin.Ipc", StringComparison.Ordinal))
            return Make(type, null);

        return type.IsValueType ? Activator.CreateInstance(type) : null;
    }

    public static T Make<T>(Func<MethodInfo, object?[]?, object?>? answer = null) where T : class
    {
        var made = Create<T, Stand>();
        ((Stand)(object)made).Answer = answer;
        return made;
    }

    public static object Make(Type service, Func<MethodInfo, object?[]?, object?>? answer)
    {
        var made = typeof(DispatchProxy).GetMethod(nameof(Create), 2, Type.EmptyTypes)!.MakeGenericMethod(service, typeof(Stand)).Invoke(null, null)!;
        ((Stand)made).Answer = answer;
        return made;
    }
}

/// <summary> One made-up character in the preview's scene. </summary>
internal sealed class Body
{
    public required string Name;
    public required FakeCharacter Character;
    public required SceneMember Member;
    public required PoseEditor Editor;
}

/// <summary>
/// The plugin as the windows see it, put together without the game: real settings, the real link engine working
/// on made-up skeletons, and stand-ins for the game's services.
/// </summary>
internal sealed unsafe class FakeGame
{
    public readonly Plugin Plugin;
    public readonly Configuration Config;
    public readonly Deformer Deformer;
    public readonly List<Body> Bodies = new();
    public readonly Entwine.Companions.CompanionService Companions;

    /// <summary> The name of the character the user plays, or empty for "not logged in". </summary>
    public string LocalName = string.Empty;

    /// <summary>
    /// A made-up camera: where on the picture a point in the world is, or null for "not in view". Without one,
    /// nothing that is drawn onto the game picture shows, as it was before the preview could look at bodies.
    /// </summary>
    public Func<Vector3, Vector2?>? Camera;

    // Pairing: the real service, talking to a mailbox in memory about players the preview makes up.
    public const uint HomeWorld = 73;
    public const string HomeWorldName = "Twintania";
    public readonly PairService Pairing;
    public MemoryMailbox Mailbox = new();
    public readonly List<Seen> Players = new();
    public Seen? Target;

    /// <summary> The sync plugins on this made-up computer, by the name of their IPC function: what each answers when asked. Missing: not there. </summary>
    public readonly Dictionary<string, Func<IReadOnlyList<nint>?>> SyncPlugins = new(StringComparer.Ordinal);

    /// <summary> How often a sync plugin was asked. </summary>
    public int SyncAsked;

    private readonly LinkEngine engine = new();
    private readonly List<SceneMember> scene;

    public FakeGame()
    {
        Service(nameof(Plugin.ClientState), Stand.Make<IClientState>());
        Service(nameof(Plugin.Targets), Stand.Make<ITargetManager>());
        Service(nameof(Plugin.GameGui), Stand.Make<IGameGui>((method, args) =>
        {
            // Where a point in the world lands on the screen, for as long as the preview has a camera.
            if (method.Name != nameof(IGameGui.WorldToScreen) || Camera == null || args == null)
                return null;

            var point = Camera((Vector3)args[0]!);
            args[1] = point ?? default(Vector2);
            if (args.Length > 2)
                args[2] = point != null;
            return point != null;
        }));
        Service(nameof(Plugin.Framework), Stand.Make<IFramework>());
        Service(nameof(Plugin.Log), Stand.Make<IPluginLog>());
        Service(nameof(Plugin.Chat), Stand.Make<IChatGui>((method, args) =>
        {
            // What the plugin says in the chat, as plain text, for the checks of its commands.
            if (method.Name is "Print" or "PrintError" && args is { Length: > 0 } && args[0] is string line)
                Chat.Add(line);
            return null;
        }));
        Service(nameof(Plugin.Party), Stand.Make<IPartyList>());
        Service(nameof(Plugin.Condition), Stand.Make<ICondition>());
        Service(nameof(Plugin.PluginInterface), Stand.Make<IDalamudPluginInterface>());
        Service(nameof(Plugin.ObjectTable), Stand.Make<IObjectTable>((method, _) =>
            method.Name == "get_LocalPlayer" && LocalName.Length > 0 ? LocalPlayer() : null));

        Config = new Configuration();
        Config.Prepare();

        // The pictures show somebody who uses everything, as the user does; the ones without adult content say so.
        Config.AdultContent = true;
        Config.DebugSetups = true;

        // The plugin object itself is never started: starting it is what hooks into the game.
        Plugin = (Plugin)RuntimeHelpers.GetUninitializedObject(typeof(Plugin));
        Part(nameof(Plugin.Configuration), Config);
        Part(nameof(Plugin.Tracker), new LinkTracker(Config));
        Part(nameof(Plugin.RenderHook), RuntimeHelpers.GetUninitializedObject(typeof(RenderHook)));
        Deformer = new Deformer(Plugin);
        Part(nameof(Plugin.Deformer), Deformer);
        Part(nameof(Plugin.Overlay), new Overlay(Plugin));
        Part(nameof(Plugin.Picker), new BonePicker(Plugin));
        Part(nameof(Plugin.Placer), new HandPlacer(Plugin));
        Part(nameof(Plugin.Acts), new ActInput(Plugin));
        Part(nameof(Plugin.Hotkeys), new Entwine.Windows.Hotkeys(Plugin));
        Part(nameof(Plugin.Toys), new Entwine.Toys.ToyService(Plugin));

        // Intimate mode as the plugin has it: its state, its menu's view and its menu. The deformer's own frame steps it.
        Part(nameof(Plugin.Intimate), new Entwine.Intimate.IntimateService(Plugin));

        // Sync and Line up, with or without intimate mode: the deformer's own frame tells it who is around.
        Part(nameof(Plugin.Tools), new Entwine.Intimate.PartnerTools(Plugin));

        // Companions are never summoned here: there is no game to summon into. The windows show what they are told.
        Companions = new Entwine.Companions.CompanionService(Plugin);
        Part(nameof(Plugin.Companions), Companions);

        Pairing = new PairService(Config, Deformer, "preview")
        {
            Me = () => LocalName.Length > 0 ? new Seen(0, 1, LocalName, HomeWorld, HomeWorldName) : null,
            Players = () => new List<Seen>(Players),
            Target = () => Target,
            MailboxFactory = _ => Mailbox,
            AskSyncPlugin = function =>
            {
                SyncAsked++;
                return SyncPlugins.TryGetValue(function, out var answer) ? answer() : null;
            },
        };
        Part(nameof(Plugin.Pairing), Pairing);

        // As the plugin wires them: what the user's companions tell their pairs goes out through pairing.
        Pairing.CompanionsOut = Companions.SharedCode;
        Pairing.LooksOut = Companions.SharedLooks;

        scene = (List<SceneMember>)typeof(Deformer).GetField("scene", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(Deformer)!;
        Deformer.SkeletonSource = member =>
        {
            foreach (var body in Bodies)
            {
                if (ReferenceEquals(body.Member, member) && member.Present)
                    return (nint)body.Character.Skel;
            }

            return 0;
        };

        // Line up: where a body is in its made-up game is its root, which stands on the ground here.
        Deformer.PlaceSource = member =>
        {
            foreach (var body in Bodies)
            {
                if (ReferenceEquals(body.Member, member) && member.Present)
                    return body.Character.Skel->Transform.Position;
            }

            return null;
        };
    }

    private MethodInfo? intimatePartnerName;

    private IPlayerCharacter LocalPlayer() => Stand.Make<IPlayerCharacter>((method, _) => method.Name switch
    {
        "get_Name" => (SeString)LocalName,
        _ => null,
    });

    private static void Service(string name, object value)
        => typeof(Plugin).GetProperty(name, BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, value);

    private void Part(string name, object value)
        => typeof(Plugin).GetField($"<{name}>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(Plugin, value);

    /// <summary> Says who the user is playing. </summary>
    public void LogIn(string name)
    {
        LocalName = name;
        typeof(Deformer).GetProperty(nameof(Deformer.LocalName))!.SetValue(Deformer, name);
    }

    /// <summary> Puts a character in the scene. <paramref name="character"/> null: it is in the list but not here. </summary>
    public Body Add(string name, FakeCharacter? character, SetupSource source, CharacterSetup? setup = null)
    {
        var member = new SceneMember(name) { Present = character != null, Source = source };
        member.Runtime.Setup = source == SetupSource.None ? member.NoSetup : setup ?? Config.SetupFor(name);
        scene.Add(member);

        var body = new Body
        {
            Name = name,
            Character = character ?? FakeCharacter.WithSockets(default, 0f),
            Member = member,
            Editor = new PoseEditor(Bodies.Count, (ulong)(Bodies.Count + 1)),
        };
        Bodies.Add(body);
        return body;
    }

    /// <summary>
    /// As the deformer's upkeep does after a setting that changes who uses which setup (Deformer.AssignSetups), by the
    /// same rules, on the made-up scene: what a pair sent is kept, only which setup is in use changes.
    /// </summary>
    public void Assign()
    {
        foreach (var body in Bodies)
        {
            var member = body.Member;
            if (member.Name == LocalName)
                (member.Source, member.Runtime.Setup) = (SetupSource.Mine, Config.SetupFor(member.Name));
            else if (member.FromCompanion)
                (member.Source, member.Runtime.Setup, member.Received) = (SetupSource.Debug, Config.SetupFor(member.Name), null);
            else if (member.Received != null && Config.AcceptFromPairs && !(Config.DebugSetups && Config.PrefersOwn(member.Name)))
                (member.Source, member.Runtime.Setup) = (SetupSource.Pair, member.Received.Setup);
            else if (Config.DebugSetups)
                (member.Source, member.Runtime.Setup) = (SetupSource.Debug, Config.SetupFor(member.Name));
            else
                (member.Source, member.Runtime.Setup) = (SetupSource.None, member.NoSetup);
        }
    }

    /// <summary> Lets the real engine work on the made-up bodies for a while, as the game would frame by frame. </summary>
    public void Play(int frames)
    {
        var members = new List<Member>();
        for (var frame = 0; frame < frames; frame++)
        {
            members.Clear();
            foreach (var body in Bodies)
            {
                if (!body.Member.Present)
                {
                    body.Member.Runtime.Editor = null;
                    continue;
                }

                body.Character.ResetPose();
                body.Editor.Begin(body.Character.Skel);
                body.Member.Runtime.Editor = body.Editor;
                members.Add(body.Member.Runtime);
            }

            // As the deformer does before every step.
            engine.AllowAdult = Config.AdultContent;
            engine.MouthFaces = Config.AdultContent && Config.IntimateMode;
            engine.LinkWith = Config.LinkWith;
            engine.Step(members, Config.Enabled, Config.BlendTime, default, 1f / 60f, Config.HandsEnabled);

            foreach (var body in Bodies)
            {
                if (body.Member.Present)
                    body.Editor.End();
            }
        }

        Stepped();
    }

    // ---- the deformer's own engine, for what goes between two whole plugins frame by frame ----

    /// <summary> What the deformer's own engine noted, as the plugin's log would have it. Filled once <see cref="Frame"/> is used. </summary>
    public readonly List<string> Notes = new();

    /// <summary> Every line the plugin printed in the chat, in order. </summary>
    public readonly List<string> Chat = new();

    /// <summary> A chat command as the user types it: "/entwine" and its words. </summary>
    public void Command(string words)
        => typeof(Plugin).GetMethod("OnCommand", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(Plugin, ["/entwine", words]);

    private LinkEngine? own;
    private MethodInfo? tellActs, assignSetups;

    /// <summary> The deformer's own engine: the one whose hands the plugin's pairing tells of and puts acts on. </summary>
    public LinkEngine Own
    {
        get
        {
            if (own == null)
            {
                own = (LinkEngine)typeof(Deformer).GetField("engine", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(Deformer)!;
                own.Note = Notes.Add;
            }

            return own;
        }
    }

    /// <summary> Says where a body is in the made-up game's memory, as the scene knows a character it has found. </summary>
    public void Seat(Body body, int objectIndex, ulong gameObjectId)
    {
        var name = body.Name;
        body.Member.Slot.Set(Stand.Make<Dalamud.Game.ClientState.Objects.Types.IGameObject>((method, _) => method.Name switch
        {
            "get_ObjectIndex" => (ushort)objectIndex,
            "get_GameObjectId" => gameObjectId,
            "get_Name" => (SeString)name,
            _ => null,
        }));
    }

    /// <summary> As the deformer's upkeep does: a setup a pair sent through the mailbox is the one their character uses. </summary>
    public void AssignFromLinks()
    {
        lock (Deformer.Gate)
        {
            var now = Environment.TickCount64;
            Deformer.Links.Settle(index =>
            {
                foreach (var body in Bodies)
                {
                    if (body.Member.Slot.IsSet && body.Member.Slot.ObjectIndex == index)
                        return (body.Member.Slot.GameObjectId, body.Name);
                }

                return null;
            }, now);
            assignSetups ??= typeof(Deformer).GetMethod("AssignSetups", BindingFlags.NonPublic | BindingFlags.Instance)!;
            assignSetups.Invoke(Deformer, null);
        }
    }

    /// <summary>
    /// One frame as the deformer runs it in the game, on the made-up bodies: its own engine steps, what landed is kept
    /// for a mark, and whoever tells the pairs hears what the user's own hands did.
    /// </summary>
    public void Frame(float dt = 1f / 60f)
    {
        lock (Deformer.Gate)
        {
            var members = new List<Member>();
            foreach (var body in Bodies)
            {
                var runtime = body.Member.Runtime;
                runtime.Label = body.Name;
                runtime.IsLocal = LocalName.Length > 0 && body.Name == LocalName;
                runtime.Kin = body.Member.Received != null || body.Member.Source == SetupSource.Pair ? Kin.Pair : Kin.Other;
                if (!body.Member.Present)
                {
                    runtime.Editor = null;
                    members.Add(runtime);
                    continue;
                }

                body.Character.ResetPose();
                body.Editor.Begin(body.Character.Skel);
                runtime.Editor = body.Editor;
                members.Add(runtime);
            }

            var engine = Own;
            engine.AllowAdult = Config.AdultContent;
            engine.MouthFaces = Config.AdultContent && Config.IntimateMode;
            engine.LinkWith = Config.LinkWith;
            engine.AllowActs = Config.ActsEnabled;
            engine.AllowSelfActs = Config.ActsOnSelf;

            // As the deformer does before every step: intimate mode goes by what the last step left.
            Deformer.StepIntimate(Config, Config.Enabled, true, dt);

            // Sync and Line up as the deformer runs them: told who is around before the engine's step, and the
            // partners drawn elsewhere baked after it.
            if (Plugin.Tools is { } tools)
            {
                intimatePartnerName ??= typeof(Deformer).GetMethod("IntimatePartnerName", BindingFlags.NonPublic | BindingFlags.Instance)!;
                var own = LocalName.Length > 0 ? Deformer.Find(LocalName) : null;
                tools.Frame(scene, own, (string)intimatePartnerName.Invoke(Deformer, null)!, Config.Enabled, dt);
            }

            engine.Step(members, Config.Enabled, Config.BlendTime, default, dt, Config.HandsEnabled);
            Plugin.Tools?.Bake();
            Stepped();
            tellActs ??= typeof(Deformer).GetMethod("TellActs", BindingFlags.NonPublic | BindingFlags.Instance)!;
            tellActs.Invoke(Deformer, null);

            foreach (var body in Bodies)
            {
                if (body.Member.Present)
                    body.Editor.End();
                body.Member.Runtime.Editor = null;
            }
        }
    }

    /// <summary>
    /// As if the deformer had just worked out a frame. What is drawn over the game for placing hands only shows
    /// while the bodies are being moved, and this engine is not the deformer's own.
    /// </summary>
    public void Stepped() => typeof(Deformer).GetProperty(nameof(Deformer.LastStepAt))!.SetValue(Deformer, Environment.TickCount64);

    /// <summary> The user's own character as pairing names it. </summary>
    public string Identity => PairCrypto.Identity(LocalName, HomeWorld);

    /// <summary> Where the character at a place in the object table sits in the made-up game's memory, as a sync plugin names it. </summary>
    public static nint AddressAt(int objectIndex) => (nint)(0x7F000000 + objectIndex * 0x1000);

    /// <summary> Somebody else's player standing in sight. </summary>
    public Seen Player(string name, int objectIndex, uint world = HomeWorld, string worldName = HomeWorldName)
    {
        var seen = new Seen(objectIndex, (ulong)(1000 + objectIndex), name, world, worldName, Address: AddressAt(objectIndex));
        Players.Add(seen);
        return seen;
    }

    /// <summary>
    /// As if the user had paired with this player earlier. With a setup, that player's box in the mailbox holds
    /// it, locked with the pair's secret as their plugin would have.
    /// </summary>
    public PairLink Paired(string name, uint world, string worldName, CharacterSetup? theirSetup = null, string? mine = null)
    {
        var secret = System.Security.Cryptography.RandomNumberGenerator.GetBytes(32);
        var identity = PairCrypto.Identity(name, world);
        var link = new PairLink
        {
            Identity = identity,
            Name = name,
            World = worldName,
            Mine = mine ?? Identity,
            Secret = Convert.ToBase64String(secret),
            Created = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
        };
        Config.Links = new List<PairLink>(Config.Links ?? []) { link };

        if (theirSetup != null)
        {
            var address = PairCrypto.BoxAddress(secret, identity);
            var content = new BoxContent(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), identity, ShareCode.EncodeForPairs(theirSetup));
            Mailbox.Plant(MailKind.Box, address, PairCrypto.Seal(secret, identity, address, content));
        }

        return link;
    }

    /// <summary> One second of pairing upkeep, as the game would give it, and a moment for the mailbox work behind it. </summary>
    public void PairingTick(int settleMilliseconds = 0)
    {
        typeof(PairService).GetField("lastTick", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(Pairing, 0L);
        Pairing.Tick();
        if (settleMilliseconds > 0)
        {
            System.Threading.Thread.Sleep(settleMilliseconds);
            typeof(PairService).GetField("lastTick", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(Pairing, 0L);
            Pairing.Tick();
        }
    }

    /// <summary> As if a sync plugin had picked the user's setup up this long ago. </summary>
    public void SyncPluginAsked(int secondsAgo)
    {
        var when = Environment.TickCount64 - secondsAgo * 1000L;
        typeof(Deformer).GetProperty(nameof(Deformer.LastAskedForLocal))!.SetValue(Deformer, when);
        typeof(Deformer).GetProperty(nameof(Deformer.LocalPickedUpAt))!.SetValue(Deformer, when);
    }

    /// <summary> As if a sync plugin had handed over the setup this character's own player made, this long ago. </summary>
    public void Received(Body body, int objectIndex, CharacterSetup setup, int secondsAgo = 60)
    {
        var now = Environment.TickCount64;
        Deformer.Pairs.Set(objectIndex, ShareCode.EncodeForPairs(setup), now, out _);
        Deformer.Pairs.Settle(index => index == objectIndex ? ((ulong)(1000 + objectIndex), body.Name) : null, now);
        foreach (var received in Deformer.Pairs.All)
        {
            if (received.ObjectIndex != objectIndex)
                continue;

            body.Member.Received = received;
            body.Member.Runtime.Setup = received.Setup;
            received.ChangedAt = now - secondsAgo * 1000L;
        }

        typeof(Deformer).GetProperty(nameof(Deformer.LastReceived))!.SetValue(Deformer, now);
    }
}
