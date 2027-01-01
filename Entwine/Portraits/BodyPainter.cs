using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.DirectX.D3D11_BIND_FLAG;
using static TerraFX.Interop.DirectX.DXGI_FORMAT;

namespace Entwine.Portraits;

/// <summary> What a surface is painted with: pictures on the graphics card, each held for as long as this is there. In the order of the shader; 0 for none. </summary>
internal sealed class SurfacePaint : IDisposable
{
    public const int Views = KeptPaint.Views;

    public PaintKind Kind { get; init; }
    public Vector3 Tint { get; init; } = Vector3.One;

    /// <summary> The mask of its clothes tells where they lie in folds. </summary>
    public bool Shaded { get; init; }
    public int TableRows { get; init; }

    /// <summary> Normal, mask, index, diffuse, and the table of colours. </summary>
    public nint[] Held { get; } = new nint[Views];

    /// <summary> Takes a picture and holds it. </summary>
    public void Hold(int place, nint view)
    {
        if (view != 0)
            Marshal.AddRef(view);
        Held[place] = view;
    }

    public void Dispose()
    {
        for (var i = 0; i < Held.Length; i++)
        {
            if (Held[i] != 0)
                Marshal.Release(Held[i]);
            Held[i] = 0;
        }
    }
}

/// <summary> One of a picture, as they are at this moment: their shape and what it is painted with, in the order of its parts (null for left out), and where their bones are. </summary>
internal ref struct Painted
{
    public BodyBuffers Shape;
    public ReadOnlySpan<SurfacePaint?> Paints;
    public ReadOnlySpan<Vector4> Rows;
    public BodyColours Colours;

    /// <summary> The giver's or the receiver's colour: they stand in a light of it. And how much they are there, or else that colour. </summary>
    public Vector4 Role, Fade;

    /// <summary> Where that light is on the floor, and how wide it is; 0 for none. </summary>
    public Vector3 Floor;
    public float Wide;
}

/// <summary> A shape on the graphics card. </summary>
internal sealed unsafe class BodyBuffers : IDisposable
{
    internal ComPtr<ID3D11Buffer> Corners, Order;
    public BodyPart[] Parts { get; init; } = [];

    public void Dispose()
    {
        Corners.Dispose();
        Order.Dispose();
    }
}

/// <summary> A texture on its way back from the graphics card, in small. </summary>
internal sealed unsafe class PictureCopy : IDisposable
{
    internal ComPtr<ID3D11Texture2D> There;
    internal int Format, Wide, High, Sizes, Most;

    public void Dispose() => There.Dispose();
}

/// <summary> A picture that is painted again and again, and shown by the window. </summary>
internal sealed unsafe class BodyPicture : IDisposable
{
    internal ComPtr<ID3D11RenderTargetView> Into;
    internal ComPtr<ID3D11ShaderResourceView> View;
    public int Wide { get; internal set; }
    public int High { get; internal set; }
    public nint Handle => (nint)View.Get();

    public void Dispose()
    {
        Into.Dispose();
        View.Dispose();
    }
}

/// <summary> Paints people on the game's graphics card, beside the game's own drawing and without a trace in it: all is written down first and then played in one go, which puts back what was set.
/// Shapes may be brought there by any thread; painting is for the thread that draws the windows. </summary>
internal sealed unsafe class BodyPainter : IDisposable
{
    private const int MostBones = BodyShape.MostBones, Samples = 4;

    [StructLayout(LayoutKind.Sequential)]
    private struct Seen
    {
        public Vector4 Across, Up, Deep, Away, Eye;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Surface
    {
        public int Kind, HasDiffuse, HasIndex, TableRows;
        public Vector4 Tint;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Somebody
    {
        public Vector4 Role, Fade, Skin, Hair, Strands, Iris;
        public int Shadow, Times, Unused0, Unused1;
    }

    private ComPtr<ID3D11Device> device;
    private ComPtr<ID3D11DeviceContext> now, later;
    private ComPtr<ID3D11VertexShader> bodyCorners, wholeCorners;
    private ComPtr<ID3D11PixelShader> bodyPaint, wholePaint;
    private ComPtr<ID3D11InputLayout> layout;
    private ComPtr<ID3D11Buffer> seen, bones, surface, somebody;
    private ComPtr<ID3D11SamplerState> smooth, nearest;
    private ComPtr<ID3D11BlendState> solid, over;
    private ComPtr<ID3D11DepthStencilState> deep, behind, once, flat;
    private ComPtr<ID3D11RasterizerState> raster;

    /// <summary> Where people are drawn before it is made one picture. One for each size; the few sizes used last are kept. </summary>
    private sealed class Easel : IDisposable
    {
        public ComPtr<ID3D11RenderTargetView> Into;
        public ComPtr<ID3D11ShaderResourceView> View;
        public ComPtr<ID3D11DepthStencilView> Depth;
        public int Wide, High;

        /// <summary> When somebody was painted on it last, in milliseconds. </summary>
        public long UsedAt;

        public void Dispose()
        {
            Into.Dispose();
            View.Dispose();
            Depth.Dispose();
        }
    }

    private readonly List<Easel> easels = [];
    private const int MostEasels = 5;

    /// <summary> Milliseconds after which a size nobody painted at is let go of: each of them is large. </summary>
    private const long EaselRests = 10_000;
    private readonly BodyBuffers disc;
    private readonly SurfacePaint light = new() { Kind = PaintKind.Light };

    /// <summary> "given" is the graphics card's device as the game has it; "shader" gives one of the compiled ones by its name. Throws where the card does not do what is asked. </summary>
    public BodyPainter(nint given, Func<string, byte[]> shader)
    {
        try
        {
            // The painter is held in its place for all of this: the graphics card writes straight into its fields.
            fixed (Guid* id = &IID.IID_ID3D11Device)
            fixed (ID3D11Device** into = device)
            {
                Check(((IUnknown*)given)->QueryInterface(id, (void**)into));
                device.Get()->GetImmediateContext(now.GetAddressOf());
                Check(device.Get()->CreateDeferredContext(0, later.GetAddressOf()));

                var (corners, paint, wholes, whole) = (shader("body-corners"), shader("body-paint"), shader("whole-corners"), shader("whole-paint"));
                fixed (byte* code = corners)
                {
                    Check(device.Get()->CreateVertexShader(code, (nuint)corners.Length, null, bodyCorners.GetAddressOf()));
                    Layout(code, corners.Length);
                }

                fixed (byte* code = wholes)
                    Check(device.Get()->CreateVertexShader(code, (nuint)wholes.Length, null, wholeCorners.GetAddressOf()));
                fixed (byte* code = paint)
                    Check(device.Get()->CreatePixelShader(code, (nuint)paint.Length, null, bodyPaint.GetAddressOf()));
                fixed (byte* code = whole)
                    Check(device.Get()->CreatePixelShader(code, (nuint)whole.Length, null, wholePaint.GetAddressOf()));

                (seen, bones, surface, somebody) = (Numbers(sizeof(Seen)), Numbers(3 * MostBones * sizeof(Vector4)), Numbers(sizeof(Surface)), Numbers(sizeof(Somebody)));
                States();
            }

            disc = Upload(Disc());
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private static void Check(HRESULT result)
    {
        if (result.FAILED)
            throw new InvalidOperationException($"the graphics card said {(int)result:X8}");
    }

    /// <summary> Only with the painter held in its place, as <see cref="States"/>. </summary>
    private void Layout(byte* code, int length)
    {
        fixed (byte* at = "POSITION"u8, facing = "NORMAL"u8, uv = "TEXCOORD"u8, bone = "BLENDINDICES"u8, share = "BLENDWEIGHT"u8)
        {
            var parts = stackalloc D3D11_INPUT_ELEMENT_DESC[5];
            parts[0] = Part(at, DXGI_FORMAT_R32G32B32_FLOAT, 0);
            parts[1] = Part(facing, DXGI_FORMAT_R32G32B32_FLOAT, 12);
            parts[2] = Part(uv, DXGI_FORMAT_R32G32_FLOAT, 24);
            parts[3] = Part(bone, DXGI_FORMAT_R16G16B16A16_UINT, 32);
            parts[4] = Part(share, DXGI_FORMAT_R8G8B8A8_UNORM, 40);
            Check(device.Get()->CreateInputLayout(parts, 5, code, (nuint)length, layout.GetAddressOf()));
        }

        static D3D11_INPUT_ELEMENT_DESC Part(byte* name, DXGI_FORMAT format, uint offset) => new()
        {
            SemanticName = (sbyte*)name, Format = format, AlignedByteOffset = offset, InputSlotClass = D3D11_INPUT_CLASSIFICATION.D3D11_INPUT_PER_VERTEX_DATA,
        };
    }

    /// <summary> Numbers for the shaders, written anew each time. </summary>
    private ComPtr<ID3D11Buffer> Numbers(int size)
    {
        var what = new D3D11_BUFFER_DESC
        {
            ByteWidth = (uint)size, Usage = D3D11_USAGE.D3D11_USAGE_DYNAMIC, BindFlags = (uint)D3D11_BIND_CONSTANT_BUFFER,
            CPUAccessFlags = (uint)D3D11_CPU_ACCESS_FLAG.D3D11_CPU_ACCESS_WRITE,
        };
        ComPtr<ID3D11Buffer> made = default;
        Check(device.Get()->CreateBuffer(&what, null, made.GetAddressOf()));
        return made;
    }

    /// <summary> How things lie over each other and how textures are read. Only with the painter held in its place. </summary>
    private void States()
    {
        var sampler = new D3D11_SAMPLER_DESC
        {
            Filter = D3D11_FILTER.D3D11_FILTER_ANISOTROPIC, MaxAnisotropy = 4, MaxLOD = float.MaxValue, ComparisonFunc = D3D11_COMPARISON_FUNC.D3D11_COMPARISON_NEVER,
            AddressU = D3D11_TEXTURE_ADDRESS_MODE.D3D11_TEXTURE_ADDRESS_WRAP, AddressV = D3D11_TEXTURE_ADDRESS_MODE.D3D11_TEXTURE_ADDRESS_WRAP, AddressW = D3D11_TEXTURE_ADDRESS_MODE.D3D11_TEXTURE_ADDRESS_WRAP,
        };
        Check(device.Get()->CreateSamplerState(&sampler, smooth.GetAddressOf()));
        sampler.Filter = D3D11_FILTER.D3D11_FILTER_MIN_MAG_MIP_POINT;
        Check(device.Get()->CreateSamplerState(&sampler, nearest.GetAddressOf()));

        var blend = new D3D11_BLEND_DESC();
        blend.RenderTarget[0] = new D3D11_RENDER_TARGET_BLEND_DESC
        {
            RenderTargetWriteMask = 15, SrcBlend = D3D11_BLEND.D3D11_BLEND_ONE, DestBlend = D3D11_BLEND.D3D11_BLEND_ZERO, BlendOp = D3D11_BLEND_OP.D3D11_BLEND_OP_ADD,
            SrcBlendAlpha = D3D11_BLEND.D3D11_BLEND_ONE, DestBlendAlpha = D3D11_BLEND.D3D11_BLEND_ZERO, BlendOpAlpha = D3D11_BLEND_OP.D3D11_BLEND_OP_ADD,
        };
        Check(device.Get()->CreateBlendState(&blend, solid.GetAddressOf()));
        blend.RenderTarget[0].BlendEnable = true;
        (blend.RenderTarget[0].SrcBlend, blend.RenderTarget[0].DestBlend) = (D3D11_BLEND.D3D11_BLEND_SRC_ALPHA, D3D11_BLEND.D3D11_BLEND_INV_SRC_ALPHA);
        blend.RenderTarget[0].DestBlendAlpha = D3D11_BLEND.D3D11_BLEND_INV_SRC_ALPHA;
        Check(device.Get()->CreateBlendState(&blend, over.GetAddressOf()));

        var depth = new D3D11_DEPTH_STENCIL_DESC
        {
            DepthEnable = true, DepthWriteMask = D3D11_DEPTH_WRITE_MASK.D3D11_DEPTH_WRITE_MASK_ALL, DepthFunc = D3D11_COMPARISON_FUNC.D3D11_COMPARISON_LESS,
            StencilReadMask = 255, StencilWriteMask = 255,
        };
        depth.FrontFace = depth.BackFace = new D3D11_DEPTH_STENCILOP_DESC
        {
            StencilFunc = D3D11_COMPARISON_FUNC.D3D11_COMPARISON_EQUAL, StencilPassOp = D3D11_STENCIL_OP.D3D11_STENCIL_OP_INCR,
            StencilFailOp = D3D11_STENCIL_OP.D3D11_STENCIL_OP_KEEP, StencilDepthFailOp = D3D11_STENCIL_OP.D3D11_STENCIL_OP_KEEP,
        };
        Check(device.Get()->CreateDepthStencilState(&depth, deep.GetAddressOf()));
        depth.DepthEnable = false;
        Check(device.Get()->CreateDepthStencilState(&depth, flat.GetAddressOf()));

        // A shadow is only so dark, however much of somebody is over it.
        depth.StencilEnable = true;
        Check(device.Get()->CreateDepthStencilState(&depth, once.GetAddressOf()));

        // And what is seen through lies over a spot only once, though it may fold over itself there: each part of it has a number of its own.
        (depth.DepthEnable, depth.DepthWriteMask) = (true, D3D11_DEPTH_WRITE_MASK.D3D11_DEPTH_WRITE_MASK_ZERO);
        depth.FrontFace.StencilFunc = depth.BackFace.StencilFunc = D3D11_COMPARISON_FUNC.D3D11_COMPARISON_NOT_EQUAL;
        depth.FrontFace.StencilPassOp = depth.BackFace.StencilPassOp = D3D11_STENCIL_OP.D3D11_STENCIL_OP_REPLACE;
        Check(device.Get()->CreateDepthStencilState(&depth, behind.GetAddressOf()));
        var sides = new D3D11_RASTERIZER_DESC { FillMode = D3D11_FILL_MODE.D3D11_FILL_SOLID, CullMode = D3D11_CULL_MODE.D3D11_CULL_NONE, DepthClipEnable = true, MultisampleEnable = true };
        Check(device.Get()->CreateRasterizerState(&sides, raster.GetAddressOf()));
    }

    /// <summary> A round place on the floor, a metre across each way, that knows how far out each corner is. </summary>
    private static BodyShape Disc()
    {
        const int around = 32;
        var (corners, order) = (new BodyCorner[around + 1], new int[3 * around]);
        corners[0] = new BodyCorner { Facing = Vector3.UnitY, Share0 = 255 };
        for (var i = 0; i < around; i++)
        {
            var (sin, cos) = MathF.SinCos(MathF.Tau * i / around);
            corners[i + 1] = new BodyCorner { At = new Vector3(cos, 0f, sin), Facing = Vector3.UnitY, Uv = Vector2.UnitX, Share0 = 255 };
            (order[3 * i], order[3 * i + 1], order[3 * i + 2]) = (0, i + 1, (i + 1) % around + 1);
        }

        return new BodyShape { Corners = corners, Order = order, Parts = [new BodyPart(0, order.Length, 0, 0, "")], Bones = [""], OnHead = [false] };
    }

    private readonly object ends = new();

    /// <summary> Brings a shape to the graphics card. By any thread; throws when everything was let go of meanwhile. </summary>
    public BodyBuffers Upload(BodyShape shape)
    {
        lock (ends)
            return Bring(shape);
    }

    private BodyBuffers Bring(BodyShape shape)
    {
        ObjectDisposedException.ThrowIf(device.Get() == null, this);
        var made = new BodyBuffers { Parts = shape.Parts };
        try
        {
            fixed (BodyCorner* corners = shape.Corners)
            fixed (int* order = shape.Order)
            {
                Still(corners, shape.Corners.Length * sizeof(BodyCorner), D3D11_BIND_VERTEX_BUFFER, ref made.Corners);
                Still(order, shape.Order.Length * sizeof(int), D3D11_BIND_INDEX_BUFFER, ref made.Order);
            }

            return made;
        }
        catch
        {
            // The first may be there already when the second fails.
            made.Dispose();
            throw;
        }
    }

    private void Still(void* from, int size, D3D11_BIND_FLAG use, ref ComPtr<ID3D11Buffer> into)
    {
        var what = new D3D11_BUFFER_DESC { ByteWidth = (uint)size, Usage = D3D11_USAGE.D3D11_USAGE_IMMUTABLE, BindFlags = (uint)use };
        var data = new D3D11_SUBRESOURCE_DATA { pSysMem = from };

        // Held in its place meanwhile, as everywhere that the card writes into a field: a bare address is wrong once the memory is tidied.
        fixed (ID3D11Buffer** to = into)
            Check(device.Get()->CreateBuffer(&what, &data, to));
    }

    // ---- textures to keep ----

    /// <summary> Has the graphics card copy a texture, no larger than this each way. Null for one of a kind that is not kept. For the thread that paints. </summary>
    public PictureCopy? Copy(nint view, int most)
    {
        D3D11_SHADER_RESOURCE_VIEW_DESC seen;
        ((ID3D11ShaderResourceView*)view)->GetDesc(&seen);
        if (seen.ViewDimension != D3D_SRV_DIMENSION.D3D11_SRV_DIMENSION_TEXTURE2D || RowOf((int)seen.Format, 4) == null)
            return null;

        using ComPtr<ID3D11Resource> from = default;
        ((ID3D11ShaderResourceView*)view)->GetResource(from.GetAddressOf());
        D3D11_TEXTURE2D_DESC what;
        ((ID3D11Texture2D*)from.Get())->GetDesc(&what);
        var (wide, high, sizes) = ((int)what.Width, (int)what.Height, (int)what.MipLevels);

        // The largest that is small enough, and can be the largest of a texture of its own.
        var first = (int)seen.Texture2D.MostDetailedMip;
        while (first + 1 < sizes && Math.Max(wide >> first, high >> first) > most && ((wide >> first + 1) % 4 | (high >> first + 1) % 4) == 0)
            first++;
        if (what.SampleDesc.Count != 1 || Math.Max(wide >> first, high >> first) > 2048)
            return null;

        what.Width = (uint)(wide >> first);
        what.Height = (uint)(high >> first);
        what.MipLevels = (uint)(sizes - first);
        (what.ArraySize, what.Usage, what.BindFlags, what.MiscFlags) = (1, D3D11_USAGE.D3D11_USAGE_STAGING, 0, 0);
        what.CPUAccessFlags = (uint)D3D11_CPU_ACCESS_FLAG.D3D11_CPU_ACCESS_READ;
        var copy = new PictureCopy { Format = (int)seen.Format, Wide = (int)what.Width, High = (int)what.Height, Sizes = sizes - first, Most = most };
        fixed (ID3D11Texture2D** to = copy.There)
            Check(device.Get()->CreateTexture2D(&what, null, to));
        for (var k = 0; k < copy.Sizes; k++)
            now.Get()->CopySubresourceRegion((ID3D11Resource*)copy.There.Get(), (uint)k, 0, 0, 0, from.Get(), (uint)(first + k), null);
        return copy;
    }

    /// <summary> The copy's bytes; null while the graphics card is not done with it. For the thread that paints. </summary>
    public KeptPicture? Read(PictureCopy copy)
    {
        var sizes = new byte[copy.Sizes][];
        var there = (ID3D11Resource*)copy.There.Get();
        for (var k = 0; k < sizes.Length; k++)
        {
            D3D11_MAPPED_SUBRESOURCE room;
            var result = now.Get()->Map(there, (uint)k, D3D11_MAP.D3D11_MAP_READ, (uint)D3D11_MAP_FLAG.D3D11_MAP_FLAG_DO_NOT_WAIT, &room);
            if (result == StillAtIt)
                return null;
            Check(result);
            var (row, rows) = RowOf(copy.Format, Math.Max(1, copy.Wide >> k), Math.Max(1, copy.High >> k))!.Value;
            sizes[k] = new byte[row * rows];
            for (var y = 0; y < rows; y++)
                new ReadOnlySpan<byte>((byte*)room.pData + y * room.RowPitch, row).CopyTo(sizes[k].AsSpan(y * row));
            now.Get()->Unmap(there, (uint)k);
        }

        var kept = new KeptPicture(copy.Format, copy.Wide, copy.High, sizes);
        return sizes.Length == 1 && copy.Most < Math.Max(copy.Wide, copy.High) && RowOf(copy.Format, 1, 1) is (4, 1) ? kept.Smaller(copy.Most) : kept;
    }

    private const int StillAtIt = unchecked((int)0x887A000A);

    /// <summary> Brings a kept texture to the graphics card; whoever asks for it lets go of it with Marshal.Release. By any thread. </summary>
    public nint Picture(KeptPicture kept)
    {
        lock (ends)
        {
            ObjectDisposedException.ThrowIf(device.Get() == null, this);
            var data = stackalloc D3D11_SUBRESOURCE_DATA[16];
            var held = new GCHandle[kept.Sizes.Length];
            try
            {
                for (var k = 0; k < held.Length; k++)
                {
                    if (RowOf(kept.Format, Math.Max(1, kept.Wide >> k), Math.Max(1, kept.High >> k)) is not var (row, rows) || kept.Sizes[k].Length != row * rows)
                        throw new InvalidDataException("a kept texture of another size than it says");
                    held[k] = GCHandle.Alloc(kept.Sizes[k], GCHandleType.Pinned);
                    data[k] = new D3D11_SUBRESOURCE_DATA { pSysMem = (void*)held[k].AddrOfPinnedObject(), SysMemPitch = (uint)row };
                }

                var what = new D3D11_TEXTURE2D_DESC
                {
                    Width = (uint)kept.Wide, Height = (uint)kept.High, MipLevels = (uint)held.Length, ArraySize = 1, Format = (DXGI_FORMAT)kept.Format, SampleDesc = new DXGI_SAMPLE_DESC(1, 0),
                    Usage = D3D11_USAGE.D3D11_USAGE_IMMUTABLE, BindFlags = (uint)D3D11_BIND_SHADER_RESOURCE,
                };
                using ComPtr<ID3D11Texture2D> made = default;
                Check(device.Get()->CreateTexture2D(&what, data, made.GetAddressOf()));
                ID3D11ShaderResourceView* view;
                Check(device.Get()->CreateShaderResourceView((ID3D11Resource*)made.Get(), null, &view));
                return (nint)view;
            }
            finally
            {
                foreach (var one in held)
                {
                    if (one.IsAllocated)
                        one.Free();
                }
            }
        }
    }

    /// <summary> How many bytes a row of a texture has, and how many rows there are: the packed kinds have one for four lines. Null for a kind that is not kept. </summary>
    private static (int Row, int Rows)? RowOf(int format, int wide, int high = 4) => (DXGI_FORMAT)format switch
    {
        DXGI_FORMAT_BC1_UNORM or DXGI_FORMAT_BC1_UNORM_SRGB or DXGI_FORMAT_BC4_UNORM => ((wide + 3) / 4 * 8, (high + 3) / 4),
        DXGI_FORMAT_BC2_UNORM or DXGI_FORMAT_BC2_UNORM_SRGB or DXGI_FORMAT_BC3_UNORM or DXGI_FORMAT_BC3_UNORM_SRGB or DXGI_FORMAT_BC5_UNORM or DXGI_FORMAT_BC7_UNORM or DXGI_FORMAT_BC7_UNORM_SRGB
            => ((wide + 3) / 4 * 16, (high + 3) / 4),
        DXGI_FORMAT_R8G8B8A8_UNORM or DXGI_FORMAT_R8G8B8A8_UNORM_SRGB or DXGI_FORMAT_B8G8R8A8_UNORM or DXGI_FORMAT_B8G8R8A8_UNORM_SRGB or DXGI_FORMAT_B8G8R8X8_UNORM => (wide * 4, high),
        DXGI_FORMAT_R16G16B16A16_FLOAT => (wide * 8, high),
        DXGI_FORMAT_R32G32B32A32_FLOAT => (wide * 16, high),
        DXGI_FORMAT_B4G4R4A4_UNORM or DXGI_FORMAT_B5G5R5A1_UNORM or DXGI_FORMAT_R8G8_UNORM => (wide * 2, high),
        DXGI_FORMAT_R8_UNORM or DXGI_FORMAT_A8_UNORM => (wide, high),
        _ => null,
    };

    // ---- painting ----

    /// <summary> Starts a picture of this size in pixels, seen from here. Then <see cref="Shades"/>, <see cref="Stands"/> and <see cref="Thin"/> for each who is in it, and <see
    /// cref="Done"/>. </summary>
    public void Begin(BodyPicture picture, int wide, int high, in BodyCamera camera)
    {
        if (picture.Wide != wide || picture.High != high)
            Size(picture, wide, high);
        (times, thin) = (Math.Max(wide, high) <= Fine ? 2 : 1, 0);
        var easel = EaselFor(wide * times, high * times);
        var on = later.Get();
        painting = (picture, easel);
        var clear = stackalloc float[4];
        on->ClearRenderTargetView(easel.Into.Get(), clear);
        on->ClearDepthStencilView(easel.Depth.Get(), (uint)(D3D11_CLEAR_FLAG.D3D11_CLEAR_DEPTH | D3D11_CLEAR_FLAG.D3D11_CLEAR_STENCIL), 1f, 0);
        var into = easel.Into.Get();
        on->OMSetRenderTargets(1, &into, easel.Depth.Get());
        var port = new D3D11_VIEWPORT { Width = wide * times, Height = high * times, MaxDepth = 1f };
        on->RSSetViewports(1, &port);
        on->RSSetState(raster.Get());
        on->IASetInputLayout(layout.Get());
        on->IASetPrimitiveTopology(D3D_PRIMITIVE_TOPOLOGY.D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
        on->VSSetShader(bodyCorners.Get(), null, 0);
        on->PSSetShader(bodyPaint.Get(), null, 0);
        var numbers = stackalloc ID3D11Buffer*[4] { seen.Get(), bones.Get(), surface.Get(), somebody.Get() };
        on->VSSetConstantBuffers(0, 4, numbers);
        on->PSSetConstantBuffers(0, 4, numbers);
        var samplers = stackalloc ID3D11SamplerState*[2] { smooth.Get(), nearest.Get() };
        on->PSSetSamplers(0, 2, samplers);
        Write(seen, See(camera, wide, high));
    }

    private (BodyPicture To, Easel On) painting;

    /// <summary> Pictures up to this size in pixels are drawn twice as large each way, which makes them smooth. </summary>
    private const int Fine = 640;
    private int times = 1;

    /// <summary> How many parts of this picture are seen through so far. </summary>
    private int thin;

    /// <summary> What takes a place in the world to its pixel: a metre that is so many pixels at a metre's distance. </summary>
    private static Seen See(in BodyCamera camera, int wide, int high)
    {
        var eye = camera.LooksAt + camera.Back * camera.Far;
        Vector4 Along(Vector3 way) => new(way, -Vector3.Dot(way, eye));
        var (right, up, away) = (Along(camera.Right), Along(camera.Up), Along(-camera.Back));
        const float near = 0.1f, far = 40f;
        return new Seen
        {
            Across = right * (2f * camera.Focal / wide) + away * (2f * camera.Middle.X / wide - 1f),
            Up = up * (2f * camera.Focal / high) + away * (1f - 2f * camera.Middle.Y / high),
            Deep = (away - new Vector4(0f, 0f, 0f, near)) * (far / (far - near)),
            Away = away,
            Eye = new Vector4(eye, camera.Floor),
        };
    }

    /// <summary> The light somebody stands in and their shadow: for everybody of a picture before anybody stands there. </summary>
    public void Shades(in Painted one)
    {
        var on = later.Get();
        on->OMSetBlendState(over.Get(), null, uint.MaxValue);
        if (one.Wide > 0f)
        {
            on->OMSetDepthStencilState(flat.Get(), 0);
            Write(somebody, Of(one, false));
            ReadOnlySpan<Vector4> rows = [new(one.Wide, 0f, 0f, one.Floor.X), new(0f, one.Wide, 0f, one.Floor.Y), new(0f, 0f, one.Wide, one.Floor.Z)];
            Write(bones, rows);
            Draw(disc, [light]);
        }

        on->OMSetDepthStencilState(once.Get(), 0);
        Write(somebody, Of(one, true));
        Write(bones, one.Rows);
        Draw(one.Shape, one.Paints, Layer.Shadow);
    }

    /// <summary> And themselves. </summary>
    public void Stands(in Painted one)
    {
        var on = later.Get();
        on->OMSetBlendState(solid.Get(), null, uint.MaxValue);
        on->OMSetDepthStencilState(deep.Get(), 0);
        Write(somebody, Of(one, false));
        Write(bones, one.Rows);
        Draw(one.Shape, one.Paints);
    }

    /// <summary> What of them is seen through: once everybody of the picture stands there, as it lets see whoever is behind it. </summary>
    public void Thin(in Painted one)
    {
        if (!HasSheer(one.Paints))
            return;

        var on = later.Get();
        on->OMSetBlendState(over.Get(), null, uint.MaxValue);
        Write(somebody, Of(one, false));
        Write(bones, one.Rows);
        Draw(one.Shape, one.Paints, Layer.Thin);
    }

    private static bool HasSheer(ReadOnlySpan<SurfacePaint?> paints)
    {
        foreach (var paint in paints)
        {
            if (paint is { Kind: PaintKind.Sheer })
                return true;
        }

        return false;
    }

    private static Somebody Of(in Painted one, bool shadow) => new()
    {
        Role = one.Role, Fade = one.Fade, Skin = new Vector4(one.Colours.Skin, 1f), Hair = new Vector4(one.Colours.Hair, 1f), Strands = new Vector4(one.Colours.Strands, 1f),
        Iris = new Vector4(one.Colours.Iris, 1f), Shadow = shadow ? 1 : 0,
    };

    /// <summary> What of somebody is painted: their shadow, all that is solid, or what is seen through. </summary>
    private enum Layer
    {
        Shadow,
        Solid,
        Thin,
    }

    /// <summary> For the shader: clothes that let see through them, where they are solid all the same. </summary>
    private const int SheerSolid = 9;

    private void Draw(BodyBuffers shape, ReadOnlySpan<SurfacePaint?> paints, Layer layer = Layer.Solid)
    {
        var on = later.Get();
        var corners = shape.Corners.Get();
        var (stride, offset) = ((uint)sizeof(BodyCorner), 0u);
        on->IASetVertexBuffers(0, 1, &corners, &stride, &offset);
        on->IASetIndexBuffer(shape.Order.Get(), DXGI_FORMAT_R32_UINT, 0);
        var views = stackalloc ID3D11ShaderResourceView*[SurfacePaint.Views];
        for (var p = 0; p < shape.Parts.Length && p < paints.Length; p++)
        {
            if (paints[p] is not { Kind: not PaintKind.Hidden } paint || layer == Layer.Thin && paint.Kind != PaintKind.Sheer)
                continue;

            // The shadows have the first numbers.
            if (layer == Layer.Thin)
                on->OMSetDepthStencilState(behind.Get(), (uint)(2 + thin++ % 250));

            // A shadow has no colours.
            if (layer != Layer.Shadow)
            {
                Write(surface, new Surface
                {
                    Kind = paint.Kind == PaintKind.Sheer && layer == Layer.Solid ? SheerSolid : (int)paint.Kind, HasDiffuse = paint.Held[3] != 0 ? 1 : 0, HasIndex = paint.Held[2] != 0 ? 1 : 0, TableRows = paint.Held[4] != 0 ? paint.TableRows : 0,
                    Tint = new Vector4(paint.Tint, paint.Shaded ? 1f : 0f),
                });
                for (var i = 0; i < SurfacePaint.Views; i++)
                    views[i] = (ID3D11ShaderResourceView*)paint.Held[i];
                on->PSSetShaderResources(0, SurfacePaint.Views, views);
            }

            on->DrawIndexed((uint)shape.Parts[p].Count, (uint)shape.Parts[p].First, 0);
        }
    }

    /// <summary> Makes one picture of it and has the graphics card do all that was written down. </summary>
    public void Done()
    {
        var on = later.Get();
        var into = painting.To.Into.Get();
        on->OMSetRenderTargets(1, &into, null);
        on->OMSetBlendState(solid.Get(), null, uint.MaxValue);
        on->OMSetDepthStencilState(flat.Get(), 0);
        var port = new D3D11_VIEWPORT { Width = painting.To.Wide, Height = painting.To.High, MaxDepth = 1f };
        on->RSSetViewports(1, &port);
        Write(somebody, new Somebody { Times = times });
        on->IASetInputLayout(null);
        on->VSSetShader(wholeCorners.Get(), null, 0);
        on->PSSetShader(wholePaint.Get(), null, 0);
        var drawn = painting.On.View.Get();
        on->PSSetShaderResources(0, 1, &drawn);
        on->Draw(3, 0);
        painting = default;

        using ComPtr<ID3D11CommandList> list = default;
        Check(on->FinishCommandList(false, list.GetAddressOf()));
        now.Get()->ExecuteCommandList(list.Get(), true);
    }

    /// <summary> Lets go of a picture that was begun and went wrong. </summary>
    public void Drop()
    {
        painting = default;
        using ComPtr<ID3D11CommandList> list = default;
        later.Get()->FinishCommandList(false, list.GetAddressOf());
    }

    private void Write<T>(in ComPtr<ID3D11Buffer> into, T value) where T : unmanaged => Write(into, new ReadOnlySpan<T>(&value, 1));

    private void Write<T>(in ComPtr<ID3D11Buffer> into, ReadOnlySpan<T> values) where T : unmanaged
    {
        D3D11_MAPPED_SUBRESOURCE room;
        Check(later.Get()->Map((ID3D11Resource*)into.Get(), 0, D3D11_MAP.D3D11_MAP_WRITE_DISCARD, 0, &room));
        values.CopyTo(new Span<T>(room.pData, values.Length));
        later.Get()->Unmap((ID3D11Resource*)into.Get(), 0);
    }

    private void Size(BodyPicture picture, int wide, int high)
    {
        picture.Dispose();
        using var made = Canvas(wide, high, DXGI_FORMAT_R8G8B8A8_UNORM, 1, D3D11_BIND_RENDER_TARGET | D3D11_BIND_SHADER_RESOURCE);
        fixed (ID3D11RenderTargetView** into = picture.Into)
        fixed (ID3D11ShaderResourceView** view = picture.View)
        {
            Check(device.Get()->CreateRenderTargetView((ID3D11Resource*)made.Get(), null, into));
            Check(device.Get()->CreateShaderResourceView((ID3D11Resource*)made.Get(), null, view));
        }

        (picture.Wide, picture.High) = (wide, high);
    }

    private Easel EaselFor(int wide, int high)
    {
        // The one used last stands last, so the first is the one that is missed least.
        for (var i = easels.Count - 1; i >= 0; i--)
        {
            if (easels[i] is not { } known || known.Wide != wide || known.High != high)
                continue;
            if (i < easels.Count - 1)
            {
                easels.RemoveAt(i);
                easels.Add(known);
            }

            known.UsedAt = Environment.TickCount64;
            return known;
        }

        if (easels.Count >= MostEasels)
        {
            easels[0].Dispose();
            easels.RemoveAt(0);
        }

        var made = new Easel { Wide = wide, High = high, UsedAt = Environment.TickCount64 };
        easels.Add(made);
        using var colours = Canvas(wide, high, DXGI_FORMAT_R8G8B8A8_UNORM, Samples, D3D11_BIND_RENDER_TARGET | D3D11_BIND_SHADER_RESOURCE);
        using var depths = Canvas(wide, high, DXGI_FORMAT_D24_UNORM_S8_UINT, Samples, D3D11_BIND_DEPTH_STENCIL);
        fixed (ID3D11RenderTargetView** into = made.Into)
        fixed (ID3D11ShaderResourceView** view = made.View)
        fixed (ID3D11DepthStencilView** depth = made.Depth)
        {
            Check(device.Get()->CreateRenderTargetView((ID3D11Resource*)colours.Get(), null, into));
            Check(device.Get()->CreateShaderResourceView((ID3D11Resource*)colours.Get(), null, view));
            Check(device.Get()->CreateDepthStencilView((ID3D11Resource*)depths.Get(), null, depth));
        }

        return made;
    }

    /// <summary> Lets go of the sizes nobody painted at for a while. For the thread that paints. </summary>
    public void Tidy()
    {
        var now = Environment.TickCount64;
        for (var i = easels.Count - 1; i >= 0; i--)
        {
            if (now - easels[i].UsedAt < EaselRests)
                continue;
            easels[i].Dispose();
            easels.RemoveAt(i);
        }
    }

    private ComPtr<ID3D11Texture2D> Canvas(int wide, int high, DXGI_FORMAT format, int samples, D3D11_BIND_FLAG use)
    {
        var what = new D3D11_TEXTURE2D_DESC
        {
            Width = (uint)wide, Height = (uint)high, MipLevels = 1, ArraySize = 1, Format = format, SampleDesc = new DXGI_SAMPLE_DESC((uint)samples, 0), BindFlags = (uint)use,
        };
        ComPtr<ID3D11Texture2D> made = default;
        Check(device.Get()->CreateTexture2D(&what, null, made.GetAddressOf()));
        return made;
    }

    public void Dispose()
    {
        lock (ends)
            LetGo();
    }

    private void LetGo()
    {
        disc?.Dispose();
        foreach (var easel in easels)
            easel.Dispose();
        easels.Clear();
        bodyCorners.Dispose();
        wholeCorners.Dispose();
        bodyPaint.Dispose();
        wholePaint.Dispose();
        layout.Dispose();
        seen.Dispose();
        bones.Dispose();
        surface.Dispose();
        somebody.Dispose();
        smooth.Dispose();
        nearest.Dispose();
        solid.Dispose();
        over.Dispose();
        deep.Dispose();
        behind.Dispose();
        once.Dispose();
        flat.Dispose();
        raster.Dispose();
        later.Dispose();
        now.Dispose();
        device.Dispose();
    }
}
