using System;
using System.Numerics;
using System.Runtime.InteropServices;
using FFXIVClientStructs.FFXIV.Client.Graphics.Kernel;
using FFXIVClientStructs.FFXIV.Client.Graphics.Render;

namespace Entwine.Fluid;

/// <summary>
/// One piece of cum as the liquid drawer takes it. <see cref="D"/>.X says what it is: <see cref="Ball"/> (in the air, round, radius A.W), <see cref="Rod"/>
/// (in the air, from A to B, radii A.W and B.W), <see cref="Patch"/> (landed: a film round A on the surface facing N, half as wide as A.W, D.Y high in
/// its middle) or <see cref="Strip"/> (landed: a film from A to B, half widths A.W and B.W, heights D.Y and D.Z). C is its colour, and C.W how far behind
/// what the scene shows it may be and still show.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct FluidPiece
{
    public const float Ball = 0f, Rod = 1f, Patch = 2f, Strip = 3f;

    public Vector4 A, B, N, C, D;

    /// <summary> Landed: a film on the surface. </summary>
    public readonly bool IsFilm => D.X > 1.5f;

    /// <summary> Moved along the view onto the surface drawn: landed, or (glue models) hanging on a landed drop (D.W: 1 + that drop's piece). </summary>
    public readonly bool Moves => D.X > 1.5f || D.W > 0.5f;
}

/// <summary> What the liquid drawer needs of the game for one frame: the picture that is shown, the scene's depth, and the camera. </summary>
internal struct FluidTarget
{
    /// <summary> The picture that goes to the screen (an ID3D11Texture2D). </summary>
    public nint Picture;

    /// <summary> A view of the scene's depth, 0 for none; and how much of that texture is in use (0 for all of it). </summary>
    public nint DepthView;
    public uint DepthWidth, DepthHeight;

    public FluidCameraView Camera;

    /// <summary> Another reading of the game's camera this frame (the other of its two sources), when there is one. </summary>
    public FluidCameraView Second;
    public bool HasSecond;

    /// <summary> The camera's depth is the scene's, so things in front of the liquid can hide it. </summary>
    public bool DepthUsable;

    /// <summary> The render camera's own matrices did not match the screen this frame, so the camera was read from the game's view-projection. </summary>
    public bool FellBack;
}

/// <summary>
/// Draws the drops as a liquid into the game's own picture with Direct3D 11, through the game's device, while Dalamud builds its frame (before its windows
/// are drawn). Everything it binds is put back as it was. A failure switches it off for the session, with the reason; a frame it cannot draw says why. Either
/// way FluidDrawer shows the simple drops instead.
/// </summary>
internal sealed unsafe partial class FluidRenderer : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Cam
    {
        public Matrix4x4 ViewProj, Inverse;
        public Vector4 Eye;
    }

    /// <summary> How many cameras are tried against the scene's depth each frame, and how many points of it. </summary>
    private const int Cameras = 4, Probes = 32;

    [StructLayout(LayoutKind.Sequential)]
    private struct Probing
    {
        public fixed float Points[Probes * 4];
        public Vector4 Counts;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Frame
    {
        public Matrix4x4 ViewProj, InvViewProj;
        public Vector4 Eye, Screen, DepthMap, Flags, Shade, Light, Blur, Right, Up, Cover, Film, Sheet, Bead, Snap, Glue;
    }

    /// <summary> How far the smoothing reaches, in metres at the drops: gaps narrower than about this between drops fill in, and edges round off. </summary>
    public const float MergeReach = 0.008f;

    /// <summary> Cum in the air: the smoothed thickness, in metres, from which it starts to show and from which it is whole. </summary>
    public const float ShowsFrom = 0.00022f, WholeFrom = 0.0009f;

    /// <summary>
    /// Landed cum: how quickly a film turns milky (per metre of height: half a millimetre lets about two thirds of the skin through, two millimetres a fifth,
    /// as the glue mods' opacity goes with thickness); the height from which it is wet all over; how far from the surface the game drew a drop's film may
    /// lie and still be laid on it, where it was not moved onto that surface (the skin a drop rides on is only an estimate of the game's); how much darker it
    /// is where it gathers in a crease.
    /// </summary>
    public const float FilmMilky = 1400f, FilmWet = 0.00012f, FilmReach = 0.025f, FilmCrease = 0.12f;

    /// <summary> How far the film's heights are smoothed together, in metres at the drops: the hills of single drops run into one sheet of glue. </summary>
    public const float FilmSmooth = 0.0025f;

    /// <summary>
    /// The height of the drops' hills together below which there is no film, in metres: so landed cum has an edge, round and organic like glue, not a
    /// haze that fades out; how much its slopes turn the light (1 as they are); how much light it has where it faces away (it is milky, so light gets round).
    /// </summary>
    public const float FilmEdge = 0.00006f, FilmBump = 1f, FilmAmbient = 0.74f;

    /// <summary>
    /// How a film's edge stands up like a bead of glue: over its first this many metres of height it rises this many times more steeply than its domes
    /// alone would. How much cum mirrors what is round it, head on (more at a slant): glossy, like the game's own glue.
    /// </summary>
    public const float BeadHeight = 0.0003f, BeadEdge = 2f, Mirror = 0.05f, GlintStrength = 0f;

    /// <summary>
    /// A landed drop rides on the plugin's own estimate of the skin, which can lie a few centimetres off the body the game draws (tights, shapes, physics):
    /// a drop up to this far (metres) from the surface the game drew where its middle is seen is moved onto it, and its film then lies within this of it.
    /// </summary>
    public const float SnapMost = 0.06f, SnapReach = 0.012f;

    /// <summary> How many frames of pixel counts are in flight: read back a few frames late, so the drawer never waits for the graphics card. </summary>
    private const int QueryRing = 4;

    private nint device, context;
    private nint splatVs, splatPs, fullVs, packPs, blurPs, filmBlurPs, compositePs, fitPs, keepDepthPs, keepCamPs;
    private nint camsBuffer, camsView, probeBuffer, chosenTex, chosenRtv, chosenSrv, keptCamTex, keptCamRtv, keptCamSrv, keptDepthTex, keptDepthRtv, keptDepthSrv;

    /// <summary> How many frames the depth kept from the last frame that fitted may stand in for a frame whose own depth holds nothing of the scene. </summary>
    public const int KeptFrames = 6;
    private readonly nint[] chosenStaging = new nint[QueryRing];
    private readonly Cam[] cams = new Cam[Cameras];

    // The cameras the glue may be drawn with this frame (this frame's two readings, the frame before's, and those of the frames the kept depth may come
    // from), and the readings of the last frames for that.
    private readonly Cam[] binCams = new Cam[Cameras + 2 * (KeptFrames + 1)];
    private readonly Cam[] pastCams = new Cam[2 * (KeptFrames + 1)];
    private int binCount, pastCount;
    private Cam lastFirst, lastSecond;
    private bool hasLast, lastHadSecond;
    private nint frameBuffer, pieceBuffer, pieceView;
    private int pieceCapacity;
    private nint splatBlend, compositeBlend, depthOff, raster, sampler;

    private uint width, height;
    private nint distTex, distRtv, distSrv, colourTex, colourRtv, colourSrv, filmTex, filmRtv, filmSrv, filmBTex, filmBRtv, filmBSrv;
    private nint blurATex, blurARtv, blurASrv, blurBTex, blurBRtv, blurBSrv, sceneTex, sceneSrv;
    private nint backRtv;
    private uint sceneFormat;

    private readonly nint[] splatQueries = new nint[QueryRing], laidQueries = new nint[QueryRing];
    private readonly bool[] issued = new bool[QueryRing];
    private int frameNumber;

    /// <summary> Why it does not draw at all (null while it does). </summary>
    public string? Failure { get; private set; }

    /// <summary> Why it did not draw the last frame it was asked to (null when it did). </summary>
    public string? Skipped { get; private set; }

    /// <summary> How many drops the last drawn frame had. </summary>
    public int Drawn => drawn;

    /// <summary> How many pixels of drops the last counted frame had, and how many of them were laid over the picture; -1 until counted. </summary>
    public long SplatPixels { get; private set; } = -1;
    public long LaidPixels { get; private set; } = -1;

    // What it saw last frame, put into words only when asked.
    private string? problem = "not started";
    private int drawn;
    private bool depthRead, depthReversed, depthFlipped;
    private float scaleX, scaleY;

    /// <summary> For the diagnostics: what it saw last frame. </summary>
    public string Status
    {
        get => problem ?? $"{drawn} pieces at {width}x{height}; depth {(depthRead ? $"read, {(depthReversed ? "reversed" : "standard")}{(depthFlipped ? ", flipped" : string.Empty)}" : "not used")}, scale {scaleX:F2} x {scaleY:F2}"
                          + (LaidPixels >= 0 ? $"; {SplatPixels} px of drops, {LaidPixels} px laid on the picture" : string.Empty);
        private set => problem = value;
    }

    /// <summary> How it treats the game's depth: 0 as the camera says, 1 flipped, 2 not at all (drawn over everything). </summary>
    public int DepthMode { get; set; }

    private void Fail(string why)
    {
        Failure = why;
        Plugin.Log?.Warning($"Entwine's liquid drawer is off: {why}");
        FileLog.Write($"cum: the liquid drawer is off for this session: {why}");
        Dispose();
    }

    private bool Start(nint deviceSource)
    {
        device = D3D.QueryDevice(deviceSource);
        if (device == 0)
        {
            Fail("the game's Direct3D 11 device was not there");
            return false;
        }

        context = D3D.ImmediateContext(device);
        if (context == 0)
        {
            Fail("the device has no immediate context");
            return false;
        }

        var source = FluidShaders.Source;
        splatVs = D3D.CreateVertexShader(device, D3D.Compile(source, "SplatVS", "vs_5_0"));
        splatPs = D3D.CreatePixelShader(device, D3D.Compile(source, "SplatPS", "ps_5_0"));
        fullVs = D3D.CreateVertexShader(device, D3D.Compile(source, "FullVS", "vs_5_0"));
        packPs = D3D.CreatePixelShader(device, D3D.Compile(source, "PackPS", "ps_5_0"));
        blurPs = D3D.CreatePixelShader(device, D3D.Compile(source, "BlurPS", "ps_5_0"));
        filmBlurPs = D3D.CreatePixelShader(device, D3D.Compile(source, "FilmBlurPS", "ps_5_0"));
        fitPs = D3D.CreatePixelShader(device, D3D.Compile(source, "FitPS", "ps_5_0"));
        keepDepthPs = D3D.CreatePixelShader(device, D3D.Compile(source, "KeepDepthPS", "ps_5_0"));
        keepCamPs = D3D.CreatePixelShader(device, D3D.Compile(source, "KeepCamPS", "ps_5_0"));
        StartGlue();
        keptCamTex = D3D.CreateTexture2D(device, new D3D.Texture2DDesc
        {
            Width = 9, Height = 1, MipLevels = 1, ArraySize = 1, Format = D3D.FormatRgba32Float, SampleCount = 1, Usage = D3D.UsageDefault,
            BindFlags = D3D.BindRenderTarget | D3D.BindShaderResource,
        });
        keptCamRtv = D3D.CreateRenderTargetView(device, keptCamTex, null);
        keptCamSrv = D3D.CreateShaderResourceView(device, keptCamTex, null);
        D3D.ClearRenderTargetView(context, keptCamRtv, 0f, 0f, 0f, 0f);
        camsBuffer = D3D.CreateBuffer(device, new D3D.BufferDesc
        {
            ByteWidth = (uint)(Cameras * sizeof(Cam)), Usage = D3D.UsageDynamic, BindFlags = D3D.BindShaderResource, CpuAccess = D3D.CpuWrite,
            MiscFlags = D3D.MiscStructured, StructureStride = (uint)sizeof(Cam),
        });
        var camsDesc = new D3D.ViewDesc { Format = D3D.FormatUnknown, Dimension = 1, A = 0, B = Cameras };
        camsView = D3D.CreateShaderResourceView(device, camsBuffer, &camsDesc);
        probeBuffer = D3D.CreateBuffer(device, new D3D.BufferDesc
        {
            ByteWidth = (uint)((sizeof(Probing) + 15) & ~15), Usage = D3D.UsageDynamic, BindFlags = D3D.BindConstant, CpuAccess = D3D.CpuWrite,
        });
        chosenTex = D3D.CreateTexture2D(device, new D3D.Texture2DDesc
        {
            Width = 1, Height = 1, MipLevels = 1, ArraySize = 1, Format = D3D.FormatRgba32Float, SampleCount = 1, Usage = D3D.UsageDefault,
            BindFlags = D3D.BindRenderTarget | D3D.BindShaderResource,
        });
        chosenRtv = D3D.CreateRenderTargetView(device, chosenTex, null);
        chosenSrv = D3D.CreateShaderResourceView(device, chosenTex, null);
        for (var i = 0; i < QueryRing; i++)
        {
            chosenStaging[i] = D3D.CreateTexture2D(device, new D3D.Texture2DDesc
            {
                Width = 1, Height = 1, MipLevels = 1, ArraySize = 1, Format = D3D.FormatRgba32Float, SampleCount = 1, Usage = D3D.UsageStaging, CpuAccess = D3D.CpuRead,
            });
        }
        compositePs = D3D.CreatePixelShader(device, D3D.Compile(source, "CompositePS", "ps_5_0"));
        frameBuffer = D3D.CreateBuffer(device, new D3D.BufferDesc
        {
            ByteWidth = (uint)((sizeof(Frame) + 15) & ~15), Usage = D3D.UsageDynamic, BindFlags = D3D.BindConstant, CpuAccess = D3D.CpuWrite,
        });

        var splat = new D3D.BlendDesc
        {
            Independent = 1, T0 = D3D.Blend(D3D.BlendOne, D3D.BlendOne, D3D.OpMin), T1 = D3D.Blend(D3D.BlendOne, D3D.BlendOne, D3D.OpAdd),
            T2 = D3D.Blend(D3D.BlendOne, D3D.BlendOne, D3D.OpAdd),
        };
        splatBlend = D3D.CreateBlendState(device, splat);
        compositeBlend = D3D.CreateBlendState(device, new D3D.BlendDesc { T0 = D3D.Blend(D3D.BlendOne, D3D.BlendInvSrcAlpha, D3D.OpAdd) });
        depthOff = D3D.CreateDepthOff(device);
        raster = D3D.CreateRasterNoCull(device);
        sampler = D3D.CreateLinearClamp(device);
        for (var i = 0; i < QueryRing; i++)
        {
            splatQueries[i] = D3D.CreateQuery(device, D3D.QueryOcclusion);
            laidQueries[i] = D3D.CreateQuery(device, D3D.QueryOcclusion);
        }

        FileLog.Write("cum: the liquid drawer started");
        return true;
    }

    /// <summary> Draws this frame's pieces into the game's picture. False where it did not (see <see cref="Skipped"/> and <see cref="Failure"/>): the simple drops show instead. </summary>
    public bool Draw(ReadOnlySpan<FluidPiece> pieces, in Look look)
    {
        if (Failure != null)
            return false;

        if (pieces.Length == 0)
        {
            Status = "nothing to draw";
            return true;
        }

        nint owned = 0;
        try
        {
            if (!GameView.Read(pieces, out var target, out owned, out var why))
            {
                Skip(why);
                return false;
            }

            return Render(Plugin.PluginInterface.UiBuilder.DeviceHandle, target, pieces, look);
        }
        finally
        {
            D3D.Release(owned);
        }
    }

    /// <summary> A frame that could not be drawn: said once in the log until it draws again, and shown in the menu. </summary>
    private void Skip(string why)
    {
        Status = why;
        if (Skipped != why)
            FileLog.Write($"cum: the liquid cannot be drawn: {why}; the simple drops show instead");
        Skipped = why;
    }

    /// <summary> Draws the pieces into a picture, with a camera and a depth: the game's in play, a made-up one offline. </summary>
    internal bool Render(nint deviceSource, in FluidTarget target, ReadOnlySpan<FluidPiece> pieces, in Look look)
    {
        if (Failure != null)
            return false;

        if (pieces.Length == 0)
        {
            Status = "nothing to draw";
            return true;
        }

        var saved = default(D3D.Saved);
        var bound = false;
        string? failed = null;
        try
        {
            if (device == 0 && !Start(deviceSource))
                return false;

            if (!Targets(target.Picture, out var why))
            {
                Skip(why);
                return false;
            }

            Pieces(pieces);
            var frame = FrameOf(target, look, Typical(target.Camera.Eye, pieces), out var depthView);
            frame.Glue = new Vector4(pieces.Length, (width + Tile - 1) / Tile, GlueIso, GlueMilky);
            Upload(frame);

            D3D.Save(context, ref saved);
            bound = true;
            var c = context;
            D3D.GSSetShader(c, 0);
            D3D.HSSetShader(c, 0);
            D3D.DSSetShader(c, 0);
            D3D.IASetInputLayout(c, 0);
            D3D.IASetVertexBuffer(c, 0, 0, 0);
            D3D.IASetIndexBuffer(c, 0, 0, 0);
            D3D.OMSetDepthStencilState(c, depthOff, 0);
            D3D.RSSetState(c, raster);
            D3D.RSSetViewport(c, new D3D.Viewport { Width = width, Height = height, MaxDepth = 1f });
            D3D.VSSetConstantBuffers(c, 0, frameBuffer);
            D3D.PSSetConstantBuffers(c, 0, frameBuffer);
            D3D.PSSetSamplers(c, 0, sampler);

            var slot = frameNumber++ % QueryRing;
            var (splatQuery, laidQuery) = (splatQueries[slot], laidQueries[slot]);

            // 0. Which of the game's cameras the scene's depth was drawn with: every pass after this uses that one.
            var (tried, probes) = Fit(target, pieces, depthView);
            (triedOf[slot], piecesOf[slot], depthOf[slot], fellBackOf[slot]) = (tried, pieces.Length, depthView, target.FellBack);
            Array.Copy(kinds, 0, kindsOf, slot * Cameras, Cameras);
            D3D.OMSetRenderTargets(c, [chosenRtv], 0);
            D3D.IASetPrimitiveTopology(c, D3D.TopologyTriangleList);
            D3D.VSSetShader(c, fullVs);
            D3D.OMSetBlendState(c, 0);
            D3D.PSSetConstantBuffers(c, 1, probeBuffer);
            var fitted = depthView != 0 && probes >= 3;
            if (fitted)
            {
                D3D.RSSetViewport(c, new D3D.Viewport { Width = 1, Height = 1, MaxDepth = 1f });
                D3D.PSSetShader(c, fitPs);
                D3D.PSSetShaderResources(c, 5, [camsView, 0, depthView, keptDepthSrv, keptCamSrv]);
                D3D.Draw(c, 3, 0);
                D3D.PSSetShaderResources(c, 5, [0, 0, 0, 0, 0]);

                // Kept for frames whose own depth holds nothing of the scene: this frame's depth and camera, where it fitted (else left as it was). The
                // choice's own target is let go first, or Direct3D would not let it be read.
                D3D.OMSetRenderTargets(c, [keptCamRtv], 0);
                D3D.PSSetShaderResources(c, 5, [camsView, chosenSrv, depthView]);
                D3D.RSSetViewport(c, new D3D.Viewport { Width = 9, Height = 1, MaxDepth = 1f });
                D3D.PSSetShader(c, keepCamPs);
                D3D.Draw(c, 3, 0);
                D3D.OMSetRenderTargets(c, [keptDepthRtv], 0);
                D3D.RSSetViewport(c, new D3D.Viewport { Width = width, Height = height, MaxDepth = 1f });
                D3D.PSSetShader(c, keepDepthPs);
                D3D.Draw(c, 3, 0);
                D3D.PSSetShaderResources(c, 5, [0, 0, 0]);
            }
            else
            {
                D3D.ClearRenderTargetView(c, chosenRtv, 0f, 0f, 0f, 0f);
            }

            D3D.RSSetViewport(c, new D3D.Viewport { Width = width, Height = height, MaxDepth = 1f });
            D3D.OMSetRenderTargets(c, [], 0);
            D3D.CopyResource(c, chosenStaging[slot], chosenTex);
            // From here on every pass reads the camera chosen and the depth that goes with it.
            D3D.VSSetShaderResources(c, 5, [camsView, chosenSrv, depthView, keptDepthSrv, keptCamSrv]);
            D3D.PSSetShaderResources(c, 5, [camsView, chosenSrv, depthView, keptDepthSrv, keptCamSrv]);

            if (Style == Styles.Glue)
            {
                DrawGlue(c, pieces, target, splatQuery, laidQuery);
            }
            else
            {
                // 1. The drops: in the air the nearest of them per pixel; landed, the film's height on the scene's surface and the way that surface faces; the
                // colour of both, by how much there is.
                D3D.ClearRenderTargetView(c, distRtv, 1e9f, 1e9f, 1e9f, 1e9f);
                D3D.ClearRenderTargetView(c, colourRtv, 0f, 0f, 0f, 0f);
                D3D.ClearRenderTargetView(c, filmRtv, 0f, 0f, 0f, 0f);
                D3D.OMSetRenderTargets(c, [distRtv, colourRtv, filmRtv], 0);
                D3D.OMSetBlendState(c, splatBlend);
                D3D.IASetPrimitiveTopology(c, D3D.TopologyTriangleStrip);
                D3D.VSSetShader(c, splatVs);
                D3D.PSSetShader(c, splatPs);
                D3D.VSSetShaderResources(c, 0, [pieceView]);
                D3D.PSSetShaderResources(c, 0, [pieceView]);
                D3D.Begin(c, splatQuery);
                D3D.DrawInstanced(c, 4, (uint)pieces.Length);
                D3D.End(c, splatQuery);

                // 2. Depth and thickness side by side, then smoothed together, so drops near each other become one surface with a round edge.
                D3D.VSSetShaderResources(c, 0, [0]);
                D3D.IASetPrimitiveTopology(c, D3D.TopologyTriangleList);
                D3D.VSSetShader(c, fullVs);
                D3D.OMSetBlendState(c, 0);
                D3D.PSSetShaderResources(c, 0, [0, 0]);
                D3D.OMSetRenderTargets(c, [blurARtv], 0);
                D3D.PSSetShader(c, packPs);
                D3D.PSSetShaderResources(c, 0, [distSrv, colourSrv, filmSrv]);
                D3D.Draw(c, 3, 0);

                D3D.PSSetShader(c, blurPs);
                for (var pass = 0; pass < 2; pass++)
                {
                    frame.Blur = new Vector4(1f, 0f, frame.Blur.Z, frame.Blur.W);
                    Upload(frame);
                    D3D.PSSetShaderResources(c, 0, [0, 0, 0]);
                    D3D.OMSetRenderTargets(c, [blurBRtv], 0);
                    D3D.PSSetShaderResources(c, 0, [blurASrv]);
                    D3D.Draw(c, 3, 0);

                    frame.Blur = new Vector4(0f, 1f, frame.Blur.Z, frame.Blur.W);
                    Upload(frame);
                    D3D.PSSetShaderResources(c, 0, [0]);
                    D3D.OMSetRenderTargets(c, [blurARtv], 0);
                    D3D.PSSetShaderResources(c, 0, [blurBSrv]);
                    D3D.Draw(c, 3, 0);
                }

                // The film's heights run together into one sheet, on each surface by itself.
                if (depthView != 0)
                {
                    D3D.PSSetShader(c, filmBlurPs);
                    frame.Blur = new Vector4(1f, 0f, frame.Blur.Z, frame.Blur.W);
                    Upload(frame);
                    D3D.PSSetShaderResources(c, 0, [0, 0]);
                    D3D.OMSetRenderTargets(c, [filmBRtv], 0);
                    D3D.PSSetShaderResources(c, 0, [filmSrv]);
                    D3D.Draw(c, 3, 0);

                    frame.Blur = new Vector4(0f, 1f, frame.Blur.Z, frame.Blur.W);
                    Upload(frame);
                    D3D.PSSetShaderResources(c, 0, [0, 0]);
                    D3D.OMSetRenderTargets(c, [filmRtv], 0);
                    D3D.PSSetShaderResources(c, 0, [filmBSrv]);
                    D3D.Draw(c, 3, 0);
                }

                // 3. Lit, and laid over the game's picture (a copy of it shows through where the liquid is thin).
                D3D.PSSetShaderResources(c, 0, [0, 0, 0, 0, 0]);
                D3D.OMSetRenderTargets(c, [], 0);
                D3D.CopyResource(c, sceneTex, target.Picture);
                D3D.OMSetRenderTargets(c, [backRtv], 0);
                D3D.OMSetBlendState(c, compositeBlend);
                D3D.PSSetShader(c, compositePs);
                D3D.PSSetShaderResources(c, 0, [blurASrv, colourSrv, sceneSrv, filmSrv]);
                D3D.Begin(c, laidQuery);
                D3D.Draw(c, 3, 0);
                D3D.End(c, laidQuery);
            }

            D3D.PSSetShaderResources(c, 0, [0, 0, 0, 0, 0, 0, 0, 0, 0, 0]);
            D3D.VSSetShaderResources(c, 0, [0, 0, 0, 0, 0, 0, 0, 0, 0, 0]);
            issued[slot] = true;
            ReadCounts(slot);
            CaptureIfAsked(target, pieces, look, frame, tried);

            (drawn, problem, Skipped) = (pieces.Length, null, null);
            return true;
        }
        catch (Exception e)
        {
            failed = $"{e.GetType().Name}: {e.Message}";
            return false;
        }
        finally
        {
            // The game's state goes back before anything is let go: the context is still there to put it back through.
            if (bound)
                D3D.Restore(context, ref saved);
            D3D.Release(backRtv);
            backRtv = 0;
            if (failed != null)
                Fail(failed);
        }
    }

    /// <summary> The pixel counts of earlier frames that the graphics card has finished, the newest of them kept; and which camera fitted their depth. </summary>
    private void ReadCounts(int now)
    {
        for (var back = QueryRing - 1; back >= 1; back--)
        {
            var slot = (now - back + QueryRing) % QueryRing;
            if (!issued[slot] || !D3D.Result(context, splatQueries[slot], out var splat) || !D3D.Result(context, laidQueries[slot], out var laid))
                continue;

            issued[slot] = false;
            (SplatPixels, LaidPixels) = ((long)splat, (long)laid);
            if (D3D.ReadFour(context, chosenStaging[slot], out var fit))
                Fitted(fit, slot, (long)splat);
        }
    }

    private readonly int[] triedOf = new int[QueryRing], piecesOf = new int[QueryRing];
    private readonly nint[] depthOf = new nint[QueryRing];
    private readonly bool[] fellBackOf = new bool[QueryRing];
    private readonly byte[] kinds = new byte[Cameras], kindsOf = new byte[QueryRing * Cameras];

    // What the frames of the last half minute showed, for the log: how often each camera fitted the depth (and how often the kept depth stood in), how
    // many frames drew no drop at all (how many times that began, and with which camera those were drawn), and how well the depth fitted on frames that
    // drew and on those that drew none.
    private readonly int[] fittedCount = new int[Cameras + 1], emptyCount = new int[Cameras + 1];
    private int countedFrames, emptyFrames, emptyRuns, emptyFellBack, fellBackFrames, emptyTold;
    private bool lastEmpty;
    private double hitsDrawn, hitsEmpty, offDrawn, offEmpty;
    private int hitsDrawnCount, hitsEmptyCount;
    private readonly System.Collections.Generic.HashSet<nint> depthsSeen = new();
    private long fittedSaidAt;

    /// <summary> Which camera fitted the depth, counted; said in the log every half minute while it draws. </summary>
    public string Fitting { get; private set; } = "not yet";

    private static readonly string[] CameraNames =
        ["the camera read now", "the game's other camera read now", "the camera of a frame before", "the other camera of a frame before", "the depth kept from a frame before"];

    private void Fitted(System.Numerics.Vector4 fit, int slot, long splat)
    {
        var (chosen, off, hits, probes) = ((int)fit.X, fit.Y, (int)fit.Z, (int)fit.W);
        if (chosen < 0 || chosen > Cameras)
            return;

        // What the camera chosen was, as that frame listed them.
        var kind = chosen < Cameras ? kindsOf[slot * Cameras + chosen] : Cameras;
        var fellBack = fellBackOf[slot];
        countedFrames++;
        fellBackFrames += fellBack ? 1 : 0;
        depthsSeen.Add(depthOf[slot]);
        if (probes >= 3)
            fittedCount[kind]++;
        var empty = splat == 0 && piecesOf[slot] >= 10;
        if (probes >= 3 && off >= 0f)
        {
            if (empty)
                (hitsEmpty, offEmpty, hitsEmptyCount) = (hitsEmpty + hits / (double)probes, offEmpty + off, hitsEmptyCount + 1);
            else
                (hitsDrawn, offDrawn, hitsDrawnCount) = (hitsDrawn + hits / (double)probes, offDrawn + off, hitsDrawnCount + 1);
        }

        if (empty)
        {
            emptyFrames++;
            emptyRuns += lastEmpty ? 0 : 1;
            emptyFellBack += fellBack ? 1 : 0;
            if (probes >= 3)
                emptyCount[kind]++;
            // The first few such frames of each half minute, each in full.
            if (emptyTold < 3)
            {
                emptyTold++;
                FileLog.Write($"cum: a frame of {piecesOf[slot]} pieces drew no drop: " + (probes >= 3 && off >= 0f
                    ? $"the depth fitted {CameraNames[kind]}, near (within 4 cm) {hits} of {probes} points where drops lie, {off * 1000f:F0} mm off on average"
                    : $"no points to try the depth at ({probes})") + (fellBack ? "; the render camera did not match the screen that frame" : string.Empty));
            }
        }

        lastEmpty = empty;
        var now = Environment.TickCount64;
        if (now - fittedSaidAt < 30_000)
            return;

        Fitting = Shares(fittedCount);
        string Share(double sum, int count) => count > 0 ? $"{sum / count * 100.0:F0}%" : "not measured";
        string Off(double sum, int count) => count > 0 ? $"{sum / count * 1000.0:F0} mm" : "not measured";
        FileLog.Write($"cum: of {countedFrames} frames, {emptyFrames} drew no drop ({emptyRuns} times it began, {emptyFellBack} on frames whose render camera did not match the screen, "
                      + $"{fellBackFrames} such frames in all); the scene's depth was near (within 4 cm) {Share(hitsDrawn, hitsDrawnCount)} of the points where drops lie and "
                      + $"{Off(offDrawn, hitsDrawnCount)} off on average on frames that drew, {Share(hitsEmpty, hitsEmptyCount)} and {Off(offEmpty, hitsEmptyCount)} on frames that drew none; "
                      + $"it fitted {Fitting}; " + (emptyFrames > 0 ? $"frames that drew none fitted {Shares(emptyCount)}; " : string.Empty)
                      + (cutFrames > 0 ? $"the glue's lists of pieces were cut short to fit on {cutFrames} frames, in {cutTilesMost} tiles at most; " : string.Empty)
                      + $"{depthsSeen.Count} depth texture{(depthsSeen.Count == 1 ? string.Empty : "s")} seen");
        Array.Clear(fittedCount);
        Array.Clear(emptyCount);
        (countedFrames, emptyFrames, emptyRuns, emptyFellBack, fellBackFrames, emptyTold) = (0, 0, 0, 0, 0, 0);
        (cutFrames, cutTilesMost) = (0, 0);
        (hitsDrawn, hitsEmpty, offDrawn, offEmpty, hitsDrawnCount, hitsEmptyCount) = (0, 0, 0, 0, 0, 0);
        depthsSeen.Clear();
        fittedSaidAt = now;
    }

    private static string Shares(int[] counts)
    {
        var total = 0;
        foreach (var n in counts)
            total += n;
        var parts = new System.Collections.Generic.List<string>();
        for (var i = 0; i < counts.Length; i++)
        {
            if (counts[i] > 0)
                parts.Add($"{CameraNames[i]} {counts[i] * 100 / Math.Max(total, 1)}%");
        }

        return parts.Count > 0 ? string.Join(", ", parts) : "nothing to choose between";
    }

    private void AddBinCamera(in Cam camera)
    {
        for (var i = 0; i < binCount; i++)
        {
            if (Same(binCams[i].ViewProj, camera.ViewProj))
                return;
        }

        if (binCount < binCams.Length)
            binCams[binCount++] = camera;
    }

    private static bool Same(in Matrix4x4 a, in Matrix4x4 b)
    {
        var d = a - b;
        var most = MathF.Max(MathF.Max(MathF.Max(MathF.Abs(a.M11), MathF.Abs(a.M22)), MathF.Max(MathF.Abs(a.M33), MathF.Abs(a.M44))), 1f);
        ReadOnlySpan<float> all =
        [
            d.M11, d.M12, d.M13, d.M14, d.M21, d.M22, d.M23, d.M24, d.M31, d.M32, d.M33, d.M34, d.M41, d.M42, d.M43, d.M44,
        ];
        foreach (var v in all)
        {
            if (!(MathF.Abs(v) <= most * 1e-6f))
                return false;
        }

        return true;
    }

    /// <summary>
    /// The cameras to try against the scene's depth this frame and the points to try them at (where drops lie on skin and on the floor), handed to the
    /// graphics card; how many cameras there are (1: nothing to choose between).
    /// </summary>
    private (int Tried, int Probes) Fit(in FluidTarget target, ReadOnlySpan<FluidPiece> pieces, nint depthView)
    {
        static Cam Of(in FluidCameraView view) => new() { ViewProj = view.ViewProj, Inverse = view.Inverse, Eye = new Vector4(view.Eye, 1f) };

        // Each with what it is, for the log.
        var count = 0;
        cams[count] = Of(target.Camera);
        kinds[count++] = 0;
        if (target.HasSecond)
        {
            cams[count] = Of(target.Second);
            kinds[count++] = 1;
        }

        if (hasLast)
        {
            cams[count] = lastFirst;
            kinds[count++] = 2;
            if (target.HasSecond)
            {
                cams[count] = lastSecond;
                kinds[count++] = (byte)(lastHadSecond ? 3 : 2);
            }
        }

        (lastFirst, lastSecond, lastHadSecond, hasLast) = (cams[0], target.HasSecond ? cams[1] : cams[0], target.HasSecond, true);

        binCount = 0;
        for (var i = 0; i < count; i++)
            AddBinCamera(cams[i]);
        for (var i = 0; i < pastCount; i++)
            AddBinCamera(pastCams[i]);
        Array.Copy(pastCams, 0, pastCams, 2, pastCams.Length - 2);
        (pastCams[0], pastCams[1]) = (cams[0], target.HasSecond ? cams[1] : cams[0]);
        pastCount = Math.Min(pastCount + 2, pastCams.Length);

        var mapped = D3D.Map(context, camsBuffer);
        if (mapped == null)
            throw new InvalidOperationException("the cameras could not be handed to the graphics card");
        for (var i = 0; i < Cameras; i++)
            ((Cam*)mapped)[i] = cams[Math.Min(i, count - 1)];
        D3D.Unmap(context, camsBuffer);

        var probing = default(Probing);
        var points = 0;
        var step = Math.Max(1, pieces.Length / (Probes * 2));
        for (var i = 0; i < pieces.Length && points < Probes; i += step)
        {
            ref readonly var piece = ref pieces[i];
            if (piece.D.X != FluidPiece.Patch)
                continue;

            // The drop sits a little off its skin: the point is on the skin under it.
            var at = new Vector3(piece.A.X, piece.A.Y, piece.A.Z) - new Vector3(piece.N.X, piece.N.Y, piece.N.Z) * 0.0012f;
            (probing.Points[points * 4], probing.Points[points * 4 + 1], probing.Points[points * 4 + 2], probing.Points[points * 4 + 3]) = (at.X, at.Y, at.Z, 1f);
            points++;
        }

        var tried = depthView != 0 && points >= 3 ? count : 1;
        probing.Counts = new Vector4(points, tried, frameNumber + 1, KeptFrames);
        mapped = D3D.Map(context, probeBuffer);
        if (mapped == null)
            throw new InvalidOperationException("the points to try the cameras at could not be handed to the graphics card");
        *(Probing*)mapped = probing;
        D3D.Unmap(context, probeBuffer);
        return (tried, points);
    }

    /// <summary> How the liquid is lit (from the owner's thickness). </summary>
    public readonly record struct Look(float Absorb, float Refraction, float Gloss, float Shine);

    private void Upload(in Frame frame)
    {
        var mapped = D3D.Map(context, frameBuffer);
        if (mapped == null)
            throw new InvalidOperationException("the frame's numbers could not be handed to the graphics card");

        *(Frame*)mapped = frame;
        D3D.Unmap(context, frameBuffer);
    }

    /// <summary> How far the drops are from the camera, about: the middle of their distances. </summary>
    private static float Typical(Vector3 eye, ReadOnlySpan<FluidPiece> pieces)
    {
        var sum = 0f;
        var count = 0;
        for (var i = 0; i < pieces.Length; i += Math.Max(1, pieces.Length / 64))
        {
            sum += Vector3.Distance(eye, new Vector3(pieces[i].A.X, pieces[i].A.Y, pieces[i].A.Z));
            count++;
        }

        return count > 0 ? MathF.Max(sum / count, 0.2f) : 2f;
    }

    /// <summary> The numbers the shaders work with this frame, from the camera and the size of the picture; and the depth to bind, if it is used. </summary>
    private Frame FrameOf(in FluidTarget target, in Look look, float distance, out nint depthView)
    {
        var camera = target.Camera;
        var (sx, sy) = target.DepthWidth > 0 && target.DepthHeight > 0 ? (target.DepthWidth / (float)width, target.DepthHeight / (float)height) : (1f, 1f);
        var useDepth = DepthMode != 2 && target.DepthView != 0 && target.DepthUsable;
        var flip = DepthMode == 1;
        depthView = useDepth ? target.DepthView : 0;
        (depthRead, depthReversed, depthFlipped, scaleX, scaleY) = (useDepth, camera.Reversed, flip, sx, sy);

        var light = Vector3.Normalize(camera.Up * 0.8f - camera.Forward * 0.35f + camera.Right * 0.3f);
        var focal = camera.Focal * height * 0.5f;
        var reach = Math.Clamp(focal * MergeReach / distance, 1.5f, 28f);
        return new Frame
        {
            ViewProj = camera.ViewProj, InvViewProj = camera.Inverse, Eye = new Vector4(camera.Eye, 1f), Screen = new Vector4(width, height, 1f / width, 1f / height),
            DepthMap = new Vector4(sx, sy, flip ? 1f : 0f, useDepth ? 1f : 0f), Flags = new Vector4(camera.Reversed ? 1f : 0f, camera.Reversed ? 0f : 1f, 0f, 0f),
            Shade = new Vector4(look.Absorb, look.Refraction, look.Gloss, look.Shine), Light = new Vector4(light, 0.55f), Blur = new Vector4(1f, 0f, reach, 60f),
            Right = new Vector4(camera.Right, 0f), Up = new Vector4(camera.Up, 0f),
            Cover = new Vector4(ShowsFrom, WholeFrom, MathF.Round(reach), Math.Clamp(focal * FilmSmooth / distance, 1f, 20f)),
            Film = new Vector4(FilmMilky, FilmWet, FilmReach, FilmCrease), Sheet = new Vector4(FilmEdge, FilmBump, FilmAmbient, 0f),
            Bead = new Vector4(BeadHeight, BeadEdge, Mirror, GlintStrength), Snap = new Vector4(SnapMost, SnapReach, 0f, 0f),
        };
    }

    /// <summary> The drawer's own targets at the size of the picture, made anew when it changes; false, with the reason, where the picture cannot be drawn into. </summary>
    private bool Targets(nint back, out string why)
    {
        why = string.Empty;
        var desc = D3D.DescOf(back);
        if (desc.Width == 0 || desc.Height == 0 || desc.SampleCount > 1)
        {
            why = $"the game's picture cannot be drawn into ({desc.Width}x{desc.Height}, {desc.SampleCount} samples)";
            return false;
        }

        // A view of the game's picture for this frame only: the swap chain cannot be resized while anything holds on to its buffers.
        var format = Typed(desc.Format);
        var target = new D3D.ViewDesc { Format = format, Dimension = 4 };
        backRtv = D3D.CreateRenderTargetView(device, back, &target);

        if (desc.Width == width && desc.Height == height && format == sceneFormat && distTex != 0)
            return true;

        FreeTargets();
        (width, height, sceneFormat) = (desc.Width, desc.Height, format);
        (distTex, distRtv, distSrv) = Target(D3D.FormatR32Float);
        (colourTex, colourRtv, colourSrv) = Target(D3D.FormatRgba16Float);
        (filmTex, filmRtv, filmSrv) = Target(D3D.FormatRgba16Float);
        (filmBTex, filmBRtv, filmBSrv) = Target(D3D.FormatRgba16Float);
        (keptDepthTex, keptDepthRtv, keptDepthSrv) = Target(D3D.FormatR32Float);
        if (keptCamRtv != 0)
            D3D.ClearRenderTargetView(context, keptCamRtv, 0f, 0f, 0f, 0f);
        (blurATex, blurARtv, blurASrv) = Target(D3D.FormatRg32Float);
        (blurBTex, blurBRtv, blurBSrv) = Target(D3D.FormatRg32Float);
        sceneTex = D3D.CreateTexture2D(device, new D3D.Texture2DDesc
        {
            Width = width, Height = height, MipLevels = 1, ArraySize = 1, Format = desc.Format, SampleCount = 1, Usage = D3D.UsageDefault, BindFlags = D3D.BindShaderResource,
        });
        var view = new D3D.ViewDesc { Format = format, Dimension = 4, A = 0, B = 1 };
        sceneSrv = D3D.CreateShaderResourceView(device, sceneTex, &view);
        FileLog.Write($"cum: the liquid draws into a picture of {width}x{height}, format {desc.Format}");
        return true;
    }

    /// <summary> A typeless format of the game's picture as the typed one a view needs. </summary>
    private static uint Typed(uint format) => format switch
    {
        27 => 28, // R8G8B8A8
        87 or 90 => 87, // B8G8R8A8
        23 => 24, // R10G10B10A2
        9 => 10, // R16G16B16A16 float
        _ => format,
    };

    private (nint Texture, nint Rtv, nint Srv) Target(uint format)
    {
        var texture = D3D.CreateTexture2D(device, new D3D.Texture2DDesc
        {
            Width = width, Height = height, MipLevels = 1, ArraySize = 1, Format = format, SampleCount = 1, Usage = D3D.UsageDefault,
            BindFlags = D3D.BindRenderTarget | D3D.BindShaderResource,
        });
        return (texture, D3D.CreateRenderTargetView(device, texture, null), D3D.CreateShaderResourceView(device, texture, null));
    }

    private void Pieces(ReadOnlySpan<FluidPiece> pieces)
    {
        if (pieces.Length > pieceCapacity)
        {
            D3D.Release(pieceView);
            D3D.Release(pieceBuffer);
            (pieceView, pieceBuffer, pieceCapacity) = (0, 0, 0);
            var capacity = Math.Max(1024, (pieces.Length + 1023) & ~1023);
            pieceBuffer = D3D.CreateBuffer(device, new D3D.BufferDesc
            {
                ByteWidth = (uint)(capacity * sizeof(FluidPiece)), Usage = D3D.UsageDynamic, BindFlags = D3D.BindShaderResource, CpuAccess = D3D.CpuWrite,
                MiscFlags = D3D.MiscStructured, StructureStride = (uint)sizeof(FluidPiece),
            });
            var view = new D3D.ViewDesc { Format = D3D.FormatUnknown, Dimension = 1, A = 0, B = (uint)capacity };
            pieceView = D3D.CreateShaderResourceView(device, pieceBuffer, &view);
            pieceCapacity = capacity;
        }

        var mapped = D3D.Map(context, pieceBuffer);
        if (mapped == null)
            throw new InvalidOperationException("the drops could not be handed to the graphics card");
        pieces.CopyTo(new Span<FluidPiece>(mapped, pieceCapacity));
        D3D.Unmap(context, pieceBuffer);
    }

    private void FreeTargets()
    {
        D3D.ReleaseAll([keptDepthSrv, keptDepthRtv, keptDepthTex]);
        (keptDepthSrv, keptDepthRtv, keptDepthTex) = (0, 0, 0);
        D3D.ReleaseAll([distSrv, distRtv, distTex, colourSrv, colourRtv, colourTex, filmSrv, filmRtv, filmTex, filmBSrv, filmBRtv, filmBTex, blurASrv, blurARtv, blurATex, blurBSrv, blurBRtv, blurBTex, sceneSrv, sceneTex]);
        (distSrv, distRtv, distTex, colourSrv, colourRtv, colourTex, filmSrv, filmRtv, filmTex) = (0, 0, 0, 0, 0, 0, 0, 0, 0);
        (filmBSrv, filmBRtv, filmBTex) = (0, 0, 0);
        (blurASrv, blurARtv, blurATex, blurBSrv, blurBRtv, blurBTex, sceneSrv, sceneTex) = (0, 0, 0, 0, 0, 0, 0, 0);
        (width, height) = (0, 0);
    }

    /// <summary> Lets go of the big buffers while nothing has been drawn for a while (they are made anew when needed); the device, shaders and states stay. </summary>
    public void Release()
    {
        if (device == 0)
            return;

        FreeTargets();
        D3D.Release(pieceView);
        D3D.Release(pieceBuffer);
        (pieceView, pieceBuffer, pieceCapacity) = (0, 0, 0);

        // Counts of frames from before the break are not this drawing's: start the counting again, and the cameras of a frame before with it.
        Array.Clear(issued);
        (SplatPixels, LaidPixels, hasLast, pastCount, binCount) = (-1, -1, false, 0, 0);
    }

    public void Dispose()
    {
        FreeTargets();
        D3D.ReleaseAll([backRtv, pieceView, pieceBuffer, frameBuffer, splatVs, splatPs, fullVs, packPs, blurPs, filmBlurPs, compositePs, splatBlend, compositeBlend, depthOff, raster, sampler]);
        ReleaseGlue();
        D3D.ReleaseAll([fitPs, keepDepthPs, keepCamPs, camsView, camsBuffer, probeBuffer, chosenSrv, chosenRtv, chosenTex, keptCamSrv, keptCamRtv, keptCamTex, .. chosenStaging]);
        (fitPs, keepDepthPs, keepCamPs, camsView, camsBuffer, probeBuffer, chosenSrv, chosenRtv, chosenTex, hasLast) = (0, 0, 0, 0, 0, 0, 0, 0, 0, false);
        (keptCamSrv, keptCamRtv, keptCamTex) = (0, 0, 0);
        Array.Clear(chosenStaging);
        D3D.ReleaseAll(splatQueries);
        D3D.ReleaseAll(laidQueries);
        Array.Clear(issued);
        (backRtv, pieceView, pieceBuffer, pieceCapacity, frameBuffer) = (0, 0, 0, 0, 0);
        (splatVs, splatPs, fullVs, packPs, blurPs, filmBlurPs, compositePs, splatBlend, compositeBlend, depthOff, raster, sampler) = (0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        D3D.Release(context);
        D3D.Release(device);
        (context, device) = (0, 0);
    }

    /// <summary> What the game shows this frame: its picture, its depth and its camera, read for the liquid drawer. </summary>
    private static class GameView
    {
        /// <summary> What the last frame used, said in the log when it changes. </summary>
        private static string said = string.Empty;

        /// <summary> The render camera's matrix that matched the screen, kept from frame to frame (-1 for none yet). </summary>
        private static int kept = -1;

        /// <summary>
        /// The picture, the depth and the camera. The camera is the game's view and projection that put things where Dalamud's own world-to-screen does
        /// (which is what the simple drops use, and is right on screen); of the render camera's own, the first that agrees, for its depth. owned: a reference
        /// the caller lets go of after the frame.
        /// </summary>
        public static bool Read(ReadOnlySpan<FluidPiece> pieces, out FluidTarget target, out nint owned, out string why)
        {
            target = default;
            owned = 0;
            why = string.Empty;
            var kernel = Device.Instance();
            if (kernel == null || kernel->SwapChain == null)
            {
                why = "the game's swap chain was not there";
                return false;
            }

            // The picture that is presented: the swap chain's current buffer, as Dalamud draws into; else the game's own handle on it.
            var swap = kernel->SwapChain;
            var fromSwapChain = swap->DXGISwapChain != null ? D3D.SwapChainBuffer((nint)swap->DXGISwapChain) : 0;
            owned = fromSwapChain;
            var gameOwn = swap->BackBuffer != null ? (nint)swap->BackBuffer->D3D11Texture2D : 0;
            target.Picture = fromSwapChain != 0 ? fromSwapChain : gameOwn;
            if (target.Picture == 0)
            {
                why = "the game's picture was not there";
                return false;
            }

            var control = FFXIVClientStructs.FFXIV.Client.Game.Control.Control.Instance();
            if (control == null)
            {
                why = "the game's camera was not there";
                return false;
            }

            Matrix4x4 known = control->ViewProjectionMatrix;
            if (!FluidCamera.From(known, out var seen))
            {
                why = "the game's camera could not be read";
                return false;
            }

            // The render camera's own matrices, tried as they are, with the view made a pure move and turn, and from the camera's origin.
            Span<Matrix4x4> candidates = stackalloc Matrix4x4[6];
            var count = 0;
            var cameras = FFXIVClientStructs.FFXIV.Client.Game.Control.CameraManager.Instance();
            var camera = cameras != null ? cameras->GetActiveCamera() : null;
            var render = camera != null ? camera->CameraBase.SceneCamera.RenderCamera : null;
            if (render != null)
            {
                Matrix4x4 renderView = render->ViewMatrix, projection = render->ProjectionMatrix, second = render->ProjectionMatrix2;
                Matrix4x4 sceneView = camera->CameraBase.SceneCamera.ViewMatrix;
                Vector3 origin = render->Origin;
                var view = FluidCamera.Affine(renderView);
                var fromOrigin = Matrix4x4.CreateTranslation(-origin) * view;
                sceneView = FluidCamera.Affine(sceneView);
                candidates[count++] = view * projection;
                candidates[count++] = view * second;
                candidates[count++] = fromOrigin * projection;
                candidates[count++] = fromOrigin * second;
                candidates[count++] = sceneView * projection;
                candidates[count++] = sceneView * second;
            }

            Span<Vector3> where = stackalloc Vector3[3];
            var drops = 0;
            for (var i = 0; i < pieces.Length && drops < where.Length; i += Math.Max(1, pieces.Length / where.Length))
                where[drops++] = new Vector3(pieces[i].A.X, pieces[i].A.Y, pieces[i].A.Z);

            Span<Vector3> points = stackalloc Vector3[6];
            var tested = FluidCamera.TestPoints(seen, where[..drops], points);
            var chosen = FluidCamera.Choose(candidates[..count], known, points[..tested], out var used, kept);
            if (chosen < count)
                kept = chosen;
            if (chosen < 0)
            {
                why = "the game's camera could not be read";
                return false;
            }

            target.Camera = used;
            target.DepthUsable = used.DepthSane;
            target.FellBack = chosen >= count;

            // The other source too, so the graphics card can try it against the depth: the game's view-projection when a render camera was taken, else
            // the render camera's first.
            if (chosen < count)
                (target.Second, target.HasSecond) = (seen, true);
            else if (count > 0 && FluidCamera.From(candidates[0], out var first) && first.DepthSane)
                (target.Second, target.HasSecond) = (first, true);

            var targets = RenderTargetManager.Instance();
            var depth = targets != null ? targets->DepthStencil : null;
            if (depth != null && depth->D3D11ShaderResourceView != null)
            {
                target.DepthView = (nint)depth->D3D11ShaderResourceView;
                target.DepthWidth = depth->ActualWidth > 0 ? depth->ActualWidth : depth->AllocatedWidth;
                target.DepthHeight = depth->ActualHeight > 0 ? depth->ActualHeight : depth->AllocatedHeight;
            }

            string[] names = ["the render camera", "the render camera (second projection)", "the render camera from its origin", "the render camera from its origin (second projection)",
                "the scene camera", "the scene camera (second projection)"];
            var source = chosen < count ? names[chosen] : "the game's view-projection (the render camera's own did not match the screen)";
            var picture = fromSwapChain != 0 ? (gameOwn == 0 || gameOwn == fromSwapChain ? "the swap chain's buffer" : "the swap chain's buffer (the game's own handle differs)") : "the game's back buffer";
            var line = $"cum: the liquid uses {source}, depth {(used.Reversed ? "reversed" : "standard")}{(used.DepthSane ? string.Empty : " that makes no sense, so it is drawn over everything")}; "
                       + $"{picture}; the scene's depth {(target.DepthView != 0 ? $"{target.DepthWidth}x{target.DepthHeight}" : "not there, so it is drawn over everything")}";
            if (line != said)
            {
                said = line;
                FileLog.Write(line);
            }

            return true;
        }
    }
}
