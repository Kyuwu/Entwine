using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary>
/// What the checks of a hug's and a placed hand's steadiness share: a scene of two players with hugs on, a way to
/// sway a body as an idle animation does, and ways to catch a bone jumping or a hand changing hands back and forth.
/// </summary>
internal static class SceneKit
{
    public const int Right = 0;
    public const int Left = 1;

    /// <summary> The bones a jump would show on: the upper body, the head and face, both elbows and both wrists. </summary>
    public static readonly (string Name, int Partial)[] UpperBody =
    [
        ("j_sebo_b", 0), ("j_kubi", 0), ("j_kao", 0), ("j_f_face", 1),
        ("j_ude_b_r", 0), ("j_ude_b_l", 0), ("j_te_r", 0), ("j_te_l", 0),
    ];

    /// <summary> Both elbows and both wrists. </summary>
    public static readonly (string Name, int Partial)[] Arms = [("j_ude_b_r", 0), ("j_ude_b_l", 0), ("j_te_r", 0), ("j_te_l", 0)];

    /// <summary> How far a point is from a line between two points, at its nearest. </summary>
    public static float FromBar(Vector3 p, Vector3 a, Vector3 b)
    {
        var ab = b - a;
        var share = Math.Clamp(Vector3.Dot(p - a, ab) / MathF.Max(ab.LengthSquared(), 1e-12f), 0f, 1f);
        return Vector3.Distance(p, a + ab * share);
    }

    /// <summary>
    /// The first body (the user's own): hugs on, right hand takes hold from 60 cm, left from 20, both reach out at
    /// 20 cm, waist and thighs offered. The second (a pair): hugs on and six places offered.
    /// </summary>
    public static (World World, Member A, Member B) FieldScene(FakeCharacter one, FakeCharacter two, bool pairFirst = false)
    {
        var world = new World { HandsEnabled = true, PlainHands = true };
        Member a, b;
        if (pairFirst)
        {
            b = world.Add(two, "Brio Two");
            a = world.Add(one, "Aria Vale");
        }
        else
        {
            a = world.Add(one, "Aria Vale");
            b = world.Add(two, "Brio Two");
        }

        a.IsLocal = true;
        a.Setup.Hugs = true;
        a.Setup.Plugs = [];
        a.Setup.Hands![Right].GrabDistance = 0.6f;
        a.Setup.Hands[Left].GrabDistance = 0.2f;
        foreach (var hand in a.Setup.Hands)
        {
            hand.Touch = true;
            hand.TouchDistance = 0.2f;
        }

        b.Kin = Kin.Pair;
        b.Setup.Hugs = true;
        foreach (var id in new[] { PartTemplates.Thighs, PartTemplates.Cheeks, PartTemplates.Head, PartTemplates.Shoulders, PartTemplates.Waist, PartTemplates.Hips })
            PartTemplates.Set(b.Setup, id, true);
        PartTemplates.Set(a.Setup, PartTemplates.Waist, true);
        PartTemplates.Set(a.Setup, PartTemplates.Thighs, true);
        return (world, a, b);
    }

    /// <summary> How far the engine has moved a bone from where the animation has it, in the world. </summary>
    public static Vector3 Off(FakeCharacter body, string name, int partial = 0) => body.WorldNow(name, partial) - Animated(body, name, partial);

    /// <summary> Where the animation has a bone this frame, in the world. </summary>
    public static Vector3 Animated(FakeCharacter body, string name, int partial = 0)
        => body.World(body.Partials[partial].Bones[body.Partials[partial].IndexOf(name)].Pos);

    public static int Count(World world, string prefix, int from = 0) => world.Notes.Skip(from).Count(n => n.StartsWith(prefix, StringComparison.Ordinal));

    /// <summary> Moves every bone but the root, as an idle animation sways the body; the character itself stays put. </summary>
    internal sealed class IdleSway
    {
        private readonly List<(FakeBone Bone, Vector3 Pos)> rest = new();

        public IdleSway(FakeCharacter body)
        {
            foreach (var partial in body.Partials)
            {
                foreach (var bone in partial.Bones)
                {
                    if (bone.Name != "n_root")
                        rest.Add((bone, bone.Pos));
                }
            }
        }

        public void Set(Vector3 model)
        {
            foreach (var (bone, pos) in rest)
                bone.Pos = pos + model;
        }
    }

    /// <summary>
    /// Watches bones on one body for jumps, from one frame to the next, two ways: how much the engine's own change to
    /// a bone moves (<see cref="Off"/>), and how much further the bone goes in the world than the animation takes it
    /// that frame. The second is what the eye sees as a jump while the whole body turns fast: a hand that stays on
    /// somebody's back while its own body spins round changes the engine's part a lot, yet moves not at all.
    /// </summary>
    internal sealed class Jumps
    {
        private readonly FakeCharacter body;
        private readonly (string Name, int Partial)[] bones;
        private readonly Dictionary<string, (Vector3 Off, Vector3 Now, Vector3 Animated, Vector3 Step)> last = new();
        public readonly Dictionary<string, (float Most, int Frame)> Worst = new(), WorstBeyond = new();

        /// <summary>
        /// How much a bone's step in the world differs from its step the frame before: a snap shows as a kick, a fast
        /// but smooth swing does not.
        /// </summary>
        public readonly Dictionary<string, (float Most, int Frame)> WorstKick = new();
        private int frame;

        public Jumps(FakeCharacter body, params (string, int)[] bones)
        {
            this.body = body;
            this.bones = bones;
        }

        public void Sample()
        {
            foreach (var (name, partial) in bones)
            {
                var animated = Animated(body, name, partial);
                var now = body.WorldNow(name, partial);
                var off = now - animated;
                var step = Vector3.Zero;
                if (last.TryGetValue(name, out var was))
                {
                    step = now - was.Now;
                    Keep(Worst, name, Vector3.Distance(off, was.Off));
                    Keep(WorstBeyond, name, Vector3.Distance(now, was.Now) - Vector3.Distance(animated, was.Animated));
                    if (frame > 1)
                        Keep(WorstKick, name, Vector3.Distance(step, was.Step));
                }

                last[name] = (off, now, animated, step);
            }

            frame++;
        }

        /// <summary> The worst kick of any bone watched. </summary>
        public (string Name, float Most, int Frame) MaxKick() => Of(WorstKick);

        private void Keep(Dictionary<string, (float Most, int Frame)> into, string name, float step)
        {
            if (!into.TryGetValue(name, out var w) || step > w.Most)
                into[name] = (step, frame);
        }

        /// <summary> The worst change of the engine's part of any bone watched. </summary>
        public (string Name, float Most, int Frame) Max() => Of(Worst);

        /// <summary> The worst movement beyond the animation's own of any bone watched. </summary>
        public (string Name, float Most, int Frame) MaxBeyond() => Of(WorstBeyond);

        private static (string Name, float Most, int Frame) Of(Dictionary<string, (float Most, int Frame)> worst)
        {
            if (worst.Count == 0)
                return (string.Empty, 0f, 0);

            var m = worst.MaxBy(kv => kv.Value.Most);
            return (m.Key, m.Value.Most, m.Value.Frame);
        }

        public float Of(string name) => Worst.TryGetValue(name, out var w) ? w.Most : 0f;

        public override string ToString() => string.Join(", ", Worst.Select(kv => $"{kv.Key} {kv.Value.Most * 100f:F1} cm @{kv.Value.Frame}"));
    }

    /// <summary> Who moves each hand, by the engine's own account (HandState.Use), frame by frame. </summary>
    internal sealed class Owners
    {
        private readonly Dictionary<HandState, List<(int Frame, HandUse Use)>> seen = new();
        private int frame;

        public void Sample(IEnumerable<HandState> hands)
        {
            foreach (var hand in hands)
            {
                if (!seen.TryGetValue(hand, out var list))
                    seen[hand] = list = new();
                if (list.Count == 0 || list[^1].Use != hand.Use)
                    list.Add((frame, hand.Use));
            }

            frame++;
        }

        /// <summary> A use that had a hand, lost it to another, and took it back, all within two seconds. </summary>
        public List<string> Fights()
        {
            var fights = new List<string>();
            foreach (var (hand, all) in seen)
            {
                // An act of the player's own is no fight: it takes the hand and gives it back, as it is meant to.
                var list = all.Where(x => x.Use is not (HandUse.None or HandUse.Act)).ToList();
                for (var i = 2; i < list.Count; i++)
                {
                    if (list[i].Use == list[i - 2].Use && list[i - 1].Use != list[i].Use && list[i].Frame - list[i - 2].Frame < 120)
                        fights.Add($"{hand.Owner.Label} {hand.Setup.Name}: {list[i - 2].Use}@{list[i - 2].Frame}, {list[i - 1].Use}@{list[i - 1].Frame}, {list[i].Use}@{list[i].Frame}");
                }
            }

            return fights;
        }

        public string Story(HandState hand) => seen.TryGetValue(hand, out var l) ? string.Join(" ", l.Select(x => $"{x.Frame}:{x.Use}")) : string.Empty;
    }
}
