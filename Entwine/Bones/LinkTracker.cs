using System.Collections.Generic;
using System.Numerics;
using Dalamud.Plugin.Services;

namespace Entwine.Bones;

/// <summary> Reads the two picked bones once per frame and keeps the result for the window and the overlay. </summary>
internal sealed unsafe class LinkTracker
{
    private readonly Configuration config;
    private readonly object gate = new();

    private LinkSnapshot snapshot;

    // Set when reading the bones failed. The probe then stays off until the plugin is loaded again, so an error in
    // it can never reach the render hook and stop the bone changes along with it.
    private bool failed;

    public readonly ActorSlot A = new();
    public readonly ActorSlot B = new();

    /// <summary> Counts plugin framework updates, which come once per frame before the frame's animation. </summary>
    public long Frame { get; private set; }

    public readonly LagProbe Lag = new();

    public LinkTracker(Configuration config)
    {
        this.config = config;
        A.Bone.Name = config.BoneA;
        B.Bone.Name = config.BoneB;
    }

    public LinkSnapshot Snapshot
    {
        get
        {
            lock (gate)
                return snapshot;
        }
    }

    public void OnFrameworkUpdate(IFramework framework)
    {
        Frame++;
        if (config.SamplePoint == SamplePoint.FrameworkUpdate)
            Sample(SamplePoint.FrameworkUpdate);
    }

    public void OnAfterPoseEdits()
    {
        if (config.SamplePoint == SamplePoint.RenderHook)
            Sample(SamplePoint.RenderHook);
    }

    private void Sample(SamplePoint point)
    {
        if (failed)
            return;

        try
        {
            var inGPose = Plugin.ClientState.IsGPosing;
            lock (gate)
            {
                snapshot = new LinkSnapshot
                {
                    A = A.Read(inGPose),
                    B = B.Read(inGPose),
                    Frame = Frame,
                    Point = point,
                };
            }
        }
        catch (System.Exception e)
        {
            failed = true;
            Plugin.Log.Error(e, "The bone probe stopped after an error.");
            FileLog.Write($"ERROR, bone probe stopped: {e}");
        }
    }

    /// <summary> Reads both bones right now, without touching the stored snapshot. </summary>
    public LinkSnapshot ReadNow()
    {
        var inGPose = Plugin.ClientState.IsGPosing;
        lock (gate)
        {
            return new LinkSnapshot
            {
                A = A.Read(inGPose),
                B = B.Read(inGPose),
                Frame = Frame,
                Point = config.SamplePoint,
            };
        }
    }

    public List<string> ListBoneNames(ActorSlot slot)
    {
        lock (gate)
        {
            var actor = slot.Resolve(Plugin.ClientState.IsGPosing, out _);
            return BoneSlot.ListBoneNames(actor);
        }
    }

    public void SetBoneName(ActorSlot slot, string name)
    {
        lock (gate)
            slot.Bone.Name = name;
    }

    public void Pick(ActorSlot slot, Dalamud.Game.ClientState.Objects.Types.IGameObject actor)
    {
        lock (gate)
            slot.Set(actor);
    }
}

/// <summary>
/// Measures how far the per-frame snapshot is from the pose the frame was drawn with.
/// </summary>
/// <remarks>
/// Called while the UI is drawn, which is after the frame's 3D render. A snapshot taken at the right moment equals
/// the pose read here, so its error stays at zero while the bones move. A snapshot taken a frame early is off by
/// about one frame of movement.
/// </remarks>
internal sealed class LagProbe
{
    public struct Window
    {
        public int Frames;
        public int StaleFrames;
        public float ErrorA, ErrorB; // peak distance between snapshot and drawn pose, metres
        public float MoveA, MoveB;   // peak bone movement from one frame to the next, metres
    }

    private Window current;
    private Vector3 lastA, lastB;
    private bool hasLastA, hasLastB;
    private long windowStart;

    /// <summary> The last finished one-second window. </summary>
    public Window Last { get; private set; }

    /// <summary>
    /// Forgets the window under way and the positions it compares with. For when probing starts again after a pause,
    /// so the first frame is not measured against a pose from long before.
    /// </summary>
    public void Reset()
    {
        current = default;
        hasLastA = hasLastB = false;
        windowStart = 0;
    }

    /// <summary> True once per finished window, so the caller can log it. </summary>
    public bool Update(in LinkSnapshot snap, in LinkSnapshot live, long frame)
    {
        current.Frames++;
        if (snap.Frame != frame)
            current.StaleFrames++;

        Accumulate(snap.A, live.A, ref lastA, ref hasLastA, ref current.ErrorA, ref current.MoveA);
        Accumulate(snap.B, live.B, ref lastB, ref hasLastB, ref current.ErrorB, ref current.MoveB);

        var now = System.Environment.TickCount64;
        if (windowStart == 0)
            windowStart = now;

        if (now - windowStart < 1000)
            return false;

        Last = current;
        current = default;
        windowStart = now;
        return true;
    }

    private static void Accumulate(in BoneSample snap, in BoneSample live, ref Vector3 last, ref bool hasLast, ref float error, ref float move)
    {
        if (!live.Ok)
        {
            hasLast = false;
            return;
        }

        if (snap.Ok)
            error = System.MathF.Max(error, Vector3.Distance(snap.Position, live.Position));

        if (hasLast)
            move = System.MathF.Max(move, Vector3.Distance(last, live.Position));

        last = live.Position;
        hasLast = true;
    }
}
