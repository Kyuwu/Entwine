using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Plugin.Ipc;
using FFXIVClientStructs.FFXIV.Common.Component.BGCollision;

namespace Entwine.Companions;

/// <summary> Paths from the MappingTheRealm plugin, when it is installed and has a mesh for where the user is, over its public IPC.
/// It took the place of vnavmesh, which is still asked where only that one is there. </summary>
internal sealed class RealmPaths : IPathSource
{
    /// <summary> At what height above the feet the straight line is looked along, in metres: over a kerb, under a railing. </summary>
    private const float KneeHeight = 0.9f;

    /// <summary> A path not there after this long is called off, in milliseconds: nobody waits for it any more by then (<see cref="PathFollower.WaitMost"/>). </summary>
    private const int CalledOffAfter = 4000;

    private enum From
    {
        Nobody,
        Realm,
        Vnavmesh,
    }

    private long checkedAt = long.MinValue / 2;
    private From from;
    private bool ready;
    private string told = string.Empty;
    private string askFailed = string.Empty;

    private string Name => from == From.Vnavmesh ? "vnavmesh" : "MappingTheRealm";

    /// <summary> One of the two answers at all. </summary>
    public bool Present
    {
        get
        {
            Check();
            return from != From.Nobody;
        }
    }

    public bool Ready
    {
        get
        {
            Check();
            return ready;
        }
    }

    /// <summary> What MappingTheRealm says of its mesh: for which zone, ready to walk, to fly and to jump by, being made, and how far that is. </summary>
    private static ICallGateSubscriber<(uint Zone, bool Walk, bool Fly, bool Jump, bool Making, float Done)> Mesh
        => Plugin.PluginInterface.GetIpcSubscriber<(uint Zone, bool Walk, bool Fly, bool Jump, bool Making, float Done)>("MappingTheRealm.GetMeshStatus");

    private static ICallGateSubscriber<bool> OldReady => Plugin.PluginInterface.GetIpcSubscriber<bool>("vnavmesh.Nav.IsReady");

    /// <summary> Asks who is there and ready, at most every two seconds. </summary>
    private void Check()
    {
        var tick = Environment.TickCount64;
        if (tick - checkedAt < 2000)
            return;

        checkedAt = tick;
        (from, ready) = (From.Nobody, false);
        try
        {
            if (Mesh.HasFunction)
                (from, ready) = (From.Realm, Mesh.InvokeFunc().Walk);
        }
        catch (Exception)
        {
            (from, ready) = (From.Nobody, false);
        }

        try
        {
            if (from == From.Nobody && OldReady.HasFunction)
                (from, ready) = (From.Vnavmesh, OldReady.InvokeFunc());
        }
        catch (Exception)
        {
            (from, ready) = (From.Nobody, false);
        }

        var state = from == From.Nobody
            ? "neither MappingTheRealm nor vnavmesh is installed or answers: companions come straight"
            : ready
                ? $"{Name} is here with a mesh: companions walk round walls and take the stairs"
                : $"{Name} is here but has no mesh for this place yet: companions come straight meanwhile";
        if (state == told)
            return;

        told = state;
        FileLog.Write($"companions: {state}");
    }

    public bool Clear(Vector3 from, Vector3 to)
    {
        try
        {
            var start = from + new Vector3(0f, KneeHeight, 0f);
            var way = to + new Vector3(0f, KneeHeight, 0f) - start;
            var length = way.Length();
            if (length < 0.2f || !float.IsFinite(length))
                return true;

            if (!BGCollisionModule.RaycastMaterialFilter(start, way / length, out var hit, length))
                return true;

            return Vector3.Distance(start, hit.Point) >= length - 0.3f;
        }
        catch (Exception)
        {
            return true;
        }
    }

    public Task<List<Vector3>>? Ask(Vector3 from, Vector3 to)
    {
        try
        {
            var task = this.from == From.Vnavmesh
                ? Plugin.PluginInterface.GetIpcSubscriber<Vector3, Vector3, bool, Task<List<Vector3>>>("vnavmesh.Nav.Pathfind").InvokeFunc(from, to, false)
                : AskRealm(from, to);
            askFailed = string.Empty;
            return task;
        }
        catch (Exception e)
        {
            var why = $"{e.GetType().Name}: {e.Message}";
            if (why != askFailed)
            {
                askFailed = why;
                FileLog.Write($"companions: {Name} could not be asked for a path ({why}); straight lines meanwhile");
            }

            checkedAt = long.MinValue / 2;
            return null;
        }
    }

    private static Task<List<Vector3>> AskRealm(Vector3 from, Vector3 to)
    {
        var off = new CancellationTokenSource(CalledOffAfter);
        try
        {
            return Listed(Plugin.PluginInterface.GetIpcSubscriber<Vector3, Vector3, bool, CancellationToken, Task<Vector3[]>>("MappingTheRealm.CalculatePath").InvokeFunc(from, to, false, off.Token), off);
        }
        catch (Exception)
        {
            off.Dispose();
            throw;
        }
    }

    private static async Task<List<Vector3>> Listed(Task<Vector3[]> path, CancellationTokenSource off)
    {
        using (off)
            return [.. await path.ConfigureAwait(false)];
    }
}
