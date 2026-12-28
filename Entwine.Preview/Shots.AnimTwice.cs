using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Entwine.Anims;
using Entwine.Deform;
using Entwine.Pairing;
using Entwine.Pairs;
using Entwine.Tests;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary>
/// What it takes to have an animation played by whole plugins: each has its own settings, its own Animations tab and pairing, both bodies and its own way to one made-up mailbox. They run by the clock on
/// the wall, as pairing does, so many evenings go on side by side: what takes thirty seconds takes them for all of them together.
/// </summary>
internal static partial class Shots
{
    /// <summary> One computer's way to the mailbox: what it puts or asks takes a while to get there, and the answer as long to come back. </summary>
    /// <param name="trip"> There and back, in milliseconds; either way takes up to a twentieth of that longer, and what the computer's own clock is late. </param>
    private sealed class SlowWay(MemoryMailbox box, int trip) : IMailbox, ILiveMail
    {
        /// <summary> Nothing gets through any more, either way. </summary>
        public volatile bool Cut;

        public bool CarriesLive => box.CarriesLive;

        private Task Way(CancellationToken cancel) => Task.Delay(trip / 2 + Random.Shared.Next(trip / 20 + 1), cancel);

        public async Task<PutResult> PutAsync(MailKind kind, string address, byte[] data, string token, CancellationToken cancel)
        {
            await Way(cancel).ConfigureAwait(false);
            if (Cut)
                return PutResult.Unreachable;
            var result = await box.PutAsync(kind, address, data, token, cancel).ConfigureAwait(false);
            await Way(cancel).ConfigureAwait(false);
            return Cut ? PutResult.Unreachable : result;
        }

        public async Task<MailRead?> ReadAsync(MailKind kind, IReadOnlyList<string> addresses, IReadOnlyDictionary<string, string>? have, CancellationToken cancel, TimeSpan hold = default)
        {
            await Way(cancel).ConfigureAwait(false);
            if (Cut)
                return null;
            var read = await box.ReadAsync(kind, addresses, have, cancel, hold).ConfigureAwait(false);
            await Way(cancel).ConfigureAwait(false);
            return Cut ? null : read;
        }
    }

    /// <summary> One computer: the plugin on it, its user, and the others as they are drawn on its screen. </summary>
    private sealed unsafe class Computer : IDisposable
    {
        /// <summary> Whose frame it is, for the lines of the log. </summary>
        public static Computer? Now;

        public readonly FakeGame Game = new();
        public readonly AnimService Service;
        public readonly SlowWay Way;
        public readonly string Name;
        public readonly Body Own;
        public readonly Dictionary<Computer, Body> Others = new();
        public readonly List<string> Log = new();

        /// <summary> Where the user stands and faces, as their own game has it: only a check changes that. The others see it a little later (<see cref="Late"/>). </summary>
        public Vector3 At;
        public float Yaw;

        /// <summary> How far from there they are drawn, as whoever sits on a chair is. </summary>
        public Vector3 Seat;
        private const long Late = 150;
        private readonly Queue<(long When, Vector3 At, float Yaw)> stood = new();

        /// <summary> The tab is open; the game hangs and gives no frame; and what a check does before each. </summary>
        public bool Open, Hangs;
        public Action<float>? Each;

        // What is watched all along: whether anybody's real place is written, whether anybody ever had anything of an animation on, how much further its clock went in a frame than its speed says (a jump),
        // how fast it was let run at the most, and how many questions the user was asked.
        public bool PlaceWritten, EverLaid, EverIn;
        public double Leaps, Fastest;
        public int Questions;

        private readonly double every;
        private readonly Stopwatch wall = Stopwatch.StartNew();
        private double due, last;
        private long frames;

        /// <summary> This computer had too much else to do a moment ago and left out frames, as a game that hangs: then an animation is behind on it, and that is nobody's fault here. </summary>
        public bool Stutters => wall.Elapsed.TotalSeconds < stuttered + 2.0;
        private double stuttered = -10.0;
        private double clockBefore = double.NaN;
        private Toast? toastBefore;

        public Computer(string name, string root, MemoryMailbox box, int trip, int rate, ClipBody bones, Vector3 at, float yaw, float size)
        {
            (Name, At, Yaw, every, Way) = (name, at, yaw, 1.0 / rate, new SlowWay(box, trip));
            Game.LogIn(name);
            (Game.Config.Enabled, Game.Config.AdultContent, Game.Config.IntimateMode, Game.Config.DebugSetups) = (true, true, true, false);
            (Game.Config.AnimSounds, Game.Config.AnimEffects) = (true, true);
            // What these evenings look at begins to play at once: standing still outside has an evening of its own (StandsOutside), which switches it on.
            Game.Config.AnimPauses = false;
            (Game.Config.AcceptPairRequests, Game.Config.Findable, Game.Config.AutoPair) = (false, false, false);
            Game.Config.SetupFor(name).Hugs = false;
            Game.Pairing.MailboxFactory = _ => Way;
            Game.Plugin.Intimate.Pace = new NotedPace();
            Own = Game.Add(name, AnimFake(bones, at, yaw, size), SetupSource.Mine);
            Game.Seat(Own, 0, 1);
            (Own.Member.Runtime.Race, Own.Member.Address, Bones, Size) = (bones.Model, 0x10000, bones, size);
            Service = new AnimService(Game.Plugin, Path.Combine(root, $"kept-{Guid.NewGuid():N}")) { ModsFolder = () => Path.Combine(root, "mods"), PretendBody = model => AnimsClipFiles.Person(0, model) };
            Game.Animations = Service;

            // The made-up game has somebody where they are drawn, but for the chair they sit on.
            var places = Game.Deformer.PlaceSource!;
            Game.Deformer.PlaceSource = member => places(member) is { } root ? root - (member == Own.Member ? Seat : Others.FirstOrDefault(other => other.Value.Member == member).Key?.Seat ?? default) : null;
        }

        public readonly ClipBody Bones;
        public readonly float Size;

        /// <summary> Somebody else is in sight here, and paired with the user when there is a secret of the two. </summary>
        public void Sees(Computer other, int index, string secret)
        {
            var body = Game.Add(other.Name, AnimFake(other.Bones, other.At, other.Yaw, other.Size), SetupSource.None);
            Game.Seat(body, index, (ulong)(1000 + index));
            (body.Member.Runtime.Race, body.Member.Address) = (other.Bones.Model, 0x10000 + index * 0x1000);
            Others[other] = body;
            Game.Player(other.Name, index);
            Game.Config.Links = [.. Game.Config.Links ?? [], new PairLink { Identity = other.Game.Identity, Name = other.Name, World = FakeGame.HomeWorldName, Mine = Game.Identity, Secret = secret }];
            Game.Config.PairingEnabled = true;
        }

        public Body Of(Computer other) => other == this ? Own : Others[other];
        public Body Partner => Others.First().Value;
        public AnimLayer Layer => Game.Deformer.Anims;

        private (Vector3 At, float Yaw) Stood(long now)
        {
            while (stood.Count > 1 && stood.ElementAt(1).When <= now - Late)
                stood.Dequeue();
            return stood.Count > 0 ? (stood.Peek().At, stood.Peek().Yaw) : (At, Yaw);
        }

        /// <summary> One frame when it is time for it: the plugin's part on the game's main thread, and then the render hook's. </summary>
        public void Step()
        {
            var time = wall.Elapsed.TotalSeconds;
            if (Hangs || time < due)
                return;

            // The render hook counts no more than a tenth of a second at once.
            var dt = (float)Math.Clamp(time - last, 0.0, 0.1);
            (last, due) = (time, Math.Max(due + every, time - every));
            var (now, went) = (Environment.TickCount64, time - lastFrame);
            if (went > 0.1)
                stuttered = time;
            Now = this;
            Game.Front();
            Each?.Invoke(dt);
            stood.Enqueue((now, At, Yaw));
            Own.Character.Place(At + Seat, Yaw, Size);
            foreach (var (other, body) in Others)
            {
                var (at, yaw) = other.Stood(now);
                body.Character.Place(at + other.Seat, yaw, body.Size());
            }

            Game.Plugin.Intimate.Tick();
            Game.Plugin.Tools.Tick();
            Service.Tick();
            Game.Plugin.Shots.Tick();
            if (Open)
                _ = Service.Tiles;
            Game.Pairing.Tick();
            if (frames++ % 8 == 0)
                Game.AssignFromLinks();
            var places = Game.Bodies.ConvertAll(GamePlace);
            Game.Frame(dt);
            Game.Plugin.Intimate.Draw();
            Now = null;

            (lastFrame, lastClock, lastSpeed) = (time, Layer.Clock, Layer.Speed);
            for (var i = 0; i < places.Count; i++)
                PlaceWritten |= GamePlace(Game.Bodies[i]) != places[i];
            EverLaid |= Laid;
            EverIn |= Own.Editor.Laid;
            if (Playing && clockBefore <= Layer.Clock)
                Leaps = Math.Max(Leaps, Layer.Clock - clockBefore - went * Layer.Speed);
            Fastest = Playing ? Math.Max(Fastest, Layer.Speed) : Fastest;
            clockBefore = Playing ? Layer.Clock : double.NaN;
            if (Toast is { } toast && !ReferenceEquals(toast, toastBefore))
                Questions++;
            toastBefore = Toast;
            Seen?.Invoke();
        }

        /// <summary> What a check looks at after each frame. </summary>
        public Action? Seen;

        private double lastFrame, lastClock, lastSpeed;

        /// <summary> Where the animation is on this screen at this very moment: between two frames it has gone on since the last one. </summary>
        public double Clock => lastClock + (wall.Elapsed.TotalSeconds - lastFrame) * lastSpeed;

        public bool Laid => Game.Bodies.Exists(body => body.Editor.Laid);
        public bool Playing => Layer.Plays && Service.State != AnimState.Nothing && Layer.Playing(Name) != null;

        /// <summary> Everybody on this screen is as the game has them, where the game has them. </summary>
        public bool Home => !Layer.Shows && Game.Bodies.TrueForAll(body => !body.Member.Present || body.Character.PoseIsUntouched(out _));

        public string Words => Service.Words;
        public AnimPerson PersonOf(Computer other) => Service.People.FirstOrDefault(p => p.Pair == other.Game.Identity);

        /// <summary> Why somebody cannot be asked: as the tab says it, or as pairing knows it where the tab was never opened. </summary>
        public string WhyNot(Computer other)
        {
            var pal = Game.Pairing.Anims.Pals.FirstOrDefault(p => p.Identity == other.Game.Identity);
            if (pal.Identity == null)
                return "nobody there";
            return Game.Pairing.Anims.WhyNot(pal) is { Length: > 0 } why ? why : !Open ? string.Empty : PersonOf(other).Pair is not { Length: > 0 } ? "not in the list" : Service.WhyNotWith(PersonOf(other));
        }
        public AnimTile Tile(string name) => Service.Tiles.First(t => t.Name == name);

        /// <summary> A click on a tile with them picked, as the tab does it. </summary>
        public void Click(string name, Computer with) => Click(Tile(name), with);

        public void Click(AnimTile tile, Computer with) => With(() =>
        {
            if (Service.With.Pair != with.Game.Identity)
                Service.Pick(PersonOf(with));
            Service.Play(tile);
        });

        public void Stop() => With(Service.Stop);

        /// <summary> What the user does between two frames, with the game's services this one's. </summary>
        public void With(Action does)
        {
            Now = this;
            Game.Front();
            does();
            Now = null;
        }

        public Toast? Toast => Game.Plugin.Toasts.All.LastOrDefault(t => t is { Leaving: false, Kind: ToastKind.Request });

        public void Press(string label) => With(() =>
        {
            var toast = Toast!;
            (toast.Answered, toast.Leaving) = (true, true);
            toast.Actions.First(a => a.Label == label).OnClick();
        });

        public void Tell(string what, params object[] with)
            => With(() => typeof(AnimService).GetMethod(what, BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(Service, with));

        /// <summary> A step in a direction, as somebody walks it, for so long. </summary>
        public void Walks(float seconds, float speed = 2.4f)
        {
            var left = seconds;
            Each = dt =>
            {
                At += new Vector3(speed * dt, 0f, 0f);
                if ((left -= dt) <= 0f)
                    Each = null;
            };
        }

        /// <summary> How many bytes lie in this user's boxes for an animation, the lock of 29 of each taken off. </summary>
        public int Lies(Computer with, MemoryMailbox box)
        {
            var secret = Game.Config.Links!.First(l => l.Identity == with.Game.Identity).SecretBytes()!;
            return Enumerable.Range(0, AnimParcel.MostBoxes).Sum(i => box.Peek(MailKind.Box, PairCrypto.AnimAddress(secret, Game.Identity, i)) is { } lies ? lies.Length - 29 : 0);
        }

        public void Dispose()
        {
            With(() =>
            {
                Service.Dispose();
                Game.Pairing.Dispose();
            });
            foreach (var body in Game.Bodies)
                body.Character.Dispose();
        }
    }

    /// <summary> How large a body is drawn, by the root it has. </summary>
    private static unsafe float Size(this Body body) => ((Vector3)body.Character.Skel->Transform.Scale).Y;

    /// <summary> What an evening waits for, and for how long at the most. </summary>
    private readonly record struct Wait(Func<bool> So, double Seconds);

    /// <summary> Two of them, or three, with one mailbox, and what they do. </summary>
    private sealed class Evening : IDisposable
    {
        public readonly string Called;
        public readonly MemoryMailbox Box = new() { Live = true, Holds = true, Clock = () => Environment.TickCount64 };
        public readonly List<Computer> Computers = new();

        /// <summary> What was waited for came about. </summary>
        public bool Came { get; private set; }

        /// <summary> How far apart the clocks of the first two are, the worst while this is looked at, in seconds. </summary>
        public bool Watches;
        public double Worst;

        private readonly IEnumerator<Wait> goes;
        private readonly Stopwatch wall = Stopwatch.StartNew();
        private double until;
        private Wait wait;
        public bool Over { get; private set; }

        /// <param name="trips"> How long each one's way to the mailbox and back takes, in milliseconds, and <paramref name="rates"/> how many frames a second each has: as many as there are of them. </param>
        /// <param name="bodies"> Of the first two; made-up ones without. </param>
        public Evening(string called, string root, int[] trips, int[] rates, Func<Evening, IEnumerable<Wait>> does, float size = 1f, (ClipBody First, ClipBody Second)? bodies = null)
        {
            var (first, second) = bodies ?? (AnimBones(101, true), AnimBones(801, false));
            Called = called;
            var place = new Vector3(3f, 0.2f, -2f);
            Computers.Add(new Computer("Aria Vale", root, Box, trips[0], rates[0], first, place, 40f, 1f));
            Computers.Add(new Computer("Mira Sol", root, Box, trips[1], rates[1], second, place + new Vector3(1.6f, 0.1f, 1.1f), 250f, size));
            if (trips.Length > 2)
                Computers.Add(new Computer("Juno Westlake", root, Box, trips[2], rates[2], AnimBones(801, false), place + new Vector3(-1.4f, 0f, 1.6f), 130f, 1f));
            for (var i = 0; i < Computers.Count; i++)
            {
                for (var j = 0; j < i; j++)
                {
                    var secret = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
                    Computers[i].Sees(Computers[j], 20 + j, secret);
                    Computers[j].Sees(Computers[i], 20 + i, secret);
                }
            }

            Aria.Open = true;
            goes = does(this).GetEnumerator();
            wait = new Wait(static () => true, 0.0);
        }

        public Computer Aria => Computers[0];
        public Computer Mira => Computers[1];

        public void Step()
        {
            if (Over)
                return;

            foreach (var screen in Computers)
                screen.Step();
            if (Watches && Aria.Playing && Mira.Playing && !Aria.Stutters && !Mira.Stutters)
                Worst = Math.Max(Worst, Math.Abs(Apart));
            Came = wait.So();
            if (!Came && wall.Elapsed.TotalSeconds < until)
                return;

            Over = !goes.MoveNext();
            if (Over)
                return;
            wait = goes.Current;
            until = wall.Elapsed.TotalSeconds + wait.Seconds;
        }

        /// <summary> How much further Aria's screen is in the animation than Mira's, at this very moment, in seconds. </summary>
        public double Apart => Aria.Clock - Mira.Clock;

        public void Check(string name, bool ok) => AnimCheck($"two screens, {Called}: {name}", ok);

        /// <summary> Both know what the other can do. </summary>
        public Wait Meet() => new(() => Aria.Service.Ready && Computers.TrueForAll(s => s.Others.Keys.All(o => s.WhyNot(o).Length == 0)), 15.0);

        public Wait Asked(Computer who) => new(() => who.Toast != null, 6.0);
        public Wait BothPlay() => new(() => Aria.Playing && Mira.Playing && Aria.Service.State == AnimState.Playing && Mira.Service.State == AnimState.Playing, 8.0);
        public Wait AllHome(double seconds = 8.0) => new(() => Computers.TrueForAll(s => s.Home && s.Service.State == AnimState.Nothing), seconds);
        public static Wait For(double seconds) => new(static () => false, seconds);

        /// <summary> Somebody clicks it with the other one picked, who says yes to it: both play it at the end. </summary>
        public IEnumerable<Wait> Begin(Computer who, Computer whom, string tile)
        {
            who.Open = true;
            yield return new Wait(() => who.Service.Ready && who.WhyNot(whom).Length == 0, 6.0);
            who.Click(tile, whom);
            yield return Asked(whom);
            if (!Came)
                yield break;
            whom.Press("Accept");
            yield return BothPlay();
        }

        /// <summary> How far apart the two screens have the hips, hands, heads and feet of the first two at this moment, in metres. </summary>
        public float Differ()
        {
            var most = 0f;
            foreach (var one in (ReadOnlySpan<Computer>)[Aria, Mira])
            {
                foreach (var bone in Watched)
                    most = MathF.Max(most, Vector3.Distance(Aria.Of(one).Character.WorldNow(bone), Mira.Of(one).Character.WorldNow(bone)));
            }

            return most;
        }

        public void Dispose()
        {
            goes.Dispose();
            foreach (var screen in Computers)
                screen.Dispose();
        }
    }

    /// <summary> Lets these evenings go on side by side until all are over. </summary>
    private static void GoOn(List<Evening> evenings)
    {
        void Hear(string line)
        {
            // What a worker writes is nobody's in particular.
            if (Computer.Now is { } screen && Environment.CurrentManagedThreadId == mainThread)
                screen.Log.Add(line);
        }

        mainThread = Environment.CurrentManagedThreadId;
        FileLog.Heard += Hear;
        try
        {
            while (evenings.Exists(evening => !evening.Over))
            {
                foreach (var evening in evenings)
                    evening.Step();
                Thread.Sleep(1);
            }
        }
        finally
        {
            FileLog.Heard -= Hear;
            foreach (var evening in evenings)
                evening.Dispose();
        }
    }

    private static int mainThread;

    /// <summary> What is looked at of a body to know that two pictures show the same. </summary>
    private static readonly string[] Watched = ["j_kosi", "j_te_l", "j_te_r", "j_kao", "j_asi_d_l", "j_asi_d_r", "n_sippo_e", "j_sk_f_c_l"];
    private static readonly int FirstToHang = Array.IndexOf(Watched, "n_sippo_e");

    /// <summary> Where the hips, hands, heads, feet, tails and skirts of two are in each moment of an animation, against the spot it is played at: as the user and a companion of theirs have it. </summary>
    private sealed class AsWithACompanion
    {
        /// <summary> How much of it was looked at, by its clock: a round of it. </summary>
        private readonly double from, seconds = 6.0;
        private readonly List<(double Clock, Vector3[] At)> seen = new();

        /// <summary> How far a hand of the one is from the one of the other that it holds, at the most. </summary>
        public float Gap;

        public AsWithACompanion(string root, string tile, float size)
        {
            using var scene = new AnimScene(root);
            PairScene.Wears(scene.Lina, AnimBones(801, false), 801, scene.At, 0f, size);
            scene.Click(tile);
            scene.Run(1.5f);
            Look(scene);
        }

        /// <summary> The same in a scene that has it on already. </summary>
        public AsWithACompanion(AnimScene scene, double most)
        {
            (from, seconds) = (scene.Layer.Clock, most);
            Look(scene);
        }

        private void Look(AnimScene scene)
        {
            for (var k = 0; k < (int)(seconds * 60.0); k++)
            {
                scene.Frame();
                var at = Of(scene.Aria, scene.Lina, scene.At, scene.Yaw);
                seen.Add((from > 0.0 ? scene.Layer.Clock : scene.Layer.Clock % seconds, at));
                Gap = MathF.Max(Gap, Vector3.Distance(at[1], at[Watched.Length + 2]));
            }

            seen.Sort((a, b) => a.Clock.CompareTo(b.Clock));
        }

        public static Vector3[] Of(Body first, Body second, Vector3 spot, float yaw)
            => [.. new[] { first, second }.SelectMany(body => Watched.Select(bone => Vector3.Transform(body.Character.WorldNow(bone) - spot, Quaternion.CreateFromAxisAngle(Vector3.UnitY, -yaw * MathF.PI / 180f))))];

        /// <summary> Tails and skirts count as well: not where one may be too long to have them sent. </summary>
        public bool Hangs = true;

        /// <summary> How far any of it is from there on a screen, in metres. </summary>
        public float Off(Vector3[] at, double clock)
        {
            if (from == 0.0)
                clock %= seconds;
            else if (clock < seen[0].Clock || clock > seen[^1].Clock)
                return 0f;
            var next = seen.FindIndex(s => s.Clock >= clock);
            var (a, b) = (seen[next <= 0 ? seen.Count - 1 : next - 1], seen[Math.Max(next, 0)]);
            var share = next <= 0 ? 0f : (float)((clock - a.Clock) / Math.Max(b.Clock - a.Clock, 1e-6));
            var most = 0f;
            for (var i = 0; i < at.Length; i++)
            {
                if (Hangs || i % Watched.Length < FirstToHang)
                    most = MathF.Max(most, Vector3.Distance(at[i], Vector3.Lerp(a.At[i], b.At[i], share)));
            }

            return most;
        }
    }
}
