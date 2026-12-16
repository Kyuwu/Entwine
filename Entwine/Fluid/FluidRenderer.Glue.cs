using System;
using System.Numerics;

namespace Entwine.Fluid;

internal sealed unsafe partial class FluidRenderer
{
    /// <summary> How the cum is drawn: as a liquid (a film on skin, drops and strings in the air), or as glue models (one thick surface in 3D). </summary>
    public enum Styles
    {
        Liquid,
        Glue,
    }

    public Styles Style { get; set; }

    /// <summary>
    /// Glue models: the strength of the blobs together at which the glue's surface stands (a lone blob then shows at its drop's own size), and how quickly
    /// the glue turns milky per metre of it the view goes through (half a millimetre lets about two thirds of the skin through, two millimetres a sixth).
    /// </summary>
    public const float GlueIso = 0.3f, GlueMilky = 900f;

    private const int Tile = 16, ShiftsAcross = 128;

    private nint gluePs, snapAllPs, shiftTex, shiftRtv, shiftSrv;
    private nint tilesBuffer, tilesView, itemsBuffer, itemsView;
    private int tilesCapacity, itemsCapacity, tilesAcross;
    private uint[] tileCounts = [], tileStarts = [], tileFill = [], tileMark = [], items = [];
    private (int X0, int Y0, int X1, int Y1)[] spans = [];
    private float[] nearness = [];
    private int[] order = [];
    private int shiftRows;

    /// <summary> How many entries the tiles' lists may hold together. </summary>
    private const long GlueItemsMost = 4_000_000;

    // For the log: on how many frames the tiles' lists were cut short to fit, and in how many tiles at most.
    private int cutFrames, cutTilesMost;

    private void StartGlue()
    {
        var source = FluidShaders.Source;
        gluePs = D3D.CreatePixelShader(device, D3D.Compile(source, "GluePS", "ps_5_0"));
        snapAllPs = D3D.CreatePixelShader(device, D3D.Compile(source, "SnapAllPS", "ps_5_0"));
    }

    /// <summary> Room for every piece's move onto the surface drawn: a row of the texture to each <see cref="ShiftsAcross"/> pieces, grown as needed. </summary>
    private void ShiftRoom(int pieces)
    {
        var rows = Math.Max(1, (pieces + ShiftsAcross - 1) / ShiftsAcross);
        if (rows <= shiftRows)
            return;

        D3D.ReleaseAll([shiftSrv, shiftRtv, shiftTex]);
        (shiftSrv, shiftRtv, shiftTex) = (0, 0, 0);
        shiftRows = Math.Max(rows, Math.Max(shiftRows * 2, 16));
        shiftTex = D3D.CreateTexture2D(device, new D3D.Texture2DDesc
        {
            Width = ShiftsAcross, Height = (uint)shiftRows, MipLevels = 1, ArraySize = 1, Format = D3D.FormatRgba32Float, SampleCount = 1, Usage = D3D.UsageDefault,
            BindFlags = D3D.BindRenderTarget | D3D.BindShaderResource,
        });
        shiftRtv = D3D.CreateRenderTargetView(device, shiftTex, null);
        shiftSrv = D3D.CreateShaderResourceView(device, shiftTex, null);
    }

    private void ReleaseGlue()
    {
        D3D.ReleaseAll([gluePs, snapAllPs, shiftSrv, shiftRtv, shiftTex, tilesView, tilesBuffer, itemsView, itemsBuffer]);
        (gluePs, snapAllPs, shiftSrv, shiftRtv, shiftTex, tilesView, tilesBuffer, itemsView, itemsBuffer) = (0, 0, 0, 0, 0, 0, 0, 0, 0);
        (tilesCapacity, itemsCapacity, shiftRows) = (0, 0, 0);
    }

    /// <summary>
    /// For each tile of 16 by 16 pixels, the pieces whose reach may show in it, handed to the graphics card. The graphics card draws with whichever camera
    /// fits the scene's depth (this frame's readings, the frame before's, or the one kept with an older depth), so a piece goes in the tiles it shows in
    /// under each of them. A landed piece is moved along the view onto the surface the game drew, which leaves where it shows on the picture as it was but
    /// can bring it nearer: its reach is counted as if it were. Each tile's list starts with the pieces nearest the camera.
    /// </summary>
    private void Bin(ReadOnlySpan<FluidPiece> pieces, ReadOnlySpan<Cam> cameras)
    {
        tilesAcross = (int)((width + Tile - 1) / Tile);
        var tilesDown = (int)((height + Tile - 1) / Tile);
        var tiles = tilesAcross * tilesDown;
        if (tileCounts.Length < tiles)
            (tileCounts, tileStarts, tileFill, tileMark) = (new uint[tiles], new uint[tiles], new uint[tiles], new uint[tiles]);
        Array.Clear(tileCounts, 0, tiles);
        Array.Clear(tileMark, 0, tiles);

        var across = cameras.Length;
        if (spans.Length < pieces.Length * across)
            spans = new (int, int, int, int)[Math.Max(pieces.Length * across, spans.Length * 2)];

        if (order.Length < pieces.Length)
            (order, nearness) = (new int[Math.Max(pieces.Length, order.Length * 2)], new float[Math.Max(pieces.Length, order.Length * 2)]);
        var eye = new Vector3(cameras[0].Eye.X, cameras[0].Eye.Y, cameras[0].Eye.Z);
        for (var i = 0; i < pieces.Length; i++)
        {
            ref readonly var p = ref pieces[i];
            var a = new Vector3(p.A.X, p.A.Y, p.A.Z);
            var b = new Vector3(p.B.X, p.B.Y, p.B.Z);
            var mid = (a + b) * 0.5f;
            var reach = Vector3.Distance(a, b) * 0.5f + MathF.Max(p.A.W, p.B.W) * 1.25f;
            (order[i], nearness[i]) = (i, Vector3.Distance(mid, eye) - reach);
            var mark = (uint)i * 2 + 1;
            for (var k = 0; k < across; k++)
            {
                var span = Span(cameras[k], mid, reach, p.Moves, tilesDown);
                spans[i * across + k] = span;
                for (var y = span.Y0; y <= span.Y1; y++)
                for (var x = span.X0; x <= span.X1; x++)
                {
                    var t = y * tilesAcross + x;
                    if (tileMark[t] == mark)
                        continue;

                    tileMark[t] = mark;
                    tileCounts[t]++;
                }
            }
        }

        // Every piece a tile may show, while they fit; when they do not (a camera close to a lot of cum puts nearly every piece in every tile), each tile
        // keeps as many as fit of its nearest, the lists being filled nearest first. The graphics card takes the first few the view of each pixel goes
        // through, so the nearest too.
        var (total, longest) = (0L, 0u);
        for (var t = 0; t < tiles; t++)
            (total, longest) = (total + tileCounts[t], Math.Max(longest, tileCounts[t]));
        var most = uint.MaxValue;
        if (total > GlueItemsMost)
        {
            var (lo, hi) = (1u, longest);
            while (lo < hi)
            {
                var mid = lo + (hi - lo + 1) / 2;
                var sum = 0L;
                for (var t = 0; t < tiles; t++)
                    sum += Math.Min(tileCounts[t], mid);
                if (sum <= GlueItemsMost)
                    lo = mid;
                else
                    hi = mid - 1;
            }

            most = lo;
            var cut = 0;
            for (var t = 0; t < tiles; t++)
                cut += tileCounts[t] > most ? 1 : 0;
            (cutFrames, cutTilesMost) = (cutFrames + 1, Math.Max(cutTilesMost, cut));
        }

        var start = 0u;
        for (var t = 0; t < tiles; t++)
        {
            (tileStarts[t], tileFill[t]) = (start, start);
            start += Math.Min(tileCounts[t], most);
        }

        var count = (int)start;
        if (items.Length < count)
            items = new uint[Math.Max(count, items.Length * 2)];
        Array.Sort(nearness, order, 0, pieces.Length);
        for (var o = 0; o < pieces.Length; o++)
        {
            var i = order[o];
            var mark = (uint)i * 2 + 2;
            for (var k = 0; k < across; k++)
            {
                var (sx0, sy0, sx1, sy1) = spans[i * across + k];
                for (var y = sy0; y <= sy1; y++)
                for (var x = sx0; x <= sx1; x++)
                {
                    var t = y * tilesAcross + x;
                    if (tileMark[t] == mark)
                        continue;

                    tileMark[t] = mark;
                    if (tileFill[t] - tileStarts[t] < most)
                        items[tileFill[t]++] = (uint)i;
                }
            }
        }

        // To the graphics card: per tile where its list starts and how long it is, then the lists.
        if (tiles > tilesCapacity)
        {
            D3D.ReleaseAll([tilesView, tilesBuffer]);
            tilesCapacity = Math.Max(tiles, tilesCapacity * 2);
            (tilesBuffer, tilesView) = StructuredBuffer(tilesCapacity, 8);
        }

        if (Math.Max(count, 1) > itemsCapacity)
        {
            D3D.ReleaseAll([itemsView, itemsBuffer]);
            itemsCapacity = Math.Max(Math.Max(count, 1), itemsCapacity * 2);
            (itemsBuffer, itemsView) = StructuredBuffer(itemsCapacity, 4);
        }

        var mapped = (uint*)D3D.Map(context, tilesBuffer);
        if (mapped == null)
            throw new InvalidOperationException("the glue's tiles could not be handed to the graphics card");
        for (var t = 0; t < tiles; t++)
            (mapped[t * 2], mapped[t * 2 + 1]) = (tileStarts[t], tileFill[t] - tileStarts[t]);
        D3D.Unmap(context, tilesBuffer);

        mapped = (uint*)D3D.Map(context, itemsBuffer);
        if (mapped == null)
            throw new InvalidOperationException("the glue's lists could not be handed to the graphics card");
        items.AsSpan(0, count).CopyTo(new Span<uint>(mapped, itemsCapacity));
        D3D.Unmap(context, itemsBuffer);
    }

    /// <summary> The tiles a piece's reach may show in under one camera; empty (x1 before x0) where it cannot show. </summary>
    private (int X0, int Y0, int X1, int Y1) Span(in Cam camera, Vector3 mid, float reach, bool moves, int tilesDown)
    {
        var eye = new Vector3(camera.Eye.X, camera.Eye.Y, camera.Eye.Z);
        var far = Vector3.Distance(mid, eye) - (moves ? SnapMost : 0f);
        // Round the camera: it may show anywhere.
        if (far <= reach + 0.02f)
            return (0, 0, tilesAcross - 1, tilesDown - 1);
        if (!FluidCamera.Screen(camera.ViewProj, mid, out var ndc))
            return (0, 0, -1, -1);

        // How big its reach shows: the screen distance to points that far off it across the view, a little more for the round edge, and as near as a
        // landed piece may be moved.
        var toward = Vector3.Normalize(mid - eye);
        var side = Vector3.Normalize(Vector3.Cross(MathF.Abs(toward.Y) < 0.99f ? Vector3.UnitY : Vector3.UnitX, toward));
        var up = Vector3.Cross(toward, side);
        var px = (ndc.X + 1f) * 0.5f * width;
        var py = (1f - ndc.Y) * 0.5f * height;
        var r = 0f;
        foreach (var off in (ReadOnlySpan<Vector3>)[side, up])
        {
            if (!FluidCamera.Screen(camera.ViewProj, mid + off * reach, out var edge))
                return (0, 0, tilesAcross - 1, tilesDown - 1);
            r = MathF.Max(r, MathF.Sqrt(Sq((edge.X - ndc.X) * 0.5f * width) + Sq((edge.Y - ndc.Y) * 0.5f * height)));
        }

        var near = Vector3.Distance(mid, eye);
        r = r * near / far * 1.1f + 2f + Tile * 0.5f;
        var x0 = Math.Max(0, (int)MathF.Floor((px - r) / Tile));
        var y0 = Math.Max(0, (int)MathF.Floor((py - r) / Tile));
        var x1 = Math.Min(tilesAcross - 1, (int)MathF.Floor((px + r) / Tile));
        var y1 = Math.Min(tilesDown - 1, (int)MathF.Floor((py + r) / Tile));
        return x0 <= x1 && y0 <= y1 ? (x0, y0, x1, y1) : (0, 0, -1, -1);

        static float Sq(float v) => v * v;
    }

    private (nint Buffer, nint View) StructuredBuffer(int capacity, int stride)
    {
        var buffer = D3D.CreateBuffer(device, new D3D.BufferDesc
        {
            ByteWidth = (uint)(capacity * stride), Usage = D3D.UsageDynamic, BindFlags = D3D.BindShaderResource, CpuAccess = D3D.CpuWrite,
            MiscFlags = D3D.MiscStructured, StructureStride = (uint)stride,
        });
        var view = new D3D.ViewDesc { Format = D3D.FormatUnknown, Dimension = 1, A = 0, B = (uint)capacity };
        return (buffer, D3D.CreateShaderResourceView(device, buffer, &view));
    }

    /// <summary> The glue models' passes: each landed piece moved onto the surface drawn, then the glue found and lit per pixel over the game's picture. </summary>
    private void DrawGlue(nint c, ReadOnlySpan<FluidPiece> pieces, in FluidTarget target, nint splatQuery, nint laidQuery)
    {
        Bin(pieces, binCams.AsSpan(0, Math.Max(binCount, 1)));
        ShiftRoom(pieces.Length);

        D3D.IASetPrimitiveTopology(c, D3D.TopologyTriangleList);
        D3D.VSSetShader(c, fullVs);
        D3D.OMSetBlendState(c, 0);
        D3D.OMSetRenderTargets(c, [shiftRtv], 0);
        D3D.RSSetViewport(c, new D3D.Viewport { Width = ShiftsAcross, Height = Math.Max(1, (pieces.Length + ShiftsAcross - 1) / ShiftsAcross), MaxDepth = 1f });
        D3D.PSSetShader(c, snapAllPs);
        D3D.PSSetShaderResources(c, 0, [pieceView]);
        D3D.Draw(c, 3, 0);
        D3D.RSSetViewport(c, new D3D.Viewport { Width = width, Height = height, MaxDepth = 1f });

        D3D.OMSetRenderTargets(c, [], 0);
        D3D.CopyResource(c, sceneTex, target.Picture);
        D3D.OMSetRenderTargets(c, [backRtv], 0);
        D3D.OMSetBlendState(c, compositeBlend);
        D3D.PSSetShader(c, gluePs);
        D3D.PSSetShaderResources(c, 0, [pieceView, 0, sceneSrv]);
        D3D.PSSetShaderResources(c, 10, [tilesView, itemsView, shiftSrv]);
        D3D.Begin(c, splatQuery);
        D3D.Begin(c, laidQuery);
        D3D.Draw(c, 3, 0);
        D3D.End(c, laidQuery);
        D3D.End(c, splatQuery);
        D3D.PSSetShaderResources(c, 10, [0, 0, 0]);
    }
}
