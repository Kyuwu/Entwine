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

/// <summary> Stands in for one of the game's services. </summary>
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
        if (type == typeof(IEnumerator))
            return Array.Empty<object>().GetEnumerator();
        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IEnumerator<>))
        {
            var item = type.GetGenericArguments()[0];
            var empty = Array.CreateInstance(item, 0);
            return typeof(IEnumerable<>).MakeGenericType(item).GetMethod(nameof(IEnumerable<object>.GetEnumerator))!.Invoke(empty, null);
        }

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

/// <summary> The plugin as the windows see it, put together without the game: real settings, the real link engine working on made-up skeletons, and stand-ins for the game's services. </summary>
internal sealed unsafe class FakeGame
{
    public readonly Plugin Plugin;
    public readonly Configuration Config;
    public readonly Deformer Deformer;
    public readonly List<Body> Bodies = new();
    public readonly Entwine.Companions.CompanionService Companions;
    public readonly Entwine.Companions.OrbiterGroup Orbiters;
    public Entwine.Companions.OrbiterService Orbiter => Orbiters[0];

    /// <summary> The name of the character the user plays, or empty for "not logged in". </summary>
    public string LocalName = string.Empty;

    /// <summary> The user's own body while it is not in the scene, as Body reads it; null for none drawn. <see cref="OwnSmall"/>: drawn as a Lalafell. </summary>
    public FakeCharacter? OwnBody;
    public bool OwnSmall;

    /// <summary> What the made-up game says of the user: what they do, and whether they are in group pose or in PvP. </summary>
    public readonly HashSet<Dalamud.Game.ClientState.Conditions.ConditionFlag> Conditions = new();
    public bool GPosing, InPvp;

    /// <summary> The zone the user is in; 0, as it comes, for none that is known. </summary>
    public uint Territory;

    /// <summary> The user hid the game's windows, and Entwine's with them. </summary>
    public bool UiHidden;

    /// <summary> What laying an animation took of memory and time, all frames together. </summary>
    public long LayBytes;
    public double LayMs;

    /// <summary> A made-up camera: where on the picture a point in the world is, or null for "not in view". </summary>
    public Func<Vector3, Vector2?>? Camera;

    public const uint HomeWorld = 73;
    public const string HomeWorldName = "Twintania";
    public readonly PairService Pairing;

    /// <summary> What everybody wears here, in place of Glamourer, and the time as the clothes count it; null for the computer's own. </summary>
    public readonly FakeWardrobe Wardrobe = new();
    public long? ClothesClock;
    public MemoryMailbox Mailbox = new();
    public readonly List<Seen> Players = new();
    public Seen? Target;

    /// <summary> The sync plugins on this made-up computer, by the name of their IPC function: what each answers when asked. </summary>
    public readonly Dictionary<string, Func<IReadOnlyList<nint>?>> SyncPlugins = new(StringComparer.Ordinal);

    /// <summary> How often a sync plugin was asked. </summary>
    public int SyncAsked;

    /// <summary> What the keys of moodles and effects go by: a made-up Moodles, a folder of mods, the game's own files, and a game that notes down what it is asked to show. </summary>
    public readonly FakeMoodles Moodles = new();
    public readonly PopsNoted PopOut = new();
    public string? PopMods;
    public Func<string, byte[]?>? PopFile;
    public bool PopsAway;

    private readonly LinkEngine engine = new();
    private readonly List<SceneMember> scene;

    public FakeGame()
    {
        Service(nameof(Plugin.ClientState), Stand.Make<IClientState>((method, _) => method.Name switch
        {
            "get_IsGPosing" => GPosing,
            "get_IsPvPExcludingDen" => InPvp,
            "get_TerritoryType" when Territory != 0 => Territory,
            _ => null,
        }));
        Service(nameof(Plugin.Targets), Stand.Make<ITargetManager>());
        Service(nameof(Plugin.GameGui), Stand.Make<IGameGui>((method, args) =>
        {
            if (method.Name == $"get_{nameof(IGameGui.GameUiHidden)}")
                return UiHidden;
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
            if (method.Name is "Print" or "PrintError" && args is { Length: > 0 } && args[0] is string line)
                Chat.Add(line);
            return null;
        }));
        Service(nameof(Plugin.Party), Stand.Make<IPartyList>());
        Service(nameof(Plugin.Condition), Stand.Make<ICondition>((method, args) => method.Name == "get_Item" && args is [Dalamud.Game.ClientState.Conditions.ConditionFlag flag] ? Conditions.Contains(flag) : null));
        Service(nameof(Plugin.PluginInterface), Stand.Make<IDalamudPluginInterface>());
        Service(nameof(Plugin.ObjectTable), Stand.Make<IObjectTable>((method, _) =>
            method.Name == "get_LocalPlayer" && LocalName.Length > 0 ? LocalPlayer() : null));

        Config = new Configuration();
        Config.Prepare();

        // The menu of before, which most checks press; the new one has checks of its own.
        Config.IntimateNewMenu = false;
        Config.IntimateMenuStays = false;
        Config.AdultContent = true;
        Config.DebugSetups = true;

        Plugin = (Plugin)RuntimeHelpers.GetUninitializedObject(typeof(Plugin));
        Part(nameof(Plugin.Configuration), Config);
        Part(nameof(Plugin.Tracker), new LinkTracker(Config));
        Part(nameof(Plugin.RenderHook), RuntimeHelpers.GetUninitializedObject(typeof(RenderHook)));
        Deformer = new Deformer(Plugin);
        Part(nameof(Plugin.Deformer), Deformer);
        Part(nameof(Plugin.Overlay), new Overlay(Plugin));
        Part(nameof(Plugin.Picker), new BonePicker(Plugin));
        // No game camera here: the ray for things meets nothing unless a scene says what is there.
        Part(nameof(Plugin.Acts), new ActInput(Plugin) { PointerSource = static _ => null });
        Part(nameof(Plugin.Hotkeys), new Entwine.Windows.Hotkeys(Plugin));
        Part(nameof(Plugin.Toys), new Entwine.Toys.ToyService(Plugin));
        Part(nameof(Plugin.Toasts), new ToastWindow());

        Part(nameof(Plugin.Shots), new ShotControl(Plugin) { Camera = Shot, Clear = ShotClear });

        Part(nameof(Plugin.Intimate), new Entwine.Intimate.IntimateService(Plugin));

        Part(nameof(Plugin.Tools), new Entwine.Intimate.PartnerTools(Plugin));

        Companions = new Entwine.Companions.CompanionService(Plugin);
        Part(nameof(Plugin.Companions), Companions);
        var standIns = new Entwine.Cum.CumStandIns(new FakeStandInWorld(), new FakePenumbra(),
            new Entwine.Cum.CumFiles(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "entwine-preview-cum"), _ => null), Deformer.Gate, _ => { });
        Part(nameof(Plugin.StandIns), standIns);
        Orbiters = new Entwine.Companions.OrbiterGroup(Plugin, new Entwine.Cum.StandInTurns());
        Part(nameof(Plugin.Orbiters), Orbiters);
        Part(nameof(Plugin.Clothes), new Entwine.Clothes.ClothesService(Plugin, Wardrobe, FakeWardrobe.Book()) { Clock = () => ClothesClock ?? Environment.TickCount64 });
        Part(nameof(Plugin.Dialogs), new Entwine.Dialogs.DialogService(Plugin));
        Part(nameof(Plugin.Pops), new Entwine.Pops.PopService(Plugin, Moodles, System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"entwine-preview-pops-{Environment.ProcessId}"), () => PopMods, path => PopFile?.Invoke(path), path => PopFile?.Invoke(path) != null)
            { EffectOut = PopOut, Away = () => PopsAway, Pretends = 7 });
        Part(nameof(Plugin.Cum), new Entwine.Cum.CumService(Plugin, standIns, _ => 0f, () => new Vector3(float.NaN)));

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

        Deformer.OwnSource = () => LocalName.Length > 0 && OwnBody != null ? ((nint)OwnBody.Skel, OwnSmall) : (0, false);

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

    /// <summary> Record mode; there is none unless a scene gives it. </summary>
    public Entwine.Recording.RecordService? Records { set => Part(nameof(Plugin.Records), value!); }

    /// <summary> Who finds and plays animations for the Animations tab; nobody unless a scene gives one. </summary>
    public Entwine.Anims.IAnimStage? Animations { set => Part(nameof(Plugin.Animations), value!); }

    /// <summary> Who shows people as themselves; nobody unless a scene gives one. </summary>
    public Entwine.Portraits.BodyPictures Portraits { set => Part(nameof(Plugin.Portraits), value); }

    /// <summary> The made-up round of the Sounds page; none unless a check listens to it. </summary>
    public Entwine.Sound.ARound Hearing { set => Part(nameof(Plugin.Hearing), value); }

    private IPlayerCharacter LocalPlayer() => Stand.Make<IPlayerCharacter>((method, _) => method.Name switch
    {
        "get_Name" => (SeString)LocalName,
        "get_Address" => OwnAddress,
        _ => null,
    });

    /// <summary> Where the user's own character lies in memory, for what reads it there; 0 for nowhere. </summary>
    public nint OwnAddress;

    private readonly List<(PropertyInfo Service, object Is)> services = new();

    private void Service(string name, object value)
    {
        var service = typeof(Plugin).GetProperty(name, BindingFlags.NonPublic | BindingFlags.Static)!;
        services.Add((service, value));
        service.SetValue(null, value);
    }

    /// <summary> The game's services are this one's from now on. They are the same for every plugin in one process, so with two of these each says so before its own frame: else what the one user does,
    /// a fight or group pose, would be the other's too. </summary>
    public void Front()
    {
        foreach (var (service, value) in services)
            service.SetValue(null, value);
    }

    /// <summary> What draws the good shot, without the game's camera. </summary>
    public readonly PretendShot Shot = new();
    public readonly PretendClear ShotClear = new();

    private void Part(string name, object value)
        => typeof(Plugin).GetField($"<{name}>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(Plugin, value);

    /// <summary> The game was patched, and its effects are off; or there is nothing of them at all, as everywhere else in the preview. </summary>
    public void EffectsOff(bool off)
    {
        var vfx = off ? System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(Entwine.Interop.GameVfx)) : null;
        if (vfx != null)
            typeof(Entwine.Interop.GameVfx).GetField("off", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(vfx, true);
        Part(nameof(Plugin.Vfx), vfx!);
    }

    /// <summary> Says who the user is playing. </summary>
    public void LogIn(string name)
    {
        LocalName = name;
        typeof(Deformer).GetProperty(nameof(Deformer.LocalName))!.SetValue(Deformer, name);
    }

    /// <summary> Somebody is gone from the scene, as while Entwine waits or a companion is made again, and back in it. </summary>
    public void Leave(Body body) => scene.Remove(body.Member);

    public void Return(Body body) => scene.Add(body.Member);

    /// <summary> Puts a character in the scene. </summary>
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

    /// <summary> As the deformer's upkeep does after a setting that changes who uses which setup (Deformer.AssignSetups), by the same rules, on the made-up scene. </summary>
    public void Assign()
    {
        foreach (var body in Bodies)
        {
            var member = body.Member;
            if (member.Name == LocalName)
                (member.Source, member.Runtime.Setup) = (SetupSource.Mine, Config.SetupFor(member.Name));
            else if (member.FromCompanion)
                (member.Source, member.Runtime.Setup, member.Received) = (SetupSource.Debug, Config.SetupFor(member.Name), null);
            else if (member.Received != null && !(Config.DebugSetups && Config.PrefersOwn(member.Name)))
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
        Plugin.WatchBusy();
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

            engine.AllowAdult = Config.AdultContent;
            engine.MouthFaces = Config.AdultContent && Config.IntimateMode;
            engine.LinkWith = Config.LinkWith;
            engine.Step(members, Config.Works, Config.BlendTime, default, 1f / 60f, Config.HandsEnabled);

            // Between steps no body has its editor, as the deformer leaves it: what a window asks for then has to come from somewhere else.
            foreach (var body in Bodies)
            {
                if (body.Member.Present)
                    body.Editor.End();
                body.Member.Runtime.Editor = null;
            }
        }

        Stepped();
    }

    /// <summary> What the deformer's own engine noted, as the plugin's log would have it. </summary>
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

    /// <summary> The cum is stepped in every frame too, as in the game; off unless a scene is about it. </summary>
    public bool StepsCum;

    /// <summary> One frame as the deformer runs it in the game, on the made-up bodies. </summary>
    public void Frame(float dt = 1f / 60f)
    {
        Plugin.WatchBusy();
        lock (Deformer.Gate)
        {
            var members = new List<Member>();
            foreach (var body in Bodies)
            {
                var runtime = body.Member.Runtime;
                runtime.Label = body.Name;
                runtime.IsLocal = LocalName.Length > 0 && body.Name == LocalName;
                runtime.Companion = body.Member.FromCompanion && !runtime.IsLocal;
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
            engine.AllowActs = true;
            engine.AllowSelfActs = Deformer.MaySelf;
            engine.SelfPaced = Plugin.Intimate is { State.Solo: true };
            engine.KeepsGoing = Config.KeepsGoing;

            var (bytes, began) = (GC.GetAllocatedBytesForCurrentThread(), System.Diagnostics.Stopwatch.GetTimestamp());
            Deformer.LayAnimation(members, dt);
            LayBytes += GC.GetAllocatedBytesForCurrentThread() - bytes;
            LayMs += System.Diagnostics.Stopwatch.GetElapsedTime(began).TotalMilliseconds;
            Deformer.StepIntimate(Config, Config.Works, true, dt);

            if (Plugin.Tools is { } tools)
            {
                intimatePartnerName ??= typeof(Deformer).GetMethod("IntimatePartnerName", BindingFlags.NonPublic | BindingFlags.Instance)!;
                var own = LocalName.Length > 0 ? Deformer.Find(LocalName) : null;
                tools.Frame(scene, own, (string)intimatePartnerName.Invoke(Deformer, null)!, Config.Works, dt);
            }

            engine.Step(members, Config.Works, Config.BlendTime, default, dt, Config.HandsEnabled);
            Plugin.Tools?.Bake();
            Deformer.PlaceEffects();
            if (StepsCum)
                Plugin.Cum.Step(dt, scene);
            Stepped();
            tellActs ??= typeof(Deformer).GetMethod("TellActs", BindingFlags.NonPublic | BindingFlags.Instance)!;
            tellActs.Invoke(Deformer, null);
            Deformer.Shoot();

            foreach (var body in Bodies)
            {
                if (body.Member.Present)
                    body.Editor.End();
                body.Member.Runtime.Editor = null;
            }
        }
    }

    /// <summary> As if the deformer had just worked out a frame. </summary>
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

    /// <summary> As if the user had paired with this player earlier. </summary>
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

/// <summary> The plugin Moodles, made up: what is saved in it, and what the user has on. </summary>
internal sealed class FakeMoodles : Entwine.Pops.IMoodles
{
    public List<(Guid Id, string Path, string Title)>? Has = [];
    public readonly HashSet<Guid> On = new();

    /// <summary> What it was asked to put on and take off, in order: "+Shy", "-Shy". </summary>
    public readonly List<string> Did = new();

    /// <summary> It says what is on. </summary>
    public bool Tells = true;

    /// <summary> It takes what another plugin puts on; where it does not, it says nothing. </summary>
    public bool Takes = true;
    public IReadOnlyList<(Guid Id, string Path, string Title)>? Saved() => Has;
    public bool? IsOn(Guid moodle) => Tells && Has != null ? On.Contains(moodle) : null;

    public bool Set(Guid moodle, bool on)
    {
        if (Has == null)
            return false;
        Did.Add((on ? "+" : "-") + Has.Find(one => one.Id == moodle).Title);
        _ = on ? Takes && On.Add(moodle) : On.Remove(moodle);
        return true;
    }
}

/// <summary> A game that only notes down which effects it is to show for the user's keys, and on whom. </summary>
internal sealed class PopsNoted : Entwine.Pops.IPopOut
{
    public readonly List<(string Path, nint Who)> Out = new();
    public Dictionary<string, string> Files = new();
    public bool Takes = true;

    public bool Carry(IReadOnlyDictionary<string, string> files)
    {
        Files = Takes ? new Dictionary<string, string>(files) : new Dictionary<string, string>();
        return Takes;
    }

    public bool Show(string path, nint who)
    {
        if (!Files.TryGetValue(path, out var file) || !System.IO.File.Exists(file))
            return false;
        Out.Add((path, who));
        return true;
    }
}

/// <summary> The names, the target circle and the game's windows, without the game: it only says whether they are hidden. </summary>
internal sealed class PretendClear : Entwine.Intimate.IShotClear
{
    public bool Hidden { get; private set; }
    public bool Windows { get; private set; }
    public bool Chat { get; private set; }
    public bool All { get; private set; }
    public void Keep(bool clear, bool windows = false, bool chat = true, bool all = false) => (Hidden, Windows, Chat, All) = (clear, clear && windows, clear && windows && !chat, all);
}

/// <summary> What draws the good shot, without the game: it only says whether it is on. </summary>
internal sealed class PretendShot : Entwine.Intimate.IShotView
{
    public string? Failure { get; set; }
    public bool On { get; private set; }
    public bool Lost { get; set; }
    public bool Inside { get; set; }
    public Entwine.Deform.ShotPose? Pose { get; set; }

    /// <summary> How it was told to film last. </summary>
    public (bool Films, (Entwine.Deform.ShotPose From, Entwine.Deform.ShotPose To, float Part)? Way) Filmed;

    public void Set(bool on) => On = on && Failure == null;

    public void Film(bool films, (Entwine.Deform.ShotPose From, Entwine.Deform.ShotPose To, float Part)? way) => Filmed = (films, way);
}
