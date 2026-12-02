using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Entwine.Bones;
using Entwine.Deform;
using Entwine.Interop;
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

    /// <summary> The name of the character the user plays, or empty for "not logged in". </summary>
    public string LocalName = string.Empty;

    private readonly LinkEngine engine = new();
    private readonly List<SceneMember> scene;

    public FakeGame()
    {
        Service(nameof(Plugin.ClientState), Stand.Make<IClientState>());
        Service(nameof(Plugin.Targets), Stand.Make<ITargetManager>());
        Service(nameof(Plugin.GameGui), Stand.Make<IGameGui>());
        Service(nameof(Plugin.Framework), Stand.Make<IFramework>());
        Service(nameof(Plugin.Log), Stand.Make<IPluginLog>());
        Service(nameof(Plugin.Chat), Stand.Make<IChatGui>());
        Service(nameof(Plugin.Party), Stand.Make<IPartyList>());
        Service(nameof(Plugin.PluginInterface), Stand.Make<IDalamudPluginInterface>());
        Service(nameof(Plugin.ObjectTable), Stand.Make<IObjectTable>((method, _) =>
            method.Name == "get_LocalPlayer" && LocalName.Length > 0 ? LocalPlayer() : null));

        Config = new Configuration();
        Config.Prepare();

        // The plugin object itself is never started: starting it is what hooks into the game.
        Plugin = (Plugin)RuntimeHelpers.GetUninitializedObject(typeof(Plugin));
        Part(nameof(Plugin.Configuration), Config);
        Part(nameof(Plugin.Tracker), new LinkTracker(Config));
        Part(nameof(Plugin.RenderHook), RuntimeHelpers.GetUninitializedObject(typeof(RenderHook)));
        Deformer = new Deformer(Plugin);
        Part(nameof(Plugin.Deformer), Deformer);
        Part(nameof(Plugin.Overlay), new Overlay(Plugin));
        Part(nameof(Plugin.Picker), new BonePicker(Plugin));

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
    }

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

            engine.Step(members, Config.Enabled, Config.BlendTime, default, 1f / 60f, Config.HandsEnabled);

            foreach (var body in Bodies)
            {
                if (body.Member.Present)
                    body.Editor.End();
            }
        }
    }

    /// <summary> As if a sync plugin had asked for the user's setup this long ago. </summary>
    public void SyncPluginAsked(int secondsAgo)
        => typeof(Deformer).GetProperty(nameof(Deformer.LastAskedForLocal))!.SetValue(Deformer, Environment.TickCount64 - secondsAgo * 1000L);

    /// <summary> As if a sync plugin had handed over the setup this character's own player made. </summary>
    public void Received(Body body, int objectIndex, CharacterSetup setup)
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
        }

        typeof(Deformer).GetProperty(nameof(Deformer.LastReceived))!.SetValue(Deformer, now);
    }
}
