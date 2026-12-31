using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Entwine.Bones;
using Entwine.Deform;
using Entwine.Pairing;
using Entwine.Windows;

namespace Entwine.Anims;

/// <summary> The Animations tab with a pair: a click asks them, and after a yes both screens lay the same movements at the same moment.
/// The other one is only drawn at the spot; nobody's real place, facing or emote is touched. </summary>
internal sealed partial class AnimService
{
    private const string TooFar = "Too far away. Stand closer.", NotDrawn = "Not while they are not drawn.", NotThere = "They are not on your Overview.", NotTheirs = "Not for their body.", OtherBody = "One of you has another body now.",
        AdultOff = "Adult content is off.", MailboxAway = "No answer from the Entwine server. Try again soon.";

    /// <summary> How long the bodies of the two may take to be seen, and how long they have to be ready and to stand still once it should begin, in milliseconds. </summary>
    private const long SeenWithin = 2000, BeginsWithin = 5000;

    /// <summary> Somebody stands who has been where they are for this long, in milliseconds, give or take so much, in metres. </summary>
    private const long StandsFor = 300;
    private const float StandsWithin = 0.05f;

    private const string ToastId = "animation_question";

    /// <summary> What goes on between the user and their pairs; null where there is no pairing. The checks have a made-up one. </summary>
    internal IAnimPairs? Pairs { get; set; }

    /// <summary> One that is played with a pair, or begins in a moment. </summary>
    private sealed class Duo
    {
        public required AnimDuet Duet;
        public required AnimPerson With;

        /// <summary> The tile the user clicked for it; null when the pair chose it. </summary>
        public AnimTile? Tile;

        /// <summary> It is for adults, by the user's own rules; what the header says while it plays, and what the log calls it. </summary>
        public required bool Adult;
        public required string Says, Called;
        public required long Since;

        /// <summary> Where the two are, and since when: it begins once both stand, as with a companion. What is waited for while it could be on already, empty for nothing; and the words for the pair. </summary>
        public (Vector3 At, long Since) Me, Them;
        public string Held = string.Empty;
        public required string Waits;

        public AnimBody[]? Bodies;
        public Task<(FittedMotion[]? Cast, double? Out)>? Work;
        public int WorkFor;

        /// <summary> The two made to measure, for the user having this part; -1 while there is nothing yet. And the moment of it at which the one who gives is just out, null for none
        /// (<see cref="OutMoment"/>). </summary>
        public FittedMotion[]? Cast;
        public int CastFor = -1;
        public double? Out;

        /// <summary> Its sounds and effects may be out of the user's own mods, though a pair chose it. </summary>
        public bool TheirMods;
        public bool Plays;

        /// <summary> How the two are set apart in it as it was looked at, or as the user has it themself. </summary>
        public LineUpOffset Apart;
    }

    /// <summary> What the two play now, and what takes its place in a moment. </summary>
    private Duo? duo, coming;
    private readonly AnimEnds duoEnds = new();

    /// <summary> Over as far as this screen goes: not begun again, however long pairing still has it. </summary>
    private AnimDuet? left;

    /// <summary> Who was picked before a pair's animation began here: who is with the user again once that pair is gone. </summary>
    private (AnimPerson With, bool Picked)? withBefore;

    /// <summary> The questions of the user's that may still get their yes, by the mark of what was sent. </summary>
    private readonly List<(uint Mark, AnimTile Tile)> sent = new();

    /// <summary> And what pairs sent that this Entwine said it may play, whether it is for adults by its own rules, and how the two were set apart in it: nothing else that came from somebody else is ever laid. </summary>
    private readonly List<(uint Mark, bool Adult, LineUpOffset Apart)> judged = new();
    private const int KeptMarks = 8;
    private readonly Dictionary<AnimTile, bool> tooLong = new(ReferenceEqualityComparer.Instance);

    /// <summary> The question of a pair's that is looked at, since when, and whether it was judged. </summary>
    private (string Pair, ushort Number, long Since, bool Judged) looksAt = (string.Empty, 0, 0, false);

    /// <summary> How the two move in it, being looked at on a worker. </summary>
    private Task<AnimLooked>? looks;

    /// <summary> And the one the user is asked now, since when. </summary>
    private AnimQuestion? shown;
    private bool shownAdult;
    private DateTime shownAt;

    /// <summary> Calls off the packing of a question nobody waits for any more. </summary>
    private CancellationTokenSource? packs;

    private string pairNot = string.Empty;

    // ---- who ----

    private AnimPal? PalOf(string identity)
    {
        if (identity.Length == 0 || Pairs?.Pals is not { } pals)
            return null;

        for (var i = 0; i < pals.Count; i++)
        {
            if (pals[i].Identity == identity)
                return pals[i];
        }

        return null;
    }

    /// <summary> The body of a pair in the scene: by its place in the game's table, as somebody else can have their name. Null while it is not there. With the gate held. </summary>
    private SceneMember? MemberOf(in AnimPal pal)
    {
        var scene = deformer.Scene;
        for (var i = 0; i < scene.Count; i++)
        {
            if (scene[i] is { Slot: { IsSet: true } slot, FromCompanion: false } member && slot.ObjectIndex == pal.ObjectIndex && slot.GameObjectId == pal.GameObjectId && member.Name != deformer.LocalName)
                return member;
        }

        return null;
    }

    /// <summary> The body of whoever is picked. With the gate held. </summary>
    private SceneMember? BodyOf(AnimPerson person)
        => person.Joins != AnimJoins.SaysYes ? person.Name.Length > 0 ? deformer.Find(person.Name) : null : PalOf(person.Pair) is { } pal ? MemberOf(pal) : null;

    /// <summary> The pairs in sight, for the list; but none whose body takes no part in this. With the gate held. </summary>
    private void GatherPairs()
    {
        if (Pairs?.Pals is not { } pals)
            return;

        var plays = (coming ?? duo)?.With;
        for (var i = 0; i < pals.Count; i++)
        {
            var pal = pals[i];
            if (TakesNoPart(MemberOf(pal)))
                continue;
            gathered.Add(new AnimPerson(pal.Name, AnimJoins.SaysYes, pal.Identity));
            if (plays?.Pair == pal.Identity)
                plays = null;
        }

        // Out of sight for a moment: pairing says when that is over.
        if (plays is { } still)
            gathered.Add(still);
    }

    public string WhyNotWith(AnimPerson person)
    {
        if (person.Joins != AnimJoins.SaysYes)
            return string.Empty;

        lock (deformer.Gate)
            return WhyNotPair(person);
    }

    /// <summary> Why this pair cannot be asked now; empty when they can. With the gate held; makes no new text. </summary>
    private string WhyNotPair(AnimPerson person)
    {
        if (Pairs is not { } pairs || PalOf(person.Pair) is not { } pal)
            return NotDrawn;
        if (pairs.WhyNot(pal) is { Length: > 0 } why)
            return why;
        return WhyNotNear(deformer.Find(deformer.LocalName), MemberOf(pal));
    }

    /// <summary> Why the one cannot be drawn where the other stands, for an animation; empty when they can. </summary>
    private static string WhyNotNear(SceneMember? own, SceneMember? them)
    {
        if (them is not { Present: true, Runtime.Race: not 0 })
            return them == null ? NotThere : NotDrawn;
        if (TakesNoPart(them))
            return NotTheirs;
        // Not finite is not near. And who sits on a chair is drawn a step from where the game has them, which counts as well.
        return own != null && Vector3.Distance(own.Place, them.Place) <= LineUpMath.MostAway && !(Vector3.Distance(own.Stands, them.Stands) > LineUpMath.MostAway) ? string.Empty : TooFar;
    }

    /// <summary> What is said of a tile with a pair picked: that their Entwine takes it for one for adults though it is none here, as it knows it by its title alone. </summary>
    public string Note(AnimTile tile)
    {
        if (tile.Solo)
            return with.Joins == AnimJoins.SaysYes ? Lones is { AnySees: true } ? AllSee : OnlyYou : string.Empty;
        if (with.Joins != AnimJoins.SaysYes || tile.Adult)
            return string.Empty;
        if (!plainly.TryGetValue(tile, out var plain))
            plainly[tile] = plain = Finder.IsEveryday(tile.Anim.Title);
        if (!plain && asksFor.Who != with.Name)
            asksFor = (with.Name, $"{with.First} is asked for it as 18+.");
        return plain ? string.Empty : asksFor.Words;
    }

    private readonly Dictionary<AnimTile, bool> plainly = new(ReferenceEqualityComparer.Instance);
    private (string Who, string Words) asksFor = (string.Empty, string.Empty);

    // ---- the user asks ----

    /// <summary> A tile was clicked with a pair picked. What the two play already goes on until they say yes to this one, or need not be asked any more. </summary>
    private void AskPair(AnimTile tile)
    {
        // The one that plays, clicked while another is asked for: that question is taken back.
        if ((coming ?? duo) is { Tile: { } on } && on.Id == tile.Id)
        {
            TakeBack("taken back");
            return;
        }

        // One the user plays alone has nobody to wait with them.
        if (round is { Pair.Length: 0 })
            End("a pair is asked for another one");

        round = new Round { Tile = tile, With = with.Name, Pair = with.Pair, Mine = MineOf(tile), Since = Time() };
        sorry = null;
        lock (deformer.Gate)
            layer.Ask();
        ends.Choose();
        FileLog.Write($"animations: {Called(tile)} is chosen, with {with.Name}, a pair; you are {(round.Mine == 0 ? "the first" : "the second")} of the two");
    }

    /// <summary> The user's question is gone, and what plays goes on. </summary>
    private void TakeBack(string why)
    {
        if (round is not { Pair.Length: > 0 } was)
            return;

        FileLog.Write($"animations: {Called(was.Tile)} with {was.With}: {why}");
        round = null;
        lock (deformer.Gate)
            layer.Ask();

        // Also when this one was not on its way yet: until then they are asked for the one clicked before it.
        if (was.Sent || Pairs is { Asking: true })
            Pairs?.TakeBack();
    }

    /// <summary> Brings the user's question on its way, a step at a time: the two are looked at, both movements are packed on a worker, and then it is sent. After that it is up to the pair. </summary>
    private void TickAsk(Round asks, IAnimPairs pairs, long now, float dt)
    {
        if (asks.Tile.Adult && WhyNotGrown(asks.Person) is { Length: > 0 } grown)
        {
            TakeBack(AnimWhy.NothingAdult);
            sorry = (asks.Tile, grown, now);
            return;
        }

        var sees = Sees(asks);
        if (ends.Why(sees, dt, plays: false, asks.Tile.Adult) is { Length: > 0 } why)
        {
            // The pair sees the question go, and the user reads why it did.
            var words = sees.NoPart && !OwnNoPart() ? $"Not with {asks.First}." : asks.Tile.Adult && !sees.Adult ? AdultOff : PalOf(asks.Pair) is { } gone ? WhyNotYet(gone, waits: true) : NotDrawn;
            TakeBack(why);
            sorry = (asks.Tile, words.Length > 0 ? words : $"No answer from {asks.First}.", now);
            return;
        }

        if (asks.Sent)
        {
            // Not answered and not out any more: the two asked each other, and theirs counts.
            if (!pairs.Asking)
                round = null;
            return;
        }

        if (asks.Bodies == null)
        {
            lock (deformer.Gate)
            {
                if (BodyOf(asks.Person) is not { Present: true } them)
                    return;
                if (!layer.Asks)
                    layer.Ask(deformer.LocalName, them.Name);
                asks.Bodies = layer.TakeSeen();
            }

            if (asks.Bodies == null)
                return;

            // Now it is known what the two are, and with that who takes which part.
            look = true;
            See();
            asks.Mine = MineOf(asks.Tile);
            var (from, tile, mine, bodies) = (library!, asks.Tile, asks.Mine, asks.Bodies);
            int[] races = mine == 0 ? [bodies[0].Bones.Model, bodies[1].Bones.Model] : [bodies[1].Bones.Model, bodies[0].Bones.Model];
            var calls = asks.Packs = packs = new CancellationTokenSource();
            LearnPicks(from, tile, now: true);
            var longer = asks.Longer = pairs.TakesLong(asks.Pair);
            asks.Pack = Task.Run(() => (AnimCast.Pack(from, tile, races, mine, BodyOf, out var no, calls.Token, longer), no), calls.Token);
        }

        if (asks.Pack is not { IsCompleted: true } packed)
            return;

        asks.Pack = null;
        var (parcel, not) = packed.IsCompletedSuccessfully ? packed.Result : (null, packed.Exception != null ? Kind(packed.Exception) : "it was called off");
        if (parcel == null)
        {
            var words = not != AnimTogether.TooLong ? NotReadable : asks.Longer ? not : AnimTogether.TooLongForOlder;
            TakeBack($"cannot be sent: {(not == AnimTogether.TooLong ? words : not)}");
            if (not == AnimTogether.TooLong)
                tooLong[asks.Tile] = asks.Longer;
            else
                unreadable.Add(asks.Tile);
            sorry = (asks.Tile, words, now);
            return;
        }

        // The pace it would begin at goes with the question.
        if ((coming ?? duo) == null)
            pairs.Goes(0.0, layer.Wish);
        if (PalOf(asks.Pair) is not { } pal || !pairs.Ask(pal, parcel, ApartIn(asks.Tile)))
        {
            string because;
            lock (deformer.Gate)
                because = WhyNotPair(asks.Person);
            TakeBack("they cannot be asked");
            sorry = (asks.Tile, because.Length > 0 ? because : $"{asks.First} cannot be asked now.", now);
            return;
        }

        asks.Sent = true;
        ends.Choose();
        sent.RemoveAll(one => one.Mark == parcel.Mark);
        sent.Add((parcel.Mark, asks.Tile));
        if (sent.Count > KeptMarks)
            sent.RemoveAt(0);
        FileLog.Write($"animations: {asks.With} is asked for {Called(asks.Tile)} ({parcel.Bytes.Length} bytes in {parcel.Boxes})");
    }

    /// <summary> What is over in less than this is not worth a bar, in milliseconds; and the least time between two messages that something comes. </summary>
    private const long LoadAfter = 500, LoadsApart = 5000;

    /// <summary> How far the user's question is on its way: nothing of nothing while it is made ready, null when it is there or nobody would see it go. </summary>
    private AnimWay? WayOf(Round asks)
    {
        if (asks.Pair.Length == 0 || Pairs is not { } pairs)
            return null;
        var way = asks.Sent ? pairs.Sending : default;
        return asks.Sent && way.All == 0 || way.All <= AnimParcel.UsualBytes && Time() - asks.Since < LoadAfter ? null : way;
    }

    public float? Load => round is { } chosen && WayOf(chosen) is { } way ? way.All > 0 ? way.Share : -1f : null;

    /// <summary> What comes from a pair, and the message that says so once it is up. </summary>
    private (string Pair, ushort Number) comes;
    private Toast? loads;
    private AnimWay loadsSaid;
    private long loadedAt = long.MinValue / 2;

    /// <summary> A long one that a pair asks for takes a moment to get here, where any other comes in one piece: the message is up before the question, and becomes it. Never with its title, which nobody looked at yet. </summary>
    private void TickComes(IAnimPairs pairs, long now)
    {
        var here = pairs.Receiving;
        var on = here is { } it ? (it.Pal.Identity, it.Number) : pairs.Question is { } question ? (question.Pal.Identity, question.Number) : (string.Empty, (ushort)0);
        if (comes != on)
        {
            HideComes();
            comes = on;
        }

        if (here is not { } coming)
        {
            // All of it is here, and is looked at.
            if (loads != null)
                loads.Load = 1f;
            return;
        }

        if (loads == null)
        {
            if (shown != null || now - loadedAt < LoadsApart || coming.Way.All <= AnimParcel.UsualBytes || WhyNotYet(coming.Pal, waits: true).Length > 0)
                return;
            (loads, loadedAt, loadsSaid) = (plugin.Toasts.Show(PairPrompts.Comes(ToastId, coming.Pal.Name)), now, default);
        }

        loads.Load = coming.Way.Share;
        if (loadsSaid.Kilobytes == coming.Way.Kilobytes)
            return;
        loadsSaid = coming.Way;
        loads.Message = $"Receiving {coming.Way.Words}";
    }

    private void HideComes()
    {
        if (loads == null)
            return;
        loads = null;
        plugin.Toasts.Dismiss(ToastId);
    }

    /// <summary> Packing a long one takes seconds: once another tile was clicked, or it was taken back, nobody waits for it. </summary>
    private void CallOff()
    {
        if (packs == null || ReferenceEquals(round?.Packs, packs))
            return;

        packs.Cancel();
        packs = null;
    }

    // ---- a pair asks ----

    /// <summary> Looks at what a pair would like to play: whether this Entwine plays it at all, before anybody is asked, and then the toast. Nothing of it is laid on anybody before the user's own yes. </summary>
    private void TickQuestion(IAnimPairs pairs, long now)
    {
        TickComes(pairs, now);
        var question = pairs.Question;
        if (shown != null && (question == null || !Same(question, shown)))
            HideToast();
        if (question == null)
        {
            (looksAt, looks) = ((string.Empty, 0, 0, false), null);
            return;
        }

        if (looksAt.Pair != question.Pal.Identity || looksAt.Number != question.Number)
            (looksAt, looks) = ((question.Pal.Identity, question.Number, now, false), null);
        if (shown != null)
        {
            // What the user switched off, or a body that is another one now, takes the question away again. That is no answer of the user's.
            if (shownAdult && !Config.AdultContent || !MayTake(question.Pal))
            {
                HideToast();
                pairs.Judge(question, false, shownAdult);
            }
            else if (shown.Starts)
            {
                TickStarts(pairs, question);
            }
            else
            {
                KeepTick(pairs, question);
            }

            return;
        }

        if (question.Show)
        {
            if (!looksAt.Judged)
                return;
            looksAt.Judged = false;
            ShowToast(question);
            return;
        }

        if (looksAt.Judged)
            return;

        var looked = new AnimLooked(question.Parcel.Adult, false);
        var not = string.Empty;
        if (looks == null)
        {
            // A hop or a spell is over before anybody could answer.
            not = WhyNotYet(question.Pal, waits: true);
            var bodies = not.Length == 0 ? SeeTwo(question.Pal) : null;
            if (not.Length == 0 && bodies == null && now - looksAt.Since < SeenWithin)
                return;
            if (bodies != null && Array.TrueForAll(bodies, body => body.TakesPart))
            {
                var parcel = question.Parcel;
                KnowBodies(parcel.First.Model, parcel.Second.Model);
                var apart = question.Apart;
                looks = Task.Run(() => AnimTogether.Look(parcel, bodies[0], bodies[1], BodyOf, apart));
                return;
            }
        }
        else if (!looks.IsCompleted)
        {
            return;
        }
        else if (looks.IsCompletedSuccessfully)
        {
            looked = looks.Result;
            not = looked.Holds ? string.Empty : "it would pull a body apart, or put it far off";
        }
        else
        {
            not = Kind(looks.Exception!);
        }

        var (adult, may) = (looked.Adult, looked.Holds && (!looked.Adult || Config.AdultContent));
        if (may && adult && !pairs.GrownWith(question.Pal.Identity))
            (may, not) = (false, AnimWhy.NothingAdult);
        (looksAt.Judged, shownAdult) = (true, adult);
        if (may)
        {
            judged.RemoveAll(one => one.Mark == question.Parcel.Mark);
            judged.Add((question.Parcel.Mark, adult, question.Apart));
            if (judged.Count > KeptMarks)
                judged.RemoveAt(0);
        }

        FileLog.Write($"animations: {question.Pal.Name}, a pair, would like to play {CalledTheirs(question.Parcel, adult)} with you{(may ? string.Empty : $", which cannot be played here now{(not.Length > 0 ? $" ({not})" : string.Empty)}")}");
        var at = AtWhat(question.Pal);
        if (may && at.Length > 0)
            FileLog.Write($"animations: whatever you picked, this one is asked: {at}");
        pairs.Judge(question, may, adult, each: !Config.AdultContent, busy: at.Length > 0);
    }

    /// <summary> The skeletons of the bodies a pair's movements were made on. Without the tab ever opened nobody asked for these yet, and without Penumbra it is the game's own. </summary>
    private void KnowBodies(params ReadOnlySpan<int> models)
    {
        foreach (var model in models)
        {
            if (!bodyFiles.ContainsKey(model))
                bodyFiles[model] = AskFileFor(SkeletonOf(model));
        }
    }

    private static bool Same(AnimQuestion one, AnimQuestion other) => one.Number == other.Number && one.Pal.Identity == other.Pal.Identity;

    private static string CalledTheirs(AnimParcel parcel, bool adult) => adult ? "one for adults" : $"\"{parcel.Title}\"";

    /// <summary> The user's own body takes no part in this, as it is drawn now. </summary>
    private bool OwnNoPart()
    {
        lock (deformer.Gate)
            return TakesNoPart(deformer.Find(deformer.LocalName));
    }

    /// <summary> Both bodies take part in this at all. </summary>
    private bool MayTake(in AnimPal pal)
    {
        lock (deformer.Gate)
            return !TakesNoPart(deformer.Find(deformer.LocalName)) && !TakesNoPart(MemberOf(pal));
    }

    /// <summary> Why the user cannot play anything with this pair right now, in words; empty when they can. </summary>
    /// <param name="waits"> There is time for what is over in a moment. </param>
    private string WhyNotYet(in AnimPal pal, bool waits = false)
    {
        lock (deformer.Gate)
        {
            var (own, them) = (deformer.Find(deformer.LocalName), MemberOf(pal));
            if (TakesNoPart(own))
                return NotForYou;
            return WhyNotNow(own, them, waits) is { Length: > 0 } why ? why : WhyNotNear(own, them);
        }
    }

    /// <summary> How the user and this pair are made; null while that was not seen. </summary>
    private AnimBody[]? SeeTwo(in AnimPal pal)
    {
        lock (deformer.Gate)
        {
            if (MemberOf(pal) is not { Present: true } them)
                return null;
            if (!layer.Pair.Asks)
                layer.Pair.Ask(deformer.LocalName, them.Name);
            return layer.Pair.Take();
        }
    }

    /// <summary> Puts up the question; or once more, with what is in the way of the yes just now (<paramref name="not"/>), for as long as it had left. </summary>
    private void ShowToast(AnimQuestion question, string not = "")
    {
        if (shown == null)
            always = !question.Starts && Config.AdultContent && Pairs?.MayAlways(question) == true ? PairPrompts.Always(question.Pal.Name, shownAdult) : null;
        var toast = asksToast = plugin.Toasts.Show(question.Starts ? PairPrompts.Starts(ToastId, question.Pal.Name, question.Parcel.Title, shownAdult, () => Answer(question, false), () => AskFromNow(question))
            : PairPrompts.ToPlay(ToastId, question.Pal.Name, question.Parcel.Title, shownAdult, yes => Answer(question, yes), not, always));
        if (shown != null)
            toast.CreatedAt = shownAt;
        else
            askNot = string.Empty;
        (shown, shownAt, loads) = (question, toast.CreatedAt, null);
    }

    private void HideToast()
    {
        HideComes();
        if (shown == null)
            return;

        (shown, asksToast, always) = (null, null, null);
        plugin.Toasts.Dismiss(ToastId);
    }

    /// <summary> The user's answer; null when the toast ran out. </summary>
    private void Answer(AnimQuestion question, bool? yes)
    {
        if (shown == null || !Same(shown, question) || Pairs is not { } pairs)
            return;

        if (yes == true && (shownAdult && !Config.AdultContent ? AdultOff : WhyNotYet(question.Pal)) is { Length: > 0 } not)
        {
            // Something is in the way right now: the question stays, and the next press may work.
            askNot = not;
            ShowToast(question, not);
            return;
        }

        var next = yes == true && always is { On: true } && Config.AdultContent;
        FileLog.Write($"animations: you {(yes switch { true => "said yes", false when shown.Starts => "stopped it before it began, and said no", false => "said no", _ => "did not answer" })} to {question.Pal.Name}{(next ? ", and to the next ones like it" : string.Empty)}");
        (shown, asksToast, always) = (null, null, null);
        pairs.Answer(question, yes, next);
    }

    // ---- the two play ----

    /// <summary> Every frame, also with the tab closed, for whoever only says yes never opens it: what a pair asks, what became of the user's question, and what the two play. </summary>
    private void TickPairs(long now, float dt)
    {
        if (Pairs is not { } pairs)
            return;

        CallOff();
        TickQuestion(pairs, now);
        var duet = pairs.Duet;
        if (duet == null)
            left = null;
        else if (!ReferenceEquals(duet, left))
            Follow(duet, now);

        while (pairs.TakeEnding(out var pal, out var why))
            Ended(pal, why, now);
        if (duet == null && (coming ?? duo) != null)
            EndDuo("it is over for both", tell: false);
        if ((coming ?? duo) == null)
            return;

        var (sees, adult) = (SeesDuo(), duo is { Adult: true } || coming is { Adult: true });
        if (adult && WhyNotGrown((coming ?? duo)!.With) is { Length: > 0 } grown)
        {
            var over18 = (coming ?? duo)!.Tile;
            EndDuo(AnimWhy.NothingAdult, atOnce: true);
            sorry = (over18, grown, now);
            return;
        }

        if (duoEnds.Why(sees, dt, duo != null, adult) is { Length: > 0 } over)
        {
            var (first, tile, began) = ((coming ?? duo)!.With.First, (coming ?? duo)!.Tile, duo != null);
            var not = began ? string.Empty : adult && !sees.Adult ? AdultOff : WhyNotYet((coming ?? duo)!.Duet.Pal, waits: true);
            EndDuo(over, atOnce: adult && !sees.Adult);
            if (over == AnimEnds.TheyMoved)
                sorry = (null, $"{first} moved.", now);
            else if (sees.NoPart && !OwnNoPart())
                sorry = (null, $"Not with {first}.", now);
            else if (not.Length > 0)
                sorry = (tile, not, now);
            return;
        }

        bool far;
        lock (deformer.Gate)
            far = layer.Guest.TooFar;
        if (far)
        {
            EndDuo("the one cannot be drawn so far from where they are");
            sorry = (null, TooFar, now);
            return;
        }

        PlayDuo(pairs, now, dt);
    }

    /// <summary> Takes in what the two play by what pairing says: another one, or the same with the parts changed. </summary>
    private void Follow(AnimDuet duet, long now)
    {
        if ((coming ?? duo) is { } last && last.Duet.Number == duet.Number && last.Duet.Pal.Identity == duet.Pal.Identity)
        {
            if (last.Duet.Mine != duet.Mine)
                FileLog.Write($"animations: the two change parts in {last.Called}; you are {(duet.Mine == 0 ? "the first" : "the second")} now");
            last.Duet = duet;
            return;
        }

        AnimTile? tile = null;
        foreach (var one in sent)
        {
            if (one.Mark == duet.Parcel.Mark)
                tile = one.Tile;
        }

        var known = judged.FindIndex(one => one.Mark == duet.Parcel.Mark);
        if (tile == null && known < 0)
        {
            FileLog.Write($"animations: one came from {duet.Pal.Name} that was not looked at here, so it is not played");
            left = duet;
            Pairs?.Stop();
            return;
        }

        // Whatever the user played with somebody else is over with this, and so is their own question once this is the answer to it.
        if (round != null && round.Pair != duet.Pal.Identity)
            End($"you play one with {duet.Pal.Name}");
        if (round is { Sent: true } asked && tile != null && ReferenceEquals(asked.Tile, tile))
            round = null;
        HideToast();
        sorry = null;
        var person = new AnimPerson(duet.Pal.Name, AnimJoins.SaysYes, duet.Pal.Identity);
        if (with.Pair != person.Pair)
        {
            withBefore ??= (with, picked);
            (with, picked, look) = (person, true, true);
        }

        var adult = tile?.Adult ?? judged[known].Adult;
        if ((coming ?? duo) == null)
            duoEnds.Choose();
        coming = new Duo
        {
            Duet = duet, With = person, Tile = tile, Adult = adult, Since = now, Says = $"{tile?.Name ?? duet.Parcel.Title} with {duet.Pal.Name}", Called = tile != null ? Called(tile) : CalledTheirs(duet.Parcel, adult),
            Waits = $"Waiting for {person.First}", Apart = tile != null ? ApartIn(tile) : judged[known].Apart,
        };
        KnowBodies(duet.Parcel.First.Model, duet.Parcel.Second.Model);
        FileLog.Write($"animations: you and {duet.Pal.Name} play {coming.Called}, where {(duet.AtMine ? "you stand" : "they stand")}; you are {(duet.Mine == 0 ? "the first" : "the second")} of the two");
    }

    /// <summary> What pairing says became of a question of the user's, or of what the two played. </summary>
    private void Ended(in AnimPal pal, AnimEnding why, long now)
    {
        var first = pal.Name.Split(' ')[0];
        var asked = round is { Sent: true } question && question.Pair == pal.Identity ? question : null;
        var played = why is AnimEnding.Over or AnimEnding.Gone || why == AnimEnding.Silent && Pairs is { Duet: null } && (coming ?? duo) != null;
        var (words, log) = why switch
        {
            AnimEnding.SaidNo => ($"{first} said no.", "they said no"),
            AnimEnding.RanOut => ($"{first} did not answer.", "they did not answer"),
            AnimEnding.Cannot => ($"{first} cannot play that right now.", "their Entwine cannot play it now"),
            AnimEnding.Later => ($"{first} was asked just now. Try again in a while.", "they were asked too often in a row"),
            AnimEnding.Silent => ($"No answer from {first}.", "nothing was heard of them"),
            AnimEnding.NotSent => (MailboxAway, "the question never got into the mailbox"),
            AnimEnding.Gone => ($"{first} is gone.", "nothing is heard of them any more"),
            // Not begun yet, as somebody still walked: that is why, whoever's Entwine said so first.
            _ => (duo == null && coming is { } late && NotStill(late) is { Length: > 0 } walks ? walks : $"{first} stopped.", "they stopped"),
        };
        var tile = asked?.Tile ?? (coming ?? duo)?.Tile;
        FileLog.Write($"animations: with {pal.Name}, a pair: {log}");
        if (asked != null)
            round = null;
        if (played && (coming ?? duo) != null)
        {
            var wasLast = last;
            EndDuo("the pair", tell: false);
            if (last != null && !ReferenceEquals(last, wasLast))
                last = last with { Why = words.TrimEnd('.') };
        }

        sorry = (tile, words, now);
    }

    private AnimSees SeesDuo()
    {
        lock (deformer.Gate)
        {
            var them = MemberOf(PalOf((coming ?? duo)!.With.Pair) ?? (coming ?? duo)!.Duet.Pal);
            return Sees(them, duo != null, waits: duo == null) with { OtherHere = them is { Present: true }, OtherPlace = them is { Present: true } ? them.Place : new Vector3(float.NaN) };
        }
    }

    private static BoneMotion?[] MotionsOf(AnimParcel parcel) => [parcel.First, parcel.Second, parcel.IntoFirst, parcel.IntoSecond];

    /// <summary> Something of it was looked for in the user's own mods. </summary>
    private static bool OfMods(AnimParcel parcel) => Array.Exists(MotionsOf(parcel), motion => motion is { OfMods: true });

    private static void ReadAhead(AnimParcel parcel)
    {
        foreach (var motion in MotionsOf(parcel))
            motion?.ReadAhead();
    }

    /// <summary> Makes what comes next ready, begins it at the moment both screens do, and keeps the two together after that. </summary>
    private void PlayDuo(IAnimPairs pairs, long now, float dt)
    {
        var next = (coming ?? duo)!;
        next.Bodies ??= SeeTwo(PalOf(next.With.Pair) ?? next.Duet.Pal);
        if (next.Work is { IsCompleted: true } done)
        {
            next.Work = null;
            if (!done.IsCompletedSuccessfully || done.Result is not { Cast: { } fitted })
            {
                FileLog.Write($"animations: {next.Called} cannot be made to measure{(done.Exception is { } wrong ? $": {Kind(wrong)}" : string.Empty)}");
                EndDuo("it cannot be played");
                sorry = (next.Tile, NotReadable, now);
                return;
            }

            (next.Cast, next.CastFor, next.Out) = (fitted, next.WorkFor, done.Result.Out);
            next.TheirMods = next.Tile == null && OfMods(next.Duet.Parcel);
            if (Config.AnimSounds)
                ReadAhead(next.Duet.Parcel);
        }

        if (next is { Bodies: { } bodies, Work: null } && next.CastFor != next.Duet.Mine)
        {
            var duet = next.Duet;
            next.WorkFor = duet.Mine;
            // One the user chose is as with a companion. Of one a pair chose nothing out of the user's own mods comes up with adult content off: nobody here looked at what that is.
            var (from, tile, mods) = (Cues(), next.Tile, Config.AdultContent || next.Tile != null);

            // Whoever chose it has it in a file: that one's mod goes first for its sounds and effects.
            string? Own(BoneMotion motion, int part)
            {
                if (from == null || tile == null)
                    return null;
                int[] races = [duet.Parcel.First.Model, duet.Parcel.Second.Model];
                return from.FilesFor(tile, races).Files is { Length: 2 } files ? files[part] : null;
            }

            next.Work = Task.Run(() =>
            {
                var cast = AnimTogether.Fit(duet.Parcel, duet.Mine, duet.AtMine, bodies[0], bodies[1], BodyOf, from != null ? (motion, part) => from.Equip(motion, Own(motion, part), mods, duet.Parcel.Adult) : null);
                return (cast, cast != null && duet.Parcel.Adult ? OutMoment.Of(cast, bodies) : null);
            });
        }

        var where = pairs.Beat.Where(now);
        lock (deformer.Gate)
        {
            if (duo is { Plays: true } && layer.Another)
            {
                EndDuo("one of the two has another body now");
                sorry = (null, OtherBody, now);
                return;
            }

            // Who still walks would end it in the very frame it begins. One that takes the place of another goes on from that: nobody moved since.
            var begins = -(double)next.Duet.Parcel.LeadSeconds;
            next.Held = duo == null && HeldBy(next, now) is { Length: > 0 } held && where >= begins ? held : string.Empty;
            if (next is { Cast: { } cast, Bodies: { } both, Held.Length: 0 } && next.CastFor == next.Duet.Mine && (!next.Plays ? where >= begins : playing != next.CastFor))
                BeginDuo(next, cast, both, where, now, dt);
        }

        if (coming is { } waits)
        {
            if (where > -waits.Duet.Parcel.LeadSeconds && now - next.Since > BeginsWithin + (long)(1000.0 * AnimSession.Lead.TotalSeconds))
            {
                var words = NotStill(waits);
                EndDuo("it did not begin in time");
                sorry = (next.Tile, words.Length > 0 ? words : "It did not begin in time.", now);
            }

            return;
        }

        // Over in the moment it was to begin: the next one goes at its own pace again.
        if (duo == null)
            return;

        lock (deformer.Gate)
        {
            // A screen that is held in group pose, or is busy with its own last thrust, stays at its moment while the shared clock goes on; it catches up after.
            // But where the two rested or stood still, the clock is set to where they go on from, so nobody hurries.
            var (thrusts, rested, stands) = (layer.Thrusts, layer.Rested, layer.PausedOrStarts);
            if (thrusts)
                thrustAt = rested ? long.MinValue / 2 : now;
            var back = !thrusts && now - thrustAt < ThrustBack;
            if (layer.TakeStarted())
                pairs.GoesFrom(layer.GoesOnAt);
            if (!(Plugin.ClientState.IsGPosing && deformer.Find(deformer.LocalName) is { GameTime: <= 0f }))
                pairs.Goes(rested || stands ? layer.GoesOnAt : thrusts || back ? where : layer.Soon, layer.Wish);
            var beat = pairs.Beat;
            // On the way in both go as it was made; the pace is for the movement.
            layer.Shared = where < 0.0 && !stands ? MathF.Max(0f, 1f + beat.Catch(layer.Soon, now))
                : MathF.Max(0f, thrusts || layer.ToRest || stands ? beat.Speed : beat.Toward(layer.Soon, now, layer.Round, back));
            ShareApart(pairs, next);
        }
    }

    /// <summary> Whether this pair's screen stands still outside as well; null asks pairing (PairService.Pauses), and a preview with no pairing says so itself. </summary>
    public Func<string, bool>? PairPauses { get; set; }

    private bool Pauses(AnimPal pal) => PairPauses?.Invoke(pal.Identity) ?? plugin.Pairing?.Pauses(pal.Identity) == true;

    /// <summary> When this screen was last on a last thrust; for how long after it comes back to the clock of the two, in milliseconds. </summary>
    private long thrustAt = long.MinValue / 2;
    internal const long ThrustBack = 3000;

    /// <summary> What keeps the two from beginning, in words for the tab: the user still walks, hops or casts, or the pair walks. Empty for nothing. Followed from the yes on, so that whoever stood all along
    /// is not waited for. With the gate held. </summary>
    private string HeldBy(Duo next, long now)
    {
        var (own, them) = (deformer.Find(deformer.LocalName), MemberOf(PalOf(next.With.Pair) ?? next.Duet.Pal));
        var (me, other) = (Stands(ref next.Me, own, now), Stands(ref next.Them, them, now));
        return !me || Busy().Passes ? StandStill : other ? string.Empty : next.Waits;

        static bool Stands(ref (Vector3 At, long Since) was, SceneMember? who, long now)
        {
            // At the first look who does not walk stands: on a slow line it could have begun already.
            if (was.Since == 0 && who != null)
                was = (who.Place, who.Walks ? now : 1);

            // Not drawn for a moment they are nowhere, and that is no step.
            if (who != null && (who.Walks || Vector3.Distance(was.At, who.Place) > StandsWithin))
                was = (float.IsFinite(who.Place.X) ? who.Place : was.At, now);
            return now - was.Since >= StandsFor;
        }
    }

    /// <summary> Who of the two did not stand still when it should have begun, in words; empty when that was not it. </summary>
    private static string NotStill(Duo late) => late.Held.Length == 0 ? string.Empty : late.Held == StandStill ? "You did not stand still." : $"{late.With.First} did not stand still.";

    /// <summary> The two begin, or go on with the parts changed. With the gate held. </summary>
    private void BeginDuo(Duo next, FittedMotion[] cast, AnimBody[] bodies, double where, long now, float dt)
    {
        var own = deformer.Find(deformer.LocalName);
        if (own == null || MemberOf(PalOf(next.With.Pair) ?? next.Duet.Pal) is not { Present: true } them)
            return;
        if (!next.Plays && WhyNotNear(own, them) is { Length: > 0 } not)
        {
            // One of the two went away between the question and the yes.
            EndDuo("they are too far apart, or cannot be drawn together");
            sorry = (next.Tile, not, now);
            return;
        }

        string[] who = [deformer.LocalName, them.Name];
        var (host, guest) = next.Duet.AtMine ? (who[0], who[1]) : (who[1], who[0]);
        if (!layer.FreeFor(who, guest))
            return;

        // A frame's time goes by before anybody sees it, and this is where it is to be then.
        var spots = new AnimSpots(next.CastFor, !next.Duet.AtMine, next.Apart, Either: true);
        if (!next.Plays)
        {
            KeepApart(now, atOnce: true);

            // They may have moved somebody since the yes.
            if (Pairs is { } pairs && MayBeApart(next, pairs.Apart, next.Apart) == true)
                spots = spots with { Apart = pairs.Apart, Host = pairs.Host };
        }

        // Held outside until one of the two picks a place, where their screen does that as well: else the two would be apart from the first moment on.
        var iGive = (next.CastFor == 0) == next.Duet.Parcel.FirstGives;
        spots = StandsOut(spots, next.Out, them.Name, who[iGive ? 0 : 1], Pauses(next.Duet.Pal));
        layer.Begin(cast, who, bodies, goesOn: next.Plays, at: where - dt, spots: spots);
        layer.Apart.Shared = Pairs is { ApartShared: true };
        layer.Guest.Begin(host, guest, layer.OnFeet(guest));
        layer.Meant(next.Duet.Parcel.Adult ? next.Duet.Parcel.Opening : string.Empty, who[iGive ? 0 : 1], who[iGive ? 1 : 0]);
        playing = next.CastFor;
        if (next.Plays)
            return;

        next.Plays = true;
        WatchApart(next.Tile, spots.Apart, spots.Host);
        if (duo == null)
            duoEnds.Begin(SeesDuo());
        (duo, coming) = (next, null);
        if (next.Tile is { } tile && KeepLately(tile))
            Config.Save();
        FileLog.Write(FormattableString.Invariant($"animations: {next.Called} plays with {them.Name}, a pair; {(next.Duet.AtMine ? "they are" : "you are")} drawn {Vector3.Distance(own.Place, them.Place):F2} m away, and it is {where:F2} s in") + WaitsWords(spots));
    }

    /// <summary> It is over between the user and the pair, on this screen: both go back softly, or <paramref name="atOnce"/>. <paramref name="tell"/>: the pair is told; not when they said so.
    /// <paramref name="byHand"/>: the user pressed Stop. </summary>
    private void EndDuo(string why, bool atOnce = false, bool tell = true, bool byHand = false)
    {
        if ((coming ?? duo) is not { } was)
            return;

        FileLog.Write($"animations: {was.Called} with {was.With.Name} is over: {why}");
        if (duo is { Plays: true } played)
            KeepLast(played, why);
        KeepApart(Time(), atOnce: true);
        (duo, coming, left) = (null, null, Pairs?.Duet);
        if (tell)
        {
            // With that the user's question is gone as well.
            if (round is { Pair.Length: > 0 })
                round = null;
            Pairs?.Stop(byHand);
        }

        // The pair stays who the user is with for as long as they are near.
        if (withBefore is { } before)
        {
            if (PalOf(with.Pair) != null)
                picked = false;
            else
                (with, picked) = before;
            (withBefore, look) = (null, true);
        }

        lock (deformer.Gate)
        {
            layer.Pair.Forget();
            if (atOnce)
                layer.Drop();
            else
                layer.Stop();
        }
    }

    /// <summary> Nothing of this goes on any more: the zone changed, or Entwine closes. </summary>
    private void LeavePairs(string why)
    {
        HideToast();
        TakeBack(why);
        EndDuo(why);
        Pairs?.Stop();
        CallOff();
    }
}
