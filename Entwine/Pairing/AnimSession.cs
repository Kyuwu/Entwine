using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using Entwine.Deform;

namespace Entwine.Pairing;

/// <summary> The rules of an animation played with a pair: who asked whom, whether a yes covers it, which one is on and when it is over. One pair at a time.
/// A pair's question never begins anything by itself: that takes the user's own yes, one they gave that pair for good (<see cref="Plays"/>), or their own question. </summary>
internal sealed partial class AnimSession(Func<long>? ticks = null, Func<ushort>? first = null) : IAnimPairs
{
    /// <summary> From a yes to the beginning on both screens: time for the other one to hear of it. </summary>
    public static readonly TimeSpan Lead = TimeSpan.FromSeconds(1);

    /// <summary> How long the user has to answer; and how long whoever asked waits, for any word at all and altogether. </summary>
    public static readonly TimeSpan AskedFor = TimeSpan.FromSeconds(30), WordWithin = TimeSpan.FromSeconds(10), WaitsFor = TimeSpan.FromSeconds(50);

    /// <summary> What plays is over when nothing was heard of the other for this long; and how long an answer stays in the box after the question is gone. </summary>
    public static readonly TimeSpan SilentFor = TimeSpan.FromSeconds(3), AnswerKept = TimeSpan.FromSeconds(10);

    /// <summary> After a no the same one is not shown to the user again before this, longer after each: a yes, or an hour without a question, forgets them. </summary>
    public static readonly TimeSpan[] AfterNo = [TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(10)];
    private static readonly TimeSpan NoForgotten = TimeSpan.FromHours(1);

    /// <summary> The same after one that ran out, but never longer: somebody who is away from the keyboard said nothing. </summary>
    public static readonly TimeSpan AfterNone = TimeSpan.FromSeconds(30);

    /// <summary> Between two questions of the same one that are shown, whatever came of the first; and twice as long after each more in a row that was gone again before the user answered, up to the second:
    /// who asks, takes it back and asks again is no bother either. </summary>
    public static readonly TimeSpan BetweenQuestions = TimeSpan.FromSeconds(5), MostBetween = TimeSpan.FromMinutes(10);

    /// <summary> So long a question waits for that to be over; for longer whoever asks is told at once, as they would have given up by the time the user could answer. </summary>
    private static readonly TimeSpan HeldFor = TimeSpan.FromSeconds(10);

    /// <summary> A pace is another one from this on; and one that glides is told at once when it is so far from what was told last, and once it has come to rest. </summary>
    private const float PaceStep = 0.005f, PaceNews = 0.1f;
    private static readonly TimeSpan PaceRests = TimeSpan.FromMilliseconds(200);

    /// <summary> So near what both are to be at, in seconds, a screen is taken to have begun: until then its clock is still that of the one before. </summary>
    private const double Begun = 1.0;

    private const long LongAgo = long.MinValue / 2;

    private readonly Func<long> ticks = ticks ?? (() => Environment.TickCount64);
    private readonly Func<ushort> first = first ?? (() => (ushort)RandomNumberGenerator.GetInt32(1, 65536));

    /// <summary> What one of two has said to the other's questions, and what that keeps back. </summary>
    private struct Nos
    {
        /// <summary> How many no's in a row, and how many questions in a row that went away again unanswered; when the last no was, and the last one that ran out. </summary>
        private int count, gone;
        private long at, noneAt, askedAt;

        public Nos() => (at, noneAt, askedAt) = (LongAgo, LongAgo, LongAgo);

        /// <summary> For how long the last no still counts, in milliseconds. </summary>
        public readonly long NoFor(long now) => count > 0 ? Math.Max(at + Milliseconds(AfterNo[Math.Min(count, AfterNo.Length) - 1]) - now, 0) : 0;

        /// <summary> What is said to a question now without asking anybody; nothing when somebody may be asked. </summary>
        public readonly AnimReply Holds(long now) => NoFor(now) > 0 ? AnimReply.No : now - noneAt < Milliseconds(AfterNone) ? AnimReply.RanOut : AnimReply.None;

        /// <summary> How long it has to be between the last question that was shown and the next, in milliseconds. </summary>
        public readonly long Between => Math.Min(Milliseconds(BetweenQuestions) << Math.Clamp(gone - 1, 0, 10), Milliseconds(MostBetween));

        public void Asked(long now)
        {
            if (now - askedAt > Milliseconds(NoForgotten))
                (count, gone) = (0, 0);
            askedAt = now;
        }

        public void No(long now) => (count, at) = (count + 1, now);
        public void RanOut(long now) => noneAt = now;
        public void Gone() => gone++;
    }

    /// <summary> What is known of a pair in this session. </summary>
    private sealed class Peer
    {
        public AnimPal Pal;
        public bool InSight;
        public long SeenAt = LongAgo;

        /// <summary> When the mailbox got their newest box, and which run of their plugin wrote it. </summary>
        public long HeardAt = LongAgo;
        public uint Run;

        /// <summary> The latest number either of the two asked with; 0 for none yet. </summary>
        public ushort Latest;

        /// <summary> The number of their question that was answered last, or is open here, and what was said to it: nothing any more once they no longer ask, but it is not taken for a new one. </summary>
        public ushort Answers;
        public AnimReply Reply;
        public long AnsweredAt = LongAgo;

        /// <summary> What the user said to their questions, and they to the user's. </summary>
        public Nos Here = new(), There = new();

        /// <summary> When a question of theirs was last before the user's eyes. </summary>
        public long ShownAt = LongAgo;

        /// <summary> How long until the next one may be, in milliseconds. </summary>
        public long Waits(long now) => Math.Max(ShownAt + Here.Between - now, 0);

        /// <summary> For how long the user cannot ask them after a no, in words that are only made anew when they change. </summary>
        public (int For, string Words) Not = (0, string.Empty);

        /// <summary> Their Entwine says how the two are set apart by hand, and so shows it too. </summary>
        public bool KnowsApart;

        /// <summary> What went into their box as news last. </summary>
        public AnimShared? Told;
    }

    /// <summary> A question of the user's. </summary>
    private sealed class Mine(ushort number, AnimParcel parcel, long since, LineUpOffset apart)
    {
        public readonly ushort Number = number;
        public readonly AnimParcel Parcel = parcel;
        public readonly long Since = since;

        /// <summary> How the two are set apart in it as it begins. </summary>
        public readonly LineUpOffset Apart = apart;

        /// <summary> Since when they can hear of it, once all of it is in the boxes; and their last word to it. </summary>
        public long? SaidAt;
        public long WordAt = LongAgo;
    }

    /// <summary> A question of the pair's. </summary>
    private sealed class Theirs(ushort number, byte boxes, uint mark, float speed, LineUpOffset apart, long since)
    {
        public readonly ushort Number = number;
        public readonly byte Boxes = boxes;
        public readonly uint Mark = mark;
        public readonly long Since = since;

        /// <summary> The pace it would begin at. </summary>
        public float Speed = speed;

        /// <summary> And how the two would be set apart in it. </summary>
        public readonly LineUpOffset Apart = apart;
        public AnimParcel? Parcel;

        /// <summary> Since when it is looked at whether the user may be asked; what came of that; and since when they are. </summary>
        public long? LooksAt;
        public bool Judged, May, Adult;
        public long? ShownAt;

        /// <summary> The user is asked whatever yes they gave for good, as they are at something else; and so is every single one, with adult content off. </summary>
        public bool AsksFirst, Each;

        /// <summary> Nobody is asked: it begins by itself in so many milliseconds, last counted at that moment. </summary>
        public bool Starts;
        public long Left, CountedAt;
    }

    private readonly Dictionary<string, Peer> peers = new(StringComparer.Ordinal);

    /// <summary> Every pair that was in sight in this session: whom <see cref="Says"/> may have a word for. </summary>
    public List<string> Known { get; } = [];

    private readonly Queue<(AnimPal Pal, AnimEnding Why)> endings = new();
    private static readonly Dictionary<string, string> Nobody = new();

    private string me = string.Empty;
    private byte[] device = [];
    private IReadOnlyList<PairLink> links = [];
    private IReadOnlyDictionary<string, string> whyNot = Nobody;

    /// <summary> Whose Entwine plays a long one too. </summary>
    private IReadOnlySet<string>? longs;

    /// <summary> The one anything is on with: a question either way, or what plays. </summary>
    private Peer? with;
    private Mine? asks;
    private Theirs? theirs;

    /// <summary> The question the user's one takes the place of, which their box says until that one is in the boxes: with no word at all in between they would take it that the user is gone. </summary>
    private Mine? before;

    /// <summary> Questions of the user's that a later one took the place of, or that were taken back, a moment ago: a yes to them may be on its way. </summary>
    private readonly List<(Mine Question, long At, bool Back)> lately = [];

    /// <summary> What lies in the user's boxes: the last one asked with, for as long as anything may come of it or it plays. </summary>
    private AnimParcel? lies;

    /// <summary> What the yes covers on this side, by what the user said yes to or asked for: nothing, everyday ones, those for adults too.
    /// Their yes for good covers nothing here: that is looked at anew for each one. </summary>
    private int covers;
    private const int Everyday = 1, Adults = 2;

    private byte turn;
    private bool leads, swapped;

    /// <summary> When the user last changed the pace. </summary>
    private long pacedAt = LongAgo;

    /// <summary> Something was on with them under this yes: when they say that nothing is any more, they stopped. And since when their box says that another one is on; or, when
    /// <see cref="unheard"/>, that they still ask for the very one that is on here: then they did not hear of it yet. </summary>
    private bool confirmed, unheard;
    private long? otherSince;

    /// <summary> When this one began here, or was said yes to: before that nobody could have heard of it. </summary>
    private long beganAt = LongAgo;

    /// <summary> This screen has begun with it; and how fast it alone would let it run, not a number while that was not said yet. </summary>
    private bool begun;
    private float wish = float.NaN;

    /// <summary> The first one of a yes: the user's own pace is not known to both yet. </summary>
    private bool fresh;

    private static long Milliseconds(TimeSpan time) => (long)time.TotalMilliseconds;

    // ---- for pairing ----

    /// <summary> How things are, every look around: who the user is, whom they are paired with, who of those is in sight, and why some of them cannot be asked: their Entwine is older, or has not been heard
    /// of. Whoever is no longer a pair, or a user who is no longer there, ends it at once; whoever is out of sight a little later (<see cref="Step"/>). </summary>
    public void See(string identity, byte[] key, IReadOnlyList<PairLink> pairs, IReadOnlyList<AnimPal> pals, IReadOnlyDictionary<string, string> why, IReadOnlySet<string>? takeLong = null)
    {
        var now = ticks();
        if (identity != me)
        {
            End(AnimEnding.Over);

            // Out of the world for a moment, the same one comes back: what was said no to stays so.
            if (identity.Length > 0 && lastMe != identity)
            {
                peers.Clear();
                Known.Clear();
                lastMe = identity;
            }
        }

        (me, device, links, whyNot, longs) = (identity, key, pairs, why, takeLong);
        foreach (var peer in peers.Values)
            peer.InSight = false;
        foreach (var pal in pals)
        {
            if (!peers.TryGetValue(pal.Identity, out var peer))
            {
                peers[pal.Identity] = peer = new Peer();
                Known.Add(pal.Identity);
            }

            (peer.InSight, peer.SeenAt) = (true, now);
            if (peer.Pal == pal)
                continue;

            peer.Pal = pal;
            if (peer != with)
                continue;
            Duet = Duet is { } on ? on with { Pal = pal } : null;
            Question = Question is { } asked ? asked with { Pal = pal } : null;
        }

        if (with is { } still && LinkWith(still.Pal.Identity) == null)
            End(AnimEnding.Over);
        if (!Same(Pals, pals))
            Pals = [.. pals];
    }

    /// <summary> The user as last seen in the world. </summary>
    private string lastMe = string.Empty;

    private static bool Same(IReadOnlyList<AnimPal> a, IReadOnlyList<AnimPal> b)
    {
        if (a.Count != b.Count)
            return false;
        for (var i = 0; i < a.Count; i++)
        {
            if (a[i] != b[i])
                return false;
        }

        return true;
    }

    private PairLink? LinkWith(string identity)
    {
        foreach (var link in links)
        {
            if (link.Identity == identity && link.IsFor(me))
                return link;
        }

        return null;
    }

    /// <summary> A newer box of a pair's was read. </summary>
    public void Hear(in AnimIn heard)
    {
        if (!peers.TryGetValue(heard.From, out var peer) || LinkWith(heard.From) == null)
            return;

        var now = ticks();
        var said = heard.Said ?? default;
        if (heard.Said != null)
            peer.KnowsApart = said.Apart != null;
        if (peer.Run != heard.Run)
        {
            // Their plugin began anew and knows nothing of what was on.
            if (peer.Run != 0 && with == peer && theirs != null)
                Forget(peer, now);
            if (peer.Run != 0 && with == peer && Duet != null)
                End(AnimEnding.Over);
            Settle();
            (peer.Run, peer.Answers, peer.Reply) = (heard.Run, 0, AnimReply.None);
        }

        peer.HeardAt = Math.Max(peer.HeardAt, heard.Written);
        foreach (var number in (ReadOnlySpan<ushort>)[said.Plays, said.Asks])
        {
            if (number != 0 && (peer.Latest == 0 || AnimShared.Wins(number, peer.Latest, false)))
                peer.Latest = number;
        }

        if (peer.Answers != 0 && said.Asks == peer.Answers)
            peer.AnsweredAt = now;
        else
            peer.Reply = AnimReply.None;

        if (with != null && with != peer)
        {
            // Whoever was first stays.
            if (said.Asks != 0 && said.Asks != peer.Answers)
                Reply(peer, said.Asks, AnimReply.Cannot);
            return;
        }

        if (with != null)
            HearOfOurs(peer, said, heard.TheirsWinsTies, now);
        if (theirs != null && said.Asks != theirs.Number)
            Forget(peer, now);
        if (said.Asks != 0 && said.Asks != peer.Answers && said.Asks != Duet?.Number && (Duet == null || AnimShared.Wins(said.Asks, Duet.Number, heard.TheirsWinsTies))
            && (asks == null || AnimShared.Wins(said.Asks, asks.Number, heard.TheirsWinsTies)))
            HearQuestion(peer, said, now);
        Settle();
    }

    /// <summary> What the one it is on with says to the user's question, and of what plays. </summary>
    private void HearOfOurs(Peer peer, in AnimShared said, bool theirsWinsTies, long now)
    {
        // Their yes: they play it. Also to one the user was done with a moment ago, or the two screens would go apart; one that was taken back only while something is on.
        var plays = said.Plays;
        if (plays != 0 && plays != Duet?.Number)
        {
            if (asks is { SaidAt: not null } mine && mine.Number == plays)
            {
                asks = null;
                Begin(peer, mine.Number, mine.Parcel, true, !said.Here, mine.Parcel.Adult, said.Beat, said.Turn, false, said.Swapped, ApartOf(said) ?? mine.Apart, HostOf(said) ?? default);
            }
            else if (lately.FindIndex(was => was.Question.Number == plays && (Duet != null || !was.Back)) is var at and >= 0)
            {
                var gone = lately[at].Question;
                Begin(peer, gone.Number, gone.Parcel, true, !said.Here, gone.Parcel.Adult, said.Beat, said.Turn, false, said.Swapped, ApartOf(said) ?? gone.Apart, HostOf(said) ?? default);
            }
        }

        if (Duet is { } on)
        {
            if (plays == on.Number)
            {
                (confirmed, unheard, otherSince) = (true, false, null);
                if (said.Leads && (said.Turn == turn && !leads || AnimShared.Later(said.Turn, turn, theirsWinsTies)))
                    Follow(on, said);
            }
            else if (plays == 0 && (said.Asks == 0 || confirmed))
            {
                // It was on there and no longer is, or they were gone before it began. What they ask now they ask anew. Who asked for it all along until now gave up, without having heard the yes.
                End(unheard && now - otherSince > Milliseconds(SilentFor) ? AnimEnding.Silent : AnimEnding.Over);
                return;
            }
            else if (otherSince == null || unheard != (said.Asks == on.Number))
            {
                (otherSince, unheard) = (now, said.Asks == on.Number);
            }
        }

        if (asks is not { SaidAt: not null } open || said.Answers != open.Number)
            return;

        switch (said.Reply)
        {
            case AnimReply.Heard:
                open.WordAt = now;
                break;
            case AnimReply.No:
                peer.There.No(now);
                EndAsking(peer, AnimEnding.SaidNo);
                break;
            case AnimReply.RanOut:
                peer.There.RanOut(now);
                EndAsking(peer, AnimEnding.RanOut);
                break;
            case AnimReply.Cannot:
            case AnimReply.Later:
                EndAsking(peer, said.Reply == AnimReply.Later ? AnimEnding.Later : AnimEnding.Cannot);
                break;
        }
    }

    /// <summary> How the two are set apart in what plays there; null when they said nothing of that: while they ask for another one it is about that one, and one from before never says it. </summary>
    private static LineUpOffset? ApartOf(in AnimShared said) => said.Asks == 0 ? said.Apart : null;

    /// <summary> And where the one whose spot it is was put: the two only count together. </summary>
    private static LineUpOffset? HostOf(in AnimShared said) => said.Asks == 0 ? said.Host : null;

    /// <summary> Pace, parts and clock are theirs, and how the two are set apart. </summary>
    private void Follow(AnimDuet on, in AnimShared said)
    {
        (turn, leads, Beat, Apart, Host) = (said.Turn, false, said.Beat, ApartOf(said) ?? Apart, HostOf(said) ?? Host);
        if (swapped != said.Swapped)
            (swapped, Duet) = (said.Swapped, on with { Mine = 1 - on.Mine });
    }

    /// <summary> They ask, and it is a question that counts. </summary>
    private void HearQuestion(Peer peer, in AnimShared said, long now)
    {
        peer.Here.Asked(now);

        // While something is on, their next one may be covered by the yes, and so may any by a yes for good: that is only known once it was looked at.
        if (Duet == null && Allowed(peer) <= PairPlays.Ask && Kept(peer, now) is var kept and not AnimReply.None)
        {
            Reply(peer, said.Asks, kept);
            return;
        }

        // Somebody who may start none keeps nobody from asking them.
        if (asks != null && Allowed(peer) == PairPlays.Never)
        {
            Reply(peer, said.Asks, AnimReply.Cannot);
            return;
        }

        // Both ask, and theirs counts: the user's own is gone without a word.
        if (asks != null)
            (asks, lies) = (null, null);
        with = peer;
        Reply(peer, said.Asks, AnimReply.Heard);
        theirs = new Theirs(said.Asks, said.Boxes, said.Mark, said.Beat.Speed, said.Apart ?? default, now);
    }

    /// <summary> What is said at once to a question of theirs that the user would have to be asked for; nothing when the user may be, now or in a moment. </summary>
    private static AnimReply Kept(Peer peer, long now)
        => peer.Here.Holds(now) is var held and not AnimReply.None ? held : peer.Waits(now) > Milliseconds(HeldFor) ? AnimReply.Later : AnimReply.None;

    private void Reply(Peer peer, ushort number, AnimReply reply) => (peer.Answers, peer.Reply, peer.AnsweredAt) = (number, reply, ticks());

    /// <summary> Every frame: what ran out is over, what came is taken in, and what is due begins. </summary>
    public void Step(AnimBoxes? boxes)
    {
        var now = ticks();
        Aim(boxes);
        if (with is { } peer)
        {
            SeePicks(peer);
            var unseen = !peer.InSight && now - peer.SeenAt > Milliseconds(SilentFor);
            if (Duet != null && (unseen || now - Math.Max(peer.HeardAt, beganAt) > Milliseconds(SilentFor)))
                End(confirmed ? AnimEnding.Gone : AnimEnding.Silent);
            else if (Duet != null && now - otherSince > Milliseconds(unheard ? WordWithin : SilentFor))
                End(unheard ? AnimEnding.Silent : AnimEnding.Over);

            // A question stands for as long as whoever asked it waits for a word: their line may be away for a moment.
            if (theirs != null && (unseen || now - peer.HeardAt > Milliseconds(WordWithin)))
                Forget(peer, now);
            if (asks is { } mine)
                StepMine(peer, mine, boxes, now);
            if (theirs is { } question)
                StepTheirs(peer, question, boxes, now);
            Settle();
        }

        lately.RemoveAll(was => now - was.At > Milliseconds(SilentFor));
        Aim(boxes);

        // One that the user is not to be asked for yet is on its way without a word.
        Sending = asks is { SaidAt: null } goes ? new AnimWay(boxes?.Sent ?? 0, goes.Parcel.Bytes.Length) : default;
        Receiving = with is { } from && theirs is { Parcel: null } comes && (from.Waits(now) == 0 || Allowed(from) > PairPlays.Ask) && Allowed(from) != PairPlays.Never ? new AnimComes(from.Pal, comes.Number, new AnimWay(boxes?.Got ?? 0, comes.Boxes * AnimParcel.BoxBytes)) : null;
    }

    /// <summary> Says what is to lie in the user's boxes, and what is wanted out of theirs. </summary>
    private void Aim(AnimBoxes? boxes)
    {
        var link = with != null ? LinkWith(with.Pal.Identity) : null;
        boxes?.Lay(link, me, device, lies);
        if (theirs is { Parcel: null } question)
            boxes?.Fetch(link, new AnimShared(0, question.Number, question.Boxes, question.Mark));
        else
            boxes?.Fetch(null, default);
    }

    private void StepMine(Peer peer, Mine mine, AnimBoxes? boxes, long now)
    {
        if (mine.SaidAt is not { } said)
        {
            if (boxes is { Laid: true })
                mine.SaidAt = now;
            else if (boxes is { LayFailed: true } || now - mine.Since > Milliseconds(WordWithin))
                EndAsking(peer, AnimEnding.NotSent);
        }
        else if (now - Math.Max(said, mine.WordAt) > Milliseconds(WordWithin) || now - said > Milliseconds(WaitsFor))
        {
            EndAsking(peer, AnimEnding.Silent);
        }
    }

    private void StepTheirs(Peer peer, Theirs question, AnimBoxes? boxes, long now)
    {
        if (question.Parcel == null && boxes?.TryTake(out var parcel) == true)
        {
            if (parcel == null)
            {
                Refuse(peer, question, AnimReply.Cannot, now);
                return;
            }

            question.Parcel = parcel;
        }

        if (question.ShownAt is { } shown)
        {
            peer.ShownAt = now;
            if (!Lets(peer, question.Adult))
            {
                Refuse(peer, question, AnimReply.Cannot, now, answered: true);
                return;
            }

            if (question.Starts)
            {
                StepStarts(peer, question, now);
                return;
            }

            if (now - shown <= Milliseconds(AskedFor))
                return;
            peer.Here.RanOut(now);
            Refuse(peer, question, AnimReply.RanOut, now, answered: true);
            return;
        }

        if (question.Parcel is not { } here)
        {
            if (now - question.Since > Milliseconds(WordWithin))
                Refuse(peer, question, AnimReply.Cannot, now);
            return;
        }

        // Too soon after the last one was shown. With nothing on it is not even looked at before that is over: a refusal that comes at once would tell whoever asks how the user has set things, and the
        // user would see nothing of it. Of a pair with a yes for good that is looked at first: neither a no nor a wait keeps back what is not asked.
        var (waits, starts) = (peer.Waits(now) > 0, ByItself(peer, question));
        if (question.LooksAt is not { } looks)
        {
            if (waits && Duet == null && Allowed(peer) <= PairPlays.Ask)
                return;
            question.LooksAt = now;
            Question = new AnimQuestion(peer.Pal, question.Number, here, false, question.Apart);
        }
        else if (!question.Judged)
        {
            if (now - looks > Milliseconds(WordWithin))
                Refuse(peer, question, AnimReply.Cannot, now);
        }
        else if (!starts && Kept(peer, now) is var kept and not AnimReply.None)
        {
            Refuse(peer, question, kept, now);
        }
        else if (starts ? now - startedAt >= Milliseconds(BetweenStarts) : !waits)
        {
            if (!question.May)
            {
                Refuse(peer, question, AnimReply.Cannot, now);
                return;
            }

            (question.ShownAt, peer.ShownAt) = (now, now);
            if (starts)
                (question.Starts, question.Left, question.CountedAt, startedAt) = (true, Milliseconds(StartsAfter), now, now);
            Question = new AnimQuestion(peer.Pal, question.Number, here, true, question.Apart, starts);
        }
    }

    /// <summary> Their question is answered with this, and gone here. <paramref name="answered"/>: the user had their time to say something to it. </summary>
    private void Refuse(Peer peer, Theirs question, AnimReply reply, long now, bool answered = false)
    {
        Forget(peer, now, answered);
        Reply(peer, question.Number, reply);
        Settle();
    }

    /// <summary> Their question is gone here, without a word to it. Heard of again it is a question again. One that was gone before the user could answer counts: the next one waits longer. </summary>
    private void Forget(Peer peer, long now, bool answered = false)
    {
        if (theirs is { ShownAt: not null })
        {
            peer.ShownAt = now;
            if (!answered)
                peer.Here.Gone();
        }

        (theirs, Question) = (null, null);
        (peer.Answers, peer.Reply) = (0, AnimReply.None);
    }

    /// <summary> The user's question came to nothing. What plays goes on. </summary>
    private void EndAsking(Peer peer, AnimEnding why)
    {
        endings.Enqueue((peer.Pal, why));
        (asks, lies) = (null, null);
        Settle();
    }

    /// <summary> With nothing on any more the next one may ask, or be asked. </summary>
    private void Settle()
    {
        if (Duet != null || asks != null || theirs != null)
            return;

        lately.Clear();
        (with, covers, lies, allowed) = (null, 0, null, default);
    }

    /// <summary> All of it is over, and the yes with it. With <paramref name="why"/> the user is told, when it was theirs to lose. </summary>
    private void End(AnimEnding? why)
    {
        if (with is not { } peer)
            return;

        if (why is { } told && (Duet != null || asks != null))
            endings.Enqueue((peer.Pal, Duet == null && told == AnimEnding.Over ? AnimEnding.Silent : told));

        // They wait for an answer, or did not hear yet that it began here.
        if (theirs is { } question)
            Refuse(peer, question, AnimReply.Cannot, ticks());
        else if (Duet is { } on && !confirmed)
            Reply(peer, on.Number, AnimReply.Cannot);
        (Duet, Beat, asks, otherSince, confirmed, unheard, unasked, byThem) = (null, default, null, null, false, false, false, false);
        Settle();
    }

    /// <summary> It begins on this screen, or goes over from the one before. "mine": the user asked for it and the pair plays it already.
    /// "atMine": at the user's spot, which stays for the next ones. "apart" and "host" are how the two are set apart. </summary>
    private void Begin(Peer peer, ushort number, AnimParcel parcel, bool mine, bool atMine, bool adult, AnimBeat at, byte counted, bool lead, bool other, in LineUpOffset apart, in LineUpOffset host = default)
    {
        (turn, leads, swapped, Beat, Apart, Host) = (counted, lead, other, at, apart, host);
        (confirmed, unheard, otherSince, begun, beganAt) = (confirmed || mine, false, null, false, ticks());
        covers = Math.Max(covers, adult ? Adults : Everyday);
        (unasked, byThem) = (false, !mine);
        fresh = Duet == null;
        Duet = new AnimDuet(peer.Pal, number, parcel, (mine ? parcel.AskerPlays : 1 - parcel.AskerPlays) ^ (other ? 1 : 0), atMine);
        lately.RemoveAll(was => was.Question.Number == number);
        if (before?.Number == number)
            before = null;
        if (asks == null && lies != parcel)
            lies = null;
        (peer.Here, peer.There) = (new Nos(), new Nos());
    }

    /// <summary> What this pair's live box is to say; null for nothing. <paramref name="news"/>: it goes out at once, not with the next second's. </summary>
    public AnimShared? Says(string pair, out bool news)
    {
        news = false;
        if (!peers.TryGetValue(pair, out var peer))
            return null;

        var now = ticks();
        var ours = with == peer;
        var plays = ours ? Duet?.Number ?? 0 : 0;
        var open = !ours ? null : asks is { SaidAt: null } ? before : asks;
        var answers = peer.Reply != AnimReply.None && now - peer.AnsweredAt <= Milliseconds(AnswerKept);
        AnimShared? said = null;
        if (plays != 0 || open != null || answers)
        {
            var beat = plays != 0 ? Beat : new AnimBeat(now, 0.0, float.IsNaN(wish) ? 1f : wish);
            said = new AnimShared((ushort)plays, open?.Number ?? 0, (byte)(open?.Parcel.Boxes ?? 0), open?.Parcel.Mark ?? 0, answers ? peer.Answers : (ushort)0, answers ? peer.Reply : AnimReply.None,
                plays != 0 ? turn : (byte)0, plays != 0 && leads, plays != 0 && swapped, beat, ours && Duet is { AtMine: true }, open?.Apart ?? (plays != 0 ? Apart : default),
                open == null && plays != 0 ? Host : null);
        }

        news = said is { } next && peer.Told is { } last
            ? News(next) != News(last) || MathF.Abs(next.Beat.Speed - last.Beat.Speed) >= (now - pacedAt >= Milliseconds(PaceRests) ? PaceStep : PaceNews)
            : said != null || peer.Told != null;
        if (news)
            peer.Told = said;
        return said;

        // How the two are set apart is news of whoever leads: the other one only says back what it heard, and with an arrow held that would be a box for each step from both.
        static AnimShared News(in AnimShared all) => all with { Beat = default, Apart = all.Leads ? all.Apart : null, Host = all.Leads ? all.Host : null };
    }
}
