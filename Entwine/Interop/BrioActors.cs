using System;
using System.Collections.Generic;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin.Ipc;
using Entwine.Anims;
using Entwine.Bones;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;

namespace Entwine.Interop;

/// <summary> The actors of Brio, which has them in group pose only. Nothing of Brio's is changed. On the game's main thread. </summary>
internal sealed unsafe class BrioActors(Plugin plugin) : IAnimActors
{
    /// <summary> Brio's own function for other plugins, by the library it brings (Brio.API 3). </summary>
    private const string Asks = "Brio.GetAllActors.V3";

    /// <summary> How often it is looked, in milliseconds. </summary>
    private const long Every = 500;

    private readonly HashSet<string> players = new(StringComparer.Ordinal);
    private readonly Dictionary<string, IGameObject> actors = new(StringComparer.Ordinal);
    private readonly List<string> found = new();
    private ICallGateSubscriber<IGameObject?[]?>? gate;
    private long lookedAt = long.MinValue / 2;
    private string said = string.Empty;

    /// <inheritdoc/>
    public IReadOnlyList<string> Names { get; private set; } = [];

    /// <inheritdoc/>
    public void Look(bool asked)
    {
        if (!Plugin.ClientState.IsGPosing)
        {
            if (players.Count > 0)
                (Names, lookedAt, said) = ([], long.MinValue / 2, string.Empty);
            players.Clear();
            actors.Clear();
            return;
        }

        var now = Environment.TickCount64;
        if (now - lookedAt < Every)
            return;

        // Also while nobody asks: whoever leaves the world meanwhile still has a copy in group pose.
        lookedAt = now;
        SeePlayers();
        actors.Clear();
        found.Clear();
        foreach (var actor in asked ? All() : [])
        {
            if (actor == null || actor.Address == 0 || actor.Name.TextValue is not { Length: > 0 } name)
                continue;
            if (ActorRules.MayPlay(name, actor.ObjectIndex >= ActorSlot.GPoseFirst, IsHuman(actor), Ours(name, actor.ObjectIndex), players) && actors.TryAdd(name, actor))
                found.Add(name);
        }

        if (!Same())
            Names = found.ToArray();
    }

    /// <inheritdoc/>
    public bool Join(string name)
        => actors.TryGetValue(name, out var actor) && Plugin.ObjectTable[actor.ObjectIndex] is { } there && there.Address == actor.Address && IsHuman(there) && plugin.Deformer.Add(there, Deform.Origin.Actor) != null;

    private bool Same()
    {
        if (found.Count != Names.Count)
            return false;
        for (var i = 0; i < found.Count; i++)
        {
            if (found[i] != Names[i])
                return false;
        }

        return true;
    }

    private void SeePlayers()
    {
        if (plugin.Deformer.LocalName is { Length: > 0 } own)
            players.Add(own);
        for (var i = 0; i < ActorSlot.GPoseFirst; i++)
        {
            if (Plugin.ObjectTable[i] is IPlayerCharacter player && ActorNames.Of(player) is { Length: > 0 } name)
                players.Add(name);
        }
    }

    private IGameObject?[] All()
    {
        try
        {
            gate ??= Plugin.PluginInterface.GetIpcSubscriber<IGameObject?[]?>(Asks);
            if (!gate.HasFunction)
                return Say([], "no Brio that other plugins can ask");

            var all = gate.InvokeFunc() ?? [];
            return Say(all, "Brio says who is in group pose");
        }
        catch (Exception e)
        {
            return Say([], $"Brio did not say who is in group pose ({e.GetType().Name})");
        }

        IGameObject?[] Say(IGameObject?[] all, string words)
        {
            if (said != words)
                FileLog.Write($"actors: {said = words}");
            return all;
        }
    }

    private bool Ours(string name, int index)
        => Cum.CumStandIns.IsStandIn(index) || plugin.Configuration.IsCompanion(name) || plugin.Companions?.OwnerOfMirror(name) is { Length: > 0 };

    private static bool IsHuman(IGameObject actor)
    {
        var draw = actor.Address != 0 ? ((GameObject*)actor.Address)->DrawObject : null;
        return draw != null && draw->GetObjectType() == FFXIVClientStructs.FFXIV.Client.Graphics.Scene.ObjectType.CharacterBase && ((CharacterBase*)draw)->GetModelType() == CharacterBase.ModelType.Human;
    }
}
