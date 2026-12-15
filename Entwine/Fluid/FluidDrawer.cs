using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace Entwine.Fluid;

/// <summary> Draws the cum of <see cref="FluidScene"/> each frame: as a liquid into the game's picture (FluidRenderer), or as simple drops over it. </summary>
internal sealed class FluidDrawer : IDisposable
{
    /// <summary> How much wider a landed drop is drawn than it is (on top of how far it spread), and how flat on skin and on the floor. </summary>
    public const float LandedWider = 1.5f, CoatFlat = 0.3f, PoolFlat = 0.18f;

    private readonly Plugin plugin;
    private readonly FluidRenderer renderer = new();
    private FluidPiece[] pieces = new FluidPiece[1024];

    /// <summary> For the diagnostics. </summary>
    public string Status { get; private set; } = string.Empty;

    /// <summary> Why the liquid drawer is off, if it is. </summary>
    public string? Failure => renderer.Failure;

    public FluidDrawer(Plugin plugin) => this.plugin = plugin;

    public void Dispose() => renderer.Dispose();

    /// <summary> How many frames in a row nothing went through the liquid drawer; after <see cref="ReleaseAfter"/> its big buffers are let go. </summary>
    private int idle;
    private const int ReleaseAfter = 300;

    public void Draw()
    {
        var scene = plugin.Fluid;
        var config = plugin.Configuration;

        // The switches count here too: once the deformer has stopped after an error, the scene is no longer stepped, and what it last held must not stay.
        var allowed = plugin.Deformer.Fault == null && config.AdultContent && config.IntimateMode && config.CumEnabled;
        if (!allowed || !scene.Showing || scene.Sim.Used == 0)
        {
            Status = string.Empty;
            Idle();
            return;
        }

        // The drops are stepped under the deformer's gate; they are copied out under it too, so a frame never draws them half moved.
        int count;
        lock (plugin.Deformer.Gate)
            count = Gather(scene);
        if (count == 0)
        {
            Idle();
            return;
        }

        if (config.CumDrawer == 0 && renderer.Failure == null)
        {
            idle = 0;
            var thick = scene.Looks[FluidScene.Own].ThicknessShare;
            renderer.DepthMode = config.CumDepth;
            if (renderer.Draw(pieces.AsSpan(0, count), new FluidRenderer.Look(90f + 160f * thick, 0.6f, 40f, 0.18f)))
            {
                Status = renderer.Status;
                return;
            }
        }

        if (config.CumDrawer != 0)
            Idle();
        DrawSimple(count);
        Status = renderer.Failure != null && config.CumDrawer == 0 ? $"simple drops (the liquid drawer is off: {renderer.Failure})" : "simple drops";
    }

    /// <summary> A frame the liquid drawer was not used: after a while its full-screen buffers go (about 200 MB at 4K). </summary>
    private void Idle()
    {
        if (idle < ReleaseAfter && ++idle == ReleaseAfter)
            renderer.Release();
    }

    /// <summary> Every drop that shows as a piece: a ball where it is alone, a rod to the drop it hangs on, a flattened ball on skin and on the floor. </summary>
    private int Gather(FluidScene scene)
    {
        var sim = scene.Sim;
        if (pieces.Length < sim.Used)
            pieces = new FluidPiece[Math.Max(sim.Used, pieces.Length * 2)];

        var count = 0;
        for (var i = 0; i < sim.Used; i++)
        {
            var state = sim.State[i];
            if (state == DropState.Free)
                continue;

            var owner = sim.Owner[i];
            if (owner > 1 || !scene.LookShown[owner])
                continue;

            var colour = scene.Looks[owner].Colour;
            var fade = Math.Clamp(sim.Fade[i], 0f, 1f);
            var r = sim.Radius[i] * (0.4f + 0.6f * fade);
            var at = sim.At[i];
            ref var piece = ref pieces[count++];
            piece.C = new Vector4(colour, 1f);
            // A string: a rod to the drop it hangs on, in the air, and lying on the skin or the floor where both have landed there.
            var linked = sim.Linked(i, out var j) && Vector3.DistanceSquared(at, sim.At[j]) < 0.0009f;
            if (linked && state != DropState.Air)
                linked = sim.State[j] == state && (state != DropState.Stuck || sim.Body[i] == sim.Body[j]);
            if (linked)
            {
                var rj = sim.Radius[j] * (0.4f + 0.6f * Math.Clamp(sim.Fade[j], 0f, 1f));
                var length = Vector3.Distance(at, sim.At[j]);
                var rest = MathF.Max(r + rj, 1e-4f);

                // A string thins as it is drawn out.
                var thin = Math.Clamp(rest / MathF.Max(length, rest), 0.35f, 1f);
                var lying = state == DropState.Air ? 1f : 0.8f;
                piece.A = new Vector4(at, r * thin * lying);
                piece.B = new Vector4(sim.At[j], rj * thin * lying);
                piece.N = new Vector4(0f, 1f, 0f, 0f);
                continue;
            }

            // Landed drops settle over a moment into a wide, flat coat, wide enough to run together with their neighbours.
            var spread = MathF.Max(sim.Spread[i].X, 1f) * LandedWider;
            var flat = state switch
            {
                DropState.Stuck => CoatFlat,
                DropState.Floor => PoolFlat,
                _ => 1f,
            };

            var settle = state == DropState.Air ? 0f : Math.Clamp(sim.Spread[i].Y, 0f, 1f);
            var size = r * (1f + (spread - 1f) * settle);
            piece.A = new Vector4(at, size);
            piece.B = new Vector4(at, size);
            piece.N = new Vector4(sim.Normal[i], 1f + (flat - 1f) * settle);
        }

        return count;
    }

    /// <summary> The drops as shaded discs over the game: no depth, so drops on the far side of a body are left out by the way their skin faces. </summary>
    private unsafe void DrawSimple(int count)
    {
        var cameras = FFXIVClientStructs.FFXIV.Client.Game.Control.CameraManager.Instance();
        var camera = cameras != null ? cameras->GetActiveCamera() : null;
        if (camera == null)
            return;

        Vector3 eye = camera->CameraBase.SceneCamera.Object.Position;
        var list = ImGui.GetBackgroundDrawList();
        for (var k = 0; k < count; k++)
        {
            ref readonly var piece = ref pieces[k];
            var a = new Vector3(piece.A.X, piece.A.Y, piece.A.Z);
            var normal = new Vector3(piece.N.X, piece.N.Y, piece.N.Z);
            if (piece.N.W > 0f && piece.N.W < 0.99f && Vector3.Dot(normal, eye - a) < 0f)
                continue;

            if (!Plugin.GameGui.WorldToScreen(a, out var centre))
                continue;

            var distance = MathF.Max(Vector3.Distance(eye, a), 0.05f);
            var px = MathF.Max(1.2f, piece.A.W / distance * ImGui.GetIO().DisplaySize.Y * 0.9f);
            var colour = new Vector4(piece.C.X, piece.C.Y, piece.C.Z, 0.92f);
            var shade = new Vector4(piece.C.X * 0.75f, piece.C.Y * 0.75f, piece.C.Z * 0.72f, 0.92f);
            if (piece.N.W <= 0f)
            {
                var b = new Vector3(piece.B.X, piece.B.Y, piece.B.Z);
                if (Plugin.GameGui.WorldToScreen(b, out var other))
                    list.AddLine(centre, other, ImGui.GetColorU32(shade), px * 2f);
            }

            list.AddCircleFilled(centre, px, ImGui.GetColorU32(shade), 12);
            list.AddCircleFilled(centre - new Vector2(px * 0.25f, px * 0.25f), px * 0.7f, ImGui.GetColorU32(colour), 12);
            list.AddCircleFilled(centre - new Vector2(px * 0.4f, px * 0.4f), MathF.Max(0.8f, px * 0.22f), 0xD0FFFFFF, 8);
        }
    }
}
