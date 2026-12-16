using System;
using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;

namespace Entwine.Fluid;

internal sealed unsafe partial class FluidRenderer
{
    /// <summary>
    /// Where to save frames the drawer draws (null for none): set by "Save this scene" while it records, so a look that is wrong in the game can be drawn
    /// again offline from exactly what the game had. A frame every half second, eight at most, each in a folder of its own (0, 1, ...), so something that
    /// comes and goes is caught both ways.
    /// </summary>
    public static volatile string? CaptureInto;

    private const int CaptureFrames = 8, CaptureEvery = 500;
    private string? captureFolder;
    private int captured;
    private long captureAt;

    private void CaptureIfAsked(in FluidTarget target, ReadOnlySpan<FluidPiece> pieces, in Look look, in Frame frame, int cameras)
    {
        if (CaptureInto is not { } into)
            return;

        if (into != captureFolder)
            (captureFolder, captured, captureAt) = (into, 0, 0);
        var now = Environment.TickCount64;
        if (captured >= CaptureFrames || now < captureAt)
            return;

        Capture(Path.Combine(into, captured.ToString(System.Globalization.CultureInfo.InvariantCulture)), target, pieces, look, frame, cameras);
        captured++;
        captureAt = now + CaptureEvery;
    }

    /// <summary>
    /// Saves one drawn frame into a folder: the game's picture as it was before the cum and as it was shown after, the scene's depth, the cameras that were
    /// tried and which one fitted, the look and every piece. Waits for the graphics card (a one-off, never every frame); says in the log how it went.
    /// </summary>
    private void Capture(string into, in FluidTarget target, ReadOnlySpan<FluidPiece> pieces, in Look look, in Frame frame, int cameras)
    {
        try
        {
            Directory.CreateDirectory(into);
            File.WriteAllBytes(Path.Combine(into, "pieces.bin"), MemoryMarshal.AsBytes(pieces).ToArray());

            var before = D3D.ReadBack(device, context, sceneTex, out var pictureDesc);
            var shown = D3D.ReadBack(device, context, target.Picture, out _);
            var fit = D3D.ReadBack(device, context, chosenTex, out _);
            byte[]? depth = null;
            var depthDesc = default(D3D.Texture2DDesc);
            var depthViewFormat = 0u;
            if (target.DepthView != 0)
            {
                var resource = D3D.ResourceOf(target.DepthView);
                try
                {
                    depthViewFormat = D3D.ViewFormat(target.DepthView);
                    depth = resource != 0 ? D3D.ReadBack(device, context, resource, out depthDesc) : null;
                }
                finally
                {
                    D3D.Release(resource);
                }
            }

            if (before != null)
                File.WriteAllBytes(Path.Combine(into, "before.raw"), before);
            if (shown != null)
                File.WriteAllBytes(Path.Combine(into, "shown.raw"), shown);
            if (depth != null)
                File.WriteAllBytes(Path.Combine(into, "depth.raw"), depth);

            static JsonArray Numbers(ReadOnlySpan<float> values)
            {
                var list = new JsonArray();
                foreach (var v in values)
                    list.Add(v);
                return list;
            }

            static JsonArray Matrix(in Matrix4x4 m) => Numbers([m.M11, m.M12, m.M13, m.M14, m.M21, m.M22, m.M23, m.M24, m.M31, m.M32, m.M33, m.M34, m.M41, m.M42, m.M43, m.M44]);

            var tried = new JsonArray();
            for (var i = 0; i < Math.Clamp(cameras, 1, Cameras); i++)
                tried.Add(new JsonObject { ["viewProj"] = Matrix(cams[i].ViewProj), ["inverse"] = Matrix(cams[i].Inverse), ["eye"] = Numbers([cams[i].Eye.X, cams[i].Eye.Y, cams[i].Eye.Z]) });

            var fitted = fit is { Length: >= 16 } ? MemoryMarshal.Cast<byte, float>(fit.AsSpan(0, 16)).ToArray() : [];
            var json = new JsonObject
            {
                ["version"] = 1,
                ["width"] = pictureDesc.Width,
                ["height"] = pictureDesc.Height,
                ["pictureFormat"] = pictureDesc.Format,
                ["depthWidth"] = depthDesc.Width,
                ["depthHeight"] = depthDesc.Height,
                ["depthFormat"] = depthDesc.Format,
                ["depthViewFormat"] = depthViewFormat,
                ["depthUsedWidth"] = target.DepthWidth,
                ["depthUsedHeight"] = target.DepthHeight,
                ["depthMap"] = Numbers([frame.DepthMap.X, frame.DepthMap.Y, frame.DepthMap.Z, frame.DepthMap.W]),
                ["flags"] = Numbers([frame.Flags.X, frame.Flags.Y, frame.Flags.Z, frame.Flags.W]),
                ["depthMode"] = DepthMode,
                ["style"] = Style.ToString(),
                ["fellBack"] = target.FellBack,
                ["cameras"] = tried,
                ["fit"] = Numbers(fitted),
                ["look"] = Numbers([look.Absorb, look.Refraction, look.Gloss, look.Shine]),
                ["pieces"] = pieces.Length,
                ["pieceBytes"] = sizeof(FluidPiece),
            };
            File.WriteAllText(Path.Combine(into, "frame.json"), json.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
            FileLog.Write($"cum: this frame was saved to draw again offline ({pieces.Length} pieces, {pictureDesc.Width}x{pictureDesc.Height}, depth "
                          + (depth != null ? $"{depthDesc.Width}x{depthDesc.Height} format {depthDesc.Format}" : "not saved") + $"): {into}");
        }
        catch (Exception e)
        {
            FileLog.Write($"cum: this frame could not be saved: {e.GetType().Name}: {e.Message}");
        }
    }
}
