using System;
using System.Numerics;
using System.Runtime.InteropServices;
using FFXIVClientStructs.FFXIV.Client.Graphics.Kernel;
using FFXIVClientStructs.FFXIV.Client.Graphics.Render;

namespace Entwine.Fluid;

/// <summary> One drop as the liquid drawer takes it: a ball (B unused, N the way it is flattened and how much) or a rod from A to B. </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct FluidPiece
{
    public Vector4 A, B, N, C;
}

/// <summary>
/// Draws the drops as a liquid into the game's own picture with Direct3D 11, through the game's device, while Dalamud builds its frame (before its windows
/// are drawn). Everything it binds is put back as it was. Any failure switches it off for the session, with the reason (FluidDrawer falls back to the simple drops).
/// </summary>
internal sealed unsafe class FluidRenderer : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Frame
    {
        public Matrix4x4 ViewProj, InvViewProj;
        public Vector4 Eye, Screen, DepthMap, Flags, Shade, Light, Blur, Right, Up;
    }

    private nint device, context;
    private nint splatVs, splatPs, fullVs, blurPs, compositePs;
    private nint frameBuffer, pieceBuffer, pieceView;
    private int pieceCapacity;
    private nint splatBlend, compositeBlend, depthOff, raster, sampler;

    private uint width, height;
    private nint distTex, distRtv, distSrv, thickTex, thickRtv, thickSrv, colourTex, colourRtv, colourSrv;
    private nint blurATex, blurARtv, blurASrv, blurBTex, blurBRtv, blurBSrv, sceneTex, sceneSrv;
    private nint backRtv;
    private uint sceneFormat;

    /// <summary> Why it does not draw (null while it does). </summary>
    public string? Failure { get; private set; }

    // What it saw last frame, put into words only when asked.
    private string? problem = "not started";
    private int drawn;
    private bool depthRead, depthReversed, depthFlipped;
    private float scaleX, scaleY;

    /// <summary> For the diagnostics: what it saw last frame. </summary>
    public string Status
    {
        get => problem ?? $"{drawn} pieces at {width}x{height}; depth {(depthRead ? $"read, {(depthReversed ? "reversed" : "standard")}{(depthFlipped ? ", flipped" : string.Empty)}" : "missing")}, scale {scaleX:F2} x {scaleY:F2}";
        private set => problem = value;
    }

    /// <summary> How it treats the game's depth: 0 as the camera says, 1 flipped, 2 not at all (drawn over everything). </summary>
    public int DepthMode { get; set; }

    private void Fail(string why)
    {
        Failure = why;
        Plugin.Log.Warning($"Entwine's liquid drawer is off: {why}");
        FileLog.Write($"cum: the liquid drawer is off for this session: {why}");
        Dispose();
    }

    private bool Start()
    {
        var unknown = Plugin.PluginInterface.UiBuilder.DeviceHandle;
        device = D3D.QueryDevice(unknown);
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
        blurPs = D3D.CreatePixelShader(device, D3D.Compile(source, "BlurPS", "ps_5_0"));
        compositePs = D3D.CreatePixelShader(device, D3D.Compile(source, "CompositePS", "ps_5_0"));
        frameBuffer = D3D.CreateBuffer(device, new D3D.BufferDesc
        {
            ByteWidth = (uint)((sizeof(Frame) + 15) & ~15), Usage = D3D.UsageDynamic, BindFlags = D3D.BindConstant, CpuAccess = D3D.CpuWrite,
        });

        var splat = new D3D.BlendDesc { Independent = 1, T0 = D3D.Blend(D3D.BlendOne, D3D.BlendOne, D3D.OpMin), T1 = D3D.Blend(D3D.BlendOne, D3D.BlendOne, D3D.OpAdd), T2 = D3D.Blend(D3D.BlendOne, D3D.BlendOne, D3D.OpAdd) };
        splatBlend = D3D.CreateBlendState(device, splat);
        compositeBlend = D3D.CreateBlendState(device, new D3D.BlendDesc { T0 = D3D.Blend(D3D.BlendOne, D3D.BlendInvSrcAlpha, D3D.OpAdd) });
        depthOff = D3D.CreateDepthOff(device);
        raster = D3D.CreateRasterNoCull(device);
        sampler = D3D.CreateLinearClamp(device);
        FileLog.Write("cum: the liquid drawer started");
        return true;
    }

    /// <summary> Draws this frame's pieces; false where it could not (see <see cref="Failure"/>). </summary>
    public bool Draw(ReadOnlySpan<FluidPiece> pieces, in Look look)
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
            if (device == 0 && !Start())
                return false;

            if (!ReadGame(out var frame, out var depthView, out var back))
                return true;

            if (!Targets(back))
                return true;

            Pieces(pieces);
            frame.Shade = new Vector4(look.Absorb, look.Refraction, look.Gloss, look.Shine);
            var mapped = D3D.Map(context, frameBuffer);
            if (mapped == null)
                return true;
            *(Frame*)mapped = frame;
            D3D.Unmap(context, frameBuffer);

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

            // 1. The drops: the nearest of them per pixel, how much liquid the view goes through, and its colour.
            D3D.ClearRenderTargetView(c, distRtv, 1e9f, 1e9f, 1e9f, 1e9f);
            D3D.ClearRenderTargetView(c, thickRtv, 0f, 0f, 0f, 0f);
            D3D.ClearRenderTargetView(c, colourRtv, 0f, 0f, 0f, 0f);
            D3D.OMSetRenderTargets(c, [distRtv, thickRtv, colourRtv], 0);
            D3D.OMSetBlendState(c, splatBlend);
            D3D.IASetPrimitiveTopology(c, D3D.TopologyTriangleStrip);
            D3D.VSSetShader(c, splatVs);
            D3D.PSSetShader(c, splatPs);
            D3D.VSSetShaderResources(c, 0, pieceView);
            D3D.PSSetShaderResources(c, 0, [pieceView, depthView]);
            D3D.DrawInstanced(c, 4, (uint)pieces.Length);

            // 2. Smoothed, so that drops near each other become one surface.
            D3D.VSSetShaderResources(c, 0, 0);
            D3D.IASetPrimitiveTopology(c, D3D.TopologyTriangleList);
            D3D.VSSetShader(c, fullVs);
            D3D.PSSetShader(c, blurPs);
            D3D.OMSetBlendState(c, 0);
            for (var pass = 0; pass < 2; pass++)
            {
                frame.Blur = new Vector4(1f, 0f, frame.Blur.Z, frame.Blur.W);
                Upload(frame);
                D3D.PSSetShaderResources(c, 0, [0, 0]);
                D3D.OMSetRenderTargets(c, [blurARtv], 0);
                D3D.PSSetShaderResources(c, 0, [pass == 0 ? distSrv : blurBSrv]);
                D3D.Draw(c, 3, 0);

                frame.Blur = new Vector4(0f, 1f, frame.Blur.Z, frame.Blur.W);
                Upload(frame);
                D3D.PSSetShaderResources(c, 0, [0]);
                D3D.OMSetRenderTargets(c, [blurBRtv], 0);
                D3D.PSSetShaderResources(c, 0, [blurASrv]);
                D3D.Draw(c, 3, 0);
            }

            // 3. Lit, and laid over the game's picture (a copy of it shows through where the liquid is thin).
            D3D.PSSetShaderResources(c, 0, [0, 0, 0, 0]);
            D3D.OMSetRenderTargets(c, [], 0);
            D3D.CopyResource(c, sceneTex, back);
            D3D.OMSetRenderTargets(c, [backRtv], 0);
            D3D.OMSetBlendState(c, compositeBlend);
            D3D.PSSetShader(c, compositePs);
            D3D.PSSetShaderResources(c, 0, [blurBSrv, thickSrv, colourSrv, sceneSrv]);
            D3D.Draw(c, 3, 0);
            D3D.PSSetShaderResources(c, 0, [0, 0, 0, 0]);
            (drawn, problem) = (pieces.Length, null);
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

    /// <summary> How the liquid is lit (from the owner's thickness). </summary>
    public readonly record struct Look(float Absorb, float Refraction, float Gloss, float Shine);

    private void Upload(in Frame frame)
    {
        var mapped = D3D.Map(context, frameBuffer);
        if (mapped != null)
        {
            *(Frame*)mapped = frame;
            D3D.Unmap(context, frameBuffer);
        }
    }

    /// <summary> The camera, the game's depth and its picture this frame. </summary>
    private bool ReadGame(out Frame frame, out nint depthView, out nint back)
    {
        frame = default;
        (depthView, back) = (0, 0);
        var kernel = Device.Instance();
        if (kernel == null || kernel->SwapChain == null || kernel->SwapChain->BackBuffer == null)
        {
            Status = "no swap chain";
            return false;
        }

        back = (nint)kernel->SwapChain->BackBuffer->D3D11Texture2D;
        if (back == 0)
        {
            Status = "no back buffer";
            return false;
        }

        var targets = RenderTargetManager.Instance();
        var depth = targets != null ? targets->DepthStencil : null;
        depthView = depth != null ? (nint)depth->D3D11ShaderResourceView : 0;

        // The camera the game draws with now (in GPose and cutscenes too).
        var cameras = FFXIVClientStructs.FFXIV.Client.Game.Control.CameraManager.Instance();
        var camera = cameras != null ? cameras->GetActiveCamera() : null;
        if (camera == null)
        {
            Status = "no camera";
            return false;
        }

        var scene = &camera->CameraBase.SceneCamera;
        var render = scene->RenderCamera;
        Matrix4x4 viewProj;
        if (render != null)
            viewProj = render->ViewMatrix * render->ProjectionMatrix;
        else
            viewProj = FFXIVClientStructs.FFXIV.Client.Game.Control.Control.Instance()->ViewProjectionMatrix;

        if (!Matrix4x4.Invert(viewProj, out var inverse))
        {
            Status = "the camera's matrix does not invert";
            return false;
        }

        Vector3 eye = scene->Object.Position;
        if (render != null && Matrix4x4.Invert(render->ViewMatrix, out var placed) && float.IsFinite(placed.Translation.X))
            eye = placed.Translation;
        Vector3 looksAt = scene->LookAtVector;
        var forward = looksAt - eye;
        if (forward.LengthSquared() < 1e-8f)
            forward = Vector3.UnitZ;
        forward = Vector3.Normalize(forward);

        // Whether the matrix puts nearer things at a higher depth (reversed), from two points in front of the camera; and what the empty sky reads.
        var nearZ = Project(viewProj, eye + forward * 1f);
        var farZ = Project(viewProj, eye + forward * 500f);
        var reversed = nearZ > farZ;
        var flip = DepthMode == 1;
        var background = reversed ? 0f : 1f;

        var right = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, forward));
        if (!float.IsFinite(right.X))
            right = Vector3.UnitX;
        var up = Vector3.Cross(forward, right);
        if (Project2(viewProj, eye + forward * 5f + right).X < Project2(viewProj, eye + forward * 5f).X)
            right = -right;
        if (Project2(viewProj, eye + forward * 5f + up).Y < Project2(viewProj, eye + forward * 5f).Y)
            up = -up;

        var desc = D3D.DescOf(back);
        var (sx, sy) = (1f, 1f);
        if (depth != null && depth->AllocatedWidth > 0 && depth->AllocatedHeight > 0 && desc.Width > 0 && desc.Height > 0)
        {
            var w = depth->ActualWidth > 0 ? depth->ActualWidth : depth->AllocatedWidth;
            var h = depth->ActualHeight > 0 ? depth->ActualHeight : depth->AllocatedHeight;
            (sx, sy) = (w / (float)desc.Width, h / (float)desc.Height);
        }

        var focal = desc.Height / 2f / MathF.Tan(MathF.Max(0.1f, render != null ? render->FoV : 0.8f) / 2f);
        frame = new Frame
        {
            ViewProj = viewProj, InvViewProj = inverse, Eye = new Vector4(eye, 1f), Screen = new Vector4(desc.Width, desc.Height, 1f / desc.Width, 1f / desc.Height),
            DepthMap = new Vector4(sx, sy, flip ? 1f : 0f, DepthMode != 2 && depthView != 0 ? 1f : 0f), Flags = new Vector4(reversed ? 1f : 0f, background, 0f, 0f),
            Light = new Vector4(Vector3.Normalize(up * 0.8f - forward * 0.35f + right * 0.3f), 0.45f), Blur = new Vector4(1f, 0f, focal * 0.008f, 120f),
            Right = new Vector4(right, 0f), Up = new Vector4(up, 0f),
        };
        (depthRead, depthReversed, depthFlipped, scaleX, scaleY) = (depthView != 0, reversed, flip, sx, sy);
        return true;
    }

    private static float Project(in Matrix4x4 m, Vector3 world)
    {
        var c = Vector4.Transform(new Vector4(world, 1f), m);
        return MathF.Abs(c.W) > 1e-9f ? c.Z / c.W : 0f;
    }

    private static Vector2 Project2(in Matrix4x4 m, Vector3 world)
    {
        var c = Vector4.Transform(new Vector4(world, 1f), m);
        return MathF.Abs(c.W) > 1e-9f ? new Vector2(c.X / c.W, c.Y / c.W) : Vector2.Zero;
    }

    /// <summary> The drawer's own targets at the size of the game's picture, made anew when it changes. </summary>
    private bool Targets(nint back)
    {
        var desc = D3D.DescOf(back);
        if (desc.Width == 0 || desc.Height == 0 || desc.SampleCount > 1)
        {
            Status = "the game's picture cannot be drawn into";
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
        (thickTex, thickRtv, thickSrv) = Target(D3D.FormatR16Float);
        (colourTex, colourRtv, colourSrv) = Target(D3D.FormatRgba16Float);
        (blurATex, blurARtv, blurASrv) = Target(D3D.FormatR32Float);
        (blurBTex, blurBRtv, blurBSrv) = Target(D3D.FormatR32Float);
        sceneTex = D3D.CreateTexture2D(device, new D3D.Texture2DDesc
        {
            Width = width, Height = height, MipLevels = 1, ArraySize = 1, Format = desc.Format, SampleCount = 1, Usage = D3D.UsageDefault, BindFlags = D3D.BindShaderResource,
        });
        var view = new D3D.ViewDesc { Format = format, Dimension = 4, A = 0, B = 1 };
        sceneSrv = D3D.CreateShaderResourceView(device, sceneTex, &view);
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
            return;
        pieces.CopyTo(new Span<FluidPiece>(mapped, pieceCapacity));
        D3D.Unmap(context, pieceBuffer);
    }

    private void FreeTargets()
    {
        D3D.ReleaseAll([distSrv, distRtv, distTex, thickSrv, thickRtv, thickTex, colourSrv, colourRtv, colourTex, blurASrv, blurARtv, blurATex, blurBSrv, blurBRtv, blurBTex, sceneSrv, sceneTex]);
        (distSrv, distRtv, distTex, thickSrv, thickRtv, thickTex, colourSrv, colourRtv, colourTex) = (0, 0, 0, 0, 0, 0, 0, 0, 0);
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
    }

    public void Dispose()
    {
        FreeTargets();
        D3D.ReleaseAll([backRtv, pieceView, pieceBuffer, frameBuffer, splatVs, splatPs, fullVs, blurPs, compositePs, splatBlend, compositeBlend, depthOff, raster, sampler]);
        (backRtv, pieceView, pieceBuffer, pieceCapacity, frameBuffer) = (0, 0, 0, 0, 0);
        (splatVs, splatPs, fullVs, blurPs, compositePs, splatBlend, compositeBlend, depthOff, raster, sampler) = (0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        D3D.Release(context);
        D3D.Release(device);
        (context, device) = (0, 0);
    }
}
