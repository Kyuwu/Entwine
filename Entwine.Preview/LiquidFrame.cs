using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using Entwine.Fluid;

namespace Entwine.Preview;

/// <summary>
/// A frame of cum saved in the game ("Save this scene" while it shows), drawn again with this build's liquid drawer on Windows' software Direct3D: the
/// game's own picture, depth, cameras and pieces, so a look that is wrong in the game can be put right on exactly what the game had.
/// </summary>
internal static unsafe partial class LiquidChecks
{
    /// <summary>
    /// "liquid-frame [scene or liquid folder] [pictures]": each frame saved, as the game had it, as it showed it, and as this build draws it. A scene saved
    /// with a frame every half second has them in numbered folders; each is drawn into a folder of the same name.
    /// </summary>
    public static int RunFrame(string folder, string? output)
    {
        (passed, failed) = (0, 0);
        var liquid = File.Exists(Path.Combine(folder, "frame.json")) || Numbered(folder).Length > 0 ? folder : Path.Combine(folder, "liquid");
        string[] frames = File.Exists(Path.Combine(liquid, "frame.json")) ? [liquid] : Numbered(liquid);
        if (frames.Length == 0)
        {
            Console.WriteLine($"FAIL  liquid frame: no frame saved in {folder} (\"Save this scene\" in Tools while cum shows saves them)");
            return 1;
        }

        foreach (var one in frames)
        {
            var into = output == null ? one : frames.Length == 1 ? output : Path.Combine(output, Path.GetFileName(one));
            Console.WriteLine($"      {one}:");
            DrawSaved(one, into);
        }

        Console.WriteLine($"the saved frames, drawn again: {passed} passed, {failed} failed");
        return failed > 0 ? 1 : 0;
    }

    private static string[] Numbered(string folder) => Directory.Exists(folder)
        ? Directory.GetDirectories(folder).Where(d => int.TryParse(Path.GetFileName(d), out _) && File.Exists(Path.Combine(d, "frame.json")))
            .OrderBy(d => int.Parse(Path.GetFileName(d), System.Globalization.CultureInfo.InvariantCulture)).ToArray()
        : [];

    private static void DrawSaved(string liquid, string output)
    {
        Directory.CreateDirectory(output);
        var frame = Load(liquid, out var why);
        if (frame == null)
        {
            Console.WriteLine($"FAIL  liquid frame: {why}");
            failed++;
            return;
        }

        Console.WriteLine($"      the frame: {frame.Width}x{frame.Height}, {frame.Pieces.Length} pieces, {frame.Cameras.Length} cameras tried, fitted {frame.Fit}, drawn as {frame.Style}"
                          + (frame.FellBack ? ", the render camera did not match the screen" : string.Empty));
        var (keptWidth, keptHeight) = (Width, Height);
        (Width, Height) = ((uint)frame.Width, (uint)frame.Height);
        nint device = 0, context = 0;
        try
        {
            uint level = 0xb000, got = 0;
            var hr = D3D11CreateDevice(0, 5, 0, 0, &level, 1, 7, &device, &got, &context);
            if (hr < 0)
            {
                Console.WriteLine($"FAIL  liquid frame: Windows' software Direct3D 11 could not be had (0x{hr:X8})");
                failed++;
                return;
            }

            var scene = new Scene(frame.Before, frame.Depth, frame.Cameras[0]);
            Save(Path.Combine(output, "before.png"), frame.Before);
            if (frame.Shown != null)
                Save(Path.Combine(output, "game.png"), frame.Shown);

            var now = Frame(device, context, scene, frame.Bgra ? FormatBgra : FormatRgba, frame.Pieces, frame.DepthMode, 0, "the saved frame", out var counts,
                second: frame.Cameras.Length > 1 ? frame.Cameras[1] : null, lookAs: frame.Look, style: frame.Style);
            Save(Path.Combine(output, "now.png"), now);
            Console.WriteLine($"      drawn now: {counts.Splat} px of drops, {counts.Laid} px laid on the picture");

            // Close on the cum: where its pieces are on the screen, twice as large.
            if (Around(frame, out var x0, out var y0, out var x1, out var y1))
            {
                SaveCrop(Path.Combine(output, "now-close.png"), now, x0, y0, x1, y1);
                if (frame.Shown != null)
                    SaveCrop(Path.Combine(output, "game-close.png"), frame.Shown, x0, y0, x1, y1);
                SaveCrop(Path.Combine(output, "before-close.png"), frame.Before, x0, y0, x1, y1);
            }
        }
        finally
        {
            (Width, Height) = (keptWidth, keptHeight);
            D3D.Release(context);
            D3D.Release(device);
        }
    }

    private sealed class SavedFrame
    {
        public int Width, Height, DepthMode;
        public bool Bgra, FellBack;
        public FluidRenderer.Styles Style;
        public float[] Before = [], Depth = [];
        public float[]? Shown;
        public FluidCameraView[] Cameras = [];
        public FluidPiece[] Pieces = [];
        public FluidRenderer.Look Look;
        public string Fit = "not measured";
    }

    private static SavedFrame? Load(string liquid, out string why)
    {
        why = string.Empty;
        var json = JsonNode.Parse(File.ReadAllText(Path.Combine(liquid, "frame.json")))!;
        var frame = new SavedFrame
        {
            Width = (int)json["width"]!, Height = (int)json["height"]!, DepthMode = (int?)json["depthMode"] ?? 0,
            Style = Enum.TryParse<FluidRenderer.Styles>((string?)json["style"], out var style) ? style : FluidRenderer.Styles.Liquid,
            FellBack = (bool?)json["fellBack"] ?? false,
        };
        var pictureFormat = (uint)json["pictureFormat"]!;
        frame.Bgra = pictureFormat is >= 87 and <= 93;
        if (!frame.Bgra && pictureFormat is not (27 or 28 or 29))
        {
            why = $"the game's picture is in format {pictureFormat}, which this cannot read yet";
            return null;
        }

        float[] Picture(string name)
        {
            var bytes = File.ReadAllBytes(Path.Combine(liquid, name));
            var rgb = new float[frame.Width * frame.Height * 3];
            for (var p = 0; p < frame.Width * frame.Height && p * 4 + 3 < bytes.Length; p++)
            {
                var (a, b, c) = (bytes[p * 4] / 255f, bytes[p * 4 + 1] / 255f, bytes[p * 4 + 2] / 255f);
                (rgb[p * 3], rgb[p * 3 + 1], rgb[p * 3 + 2]) = frame.Bgra ? (c, b, a) : (a, b, c);
            }

            return rgb;
        }

        frame.Before = Picture("before.raw");
        frame.Shown = File.Exists(Path.Combine(liquid, "shown.raw")) ? Picture("shown.raw") : null;

        // The depth as numbers from 0 to 1, at the picture's size.
        var (dw, dh, depthFormat) = ((int)json["depthWidth"]!, (int)json["depthHeight"]!, (uint)json["depthFormat"]!);
        var depthFile = Path.Combine(liquid, "depth.raw");
        frame.Depth = new float[frame.Width * frame.Height];
        if (File.Exists(depthFile) && dw > 0 && dh > 0)
        {
            var bytes = File.ReadAllBytes(depthFile);
            var each = (int)D3D.BytesPerPixel(depthFormat);
            float At(int x, int y)
            {
                var i = (y * dw + x) * each;
                return depthFormat switch
                {
                    44 or 45 or 46 => (BitConverter.ToUInt32(bytes, i) & 0xFFFFFF) / 16777215f,
                    _ => BitConverter.ToSingle(bytes, i),
                };
            }

            for (var y = 0; y < frame.Height; y++)
            {
                for (var x = 0; x < frame.Width; x++)
                    frame.Depth[y * frame.Width + x] = At(Math.Min(x * dw / frame.Width, dw - 1), Math.Min(y * dh / frame.Height, dh - 1));
            }
        }
        else
        {
            frame.DepthMode = 2;
        }

        static Matrix4x4 Matrix(JsonNode node)
        {
            var v = node.AsArray().Select(n => (float)n!).ToArray();
            return new Matrix4x4(v[0], v[1], v[2], v[3], v[4], v[5], v[6], v[7], v[8], v[9], v[10], v[11], v[12], v[13], v[14], v[15]);
        }

        frame.Cameras = json["cameras"]!.AsArray()
            .Select(c => FluidCamera.From(Matrix(c!["viewProj"]!), out var view) ? view : (FluidCameraView?)null)
            .Where(c => c != null).Select(c => c!.Value).ToArray();
        if (frame.Cameras.Length == 0)
        {
            why = "no camera in the saved frame could be read";
            return null;
        }

        var look = json["look"]!.AsArray().Select(n => (float)n!).ToArray();
        frame.Look = new FluidRenderer.Look(look[0], look[1], look[2], look[3]);
        var fit = json["fit"]?.AsArray().Select(n => (float)n!).ToArray() ?? [];
        if (fit.Length >= 4)
            frame.Fit = $"camera {fit[0]:F0} (4: the depth kept from a frame before), at {fit[2]:F0} of {fit[3]:F0} points where drops lie, {fit[1] * 1000f:F0} mm off on average";

        var raw = File.ReadAllBytes(Path.Combine(liquid, "pieces.bin"));
        if ((int?)json["pieceBytes"] != sizeof(FluidPiece))
        {
            why = $"the pieces were saved {(int?)json["pieceBytes"]} bytes each, this build has {sizeof(FluidPiece)}";
            return null;
        }

        frame.Pieces = MemoryMarshal.Cast<byte, FluidPiece>(raw).ToArray();
        return frame;
    }

    /// <summary> Where on the picture the pieces are, with room round them. </summary>
    private static bool Around(SavedFrame frame, out int x0, out int y0, out int x1, out int y1)
    {
        (x0, y0, x1, y1) = (int.MaxValue, int.MaxValue, int.MinValue, int.MinValue);
        foreach (var piece in frame.Pieces)
        {
            if (!FluidCamera.Screen(frame.Cameras[0].ViewProj, new Vector3(piece.A.X, piece.A.Y, piece.A.Z), out var ndc) || MathF.Abs(ndc.X) > 1.2f || MathF.Abs(ndc.Y) > 1.2f)
                continue;

            var (x, y) = ((int)((ndc.X + 1f) * 0.5f * frame.Width), (int)((1f - ndc.Y) * 0.5f * frame.Height));
            (x0, y0, x1, y1) = (Math.Min(x0, x), Math.Min(y0, y), Math.Max(x1, x), Math.Max(y1, y));
        }

        if (x0 > x1)
            return false;

        var margin = Math.Max(60, Math.Max(x1 - x0, y1 - y0) / 3);
        (x0, y0, x1, y1) = (Math.Max(0, x0 - margin), Math.Max(0, y0 - margin), Math.Min(frame.Width - 1, x1 + margin), Math.Min(frame.Height - 1, y1 + margin));
        return true;
    }

    /// <summary> A part of a picture, twice as large if it is small. </summary>
    private static void SaveCrop(string path, float[] rgb, int x0, int y0, int x1, int y1)
    {
        var (w, h) = (x1 - x0 + 1, y1 - y0 + 1);
        var times = Math.Max(w, h) < 500 ? 2 : 1;
        var bytes = new byte[w * times * h * times * 4];
        for (var y = 0; y < h * times; y++)
        {
            for (var x = 0; x < w * times; x++)
            {
                var i = ((y0 + y / times) * (int)Width + x0 + x / times) * 3;
                var o = (y * w * times + x) * 4;
                for (var k = 0; k < 3; k++)
                    bytes[o + k] = (byte)Math.Clamp((int)MathF.Round(rgb[i + k] * 255f), 0, 255);
                bytes[o + 3] = 255;
            }
        }

        Png.Save(path, w * times, h * times, bytes);
        Console.WriteLine(path);
    }
}
