using System;
using System.Runtime.InteropServices;

namespace Entwine.Fluid;

/// <summary> The few Direct3D 11 calls the liquid drawer needs, through the objects' own tables of functions (no wrapper library). </summary>
internal static unsafe class D3D
{
    public const uint UsageDefault = 0, UsageDynamic = 2, UsageStaging = 3, CpuRead = 0x20000, MapRead = 1, MapDoNotWait = 0x100000;
    public const uint BindConstant = 0x4, BindShaderResource = 0x8, BindRenderTarget = 0x20;
    public const uint CpuWrite = 0x10000, MiscStructured = 0x40, MapWriteDiscard = 4;
    public const uint FormatUnknown = 0, FormatRgba32Float = 2, FormatRgba16Float = 10, FormatRg32Float = 16, FormatR32Float = 41, FormatR16Float = 54;
    public const uint BlendZero = 1, BlendOne = 2, BlendInvSrcAlpha = 6, OpAdd = 1, OpMin = 4;
    public const uint TopologyTriangleStrip = 5, TopologyTriangleList = 4;
    public const uint QueryOcclusion = 1;

    private static readonly Guid DeviceGuid = new("db6f6ddb-ac77-4e88-8253-819df9bbf140");
    private static readonly Guid TextureGuid = new("6f15aaf2-d208-4e89-9ab4-489535d34f9c");

    private static void** Table(nint o) => *(void***)o;

    public static uint Release(nint o) => o == 0 ? 0 : ((delegate* unmanaged<nint, uint>)Table(o)[2])(o);

    public static void AddRef(nint o)
    {
        if (o != 0)
            ((delegate* unmanaged<nint, uint>)Table(o)[1])(o);
    }

    public static void ReleaseAll(Span<nint> objects)
    {
        foreach (ref var o in objects)
        {
            Release(o);
            o = 0;
        }
    }

    /// <summary> The ID3D11Device inside what Dalamud hands out (it AddRefs it: release it once done). </summary>
    public static nint QueryDevice(nint unknown)
    {
        if (unknown == 0)
            return 0;

        var guid = DeviceGuid;
        nint device = 0;
        var hr = ((delegate* unmanaged<nint, Guid*, nint*, int>)Table(unknown)[0])(unknown, &guid, &device);
        return hr >= 0 ? device : 0;
    }

    // ---- ID3D11Device ----

    public static nint ImmediateContext(nint device)
    {
        nint context = 0;
        ((delegate* unmanaged<nint, nint*, void>)Table(device)[40])(device, &context);
        return context;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct BufferDesc
    {
        public uint ByteWidth, Usage, BindFlags, CpuAccess, MiscFlags, StructureStride;
    }

    public static nint CreateBuffer(nint device, BufferDesc desc)
    {
        nint buffer = 0;
        var hr = ((delegate* unmanaged<nint, BufferDesc*, void*, nint*, int>)Table(device)[3])(device, &desc, null, &buffer);
        return hr >= 0 ? buffer : throw new InvalidOperationException($"CreateBuffer failed (0x{hr:X8})");
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Texture2DDesc
    {
        public uint Width, Height, MipLevels, ArraySize, Format, SampleCount, SampleQuality, Usage, BindFlags, CpuAccess, MiscFlags;
    }

    public static nint CreateTexture2D(nint device, Texture2DDesc desc)
    {
        nint texture = 0;
        var hr = ((delegate* unmanaged<nint, Texture2DDesc*, void*, nint*, int>)Table(device)[5])(device, &desc, null, &texture);
        return hr >= 0 ? texture : throw new InvalidOperationException($"CreateTexture2D failed (0x{hr:X8}, {desc.Width}x{desc.Height}, format {desc.Format})");
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct ViewDesc
    {
        public uint Format, Dimension, A, B, C, D;
    }

    public static nint CreateShaderResourceView(nint device, nint resource, ViewDesc* desc)
    {
        nint view = 0;
        var hr = ((delegate* unmanaged<nint, nint, ViewDesc*, nint*, int>)Table(device)[7])(device, resource, desc, &view);
        return hr >= 0 ? view : throw new InvalidOperationException($"CreateShaderResourceView failed (0x{hr:X8})");
    }

    public static nint CreateRenderTargetView(nint device, nint resource, ViewDesc* desc)
    {
        nint view = 0;
        var hr = ((delegate* unmanaged<nint, nint, ViewDesc*, nint*, int>)Table(device)[9])(device, resource, desc, &view);
        return hr >= 0 ? view : throw new InvalidOperationException($"CreateRenderTargetView failed (0x{hr:X8})");
    }

    public static nint CreateVertexShader(nint device, ReadOnlySpan<byte> code)
    {
        nint shader = 0;
        int hr;
        fixed (byte* p = code)
            hr = ((delegate* unmanaged<nint, byte*, nuint, nint, nint*, int>)Table(device)[12])(device, p, (nuint)code.Length, 0, &shader);
        return hr >= 0 ? shader : throw new InvalidOperationException($"CreateVertexShader failed (0x{hr:X8})");
    }

    public static nint CreatePixelShader(nint device, ReadOnlySpan<byte> code)
    {
        nint shader = 0;
        int hr;
        fixed (byte* p = code)
            hr = ((delegate* unmanaged<nint, byte*, nuint, nint, nint*, int>)Table(device)[15])(device, p, (nuint)code.Length, 0, &shader);
        return hr >= 0 ? shader : throw new InvalidOperationException($"CreatePixelShader failed (0x{hr:X8})");
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct TargetBlend
    {
        public int Enable;
        public uint Src, Dest, Op, SrcAlpha, DestAlpha, OpAlpha;
        public byte WriteMask;
        private fixed byte pad[3];
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct BlendDesc
    {
        public int AlphaToCoverage, Independent;
        public TargetBlend T0, T1, T2, T3, T4, T5, T6, T7;
    }

    public static TargetBlend Blend(uint src, uint dest, uint op) => new() { Enable = 1, Src = src, Dest = dest, Op = op, SrcAlpha = src, DestAlpha = dest, OpAlpha = op, WriteMask = 0xF };

    public static nint CreateBlendState(nint device, BlendDesc desc)
    {
        nint state = 0;
        var hr = ((delegate* unmanaged<nint, BlendDesc*, nint*, int>)Table(device)[20])(device, &desc, &state);
        return hr >= 0 ? state : throw new InvalidOperationException($"CreateBlendState failed (0x{hr:X8})");
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct DepthDesc
    {
        public int DepthEnable;
        public uint WriteMask, Func;
        public int StencilEnable;
        public byte ReadMask, StencilWriteMask;
        private fixed byte pad[2];
        public uint FrontFail, FrontDepthFail, FrontPass, FrontFunc, BackFail, BackDepthFail, BackPass, BackFunc;
    }

    public static nint CreateDepthOff(nint device)
    {
        var desc = new DepthDesc { DepthEnable = 0, WriteMask = 0, Func = 8, FrontFail = 1, FrontDepthFail = 1, FrontPass = 1, FrontFunc = 8, BackFail = 1, BackDepthFail = 1, BackPass = 1, BackFunc = 8 };
        nint state = 0;
        var hr = ((delegate* unmanaged<nint, DepthDesc*, nint*, int>)Table(device)[21])(device, &desc, &state);
        return hr >= 0 ? state : throw new InvalidOperationException($"CreateDepthStencilState failed (0x{hr:X8})");
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct RasterDesc
    {
        public uint Fill, Cull;
        public int FrontCounterClockwise, DepthBias;
        public float DepthBiasClamp, SlopeScaledDepthBias;
        public int DepthClip, Scissor, Multisample, AntialiasedLine;
    }

    public static nint CreateRasterNoCull(nint device)
    {
        var desc = new RasterDesc { Fill = 3, Cull = 1, DepthClip = 1 };
        nint state = 0;
        var hr = ((delegate* unmanaged<nint, RasterDesc*, nint*, int>)Table(device)[22])(device, &desc, &state);
        return hr >= 0 ? state : throw new InvalidOperationException($"CreateRasterizerState failed (0x{hr:X8})");
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct SamplerDesc
    {
        public uint Filter, U, V, W;
        public float MipBias;
        public uint MaxAnisotropy, Compare;
        public float B0, B1, B2, B3, MinLod, MaxLod;
    }

    public static nint CreateLinearClamp(nint device)
    {
        var desc = new SamplerDesc { Filter = 0x15, U = 3, V = 3, W = 3, MaxAnisotropy = 1, Compare = 1, MaxLod = float.MaxValue };
        nint state = 0;
        var hr = ((delegate* unmanaged<nint, SamplerDesc*, nint*, int>)Table(device)[23])(device, &desc, &state);
        return hr >= 0 ? state : throw new InvalidOperationException($"CreateSamplerState failed (0x{hr:X8})");
    }

    /// <summary> A query that counts the pixels drawn between its begin and its end. </summary>
    public static nint CreateQuery(nint device, uint kind)
    {
        var desc = stackalloc uint[2] { kind, 0 };
        nint query = 0;
        var hr = ((delegate* unmanaged<nint, uint*, nint*, int>)Table(device)[24])(device, desc, &query);
        return hr >= 0 ? query : throw new InvalidOperationException($"CreateQuery failed (0x{hr:X8})");
    }

    // ---- IDXGISwapChain ----

    /// <summary> The swap chain's current buffer, the picture that is presented next (with a reference to let go of); 0 where it cannot be had. </summary>
    public static nint SwapChainBuffer(nint swapChain)
    {
        var guid = TextureGuid;
        nint texture = 0;
        var hr = ((delegate* unmanaged<nint, uint, Guid*, nint*, int>)Table(swapChain)[9])(swapChain, 0, &guid, &texture);
        return hr >= 0 ? texture : 0;
    }

    // ---- ID3D11Texture2D ----

    public static Texture2DDesc DescOf(nint texture)
    {
        Texture2DDesc desc;
        ((delegate* unmanaged<nint, Texture2DDesc*, void>)Table(texture)[10])(texture, &desc);
        return desc;
    }

    // ---- ID3D11DeviceContext ----

    public static void VSSetConstantBuffers(nint c, uint slot, nint buffer) => ((delegate* unmanaged<nint, uint, uint, nint*, void>)Table(c)[7])(c, slot, 1, &buffer);

    public static void PSSetShaderResources(nint c, uint slot, ReadOnlySpan<nint> views)
    {
        fixed (nint* p = views)
            ((delegate* unmanaged<nint, uint, uint, nint*, void>)Table(c)[8])(c, slot, (uint)views.Length, p);
    }

    public static void PSSetShader(nint c, nint shader) => ((delegate* unmanaged<nint, nint, nint*, uint, void>)Table(c)[9])(c, shader, null, 0);

    public static void PSSetSamplers(nint c, uint slot, nint sampler) => ((delegate* unmanaged<nint, uint, uint, nint*, void>)Table(c)[10])(c, slot, 1, &sampler);

    public static void VSSetShader(nint c, nint shader) => ((delegate* unmanaged<nint, nint, nint*, uint, void>)Table(c)[11])(c, shader, null, 0);

    public static void Draw(nint c, uint vertices, uint start) => ((delegate* unmanaged<nint, uint, uint, void>)Table(c)[13])(c, vertices, start);

    [StructLayout(LayoutKind.Sequential)]
    public struct Mapped
    {
        public void* Data;
        public uint RowPitch, DepthPitch;
    }

    public static void* Map(nint c, nint resource)
    {
        Mapped mapped;
        var hr = ((delegate* unmanaged<nint, nint, uint, uint, uint, Mapped*, int>)Table(c)[14])(c, resource, 0, MapWriteDiscard, 0, &mapped);
        return hr >= 0 ? mapped.Data : null;
    }

    public static void Unmap(nint c, nint resource) => ((delegate* unmanaged<nint, nint, uint, void>)Table(c)[15])(c, resource, 0);

    /// <summary> The first four numbers of a staging texture the graphics card has finished writing, without waiting for it; false while it has not. </summary>
    public static bool ReadFour(nint c, nint staging, out System.Numerics.Vector4 value)
    {
        value = default;
        Mapped mapped;
        var hr = ((delegate* unmanaged<nint, nint, uint, uint, uint, Mapped*, int>)Table(c)[14])(c, staging, 0, MapRead, MapDoNotWait, &mapped);
        if (hr != 0)
            return false;

        value = *(System.Numerics.Vector4*)mapped.Data;
        Unmap(c, staging);
        return true;
    }

    public static void PSSetConstantBuffers(nint c, uint slot, nint buffer) => ((delegate* unmanaged<nint, uint, uint, nint*, void>)Table(c)[16])(c, slot, 1, &buffer);

    public static void IASetInputLayout(nint c, nint layout) => ((delegate* unmanaged<nint, nint, void>)Table(c)[17])(c, layout);

    public static void IASetVertexBuffer(nint c, nint buffer, uint stride, uint offset) => ((delegate* unmanaged<nint, uint, uint, nint*, uint*, uint*, void>)Table(c)[18])(c, 0, 1, &buffer, &stride, &offset);

    public static void IASetIndexBuffer(nint c, nint buffer, uint format, uint offset) => ((delegate* unmanaged<nint, nint, uint, uint, void>)Table(c)[19])(c, buffer, format, offset);

    public static void Begin(nint c, nint query)
    {
        if (query != 0)
            ((delegate* unmanaged<nint, nint, void>)Table(c)[27])(c, query);
    }

    public static void End(nint c, nint query)
    {
        if (query != 0)
            ((delegate* unmanaged<nint, nint, void>)Table(c)[28])(c, query);
    }

    /// <summary> A query's count, without waiting for it: false while the graphics card has not got there yet. </summary>
    public static bool Result(nint c, nint query, out ulong value)
    {
        ulong v = 0;
        var hr = query == 0 ? 1 : ((delegate* unmanaged<nint, nint, void*, uint, uint, int>)Table(c)[29])(c, query, &v, sizeof(ulong), 1);
        value = v;
        return hr == 0;
    }

    public static void DrawInstanced(nint c, uint vertices, uint instances) => ((delegate* unmanaged<nint, uint, uint, uint, uint, void>)Table(c)[21])(c, vertices, instances, 0, 0);

    public static void GSSetShader(nint c, nint shader) => ((delegate* unmanaged<nint, nint, nint*, uint, void>)Table(c)[23])(c, shader, null, 0);

    public static void IASetPrimitiveTopology(nint c, uint topology) => ((delegate* unmanaged<nint, uint, void>)Table(c)[24])(c, topology);

    public static void VSSetShaderResources(nint c, uint slot, nint view) => ((delegate* unmanaged<nint, uint, uint, nint*, void>)Table(c)[25])(c, slot, 1, &view);

    public static void VSSetShaderResources(nint c, uint slot, ReadOnlySpan<nint> views)
    {
        fixed (nint* p = views)
            ((delegate* unmanaged<nint, uint, uint, nint*, void>)Table(c)[25])(c, slot, (uint)views.Length, p);
    }

    public static void OMSetRenderTargets(nint c, ReadOnlySpan<nint> targets, nint depth)
    {
        fixed (nint* p = targets)
            ((delegate* unmanaged<nint, uint, nint*, nint, void>)Table(c)[33])(c, (uint)targets.Length, p, depth);
    }

    public static void OMSetBlendState(nint c, nint state, uint mask = 0xFFFFFFFF)
    {
        var factor = stackalloc float[4] { 0f, 0f, 0f, 0f };
        ((delegate* unmanaged<nint, nint, float*, uint, void>)Table(c)[35])(c, state, factor, mask);
    }

    public static void OMSetDepthStencilState(nint c, nint state, uint reference) => ((delegate* unmanaged<nint, nint, uint, void>)Table(c)[36])(c, state, reference);

    public static void RSSetState(nint c, nint state) => ((delegate* unmanaged<nint, nint, void>)Table(c)[43])(c, state);

    [StructLayout(LayoutKind.Sequential)]
    public struct Viewport
    {
        public float X, Y, Width, Height, MinDepth, MaxDepth;
    }

    public static void RSSetViewport(nint c, Viewport viewport) => ((delegate* unmanaged<nint, uint, Viewport*, void>)Table(c)[44])(c, 1, &viewport);

    public static void CopyResource(nint c, nint destination, nint source) => ((delegate* unmanaged<nint, nint, nint, void>)Table(c)[47])(c, destination, source);

    /// <summary> The first level of one texture into another of the same size and kind (the whole of it). </summary>
    public static void CopyFirstLevel(nint c, nint destination, nint source) =>
        ((delegate* unmanaged<nint, nint, uint, uint, uint, uint, nint, uint, void*, void>)Table(c)[46])(c, destination, 0, 0, 0, 0, source, 0, null);

    /// <summary> The texture (or buffer) a view is of, with a reference the caller lets go of. </summary>
    public static nint ResourceOf(nint view)
    {
        nint resource = 0;
        ((delegate* unmanaged<nint, nint*, void>)Table(view)[7])(view, &resource);
        return resource;
    }

    /// <summary> The format a shader resource view reads its texture as. </summary>
    public static uint ViewFormat(nint view)
    {
        var desc = stackalloc uint[10];
        ((delegate* unmanaged<nint, uint*, void>)Table(view)[8])(view, desc);
        return desc[0];
    }

    /// <summary>
    /// A texture's first level as bytes, row after row with no gaps, waiting for the graphics card to finish it (only for a one-off look, never each
    /// frame); null for a format whose size per pixel is not known here.
    /// </summary>
    public static byte[]? ReadBack(nint device, nint c, nint texture, out Texture2DDesc desc)
    {
        desc = DescOf(texture);
        var each = BytesPerPixel(desc.Format);
        if (each == 0 || desc.Width == 0 || desc.Height == 0)
            return null;

        var staging = CreateTexture2D(device, new Texture2DDesc
        {
            Width = desc.Width, Height = desc.Height, MipLevels = 1, ArraySize = 1, Format = desc.Format, SampleCount = 1, Usage = UsageStaging, CpuAccess = CpuRead,
        });
        try
        {
            CopyFirstLevel(c, staging, texture);
            Mapped mapped;
            var hr = ((delegate* unmanaged<nint, nint, uint, uint, uint, Mapped*, int>)Table(c)[14])(c, staging, 0, MapRead, 0, &mapped);
            if (hr < 0)
                return null;

            var row = (int)(desc.Width * each);
            var bytes = new byte[row * desc.Height];
            for (var y = 0; y < desc.Height; y++)
                new ReadOnlySpan<byte>((byte*)mapped.Data + y * mapped.RowPitch, row).CopyTo(bytes.AsSpan(y * row, row));
            Unmap(c, staging);
            return bytes;
        }
        finally
        {
            Release(staging);
        }
    }

    /// <summary> Bytes a pixel takes in the formats a picture or a depth comes in; 0 for others. </summary>
    public static uint BytesPerPixel(uint format) => format switch
    {
        >= 1 and <= 4 => 16,
        >= 9 and <= 14 or >= 15 and <= 18 or >= 19 and <= 22 => 8,
        >= 23 and <= 47 or >= 87 and <= 93 => 4,
        _ => 0,
    };

    public static void UpdateSubresource(nint c, nint resource, void* data) => ((delegate* unmanaged<nint, nint, uint, void*, void*, uint, uint, void>)Table(c)[48])(c, resource, 0, null, data, 0, 0);

    public static void ClearRenderTargetView(nint c, nint view, float r, float g, float b, float a)
    {
        var colour = stackalloc float[4] { r, g, b, a };
        ((delegate* unmanaged<nint, nint, float*, void>)Table(c)[50])(c, view, colour);
    }

    public static void HSSetShader(nint c, nint shader) => ((delegate* unmanaged<nint, nint, nint*, uint, void>)Table(c)[60])(c, shader, null, 0);

    public static void DSSetShader(nint c, nint shader) => ((delegate* unmanaged<nint, nint, nint*, uint, void>)Table(c)[64])(c, shader, null, 0);

    /// <summary> What the context had bound before the drawer changed it, put back afterwards so the game and Dalamud find it as they left it. </summary>
    public struct Saved
    {
        public fixed long Targets[8];
        public nint Depth, Blend, DepthState, Raster, Vs, Ps, Gs, Hs, Ds, Layout, Sampler, VertexBuffer, IndexBuffer;
        public fixed long PsViews[16], VsViews[16], VsBuffers[2], PsBuffers[2];
        public fixed float BlendFactor[4];
        public uint BlendMask, StencilRef, Topology, ViewportCount, Stride, Offset, IndexFormat, IndexOffset;
        public Viewport Viewport0;
    }

    public static void Save(nint c, ref Saved s)
    {
        var t = Table(c);
        fixed (Saved* p = &s)
        {
            ((delegate* unmanaged<nint, uint, nint*, nint*, void>)t[89])(c, 8, (nint*)p->Targets, &p->Depth);
            ((delegate* unmanaged<nint, nint*, float*, uint*, void>)t[91])(c, &p->Blend, p->BlendFactor, &p->BlendMask);
            ((delegate* unmanaged<nint, nint*, uint*, void>)t[92])(c, &p->DepthState, &p->StencilRef);
            ((delegate* unmanaged<nint, nint*, void>)t[94])(c, &p->Raster);
            p->ViewportCount = 1;
            ((delegate* unmanaged<nint, uint*, Viewport*, void>)t[95])(c, &p->ViewportCount, &p->Viewport0);
            uint none = 0;
            ((delegate* unmanaged<nint, nint*, nint*, uint*, void>)t[76])(c, &p->Vs, null, &none);
            none = 0;
            ((delegate* unmanaged<nint, nint*, nint*, uint*, void>)t[74])(c, &p->Ps, null, &none);
            none = 0;
            ((delegate* unmanaged<nint, nint*, nint*, uint*, void>)t[82])(c, &p->Gs, null, &none);
            none = 0;
            ((delegate* unmanaged<nint, nint*, nint*, uint*, void>)t[98])(c, &p->Hs, null, &none);
            none = 0;
            ((delegate* unmanaged<nint, nint*, nint*, uint*, void>)t[102])(c, &p->Ds, null, &none);
            ((delegate* unmanaged<nint, uint, uint, nint*, void>)t[73])(c, 0, 16, (nint*)p->PsViews);
            ((delegate* unmanaged<nint, uint, uint, nint*, void>)t[84])(c, 0, 16, (nint*)p->VsViews);
            ((delegate* unmanaged<nint, uint, uint, nint*, void>)t[75])(c, 0, 1, &p->Sampler);
            ((delegate* unmanaged<nint, uint, uint, nint*, void>)t[72])(c, 0, 2, (nint*)p->VsBuffers);
            ((delegate* unmanaged<nint, uint, uint, nint*, void>)t[77])(c, 0, 2, (nint*)p->PsBuffers);
            ((delegate* unmanaged<nint, nint*, void>)t[78])(c, &p->Layout);
            ((delegate* unmanaged<nint, uint*, void>)t[83])(c, &p->Topology);
            ((delegate* unmanaged<nint, uint, uint, nint*, uint*, uint*, void>)t[79])(c, 0, 1, &p->VertexBuffer, &p->Stride, &p->Offset);
            ((delegate* unmanaged<nint, nint*, uint*, uint*, void>)t[80])(c, &p->IndexBuffer, &p->IndexFormat, &p->IndexOffset);
        }
    }

    public static void Restore(nint c, ref Saved s)
    {
        var t = Table(c);
        fixed (Saved* p = &s)
        {
            var count = 0u;
            for (var i = 0u; i < 8; i++)
            {
                if (p->Targets[i] != 0)
                    count = i + 1;
            }

            ((delegate* unmanaged<nint, uint, nint*, nint, void>)t[33])(c, count, (nint*)p->Targets, p->Depth);
            ((delegate* unmanaged<nint, nint, float*, uint, void>)t[35])(c, p->Blend, p->BlendFactor, p->BlendMask);
            ((delegate* unmanaged<nint, nint, uint, void>)t[36])(c, p->DepthState, p->StencilRef);
            ((delegate* unmanaged<nint, nint, void>)t[43])(c, p->Raster);
            if (p->ViewportCount > 0)
                ((delegate* unmanaged<nint, uint, Viewport*, void>)t[44])(c, 1, &p->Viewport0);
            ((delegate* unmanaged<nint, nint, nint*, uint, void>)t[11])(c, p->Vs, null, 0);
            ((delegate* unmanaged<nint, nint, nint*, uint, void>)t[9])(c, p->Ps, null, 0);
            ((delegate* unmanaged<nint, nint, nint*, uint, void>)t[23])(c, p->Gs, null, 0);
            ((delegate* unmanaged<nint, nint, nint*, uint, void>)t[60])(c, p->Hs, null, 0);
            ((delegate* unmanaged<nint, nint, nint*, uint, void>)t[64])(c, p->Ds, null, 0);
            ((delegate* unmanaged<nint, uint, uint, nint*, void>)t[8])(c, 0, 16, (nint*)p->PsViews);
            ((delegate* unmanaged<nint, uint, uint, nint*, void>)t[25])(c, 0, 16, (nint*)p->VsViews);
            ((delegate* unmanaged<nint, uint, uint, nint*, void>)t[10])(c, 0, 1, &p->Sampler);
            ((delegate* unmanaged<nint, uint, uint, nint*, void>)t[7])(c, 0, 2, (nint*)p->VsBuffers);
            ((delegate* unmanaged<nint, uint, uint, nint*, void>)t[16])(c, 0, 2, (nint*)p->PsBuffers);
            ((delegate* unmanaged<nint, nint, void>)t[17])(c, p->Layout);
            ((delegate* unmanaged<nint, uint, void>)t[24])(c, p->Topology);
            ((delegate* unmanaged<nint, uint, uint, nint*, uint*, uint*, void>)t[18])(c, 0, 1, &p->VertexBuffer, &p->Stride, &p->Offset);
            ((delegate* unmanaged<nint, nint, uint, uint, void>)t[19])(c, p->IndexBuffer, p->IndexFormat, p->IndexOffset);

            // The getters each took a reference.
            for (var i = 0; i < 8; i++)
                Release((nint)p->Targets[i]);
            for (var i = 0; i < 16; i++)
            {
                Release((nint)p->PsViews[i]);
                Release((nint)p->VsViews[i]);
            }

            for (var i = 0; i < 2; i++)
            {
                Release((nint)p->VsBuffers[i]);
                Release((nint)p->PsBuffers[i]);
            }

            foreach (var o in (ReadOnlySpan<nint>)[p->Depth, p->Blend, p->DepthState, p->Raster, p->Vs, p->Ps, p->Gs, p->Hs, p->Ds, p->Layout, p->Sampler, p->VertexBuffer, p->IndexBuffer])
                Release(o);
        }

        s = default;
    }

    // ---- The shader compiler that comes with Windows ----

    [DllImport("d3dcompiler_47.dll", EntryPoint = "D3DCompile")]
    private static extern int D3DCompile(byte* source, nuint length, byte* name, nint defines, nint include, byte* entry, byte* target, uint flags, uint effectFlags,
        out nint code, out nint errors);

    /// <summary> Compiles one entry point of HLSL source into bytecode. </summary>
    public static byte[] Compile(string source, string entry, string target)
    {
        var src = System.Text.Encoding.UTF8.GetBytes(source);
        var e = System.Text.Encoding.ASCII.GetBytes(entry + "\0");
        var t = System.Text.Encoding.ASCII.GetBytes(target + "\0");
        var n = System.Text.Encoding.ASCII.GetBytes("entwine-fluid\0");
        int hr;
        nint code, errors;
        fixed (byte* ps = src, pe = e, pt = t, pn = n)
            hr = D3DCompile(ps, (nuint)src.Length, pn, 0, 0, pe, pt, 1u << 15, 0, out code, out errors);

        try
        {
            if (hr < 0 || code == 0)
            {
                var message = errors != 0 ? Marshal.PtrToStringAnsi((nint)BlobPointer(errors), (int)BlobSize(errors)) : string.Empty;
                throw new InvalidOperationException($"the shader {entry} did not compile (0x{hr:X8}): {message}");
            }

            var bytes = new byte[(int)BlobSize(code)];
            new ReadOnlySpan<byte>(BlobPointer(code), bytes.Length).CopyTo(bytes);
            return bytes;
        }
        finally
        {
            Release(code);
            Release(errors);
        }
    }

    private static void* BlobPointer(nint blob) => ((delegate* unmanaged<nint, void*>)Table(blob)[3])(blob);

    private static nuint BlobSize(nint blob) => ((delegate* unmanaged<nint, nuint>)Table(blob)[4])(blob);
}
