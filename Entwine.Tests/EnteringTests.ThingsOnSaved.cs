using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

internal static partial class EnteringTests
{
    /// <summary> What a real body does with a hand or a foot on one thing: whether the mouse would let it, how far off its place it ends, and what the body did for it. </summary>
    internal readonly record struct ThingTried(string Name, string? Why, string? RightWhy, string? LeftWhy, float Off, float Lean, float HipsAlong, float HipsUp, float Heel, float Kick, bool Held, bool Back, float Bowed, float Hollow, float Sink, float Aside);

    /// <summary> Things to put a hand on, as they stand before a body: how high their surface is, how far off its front edge, whether it is a wall. Metres, for a body of usual size. </summary>
    private static readonly (string Name, float High, float Ahead, float Aside, bool Wall)[] Things =
    [
        ("bench", 0.45f, 0.40f, 0f, false), ("bench beside", 0.45f, 0.10f, 0.40f, false), ("table", 0.75f, 0.50f, 0f, false), ("table far", 0.75f, 0.70f, 0f, false),
        ("counter", 1.00f, 0.55f, 0f, false), ("shelf", 1.45f, 0.40f, 0f, false), ("shelf high", 1.75f, 0.30f, 0f, false), ("wall", 1.20f, 0.45f, 0f, true), ("wall far", 1.20f, 0.65f, 0f, true),
        ("wall high", 1.75f, 0.35f, 0f, true), ("wall higher", 1.85f, 0.35f, 0f, true), ("wall low", 0.55f, 0.40f, 0f, true), ("floor", 0f, 0.35f, 0f, false), ("step", 0.18f, 0.30f, 0f, false),
    ];

    /// <summary> Puts one limb of a real body on each of the things, one after the other, and says what came of it. With <paramref name="footOn"/> its left foot is on a step already. </summary>
    private static unsafe List<ThingTried> TryThings(SavedBody body, float size, bool leans, bool footOn, Xform[]? pose, ThingSheet? sheet = null, BendPose bend = BendPose.Neutral)
    {
        var tried = new List<ThingTried>();
        foreach (var (name, high, ahead, aside, wall) in Things)
        {
            using var fake = FakeOf(body);
            if (pose != null)
                Pose(fake, body, new Xform(Vector3.Zero, Quaternion.Identity, Vector3.One), pose);
            fake.Skel->Transform.Scale = new Vector3(size);
            var world = new World { HandsEnabled = true };
            world.Engine.AllowActs = true;
            var me = world.Add(fake, "Me", body.Setup);
            (me.IsLocal, me.Setup.Plugs, me.Setup.Sockets, me.Setup.LeanOver, me.Setup.Hugs, me.Setup.Kiss, me.Setup.Holding) = (true, [], [], leans, false, false, false);
            me.Setup.Bend = bend;
            foreach (var hand in me.Setup.Hands ?? [])
                (hand.Enabled, hand.Touch, hand.PinTo) = (true, false, string.Empty);
            world.Run(3);
            var serial = 88000;
            ActAsk Ask(HandState limb, Vector3 at, Vector3 facing)
            {
                var ask = new ActAsk { Serial = ++serial, Kind = ActKind.Hold, Target = world.Engine.Things, Spot = world.Engine.Thing, World = new WorldPlace(at, facing, Vector3.Zero), Strength = 1f };
                limb.Asked = ask;
                return ask;
            }

            var asks = new List<ActAsk>();
            void Keep(int frames)
            {
                for (var k = 0; k < frames; k++)
                {
                    foreach (var ask in asks)
                        ask.Quiet = 0f;
                    world.Frame();
                }
            }

            var floor = me.Feet.Min(f => f.GripWorld.Y);
            if (footOn)
            {
                var foot = me.Feet.First(f => !f.IsRight);
                asks.Add(Ask(foot, new Vector3(foot.GripWorld.X + 0.06f * size, floor + 0.12f * size, foot.GripWorld.Z + 0.16f * size), Vector3.UnitY));
                Keep(120);
            }

            var (right, left) = (me.Hands.First(h => h.Standard && h.IsRight), me.Hands.First(h => h.Standard && !h.IsRight));
            var spot = new Vector3(-0.12f * size - aside, floor + high, ahead);
            var out_ = wall ? -Vector3.UnitZ : Vector3.UnitY;
            var (rightWhy, leftWhy) = (LinkEngine.ThingWhyNot(right, spot, out_, 1f), LinkEngine.ThingWhyNot(left, spot, out_, 1f));
            var limb = rightWhy == null || leftWhy != null ? right : left;
            var (hips, heel) = (fake.WorldNow("j_kosi"), fake.WorldNow("j_asi_d_r").Y);
            asks.Add(Ask(limb, spot, out_));
            var (kick, last) = (0f, hips);
            for (var k = 0; k < 150; k++)
            {
                Keep(1);
                kick = MathF.Max(kick, Vector3.Distance(fake.WorldNow("j_kosi"), last));
                last = fake.WorldNow("j_kosi");
            }

            sheet?.Draw(fake, spot, wall, floor, footOn, limb.Act is { Phase: ActPhase.Held } ? name : name + " (no)");
            var held = limb.Act is { Phase: ActPhase.Held };
            var off = Vector3.Distance(limb.ShownGripWorld, spot + out_ * (HandShape.HalfThickness * limb.PalmLength + limb.LieLift));
            var went = last - hips;
            var (lean, heelUp, bowed, hollow, sink, back) = (me.Lean.Length() * 57.3f, fake.WorldNow("j_asi_d_r").Y - heel, me.StanceBow * 57.3f, me.StanceArch * 57.3f, me.StanceSink * size, me.StanceAside.Z * size);
            foreach (var each in me.Hands.Concat(me.Feet))
                each.Asked = null;
            asks.Clear();
            world.Run(220);
            tried.Add(new ThingTried(name, held ? null : limb.Refused ?? limb.Ended ?? "nothing", rightWhy, leftWhy, off, lean, (went with { Y = 0f }).Length(), went.Y, heelUp, kick, held, fake.PoseIsUntouched(out _), bowed, hollow, sink, back));
        }

        return tried;
    }

    /// <summary> A picture of stick figures from the side and from the front, one square for each thing tried. </summary>
    private sealed class ThingSheet(int across, int down)
    {
        private const int Cell = 330;
        private readonly byte[] rgb = Enumerable.Repeat((byte)24, across * Cell * down * Cell * 3).ToArray();
        private int at;

        private void Dot(int left, int top, float x, float y, float thick, (byte R, byte G, byte B) colour)
        {
            for (var py = (int)(y - thick); py <= y + thick; py++)
            for (var px = (int)(x - thick); px <= x + thick; px++)
            {
                if ((px - x) * (px - x) + (py - y) * (py - y) > thick * thick || px < 0 || py < 0 || px >= Cell || py >= Cell)
                    continue;
                var o = ((top + py) * across * Cell + left + px) * 3;
                (rgb[o], rgb[o + 1], rgb[o + 2]) = colour;
            }
        }

        public void Draw(FakeCharacter fake, Vector3 spot, bool wall, float floor, bool footOn, string name)
        {
            if (at >= across * down)
                return;
            var (left, top) = (at % across * Cell, at / across * Cell);
            at++;

            // Two views in one square: from its right side on the left, from the front on the right.
            for (var view = 0; view < 2; view++)
            {
                var middle = view == 0 ? Cell * 0.22f : Cell * 0.76f;
                (float X, float Y) At(Vector3 p) => (middle + (view == 0 ? p.Z : -p.X) * Cell * 0.42f, Cell * 0.94f - (p.Y - floor) * Cell * 0.50f);
                void Line(Vector3 a, Vector3 b, float thick, (byte, byte, byte) colour)
                {
                    for (var k = 0; k <= 160; k++)
                    {
                        var (x, y) = At(Vector3.Lerp(a, b, k / 160f));
                        if (view == 0 ? x < Cell * 0.56f : x > Cell * 0.56f)
                            Dot(left, top, x, y, thick, colour);
                    }
                }

                var grey = ((byte)95, (byte)105, (byte)115);
                Line(new Vector3(-0.5f, floor, -0.5f), new Vector3(0.5f, floor, 0.9f), 0.8f, (60, 60, 60));
                if (wall)
                    Line(spot with { Y = floor }, spot with { Y = floor + 1.75f }, 1.6f, grey);
                else if (view == 0)
                    for (var h = 0; h < 14; h++)
                        Line(new Vector3(spot.X, floor + (spot.Y - floor) * h / 13f, spot.Z - 0.10f), new Vector3(spot.X, floor + (spot.Y - floor) * h / 13f, spot.Z + 0.35f), h == 13 ? 1.6f : 0.6f, grey);
                else
                    Line(spot - Vector3.UnitX * 0.25f, spot + Vector3.UnitX * 0.25f, 1.6f, grey);
                foreach (var (stick, thick, colour) in new (string[], float, (byte, byte, byte))[]
                {
                    (["j_asi_a_l", "j_asi_b_l", "j_asi_c_l", "j_asi_d_l", "j_asi_e_l"], 3f, (110, 130, 200)), (["j_asi_a_r", "j_asi_b_r", "j_asi_c_r", "j_asi_d_r", "j_asi_e_r"], 3f, (200, 150, 110)),
                    (["j_asi_a_l", "j_kosi", "j_asi_a_r"], 4f, (210, 210, 210)), (["j_kosi", "j_sebo_a", "j_sebo_b", "j_sebo_c", "j_kubi"], 5f, (230, 200, 180)), (["j_kubi", "j_kao"], 3f, (230, 200, 180)),
                    (["j_sebo_c", "j_ude_a_l", "j_ude_b_l", "j_te_l"], 2.4f, (110, 130, 200)), (["j_sebo_c", "j_ude_a_r", "j_ude_b_r", "j_te_r", "j_naka_a_r"], 2.4f, (230, 120, 90)),
                })
                {
                    for (var i = 0; i + 1 < stick.Length; i++)
                        Line(fake.WorldNow(stick[i]), fake.WorldNow(stick[i + 1]), thick, colour);
                }

                var head = fake.WorldNow("j_kao");
                var (hx, hy) = At(head + (head - fake.WorldNow("j_kubi")) * 0.8f);
                Dot(left, top, hx, hy, 10f, (230, 200, 180));
                var (sx, sy) = At(spot);
                Dot(left, top, sx, sy, 3.2f, (90, 220, 120));
            }

            _ = (footOn, name);
        }

        public void Save(string file)
            => System.IO.File.WriteAllBytes(file, (byte[])typeof(HandPicture).GetMethod("Png", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.Invoke(null, [across * Cell, down * Cell, rgb])!);
    }

    /// <summary> "things-saved FOLDER WHO [size=..] [frame=..] [draw=FILE]": a real body of a saved scene puts its hand on a bench, tables, shelves and walls. </summary>
    public static unsafe void ThingsOnSavedScene(string folder, string who, string[] args)
    {
        float Number(string name, float otherwise) => args.FirstOrDefault(a => a.StartsWith(name + "=", StringComparison.Ordinal)) is { } said && float.TryParse(said[(name.Length + 1)..], NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n : otherwise;
        var scene = ReadScene(folder);
        var body = scene.Bodies.First(b => b.Label.Contains(who, StringComparison.OrdinalIgnoreCase));
        var frame = (int)Number("frame", -1f);
        var pose = frame >= 0 ? scene.Frames[frame].Before[scene.Bodies.IndexOf(body)] : null;
        using (var fake = FakeOf(body))
        {
            fake.Skel->Transform.Scale = new Vector3(Number("size", 0.96f));
            var world = new World { HandsEnabled = true };
            world.Engine.AllowActs = true;
            var me = world.Add(fake, "Me", body.Setup);
            (me.IsLocal, me.Setup.Plugs, me.Setup.Sockets, me.Setup.LeanOver) = (true, [], [], false);
            foreach (var hand in me.Setup.Hands ?? [])
                (hand.Enabled, hand.Touch, hand.PinTo) = (true, false, string.Empty);
            world.Run(3);
            var arm = me.Hands.First(h => h.Standard && h.IsRight);
            var floor = me.Feet.Min(f => f.GripWorld.Y);
            Console.WriteLine(FormattableString.Invariant($"head at {fake.WorldNow("j_kao").Y - floor:F2} m, shoulder {arm.ShoulderWorld.Y - floor:F2}, reach {arm.ReachWorld:F2}; room: hips {me.ReachStands.Room.Level * 100f:F0} cm, down {me.ReachStands.Room.Down * 100f:F0}, up {me.ReachStands.Room.Up * 100f:F1}"));
            foreach (var ahead in new[] { 0.2f, 0.35f, 0.5f, 0.65f })
            {
                float Highest(bool body)
                {
                    var high = 0f;
                    for (var y = 0.3f; y < 2.6f; y += 0.01f)
                    {
                        if (LinkEngine.ThingWhyNot(arm, new Vector3(arm.ShoulderWorld.X, floor + y, ahead), -Vector3.UnitZ, 1f, body) == null)
                            high = y;
                    }

                    return high;
                }

                Console.WriteLine(FormattableString.Invariant($"  a wall {ahead * 100f:F0} cm ahead: the hand gets to {Highest(false):F2} m, with the whole body to {Highest(true):F2} m"));
            }
        }

        var file = args.FirstOrDefault(a => a.StartsWith("draw=", StringComparison.Ordinal))?[5..];
        var sheet = file != null ? new ThingSheet(5, 3) : null;
        foreach (var footOn in new[] { false, true })
        {
            Console.WriteLine($"{body.Label}, {(pose == null ? "at rest" : $"as it stood in frame {frame}")}, Lean over off{(footOn ? ", its left foot on a step" : string.Empty)}:");
            foreach (var t in TryThings(body, Number("size", 0.96f), leans: false, footOn, pose, footOn ? null : sheet, args.Contains("teasing") ? BendPose.Teasing : BendPose.Neutral))
                Console.WriteLine(FormattableString.Invariant($"  {t.Name,-13} {(t.Held ? $"held, {t.Off * 100f:F1} cm off" : $"NOT HELD ({t.Why})"),-34} right: {t.RightWhy ?? "gets there",-22} left: {t.LeftWhy ?? "gets there",-22} bowed {t.Bowed,2:F0}, hollow {t.Hollow,2:F0}, back {t.Lean,2:F0}, knees {t.Sink * 100f:F0}, hips on {t.Aside * 100f:+0;-0;0}, heel {t.Heel * 100f:+0;-0;0}, {t.Kick * 1000f:F0} mm a frame{(t.Back ? string.Empty : ", NOT BACK")}"));
        }

        if (file != null)
            sheet!.Save(file);
    }
}
