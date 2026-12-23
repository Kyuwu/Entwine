using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

internal static partial class EnteringTests
{
    /// <summary> One body of a saved scene alone on a stage: in the animation it was saved in, there and back again, in a size, a way of bending and at frame rates drawn by lot.
    /// It holds nothing and lets both hands be used. </summary>
    private sealed class SavedStage : IDisposable
    {
        public readonly SavedBody Body;
        public readonly FakeCharacter Fake;
        public readonly World World = new() { HandsEnabled = true };
        public readonly Member Me;
        public readonly Xform Root;
        public readonly float Size;

        /// <summary> Frames a second; 0 for ones of all lengths. </summary>
        public readonly float Pace;

        /// <summary> This frame's bones as the animation has them, before Entwine; and how long it has gone on, in seconds. </summary>
        public Xform[] Before = [];
        public float Clock;

        private readonly SavedScene scene;
        private readonly Random random;
        private readonly float length;
        private readonly int who, start;

        public SavedStage(SavedScene scene, int who, Random random)
        {
            (this.scene, this.who, this.random, Body) = (scene, who, random, scene.Bodies[who]);
            Fake = FakeOf(Body);
            World.Engine.AllowActs = true;
            Me = World.Add(Fake, "Me", Body.Setup);
            (Me.IsLocal, Me.Setup.Plugs, Me.Setup.Sockets, Me.Setup.LeanOver, Me.Setup.Hugs, Me.Setup.Kiss, Me.Setup.Holding) = (true, [], [], random.Next(2) == 0, false, false, false);
            Me.Setup.Bend = random.Next(2) == 0 ? BendPose.Neutral : BendPose.Teasing;
            foreach (var hand in Me.Setup.Hands ?? [])
                (hand.Enabled, hand.Touch, hand.PinTo) = (true, false, string.Empty);

            (Size, Pace, start) = (Between(0.7f, 1.35f), random.Next(4) switch { 0 => 30f, 1 => 60f, 2 => 144f, _ => 0f }, random.Next(scene.Frames.Count));
            length = scene.Frames.Sum(f => Math.Clamp(f.Dt, 1f / 240f, 0.1f));
            Root = new Xform(new Vector3(2f, 0f, -1f), Quaternion.CreateFromAxisAngle(Vector3.UnitY, Between(-3f, 3f)), new Vector3(Size));
        }

        private float Between(float low, float high) => low + (high - low) * random.NextSingle();

        /// <summary> A point given in the body's own terms (left, up, ahead, on a body of the usual size), in the world. </summary>
        public Vector3 At(Vector3 own) => Root.Pos + Vector3.Transform(own * Size, Root.Rot);

        /// <summary> One frame on, with these asks still wanted; how long it took. </summary>
        public float Step(IEnumerable<ActAsk> asks)
        {
            var dt = Pace > 0f ? 1f / Pace : random.Next(12) == 0 ? Between(0.03f, 0.06f) : Between(0.005f, 0.02f);
            Clock += dt;
            Before = PoseAt(Clock);
            Pose(Fake, Body, Root, Before);
            foreach (var ask in asks)
                ask.Quiet = 0f;
            World.Frame(dt);
            return dt;
        }

        private Xform[] PoseAt(float time)
        {
            var t = (time + start * length / scene.Frames.Count) % (2f * length);
            t = t > length ? 2f * length - t : t;
            for (var k = 0; k + 1 < scene.Frames.Count; k++)
            {
                var step = Math.Clamp(scene.Frames[k + 1].Dt, 1f / 240f, 0.1f);
                if (t > step)
                {
                    t -= step;
                    continue;
                }

                if (!scene.Frames[k].Present[who] || !scene.Frames[k + 1].Present[who])
                    break;
                var (from, to) = (scene.Frames[k].Before[who], scene.Frames[k + 1].Before[who]);
                var mixed = new Xform[from.Length];
                for (var i = 0; i < mixed.Length; i++)
                    mixed[i] = Mix(from[i], to[i], t / step);
                return mixed;
            }

            return scene.Frames[^1].Present[who] ? scene.Frames[^1].Before[who] : Body.RestModel;
        }

        public void Dispose() => Fake.Dispose();
    }
}
