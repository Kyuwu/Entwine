using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary>
/// Two pictures of the climax, drawn from what the real state and the real engine do on the made-up skeletons:
/// "intimate chart FOLDER" writes climax-timeline.png (the twenty-odd seconds from the press of "Climax": the speed of
/// the animations, the pulses, the faces and the toys) and climax-girth.png (the plug through its first pulse, a
/// twentieth of a second apart), each with its numbers as a .csv beside it.
/// </summary>
internal static partial class EnteringTests
{
    private static void WriteClimaxCharts(string folder)
    {
        Directory.CreateDirectory(folder);
        WriteTimelineChart(folder);
        WriteGirthStrip(folder);
    }

    // ---- the timeline ----

    private static void WriteTimelineChart(string folder)
    {
        // The state by itself at 60 fps, at the pace it begins at: a second before the press, the whole round, "Again"
        // pressed half a second after it shows, and on until the speed is back.
        const float fps = 60f, from = -1f, to = 23f;
        var run = new IntimateRun { Fps = fps, Paired = false }.Begin();
        run.Wait(3f);
        var rows = new List<(float T, IntimatePhase Phase, float Speed, float Level, float Beat, int Pulse, float Face, float Toy, float Breath)>();
        var pressed = float.NaN;
        var again = float.NaN;
        var began = run.Seconds;
        while (true)
        {
            var t = float.IsNaN(pressed) ? run.Seconds - began + from : run.Seconds - pressed;
            if (float.IsNaN(pressed) && t >= 0f)
            {
                run.Press(IntimateButton.Climax);
                pressed = run.Seconds;
                t = 0f;
            }

            if (float.IsNaN(again) && t >= ToAgain + 0.5f && run.State.Now.MayAgain)
            {
                run.Press(IntimateButton.Again);
                again = t;
            }

            run.Frame();
            t = float.IsNaN(pressed) ? run.Seconds - began + from : run.Seconds - pressed;
            if (t > to)
                break;

            var now = run.State.Now;
            var body = run.State.BodyOf(own: true);
            rows.Add((t, now.Phase, run.State.Speed, body.Level, body.Beat, now.Climax.Pulse, body.Face, MathF.Max(run.State.Toy, 0f), body.Breath));
        }

        var csv = new StringBuilder("seconds after the press,phase,speed,level,beat,pulse,face,toy,breath (degrees)\n");
        foreach (var r in rows)
            csv.Append(string.Create(CultureInfo.InvariantCulture, $"{r.T:F3},{r.Phase},{r.Speed:F3},{r.Level:F3},{r.Beat:F3},{(r.Pulse >= 0 ? r.Pulse + 1 : 0)},{r.Face:F3},{r.Toy:F3},{r.Breath:F3}\n"));
        File.WriteAllText(Path.Combine(folder, "climax-timeline.csv"), csv.ToString());

        const int width = 1180, left = 96, right = 24, top = 44, panel = 92, gap = 18;
        var panels = new (string Name, float Most, Func<int, float> Of, (byte, byte, byte) Colour, string[] Marks)[]
        {
            ("SPEED", 1.7f, i => rows[i].Speed, (40, 90, 200), ["0", "1.0", "1.6"]),
            ("PULSES", 1.05f, i => rows[i].Beat, (200, 50, 60), ["0", "1"]),
            ("FACE", 1.05f, i => rows[i].Face, (150, 60, 170), ["0", "1"]),
            ("TOYS", 1.05f, i => rows[i].Toy, (30, 140, 80), ["0", "1"]),
            ("BREATH", 2.8f, i => rows[i].Breath, (120, 120, 120), ["0", "2.6"]),
        };
        var height = top + panels.Length * (panel + gap) + 40;
        var picture = new Canvas(width, height);
        var plot = width - left - right;
        int X(float t) => left + (int)MathF.Round((t - from) / (to - from) * plot);

        picture.Text(left, 10, "INTIMATE MODE: FROM THE PRESS OF CLIMAX, AT THE PACE NORMAL (60 FPS, FROM THE REAL STATE)", (40, 40, 40));
        picture.Text(left, 24, $"BUILD-UP {F(Climax.Lead, "F1")} S, CLIMAX {F(ToClimax, "F1")} S, AFTERWARDS {F(ToAfter)} S, AGAIN READY {F(ToAgain)} S (PRESSED AT {F(again, "F1")} S)", (110, 110, 110));

        // The parts of it, as bands behind every panel.
        var bands = new (float From, float To, string Name, (byte, byte, byte) Colour)[]
        {
            (from, 0f, "GOING", (246, 246, 246)),
            (0f, ToClimax, "BUILD-UP", (255, 244, 226)),
            (ToClimax, ToAfter, "CLIMAX", (255, 230, 232)),
            (ToAfter, again, "AFTERWARDS", (234, 240, 252)),
            (again, to, "GOING AGAIN", (246, 246, 246)),
        };
        for (var p = 0; p < panels.Length; p++)
        {
            var y0 = top + p * (panel + gap);
            foreach (var band in bands)
                picture.Fill(X(band.From), y0, X(band.To), y0 + panel, band.Colour);
            if (p == 0)
            {
                foreach (var band in bands)
                    picture.Text(X(band.From) + 4, y0 + 3, band.Name, (150, 130, 120));
            }

            // The moments the swelling is at the tip: where a sound and an effect would go.
            foreach (var pulse in Climax.PulseAt)
                picture.Line(X(ToClimax + pulse + Climax.TipAt), y0, X(ToClimax + pulse + Climax.TipAt), y0 + panel, (225, 190, 150));

            var (name, most, of, colour, marks) = panels[p];
            picture.Line(left, y0 + panel, left + plot, y0 + panel, (150, 150, 150));
            picture.Line(left, y0, left, y0 + panel, (150, 150, 150));
            picture.Text(8, y0 + panel / 2 - 3, name, colour);
            foreach (var mark in marks)
            {
                var value = float.Parse(mark, CultureInfo.InvariantCulture);
                var y = y0 + panel - (int)MathF.Round(value / most * panel);
                picture.Line(left - 4, y, left, y, (150, 150, 150));
                picture.Text(left - 8 - mark.Length * 6, y - 3, mark, (110, 110, 110));
            }

            for (var i = 1; i < rows.Count; i++)
            {
                int Y(int k) => y0 + panel - (int)MathF.Round(Math.Clamp(of(k) / most, 0f, 1f) * panel);
                picture.Line(X(rows[i - 1].T), Y(i - 1), X(rows[i].T), Y(i), colour, thick: true);
            }
        }

        var axis = top + panels.Length * (panel + gap) - gap + 4;
        for (var s = 0; s <= (int)to; s += 2)
        {
            picture.Line(X(s), axis - 4, X(s), axis, (150, 150, 150));
            var label = s.ToString(CultureInfo.InvariantCulture);
            picture.Text(X(s) - label.Length * 3, axis + 4, label, (110, 110, 110));
        }

        picture.Text(left + plot - 150, axis + 18, "SECONDS AFTER THE PRESS", (110, 110, 110));
        picture.Text(left, axis + 18, "THIN LINES: THE SWELLING IS AT THE TIP", (190, 150, 110));
        picture.Save(Path.Combine(folder, "climax-timeline.png"));
        Console.WriteLine($"wrote {Path.Combine(folder, "climax-timeline.png")} and .csv ({rows.Count} frames)");
    }

    // ---- the plug through one pulse ----

    private static void WriteGirthStrip(string folder)
    {
        // The real engine at 144 fps: each bone's girth through the first pulse, as it is written to the bones.
        const float dt = 1f / 144f;
        using var c = new Couple().Begin(dt);
        c.Press(IntimateButton.Climax);
        var frames = new List<(float Tau, float[] Girth)>();
        c.Until(() => c.State.Now.Climax.Pulse == 1, dt, 12f, () =>
        {
            var now = c.State.Now.Climax;
            if (c.State.Now.Phase == IntimatePhase.Climax && (now.Pulse == 0 || (frames.Count > 0 && now.Pulse < 0 && frames[^1].Tau < 0.7f)))
                frames.Add((frames.Count == 0 ? MathF.Max(now.PulseTau, 0f) : frames[^1].Tau + dt, Enumerable.Range(0, 6).Select(c.Girth).ToArray()));
        });

        var csv = new StringBuilder("seconds into the pulse,bone a,bone b,bone c,bone d,bone e,bone f\n");
        foreach (var (tau, girth) in frames)
            csv.Append(string.Create(CultureInfo.InvariantCulture, $"{tau:F4},{string.Join(",", girth.Select(g => g.ToString("F4", CultureInfo.InvariantCulture)))}\n"));
        File.WriteAllText(Path.Combine(folder, "climax-girth.csv"), csv.ToString());

        // One row every twentieth of a second: the plug from its base (left) to its tip, as thick as its bones are.
        const int width = 900, left = 110, length = 600, row = 58, top = 62, half = 18;
        var times = Enumerable.Range(0, 14).Select(k => 0.05f * k).ToArray();
        var picture = new Canvas(width, top + times.Length * row + 30);
        picture.Text(left, 10, "THE PLUG THROUGH ITS FIRST PULSE: BASE (LEFT) TO TIP, AS THICK AS ITS SIX BONES ARE (144 FPS, FROM THE REAL ENGINE)", (40, 40, 40));
        picture.Text(left, 24, $"THE SWELLING IS AT THE TIP AT {F(Climax.TipAt, "F3")} S. NO BONE GROWS ALONG THE PLUG. DOTS: THE BONES. GRAY: AS THE ANIMATION HAS IT.", (110, 110, 110));
        picture.Text(left, 40, "BONE A", (110, 110, 110));
        picture.Text(left + length - 36, 40, "BONE F", (110, 110, 110));
        picture.Text(left + length + 16, 40, "THICKEST BONE", (110, 110, 110));
        for (var k = 0; k < times.Length; k++)
        {
            var frame = frames.MinBy(f => MathF.Abs(f.Tau - times[k]));
            var middle = top + k * row + row / 2;
            picture.Text(16, middle - 3, $"{F(times[k])} S", (60, 60, 60));

            // Where each bone's own piece of skin lies along the plug, and the girth between two bones as a straight line.
            float GirthAt(float along)
            {
                var at = Math.Clamp(along * 6f - 0.5f, 0f, 5f);
                var i = Math.Min((int)at, 4);
                return frame.Girth[i] + (frame.Girth[i + 1] - frame.Girth[i]) * (at - i);
            }

            for (var x = 0; x <= length; x++)
            {
                var girth = GirthAt(x / (float)length);
                var h = (int)MathF.Round(half * girth);
                var warm = Math.Clamp((girth - 1f) / 0.34f, 0f, 1f);
                var colour = ((byte)(232 + 20 * warm), (byte)(196 - 96 * warm), (byte)(190 - 110 * warm));
                picture.Fill(left + x, middle - h, left + x + 1, middle + h + 1, colour);
                picture.Put(left + x, middle - half, (150, 150, 150));
                picture.Put(left + x, middle + half, (150, 150, 150));
            }

            for (var i = 0; i < 6; i++)
                picture.Fill(left + (int)((i + 0.5f) / 6f * length) - 1, middle - 1, left + (int)((i + 0.5f) / 6f * length) + 2, middle + 2, (70, 40, 40));

            var most = frame.Girth.Max();
            picture.Text(left + length + 16, middle - 3, $"{(char)('A' + Array.IndexOf(frame.Girth, most))} +{(most - 1f) * 100f:F0}%", (150, 60, 60));
        }

        picture.Save(Path.Combine(folder, "climax-girth.png"));
        Console.WriteLine($"wrote {Path.Combine(folder, "climax-girth.png")} and .csv ({frames.Count} frames)");
    }

    /// <summary> A small picture to draw lines, boxes and a few capital letters on, saved as a PNG. </summary>
    private sealed class Canvas
    {
        private readonly int width, height;
        private readonly byte[] rgb;

        public Canvas(int width, int height)
        {
            (this.width, this.height) = (width, height);
            rgb = new byte[width * height * 3];
            Array.Fill(rgb, (byte)255);
        }

        public void Put(int x, int y, (byte R, byte G, byte B) colour)
        {
            if (x < 0 || y < 0 || x >= width || y >= height)
                return;

            var i = (y * width + x) * 3;
            (rgb[i], rgb[i + 1], rgb[i + 2]) = colour;
        }

        public void Fill(int x0, int y0, int x1, int y1, (byte, byte, byte) colour)
        {
            for (var y = y0; y < y1; y++)
            {
                for (var x = x0; x < x1; x++)
                    Put(x, y, colour);
            }
        }

        public void Line(int x0, int y0, int x1, int y1, (byte, byte, byte) colour, bool thick = false)
        {
            var steps = Math.Max(Math.Max(Math.Abs(x1 - x0), Math.Abs(y1 - y0)), 1);
            for (var k = 0; k <= steps; k++)
            {
                var x = x0 + (int)MathF.Round((x1 - x0) * k / (float)steps);
                var y = y0 + (int)MathF.Round((y1 - y0) * k / (float)steps);
                Put(x, y, colour);
                if (thick)
                    Put(x, y + 1, colour);
            }
        }

        public void Text(int x, int y, string text, (byte, byte, byte) colour)
        {
            foreach (var ch in text)
            {
                if (Glyphs.TryGetValue(ch, out var glyph))
                {
                    for (var k = 0; k < 35; k++)
                    {
                        if (glyph[k] == '1')
                            Put(x + k % 5, y + k / 5, colour);
                    }
                }

                x += 6;
            }
        }

        public void Save(string path)
        {
            using var raw = new MemoryStream();
            using (var z = new ZLibStream(raw, CompressionLevel.Optimal, leaveOpen: true))
            {
                for (var y = 0; y < height; y++)
                {
                    z.WriteByte(0);
                    z.Write(rgb, y * width * 3, width * 3);
                }
            }

            using var png = new MemoryStream();
            png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
            var header = new byte[13];
            Big(header, 0, (uint)width);
            Big(header, 4, (uint)height);
            (header[8], header[9]) = (8, 2);
            Chunk(png, "IHDR", header);
            Chunk(png, "IDAT", raw.ToArray());
            Chunk(png, "IEND", []);
            File.WriteAllBytes(path, png.ToArray());
        }

        private static void Big(byte[] into, int at, uint value) => (into[at], into[at + 1], into[at + 2], into[at + 3]) = ((byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value);

        private static void Chunk(Stream stream, string type, byte[] data)
        {
            var size = new byte[4];
            Big(size, 0, (uint)data.Length);
            stream.Write(size);
            var body = new byte[4 + data.Length];
            for (var i = 0; i < 4; i++)
                body[i] = (byte)type[i];
            data.CopyTo(body, 4);
            stream.Write(body);

            var crc = 0xFFFFFFFFu;
            foreach (var b in body)
            {
                crc ^= b;
                for (var k = 0; k < 8; k++)
                    crc = (crc & 1) != 0 ? 0xEDB88320u ^ (crc >> 1) : crc >> 1;
            }

            var sum = new byte[4];
            Big(sum, 0, crc ^ 0xFFFFFFFFu);
            stream.Write(sum);
        }

        // Capital letters, digits and a few signs, five dots wide and seven high.
        private static readonly Dictionary<char, string> Glyphs = new()
        {
            ['A'] = "01110100011000111111100011000110001", ['B'] = "11110100011000111110100011000111110", ['C'] = "01110100011000010000100001000101110",
            ['D'] = "11110100011000110001100011000111110", ['E'] = "11111100001000011110100001000011111", ['F'] = "11111100001000011110100001000010000",
            ['G'] = "01110100011000010111100011000101111", ['H'] = "10001100011000111111100011000110001", ['I'] = "01110001000010000100001000010001110",
            ['J'] = "00111000100001000010000101001001100", ['K'] = "10001100101010011000101001001010001", ['L'] = "10000100001000010000100001000011111",
            ['M'] = "10001110111010110101100011000110001", ['N'] = "10001110011010110011100011000110001", ['O'] = "01110100011000110001100011000101110",
            ['P'] = "11110100011000111110100001000010000", ['Q'] = "01110100011000110001101011001001101", ['R'] = "11110100011000111110101001001010001",
            ['S'] = "01111100001000001110000010000111110", ['T'] = "11111001000010000100001000010000100", ['U'] = "10001100011000110001100011000101110",
            ['V'] = "10001100011000110001100010101000100", ['W'] = "10001100011000110101101011010101010", ['X'] = "10001100010101000100010101000110001",
            ['Y'] = "10001100011000101010001000010000100", ['Z'] = "11111000010001000100010001000011111",
            ['0'] = "01110100011001110101110011000101110", ['1'] = "00100011000010000100001000010001110", ['2'] = "01110100010000100010001000100011111",
            ['3'] = "11111000100010000010000011000101110", ['4'] = "00010001100101010010111110001000010", ['5'] = "11111100001111000001000011000101110",
            ['6'] = "00110010001000011110100011000101110", ['7'] = "11111000010001000100010000100001000", ['8'] = "01110100011000101110100011000101110",
            ['9'] = "01110100011000101111000010001001100", ['.'] = "00000000000000000000000000110001100", [','] = "00000000000000000000001100010001000",
            ['-'] = "00000000000000011111000000000000000", ['/'] = "00001000010001000100010001000010000", [':'] = "00000011000110000000011000110000000",
            ['('] = "00010001000100001000010000010000010", [')'] = "01000001000001000010000100010001000", ['+'] = "00000001000010011111001000010000000",
            ['='] = "00000000001111100000111110000000000", ['%'] = "11000110010001000100010001001100011",
        };
    }
}
