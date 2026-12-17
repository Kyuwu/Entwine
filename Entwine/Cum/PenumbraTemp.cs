using System;
using System.Collections.Generic;
using Entwine.Companions;

namespace Entwine.Cum;

/// <summary>
/// Penumbra's temporary collections, through its IPC: used by the companions' looks from files and by the cum stand-ins.
/// Each call goes through <see cref="PretendIpc"/> when that is set (the offline preview answers in Penumbra's place).
/// </summary>
internal sealed class PenumbraTemp : IPenumbraTemp
{
    /// <summary> The one Entwine asks. </summary>
    public static PenumbraTemp Game { get; } = new();

    /// <summary> The name temporary collections are made under. </summary>
    public const string Identity = "Entwine";

    /// <summary> For the offline preview, which has no Penumbra: answers in its place, by the name of the call and what it was given. </summary>
    internal Func<string, object?[], object?>? PretendIpc { get; set; }

    public bool Answers()
    {
        var (major, _) = Ask("Penumbra.ApiVersion.V5", () => Plugin.PluginInterface.GetIpcSubscriber<(int, int)>("Penumbra.ApiVersion.V5").InvokeFunc());
        return major == 5;
    }

    public int CreateCollection(string name, out Guid collection)
    {
        var made = Ask<object?>("Penumbra.CreateTemporaryCollection.V6",
            () => Plugin.PluginInterface.GetIpcSubscriber<string, string, object>("Penumbra.CreateTemporaryCollection.V6").InvokeFunc(Identity, name), Identity, name);
        var (code, id) = PenumbraAnswer.CodeAndId(made);
        collection = id;
        return code;
    }

    public int AddMod(string tag, Guid collection, Dictionary<string, string> files, string meta, int priority)
        => Ask("Penumbra.AddTemporaryMod.V5",
            () => Plugin.PluginInterface.GetIpcSubscriber<string, Guid, Dictionary<string, string>, string, int, int>("Penumbra.AddTemporaryMod.V5")
                .InvokeFunc(tag, collection, files, meta, priority), tag, collection, files, meta, priority);

    public int RemoveMod(string tag, Guid collection, int priority)
        => Ask("Penumbra.RemoveTemporaryMod.V5",
            () => Plugin.PluginInterface.GetIpcSubscriber<string, Guid, int, int>("Penumbra.RemoveTemporaryMod.V5").InvokeFunc(tag, collection, priority), tag, collection, priority);

    public int Assign(Guid collection, int objectIndex, bool force)
        => Ask("Penumbra.AssignTemporaryCollection.V5",
            () => Plugin.PluginInterface.GetIpcSubscriber<Guid, int, bool, int>("Penumbra.AssignTemporaryCollection.V5").InvokeFunc(collection, objectIndex, force),
            collection, objectIndex, force);

    public int DeleteCollection(Guid collection)
        => Ask("Penumbra.DeleteTemporaryCollection.V5",
            () => Plugin.PluginInterface.GetIpcSubscriber<Guid, int>("Penumbra.DeleteTemporaryCollection.V5").InvokeFunc(collection), collection);

    public int Unparent(int objectIndex)
        => Ask("Penumbra.SetCutsceneParentIndex.V5",
            () => Plugin.PluginInterface.GetIpcSubscriber<int, int, int>("Penumbra.SetCutsceneParentIndex.V5").InvokeFunc(objectIndex, -1), objectIndex, -1);

    public void Redraw(int objectIndex)
        => Ask<object?>("Penumbra.RedrawObject.V5", () =>
        {
            Plugin.PluginInterface.GetIpcSubscriber<int, int, object>("Penumbra.RedrawObject.V5").InvokeAction(objectIndex, 0);
            return null;
        }, objectIndex, 0);

    private T Ask<T>(string name, Func<T> real, params object?[] args)
    {
        if (PretendIpc == null)
            return real();

        var answer = PretendIpc(name, args);
        return answer is T typed ? typed : answer == null && default(T) == null ? default! : throw new InvalidOperationException($"{name} is not there");
    }
}
