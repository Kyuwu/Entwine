using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Plugin.Services;
using Entwine.Pairs;
using Entwine.Tests;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;
using Character = FFXIVClientStructs.FFXIV.Client.Game.Character.Character;
using ObjectType = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.ObjectType;

namespace Entwine.Preview;

/// <summary> The whole plugin with bodies in made-up memory, as the game has its own, and each frame in the game's order: the update, the render hook's own code (the deformer's whole frame, to where it lets
/// go of the bodies, and what comes after it), and only then the windows. </summary>
internal sealed unsafe class OrderGame : IDisposable
{
    private const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
    private const float Dt = 1f / 60f;

    public readonly FakeGame Game = new();
    private readonly List<nint> blocks = new();
    private readonly List<(Body Body, nint Actor)> there = new();
    private readonly MethodInfo hook = typeof(Plugin).GetMethod("OnAfterPoseEdits", Any)!;
    private readonly FieldInfo ticks = typeof(Deform.Deformer).GetField("lastTicks", Any)!;

    public OrderGame()
    {
        AnimWorld.NewTable();

        // Nobody looks: no camera.
        Control.Addresses.Instance.Value = Block(sizeof(Control));
        typeof(Plugin).GetProperty("ObjectTable", BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, Stand.Make<IObjectTable>((method, _) => method.Name == "get_LocalPlayer" && there.Count > 0 ? Player() : null));
        (Game.Config.Enabled, Game.Config.AdultContent, Game.Config.IntimateMode) = (true, true, true);
    }

    private IPlayerCharacter Player() => Stand.Make<IPlayerCharacter>((method, _) => method.Name switch
    {
        "get_Name" => (SeString)Game.LocalName,
        "get_GameObjectId" => 1UL,
        "get_Address" => there[0].Actor,
        _ => null,
    });

    /// <summary> Somebody drawn at this place in the object table: a person's body, whose bones are the made-up character's. The first is the user. </summary>
    public Body Add(string name, int index, FakeCharacter bones, SetupSource source)
    {
        var body = Game.Add(name, bones, source);
        Game.Seat(body, index, (ulong)index + 1);
        var actor = (GameObject*)AnimWorld.NewCharacter((ushort)index, 0x1000_0001 + (uint)index);
        var human = (Human*)Block(sizeof(Human));
        var drawn = Table();
        var own = Table();
        drawn[2] = (nint)(delegate* unmanaged<nint, ObjectType>)&DrawnAs;
        drawn[50] = (nint)(delegate* unmanaged<nint, CharacterBase.ModelType>)&ModelOf;
        own[1] = (nint)(delegate* unmanaged<nint, GameObjectId>)&IdOf;
        *(nint**)human = drawn;
        *(nint**)actor = own;
        ((CharacterBase*)human)->Skeleton = bones.Skel;
        human->RaceSexId = 801;
        actor->DrawObject = (DrawObject*)human;
        actor->Position = bones.Skel->Transform.Position;
        there.Add((body, (nint)actor));
        if (there.Count == 1)
            Game.LogIn(name);
        return body;
    }

    public Character* ActorOf(Body body) => (Character*)there.Find(one => ReferenceEquals(one.Body, body)).Actor;

    /// <summary> So many frames up to where the windows draw: whatever is asked after this is asked as a window asks, or as the next update does. </summary>
    public void Frames(int count)
    {
        for (var k = 0; k < count; k++)
        {
            Game.Plugin.Intimate.Tick();
            foreach (var (body, _) in there)
                body.Character.ResetPose();
            ticks.SetValue(Game.Deformer, Stopwatch.GetTimestamp() - (long)(Stopwatch.Frequency * Dt));
            hook.Invoke(Game.Plugin, null);
            Game.Plugin.Intimate.Draw();
        }

        if (Game.Deformer.Fault is { } fault)
            throw new InvalidOperationException($"the frame did not go through: {fault}");
    }

    private nint Block(int size)
    {
        var block = (nint)NativeMemory.AllocZeroed((nuint)size);
        blocks.Add(block);
        return block;
    }

    /// <summary> The functions of one of the game's classes, none of which does anything. </summary>
    private nint* Table()
    {
        var calls = (nint*)Block(sizeof(nint) * 200);
        for (var k = 0; k < 200; k++)
            calls[k] = (nint)(delegate* unmanaged<nint, nint>)&Nothing;
        return calls;
    }

    [UnmanagedCallersOnly]
    private static nint Nothing(nint _) => 0;

    [UnmanagedCallersOnly]
    private static ObjectType DrawnAs(nint _) => ObjectType.CharacterBase;

    [UnmanagedCallersOnly]
    private static CharacterBase.ModelType ModelOf(nint _) => CharacterBase.ModelType.Human;

    [UnmanagedCallersOnly]
    private static GameObjectId IdOf(nint actor) => new() { Id = (ulong)((GameObject*)actor)->ObjectIndex + 1 };

    public void Dispose()
    {
        foreach (var (body, _) in there)
            body.Character.Dispose();
        AnimWorld.FreeAll();
        Control.Addresses.Instance.Value = 0;
        foreach (var block in blocks)
            NativeMemory.Free((void*)block);
    }
}
