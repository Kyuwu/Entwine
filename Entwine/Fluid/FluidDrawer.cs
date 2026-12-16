using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace Entwine.Fluid;

/// <summary> Draws the cum of <see cref="FluidScene"/> each frame: as a liquid into the game's picture (FluidRenderer), or as simple drops over it. </summary>
internal sealed class FluidDrawer : IDisposable
{
    private readonly Plugin plugin;
    private readonly FluidRenderer renderer = new();
    private readonly FluidPieces shapes = new();
    private readonly Vector3[] colours = new Vector3[2];
    private FluidPiece[] pieces = [];

    /// <summary> For the diagnostics. </summary>
    public string Status { get; private set; } = string.Empty;

    /// <summary> Why the liquid drawer is off, if it is. </summary>
    public string? Failure => renderer.Failure;

    /// <summary> For the menu: the liquid, in a few words, while it is the look picked. </summary>
    public string Note => renderer.Failure != null ? "The liquid could not be drawn, so simple drops show."
        : renderer.Skipped != null ? "The liquid can't be drawn right now, so simple drops show."
        : renderer.LaidPixels > 0 ? $"liquid on {renderer.LaidPixels:N0} px"
        : string.Empty;

    /// <summary> When the pixel counts were last said in the log, and whether any liquid showed then. </summary>
    private long countsSaidAt;
    private bool? countsShowed;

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
        {
            for (var k = 0; k < colours.Length; k++)
                colours[k] = scene.Looks[k].Colour;
            count = config.CumDrawer == 2 ? shapes.GatherGlue(scene.Sim, scene.LookShown, colours) : shapes.Gather(scene.Sim, scene.LookShown, colours);
            pieces = shapes.Pieces;
        }
        if (count == 0)
        {
            Idle();
            return;
        }

        if (config.CumDrawer is 0 or 2 && renderer.Failure == null)
        {
            idle = 0;
            renderer.Style = config.CumDrawer == 2 ? FluidRenderer.Styles.Glue : FluidRenderer.Styles.Liquid;
            var thick = scene.Looks[FluidScene.Own].ThicknessShare;
            renderer.DepthMode = config.CumDepth;
            if (renderer.Draw(pieces.AsSpan(0, count), new FluidRenderer.Look(900f + 1600f * thick, 0.35f, 90f, 0.35f)))
            {
                Status = renderer.Status;
                SayCounts();
                return;
            }
        }

        if (config.CumDrawer == 1)
            Idle();
        DrawSimple(count);
        Status = renderer.Failure != null && config.CumDrawer is 0 or 2 ? $"simple drops (the liquid drawer is off: {renderer.Failure})" : "simple drops";
    }

    /// <summary> In the log, how much the liquid covers: when it starts or stops showing, and every half minute while it does. </summary>
    private void SayCounts()
    {
        if (renderer.LaidPixels < 0)
            return;

        var showed = renderer.LaidPixels > 0;
        var now = Environment.TickCount64;
        if (countsShowed == showed && now - countsSaidAt < 30_000)
            return;

        (countsShowed, countsSaidAt) = (showed, now);
        FileLog.Write($"cum: the liquid drew {renderer.Drawn} drops: {renderer.SplatPixels} px of drops, {renderer.LaidPixels} px laid on the picture");
    }

    /// <summary> A frame the liquid drawer was not used: after a while its full-screen buffers go (about 200 MB at 4K). </summary>
    private void Idle()
    {
        if (idle < ReleaseAfter && ++idle == ReleaseAfter)
            renderer.Release();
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
            if (piece.IsFilm && Vector3.Dot(normal, eye - a) < 0f)
                continue;

            if (!Plugin.GameGui.WorldToScreen(a, out var centre))
                continue;

            var distance = MathF.Max(Vector3.Distance(eye, a), 0.05f);
            var px = MathF.Max(1.2f, piece.A.W / distance * ImGui.GetIO().DisplaySize.Y * 0.9f);
            var colour = new Vector4(piece.C.X, piece.C.Y, piece.C.Z, 0.92f);
            var shade = new Vector4(piece.C.X * 0.75f, piece.C.Y * 0.75f, piece.C.Z * 0.72f, 0.92f);
            if (piece.D.X is FluidPiece.Rod or FluidPiece.Strip)
            {
                var b = new Vector3(piece.B.X, piece.B.Y, piece.B.Z);
                var tail = MathF.Max(1.2f, piece.B.W / distance * ImGui.GetIO().DisplaySize.Y * 0.9f);
                if (Plugin.GameGui.WorldToScreen(b, out var other))
                {
                    list.AddLine(centre, other, ImGui.GetColorU32(shade), (px + tail) * 1.6f);
                    list.AddLine(centre - new Vector2(px * 0.2f, px * 0.2f), other - new Vector2(tail * 0.2f, tail * 0.2f), ImGui.GetColorU32(colour), (px + tail) * 0.9f);
                    list.AddCircleFilled(other, tail, ImGui.GetColorU32(shade), 10);
                }

                list.AddCircleFilled(centre, px, ImGui.GetColorU32(shade), 12);
                continue;
            }

            list.AddCircleFilled(centre, px, ImGui.GetColorU32(shade), 12);
            list.AddCircleFilled(centre - new Vector2(px * 0.25f, px * 0.25f), px * 0.7f, ImGui.GetColorU32(colour), 12);
            list.AddCircleFilled(centre - new Vector2(px * 0.4f, px * 0.4f), MathF.Max(0.8f, px * 0.22f), 0xD0FFFFFF, 8);
        }
    }
}
