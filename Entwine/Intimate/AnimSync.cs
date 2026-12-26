using System;
using Entwine.Deform;

namespace Entwine.Intimate;

/// <summary> The game as <see cref="AnimSync"/> needs it: one body's main looping animation, read and put at a time (Interop.LoopClocks). </summary>
internal interface ILoopGame
{
    /// <summary> True while it reads and writes at all: false for good once a check of the game failed. </summary>
    bool Works { get; }

    /// <summary> Why it does not work, in words for the log; null while it does. </summary>
    string? Failure { get; }

    /// <summary> The main looping animation of the character at this place (a Character* of this frame). </summary>
    bool TryRead(nint character, out LoopClock clock, out LoopWhy why);

    /// <summary> Puts the loop read this frame at this time (seconds into the animation), and every other animation of the body that plays in step with it by as much. </summary>
    bool TrySet(nint character, in LoopClock read, float time, out int layers);
}

/// <summary> Why a body has no loop to read. </summary>
internal enum LoopNot : byte
{
    None,
    Off,
    NotDrawn,
    NotCharacter,
    NotLaidOut,
    NoLoopingEmote,
    OneOff,
    NoAnimations,
    TooManyAnimations,
    NoneLoops,
    OddAddress,
    NotGameObject,
    OtherKind,
    NoAnimation,
    BadNumbers,
    PlayedOut,
    BadLoop,
    LowWeight,
}

/// <summary> Why a body has no loop to read, as a code with the numbers that go with it. </summary>
internal readonly record struct LoopWhy(LoopNot Not, LoopNot First = LoopNot.None, int Count = 0, int Cycles = 0, float A = 0f, float B = 0f, float C = 0f, float D = 0f)
{
    /// <summary> The everyday reasons a body has no loop to sync, which need no line in the log. </summary>
    public bool Usual => Not is LoopNot.None or LoopNot.NotDrawn or LoopNot.NoLoopingEmote or LoopNot.OneOff or LoopNot.NoAnimations or LoopNot.Off;

    /// <summary> The same reason, whatever its numbers, which may change every frame. </summary>
    public bool SameAs(in LoopWhy other) => Not == other.Not && First == other.First;

    /// <summary> In a few words, for the log. </summary>
    public override string ToString() => Not == LoopNot.NoneLoops
        ? $"none of the {Count} animations on the body is a loop (the first: {Words(First)})"
        : Words(Not);

    private string Words(LoopNot not) => not switch
    {
        LoopNot.None => string.Empty,
        LoopNot.Off => "off",
        LoopNot.NotDrawn => "not drawn",
        LoopNot.NotCharacter => "not a character",
        LoopNot.NotLaidOut => "not laid out as expected",
        LoopNot.NoLoopingEmote => "no looping emote or pose",
        LoopNot.OneOff => "an emote that is over by itself plays",
        LoopNot.NoAnimations => "no animations on the body",
        LoopNot.TooManyAnimations => $"{Count} animations on the body, more than can be right",
        LoopNot.OddAddress => "an odd address",
        LoopNot.NotGameObject => "not an object of the game",
        LoopNot.OtherKind => "another kind of animation",
        LoopNot.NoAnimation => "no animation in it",
        LoopNot.BadNumbers => FormattableString.Invariant($"numbers that cannot be right (length {A:F2} s, weight {B:F2})"),
        LoopNot.PlayedOut => $"played its {Cycles} times",
        LoopNot.BadLoop => FormattableString.Invariant($"no loop that can be right ({A:F2} to {B:F2} s, at {C:F2} s, x{D:F2})"),
        LoopNot.LowWeight => FormattableString.Invariant($"weight {A:F2}"),
        _ => "no animation that loops",
    };
}

/// <summary> Sync with one partner: the partner's looping animation is put where the user's is, on this screen, at the next frame; the user's own animation is never written. </summary>
internal sealed class AnimSync
{
    /// <summary> How long the button reads "Synced" after a sync on this screen, in microseconds. </summary>
    public const long LitFor = 2_000_000;

    /// <summary> A press in the first word from the partner's screen that is too old still goes in the log when it is younger than this, in milliseconds. </summary>
    private const int StartedTold = 10_000;

    private readonly Action<string> log;

    /// <summary> The presses of Sync, the user's own and the partner's. </summary>
    public SyncPress Presses { get; } = new();

    /// <summary> What keeps the two together after a sync. </summary>
    public SyncLock Lock { get; } = new();

    /// <summary> A press does something right now: both bodies play a loop the game shows, and it is not the climax. </summary>
    public bool May { get; private set; }

    /// <summary> The two play the same loop at the same point of it right now, whoever saw to that. </summary>
    public bool InStep { get; private set; }

    /// <summary> Why it does not, in a few words for its tooltip; empty while it does. </summary>
    public string WhyNot { get; private set; } = "Not read yet.";

    /// <summary> How many syncs were carried out on this screen, and when the last one was (microseconds; long.MinValue for never). </summary>
    public int Count { get; private set; }

    public long LastAt { get; private set; } = long.MinValue;

    /// <summary> A press is waiting for the next frame. </summary>
    public bool Asked => asked;

    /// <summary> No frame has said yet what a press can do. </summary>
    public bool Unread { get; private set; } = true;

    private bool asked, askedHere, offTold, ownRefused;
    private long againUntil = long.MinValue;
    private string askedHow = string.Empty;
    private string lastNote = string.Empty;

    private bool oddYours;
    private LoopWhy oddWhy;

    private bool doneFlag, doneHere;

    public AnimSync(Action<string> log) => this.log = log;

    /// <summary> True for a sync on this screen less than <see cref="LitFor"/> ago. </summary>
    public bool Lit(long now) => Count > 0 && now - LastAt >= 0 && now - LastAt < LitFor;

    /// <summary> The user pressed Sync: carried out at the next frame. </summary>
    public bool Press(long now)
    {
        if (!May)
            return false;

        Presses.Press(now);
        (asked, askedHere, askedHow) = (true, true, "pressed here");
        return true;
    }

    /// <summary> The pace had moved only one of the two loops for a while: they are put in step once more, on this screen, as soon as both are read. Loops of two lengths are left as they are. </summary>
    public void Again(long now) => againUntil = now + 2_000_000;

    /// <summary> The partner's screen says this of their last press: a new and fresh one is carried out here too at the next frame, an old one only goes in the log (once). </summary>
    public SyncHeard Hear(byte number, int msAgo, bool first, string them)
    {
        var heard = Presses.Hear(number, msAgo, first);
        if (heard == SyncHeard.Follow)
            (asked, askedHere, askedHow) = (true, false, $"pressed on their screen {msAgo / 1000f:F1} s ago");
        else if (heard == SyncHeard.TooOld || (heard == SyncHeard.Started && msAgo < StartedTold))
            log($"animation sync: a press on {them}'s screen {msAgo / 1000f:F1} s ago, too old, nothing done");
        return heard;
    }

    /// <summary> What the last frame carried out: true once for a sync, with whether it was pressed here (else on the partner's screen). </summary>
    public bool TakeDone(out bool here)
    {
        here = doneHere;
        var was = doneFlag;
        doneFlag = false;
        return was;
    }

    /// <summary> Once a frame in the render hook, with the gate held: says what a press can do, carries out one that waits, and keeps the two together. </summary>
    public void Frame(ILoopGame? game, in PaceTarget own, in PaceTarget partner, string them, bool calm, bool noteOdd, long now, float dt)
    {
        LoopWhy whyA = default;
        var a = game is { Works: true } ? Read(game, own, out whyA) : LoopClock.None;
        Frame(game, own, a, whyA, partner, them, calm, noteOdd, now, dt);
    }

    /// <summary> The same, with the user's own loop as it was read once this frame for every partner (<see cref="Read"/>). </summary>
    public void Frame(ILoopGame? game, in PaceTarget own, in LoopClock a, in LoopWhy whyA, in PaceTarget partner, string them, bool calm, bool noteOdd, long now, float dt)
    {
        Unread = false;
        if (game is not { Works: true })
        {
            if (game != null && !offTold)
            {
                offTold = true;
                log($"animation sync: off, {game.Failure ?? "the game's animations cannot be read"}. Nothing of the game is touched.");
            }

            if (Lock.On)
                Lock.Release();
            asked = InStep = false;
            Dim("The game's animations cannot be read.");
            return;
        }

        var b = Read(game, partner, out var whyB);
        var both = a.Valid && b.Valid;
        May = both && calm && partner.Character != own.Character;
        InStep = both && LoopMath.Matched(a, b) && LoopMath.Together(a, b);
        WhyNot = May ? string.Empty
            : !calm ? "Not during the climax."
            : !a.Valid ? "You need a looping emote or pose."
            : "They need a looping emote or pose.";

        if (noteOdd && !a.Valid && !whyA.Usual)
            NoteOdd(true, whyA, them);
        else if (noteOdd && !b.Valid && !whyB.Usual)
            NoteOdd(false, whyB, them);

        if (asked)
        {
            asked = false;
            if (!May)
                Note($"animation sync: not done ({askedHow}), {(!calm ? "not during the climax" : !a.Valid ? $"your loop: {whyA}" : $"{them}'s loop: {whyB}")}");
            else if (Carry(game, own, partner, a, b, $"{them} follows your loop ({askedHow})", them, now))
                (doneFlag, doneHere) = (true, askedHere);
        }

        if (now < againUntil && both && calm && partner.Character != own.Character)
        {
            againUntil = long.MinValue;
            if (LoopMath.Matched(a, b) && !LoopMath.Together(a, b))
                Carry(game, own, partner, a, b, $"{them} follows your loop (the pace had moved yours alone)", them, now);
        }

        Keep(game, own, partner, a, b, them, dt);
    }

    /// <summary> Nothing is kept together and nothing waits, for a reason in a few words for the log (a zone change, Entwine is off). </summary>
    public void Reset(string why, string them)
    {
        if (Lock.On && why.Length > 0)
            log($"animation sync: no longer kept together with {them} ({why})");

        Lock.Release();
        asked = false;
        doneFlag = false;
        Dim(string.Empty);
    }

    /// <summary> The partner is put at the user's point in the loop, and the two are held there from now on. </summary>
    private bool Carry(ILoopGame game, in PaceTarget own, in PaceTarget partner, in LoopClock a, in LoopClock b, string what, string them, long now)
    {
        var tb = LoopMath.Follow(a, b);
        if (!Set(game, own, partner, b, tb, out var layers))
        {
            Note($"animation sync: not done, {them}'s loop changed in the same frame");
            return false;
        }

        var nb = b with { Time = tb };
        Count++;
        LastAt = now;
        Lock.Hold(a, nb);
        var lengths = LoopMath.Matched(a, b) ? $"{a.Period:F2} s loops" : $"loops of {a.Period:F2} s and {b.Period:F2} s, not the same length, so they come apart again";
        var more = layers > 0 ? $"; {layers} more animation{(layers == 1 ? string.Empty : "s")} moved with it" : string.Empty;
        log($"animation sync: {what}; {lengths}; theirs {b.Time:F2} -> {tb:F2} s; yours left as it was{more}");
        return true;
    }

    /// <summary> After a sync: either of the two playing the same loop anew puts the partner back; another loop lets go. </summary>
    private void Keep(ILoopGame game, in PaceTarget own, in PaceTarget partner, in LoopClock a, in LoopClock b, string them, float dt)
    {
        switch (Lock.Step(a, b, dt))
        {
            case SyncKeep.Again:
                {
                    var time = LoopMath.Follow(a, b);
                    if (Set(game, own, partner, b, time, out _))
                    {
                        Lock.Took(a, b with { Time = time });
                        log(Lock.FirstAgain
                            ? $"animation sync: your loop plays anew; {them}'s put back in step with it, {b.Time:F2} -> {time:F2} s"
                            : $"animation sync: {them}'s loop plays anew (drawn anew, or started again); put back in step, {b.Time:F2} -> {time:F2} s");
                    }

                    break;
                }

            case SyncKeep.Apart:
                log(LoopMath.Matched(a, b)
                    ? $"animation sync: the two loops are {MathF.Abs(LoopMath.Ahead(a, b)):F2} s apart again (one plays at x{a.Rate:F2}, the other at x{b.Rate:F2}); Sync puts them back"
                    : $"animation sync: the loops are {a.Period:F2} s and {b.Period:F2} s long, so they have come apart");
                break;

            case SyncKeep.Over:
                log($"animation sync: no longer kept together, {Lock.Why}");
                break;
        }
    }

    /// <summary> The one way a time is written: only ever to the partner, never to the user's own character. </summary>
    private bool Set(ILoopGame game, in PaceTarget own, in PaceTarget partner, in LoopClock read, float time, out int layers)
    {
        layers = 0;
        if (partner.Character == 0)
            return false;

        if (partner.Character == own.Character)
        {
            if (!ownRefused)
            {
                ownRefused = true;
                log("animation sync: the partner is drawn as your own body; nothing written (your own animation is never set)");
            }

            return false;
        }

        return game.TrySet(partner.Character, read, time, out layers);
    }

    /// <summary> One body's loop as the game has it, or none with why. </summary>
    internal static LoopClock Read(ILoopGame game, in PaceTarget target, out LoopWhy why)
    {
        if (target.Character == 0)
        {
            why = new LoopWhy(LoopNot.NotDrawn);
            return LoopClock.None;
        }

        if (!target.Loops || target.OneOff)
        {
            why = new LoopWhy(target.OneOff ? LoopNot.OneOff : LoopNot.NoLoopingEmote);
            return LoopClock.None;
        }

        return game.TryRead(target.Character, out var clock, out why) && clock.Valid ? clock : LoopClock.None;
    }

    private void Dim(string why)
    {
        May = false;
        WhyNot = why;
    }

    /// <summary> A loop that cannot be read, for the log: the line is only made when the reason is new, not every frame. </summary>
    private void NoteOdd(bool yours, in LoopWhy why, string them)
    {
        if (yours == oddYours && why.SameAs(oddWhy))
            return;

        (oddYours, oddWhy) = (yours, why);
        Note(yours ? $"animation sync: your loop cannot be read ({why}), so Sync stays dim" : $"animation sync: {them}'s loop cannot be read ({why}), so Sync stays dim");
    }

    /// <summary> A line for the log, but not the same one twice in a row. </summary>
    private void Note(string line)
    {
        if (line == lastNote)
            return;

        lastNote = line;
        log(line);
    }
}

/// <summary> A companion that stands in the user for an emote (Companions.StandIn) lines its loop up with the user's by itself. </summary>
internal sealed class StandInSync
{
    private readonly Action<string> log;
    private nint control;
    private ushort timeline;

    /// <summary> How many starts it followed, for the checks. </summary>
    public int Count { get; private set; }

    public StandInSync(Action<string> log) => this.log = log;

    /// <summary> Once a frame in the render hook, with the gate held, while the companion stands in. </summary>
    public bool Step(ILoopGame game, in PaceTarget own, in PaceTarget companion, string name)
    {
        if (!game.Works || companion.Character == 0 || companion.Character == own.Character)
            return false;

        var b = AnimSync.Read(game, companion, out _);
        if (!b.Valid || (b.Control == control && b.Timeline == timeline))
            return false;

        var a = AnimSync.Read(game, own, out _);
        if (!a.Valid)
            return false;

        var time = LoopMath.Follow(a, b);
        if (!game.TrySet(companion.Character, b, time, out _))
            return false;

        (control, timeline) = (b.Control, b.Timeline);
        Count++;
        log($"animation sync: {name} stands in for you and starts its loop; it follows yours, {b.Time:F2} -> {time:F2} s");
        return true;
    }

    /// <summary> It no longer stands in: the next time it does, its first loop is followed again. </summary>
    public void Reset() => (control, timeline) = (0, 0);
}
