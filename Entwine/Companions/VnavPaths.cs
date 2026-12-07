using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading.Tasks;
using FFXIVClientStructs.FFXIV.Common.Component.BGCollision;

namespace Entwine.Companions;

/// <summary>
/// Paths from the vnavmesh plugin, when it is installed and has a mesh for where the user is, over its public IPC.
/// It works a path out on a task of its own and hands it back on the game's main thread; nothing here waits for it.
/// Whether the straight line is clear is asked of the game's own collision, as the ground under a companion is.
///
/// <code>
/// vnavmesh    vnavmesh.Nav.IsReady    () -> bool
///             vnavmesh.Nav.Pathfind   (Vector3 from, Vector3 to, bool fly) -> Task&lt;List&lt;Vector3&gt;&gt;
/// </code>
/// </summary>
internal sealed class VnavPaths : IPathSource
{
    /// <summary> At what height above the feet the straight line is looked along, in metres: over a kerb, under a railing. </summary>
    private const float KneeHeight = 0.9f;

    private long checkedAt = long.MinValue / 2;
    private bool ready;
    private bool present;
    private string told = string.Empty;
    private string askFailed = string.Empty;

    /// <summary> In words, for the window and the log: whether vnavmesh is there and has a mesh here. </summary>
    public string State => !present ? "vnavmesh not found" : !ready ? "vnavmesh has no mesh here yet" : "vnavmesh ready";

    /// <summary> vnavmesh answers at all. </summary>
    public bool Present
    {
        get
        {
            Check();
            return present;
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

    /// <summary> Asks vnavmesh whether it is there and ready, at most every two seconds. Tells the log when that changes. </summary>
    private void Check()
    {
        var tick = Environment.TickCount64;
        if (tick - checkedAt < 2000)
            return;

        checkedAt = tick;
        try
        {
            ready = Plugin.PluginInterface.GetIpcSubscriber<bool>("vnavmesh.Nav.IsReady").InvokeFunc();
            present = true;
        }
        catch (Exception)
        {
            (ready, present) = (false, false);
        }

        var state = State;
        if (state != told)
        {
            told = state;
            FileLog.Write(present && ready
                ? "companions: vnavmesh is here with a mesh: companions walk round walls and take the stairs"
                : present
                    ? "companions: vnavmesh is here but has no mesh for this place yet: companions come straight meanwhile"
                    : "companions: vnavmesh is not installed or not answering: companions come straight");
        }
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

            // Something within the line, short of its end.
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
            var task = Plugin.PluginInterface.GetIpcSubscriber<Vector3, Vector3, bool, Task<List<Vector3>>>("vnavmesh.Nav.Pathfind").InvokeFunc(from, to, false);
            askFailed = string.Empty;
            return task;
        }
        catch (Exception e)
        {
            var why = $"{e.GetType().Name}: {e.Message}";
            if (why != askFailed)
            {
                askFailed = why;
                FileLog.Write($"companions: vnavmesh could not be asked for a path ({why}); straight lines meanwhile");
            }

            checkedAt = long.MinValue / 2;
            return null;
        }
    }
}
