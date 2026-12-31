using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Entwine.Anims;
using Entwine.Deform;
using Entwine.Pairing;

namespace Entwine.Tests;

/// <summary> Two or three computers that share one mailbox in memory, each with all of the wire side there is: the live box, the boxes of an animation and the session; and a stand-in for the tab and the
/// bodies, which does what <see cref="IAnimPairs"/> asks of them. Time goes on as the test lets it. </summary>
internal static partial class AnimsPairTests
{
    private const string Aria = "Aria Vale@73", Mira = "Mira Sol@42", Brio = "Brio Two@42";

    /// <summary> The way from one computer to the mailbox: what gets lost on it, comes late, twice or after what was sent later. </summary>
    private sealed class Line(Stage stage) : IMailbox, ILiveMail
    {
        private readonly MemoryMailbox box = stage.Box;
        private readonly List<(long Due, MailKind Kind, string Address, byte[] Data, string Token)> way = [];

        /// <summary> Nothing gets through either way. </summary>
        public bool Down;

        /// <summary> How many milliseconds a box or an answer is on its way, which whoever sends it waits for. </summary>
        public int Way;

        /// <summary> What becomes of a write: how many milliseconds later it is there, each time it is; nothing at all for one that is lost and nobody says so; null for no answer. Without it every
        /// write is there at once. </summary>
        public Func<MailKind, long[]?>? Fate;

        /// <summary> How many boxes of each sort went out, and the addresses they went to. </summary>
        public int Live, Boxes;
        public readonly List<string> Asked = [];

        public bool CarriesLive => box.CarriesLive;

        public Task<PutResult> PutAsync(MailKind kind, string address, byte[] data, string token, CancellationToken cancel)
        {
            _ = kind == MailKind.Live ? Live++ : Boxes++;
            if (Down)
                return Task.FromResult(PutResult.Unreachable);
            if (Fate == null)
            {
                stage.Now += Way;
                var result = box.PutAsync(kind, address, data, token, cancel);
                stage.Now += Way;
                return result;
            }

            if (Fate(kind) is not { } times)
                return Task.FromResult(PutResult.Unreachable);

            foreach (var late in times)
                way.Add((stage.Now + late, kind, address, data, token));
            Arrive();
            return Task.FromResult(PutResult.Stored);
        }

        public Task<MailRead?> ReadAsync(MailKind kind, IReadOnlyList<string> addresses, IReadOnlyDictionary<string, string>? have, CancellationToken cancel, TimeSpan hold = default)
        {
            if (kind == MailKind.Box)
                Asked.AddRange(addresses);
            if (Down)
                return Task.FromResult<MailRead?>(null);
            var read = box.ReadAsync(kind, addresses, have, cancel, hold);
            stage.Now += Way;
            return read;
        }

        /// <summary> What was on its way and is there by now. </summary>
        public void Arrive()
        {
            foreach (var letter in way.Where(l => l.Due <= stage.Now).OrderBy(l => l.Due).ToList())
            {
                way.Remove(letter);
                box.PutAsync(letter.Kind, letter.Address, letter.Data, letter.Token, default).Wait();
            }
        }
    }

    private sealed class Screen
    {
        private readonly Stage stage;
        private readonly long ahead;

        /// <summary> How far this computer's own clock on the wall is off. </summary>
        public long Wall;
        private readonly Func<ushort>? first;
        private readonly List<AnimIn> heard = [];

        public readonly string Me;
        public readonly byte[] Device = RandomNumberGenerator.GetBytes(32);
        public readonly Line Line;
        public PairLive Live = null!;
        public AnimBoxes Boxes = null!;
        public AnimSession Anims = null!;

        /// <summary> Whom it is paired with and sees; whose Entwine is too old, as pairing would say. </summary>
        public List<PairLink> Links = [];
        public readonly HashSet<string> Sight = new(StringComparer.Ordinal), Older = new(StringComparer.Ordinal);

        /// <summary> Its plugin does nothing at all, as after a crash. </summary>
        public bool Off;

        /// <summary> What this one's own rules say of any animation, and what the user presses once asked: null for nothing yet. </summary>
        public bool May = true, CallsAdult;

        /// <summary> Their adult content is off: they are asked for every single one. </summary>
        public bool Each;
        public bool? Says;

        /// <summary> What this one's user picked for their pairs, as on the page for that; that they press the tick with a yes;
        /// that they are at something else; and how often the pairs were kept. </summary>
        public readonly Dictionary<string, PairRule> Picked = new(StringComparer.Ordinal);
        public bool Ticks, Busy;
        public int Kept;

        /// <summary> When one that begins by itself came up, by the clock of the test, and their titles. </summary>
        public readonly List<long> StartsAt = [];
        public readonly List<string> Starts = [];
        private ushort starting;

        /// <summary> The tab's own speed, how far the animation is on this screen, and which one that is. </summary>
        public float Wish = 1f;
        public double Clock;
        public ushort Plays;

        /// <summary> When that was, by the clock on the wall of the test. </summary>
        public long At;

        /// <summary> How often the user was asked, the titles asked, and what ended by itself. </summary>
        public int Toasts;
        public readonly List<string> Titles = [];
        public readonly List<AnimEnding> Endings = [];
        private ushort shown;
        private int readAt = -1;

        /// <summary> Something was laid on this screen that its user never said yes to, nor asked for. </summary>
        public readonly List<string> Uncalled = [];
        private readonly HashSet<ushort> own = [], adults = [], forGood = [];
        private bool said, saidAdult;

        public Screen(Stage stage, string me, long ahead, long wall, Func<ushort>? first)
        {
            (this.stage, Me, this.ahead, Wall, this.first) = (stage, me, ahead, wall, first);
            Line = new Line(stage);
            Start();
        }

        public long Now => stage.Now + ahead;

        /// <summary> The plugin begins anew. </summary>
        public void Start()
        {
            Live = new PairLive(Line, () => Now, () => stage.Now + Wall);
            Boxes = new AnimBoxes(Line, () => Now);
            Anims = Session(first);
            (Plays, shown, Off) = (0, 0, false);
        }

        /// <summary> As PairRules has it, which needs the plugin's settings: "animtwice" looks at the two together. </summary>
        private PairRule RuleFor(PairLink link) => Picked.GetValueOrDefault(link.Identity) ?? new PairRule();

        /// <summary> The user picks something for a pair. </summary>
        public void Pick(string who, Action<PairRule> how)
        {
            var next = Picked.GetValueOrDefault(who)?.Copy() ?? new PairRule { Identity = who, Own = true };
            how(next);
            Picked[who] = next;
        }

        /// <summary> The rules as pairing has them made, by what is picked. </summary>
        public AnimSession Session(Func<ushort>? first) => new(() => Now, first)
        {
            Plays = (link, yes) => RuleFor(link) switch
            {
                { NoPlays: true } => PairPlays.Never,
                { Close: var close } => link.Light || close == PairClose.HandsOff || yes <= PairPlays.Ask ? PairPlays.Ask : close < PairClose.All ? PairPlays.Everyday : yes,
            },
            Grown = link => RuleFor(link).Close == PairClose.All,
            Picks = (link, yes) => (link.Yes, link.AsksAgain, Kept) = (yes, false, Kept + 1),
            AsksAgain = (link, again) => (link.AsksAgain, Kept) = (again, Kept + 1),
            Paused = link => RuleFor(link).PausedUntil != 0,
        };

        /// <summary> The pair of this one's that goes by this name. </summary>
        public PairLink Link(string who) => Links.First(link => link.Identity == who);

        public AnimPal Pal(string who) => new(who, who.Split('@')[0], 200 + who.Length, (ulong)who.Length);

        /// <summary> A build from before the two could be set apart: it says nothing of that, and hears nothing of it. </summary>
        public bool BeforeApart;

        /// <summary> 1.9.2: it says and hears that, but nothing of the one whose spot it is. </summary>
        public bool BeforeHost;

        /// <summary> 1.10.0: it takes the usual boxes only. </summary>
        public bool BeforeLong;

        public bool Ask(string who, AnimParcel parcel, LineUpOffset apart = default)
        {
            var asked = Anims.Ask(Pal(who), parcel, apart);
            if (asked)
                own.Add(Number());
            return asked;
        }

        /// <summary> The number of the user's question, as the session has it. </summary>
        private ushort Number()
        {
            var mine = typeof(AnimSession).GetField("asks", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(Anims)!;
            return (ushort)mine.GetType().GetField("Number")!.GetValue(mine)!;
        }

        public void Look()
        {
            var seen = Links.Where(l => Sight.Contains(l.Identity)).ToList();
            if (BeforeHost || BeforeApart)
                Live.Knows = ToolsWire.ThisBuild & ~ToolsWire.Knows.Movers;
            if (BeforeLong)
                Live.Knows = ToolsWire.ThisBuild & ~ToolsWire.Knows.Longs;
            Live.Update(Me, Device, seen, seen, [Me, .. Sight]);
            Anims.See(Me, Device, Links, seen.Select(l => Pal(l.Identity)).ToList(), Older.ToDictionary(who => who, _ => AnimSession.Older),
                Sight.Where(who => Live.KnowsOf(who)?.HasFlag(ToolsWire.Knows.Longs) != false && !stage.All.First(s => s.Me == who).BeforeLong).ToHashSet());
        }

        /// <summary> One frame: first the tab and the bodies, then pairing, then the rounds with the mailbox. </summary>
        public void Frame()
        {
            if (Off)
                return;

            var seconds = Math.Min((stage.Now - At) / 1000.0, 1.0);
            At = stage.Now;
            Act(seconds);
            Look();
            heard.Clear();
            Live.TakeAnims(heard);
            foreach (var one in heard)
                Anims.Hear((BeforeApart || BeforeHost) && one.Said is { } heardThere ? one with { Said = heardThere with { Apart = BeforeApart ? null : heardThere.Apart, Host = null } } : one);
            Over();
            Anims.Step(Boxes);
            Over();
            foreach (var who in Anims.Known)
            {
                var word = Anims.Says(who, out var news);
                Live.SayAnim(who, (BeforeApart || BeforeHost) && word is { } all ? all with { Apart = BeforeApart ? null : all.Apart, Host = null } : word, news);
            }

            Live.WriteAsync(default).Wait();

            // The real mailbox holds a question until something is written; this one answers at once, so it is asked when something was.
            if (Line.Down || readAt != stage.Box.LivePuts)
            {
                var reads = stage.Box.LiveReads;
                Live.ReadAsync(default).Wait();
                if (stage.Box.LiveReads != reads)
                    readAt = stage.Box.LivePuts;
            }

            Boxes.PutAsync(default).Wait();
            Boxes.FetchAsync(default).Wait();
        }

        /// <summary> With nothing on any more a yes from before is worth nothing; and what this user asked for themself is a yes once it is on. </summary>
        private void Over()
        {
            if (Anims.Duet is not { } on)
                (Plays, said, saidAdult) = (0, false, false);
            else if (own.Contains(on.Number))
                (said, saidAdult) = (true, saidAdult || on.Parcel.Adult);
            else if (forGood.Contains(on.Number))
                (said, saidAdult) = (true, saidAdult || adults.Contains(on.Number));
        }

        private void Act(double seconds)
        {
            while (Anims.TakeEnding(out _, out var why))
                Endings.Add(why);

            if (Anims.Question is { } question)
            {
                if (!question.Show)
                {
                    if (CallsAdult || question.Parcel.Adult)
                        adults.Add(question.Number);
                    Anims.Judge(question, May, CallsAdult, Each, Busy);
                }
                else if (question.Starts)
                {
                    if (starting != question.Number)
                    {
                        starting = question.Number;
                        StartsAt.Add(stage.Now);
                        Starts.Add(question.Parcel.Title);
                    }

                    // The user's yes for good, once they had their time to stop it.
                    if (stage.Now - StartsAt[^1] >= 2900)
                        forGood.Add(question.Number);
                    if (Busy)
                        Anims.AskFirst(question);
                }
                else
                {
                    if (shown != question.Number)
                    {
                        (shown, Toasts) = (question.Number, Toasts + 1);
                        Titles.Add(question.Parcel.Title);
                    }

                    if (Says is { } answer)
                    {
                        if (answer)
                            (said, saidAdult) = (true, saidAdult || adults.Contains(question.Number));
                        Anims.Answer(question, answer, Ticks && Anims.MayAlways(question));
                    }
                }
            }
            else
            {
                shown = 0;
            }

            Over();
            if (Anims.Duet is not { } on)
                return;

            if (Plays != on.Number && Anims.Beat.Where(Now) >= 0)
            {
                if (!said || adults.Contains(on.Number) && !saidAdult && !own.Contains(on.Number))
                    Uncalled.Add($"{on.Parcel.Title} #{on.Number}{(said ? " for adults" : string.Empty)}");
                (Plays, Clock) = (on.Number, Anims.Beat.Where(Now));
            }
            else if (Plays != 0)
            {
                // Held against where it would be without: a slow frame alone is nothing to take up.
                var (speed, there) = (Anims.Beat.Speed, Clock + seconds * Anims.Beat.Speed);
                Clock += seconds * (speed + (Plays == on.Number ? Anims.Beat.Catch(there, Now) : 0f));
            }

            if (Plays != 0)
                Anims.Goes(Clock, Wish);
        }

        public bool Both(Screen other) => Anims.Duet is { } mine && other.Anims.Duet is { } theirs && mine.Number == theirs.Number && mine.Mine != theirs.Mine && mine.AtMine != theirs.AtMine
            && mine.Parcel.Mark == theirs.Parcel.Mark;
    }

    private sealed class Stage
    {
        public long Now = 1_800_000_000_000;
        public readonly MemoryMailbox Box;
        public readonly byte[] AriaMira = RandomNumberGenerator.GetBytes(32), AriaBrio = RandomNumberGenerator.GetBytes(32), MiraBrio = RandomNumberGenerator.GetBytes(32);
        public readonly Screen A, M, B;

        /// <summary> The computers' own clocks are hours and seconds apart. </summary>
        public Stage(Func<ushort>? first = null)
        {
            Box = new MemoryMailbox { Live = true, Clock = () => Now };
            A = new Screen(this, Aria, -1_700_000_000_000, 1500, first) { Links = [Pair(Mira, AriaMira), Pair(Brio, AriaBrio)] };
            M = new Screen(this, Mira, 7_000_000, -900, first) { Links = [Pair(Aria, AriaMira), Pair(Brio, MiraBrio)] };
            B = new Screen(this, Brio, 0, 0, first) { Links = [Pair(Aria, AriaBrio), Pair(Mira, MiraBrio)] };
            foreach (var (one, others) in new[] { (A, new[] { Mira, Brio }), (M, [Aria, Brio]), (B, [Aria, Mira]) })
                one.Sight.UnionWith(others);
            Run(100);
        }

        public Screen[] All => [A, M, B];

        /// <summary> Lets time pass in frames of 50 ms, up to when something is true: false when it never was. </summary>
        public bool Run(double milliseconds, Func<bool>? until = null)
        {
            for (var passed = 0.0; passed < milliseconds; passed += 50)
            {
                Now += 50;
                foreach (var one in All)
                    one.Line.Arrive();
                foreach (var one in All)
                    one.Frame();
                if (until?.Invoke() == true)
                    return true;
            }

            return false;
        }

        /// <summary> Both play what Aria asked for, and Mira said yes to. </summary>
        public bool Together(AnimParcel parcel)
        {
            M.Says = true;
            var came = A.Ask(Mira, parcel) && Run(4000, () => A.Plays != 0 && A.Plays == M.Plays && A.Both(M));
            M.Says = null;
            return came;
        }

        /// <summary> How far the two screens are apart, in seconds. </summary>
        public double Apart => Math.Abs(A.Clock - M.Clock - (A.At - M.At) / 1000.0 * A.Anims.Beat.Speed);

        /// <summary> What lies in the boxes of whoever sends, as the other one opens it: how many bytes in each of the usual ones, and in those behind them that were ever used. </summary>
        public int[] Lies(string sender, byte[] secret)
            => Enumerable.Range(0, AnimParcel.MostBoxes).Select(i => PairCrypto.AnimAddress(secret, sender, AnimParcel.Slot(i))).Select(at => Box.Peek(MailKind.Box, at) is { } blob
                && PairCrypto.TryOpenAnim(secret, sender, at, blob, out var piece) ? piece.Length : -1).Where((size, i) => i < AnimParcel.UsualBoxes || size >= 0).ToArray();
    }

    private static PairLink Pair(string identity, byte[] secret) => new() { Identity = identity, Name = identity.Split('@')[0], World = "World", Secret = Convert.ToBase64String(secret) };

    private static (BoneMotion First, BoneMotion Second)? danced;

    /// <summary> An animation to ask with; for adults only by what its sender says. </summary>
    private static AnimParcel Dance(string title, bool adult = false, int asker = 0)
    {
        var (one, two) = danced ??= Dances();
        return AnimParcel.Make(title, adult, string.Empty, true, null, asker, one, two)!;
    }
}
