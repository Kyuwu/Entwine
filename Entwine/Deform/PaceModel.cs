using System;

namespace Entwine.Deform;

// The pace of intimate mode on the game's own animations, as far as it can be worked out without the game: which of
// two characters play slower or faster, what the game itself wants their speed to be, and what is written in its
// stead. The one rule everything here follows: the game's own value is remembered, and what is written is always
// that value times the pace. A value read back is never multiplied again, so nothing builds up however long it runs,
// and at the end the remembered value goes back exactly. Interop.AnimSpeed is the thin part that reaches the game.

/// <summary> The game as <see cref="PaceModel"/> needs it: one character's animation speed, read and written, and whether a place still holds who it held. </summary>
internal interface IPaceGame
{
    /// <summary> The speed the character at this place plays its animations at, as it stands right now. </summary>
    float Read(nint place);

    void Write(nint place, float speed);

    /// <summary> True when a place kept from an earlier frame still holds the same character. Asked before anything is written to one. </summary>
    bool Still(nint place, ulong mark);
}

/// <summary> One of the two characters as a frame hands it in. </summary>
/// <param name="Place"> Where the character is this frame, as <see cref="IPaceGame"/> takes it; 0 while it is not drawn. </param>
/// <param name="Index"> Who it is from frame to frame, with <paramref name="Id"/>; below 0 for nobody. </param>
/// <param name="Mark"> What the character at that place says of itself, to know it again later (see <see cref="IPaceGame.Still"/>). </param>
/// <param name="Paced"> It plays a looping animation and no emote that is over by itself: the pace is for it. </param>
internal readonly record struct PaceWho(nint Place, int Index, ulong Id, ulong Mark, bool Paced)
{
    public static readonly PaceWho Nobody = new(0, -1, 0, 0, false);

    public bool Named => Index >= 0;
}

/// <summary> One of the two as the model has it, for the checks and the log. </summary>
/// <param name="Base"> The game's own speed, as last seen. </param>
/// <param name="Factor"> What it is multiplied by this frame: 1 for the game's own speed. </param>
/// <param name="Share"> How much of the pace it plays at, 0 to 1: eased in as it loops and out as it stops. </param>
/// <param name="Holds"> Entwine's value is the one in the game right now, as far as the model knows. </param>
internal readonly record struct PaceSeen(bool Named, nint Place, float Base, float Factor, float Share, bool Holds, float Written);

/// <summary>
/// Remembers the game's own animation speed of at most two characters and says what to write over it. Fed from two
/// sides: once a frame with both characters and the pace (<see cref="Frame"/>), and whenever the game works a
/// character's speed out anew (<see cref="Game"/>). Whoever calls keeps the two apart with a lock of its own.
/// </summary>
internal sealed class PaceModel
{
    /// <summary> The pace never slows an animation below this much of the game's own speed, or speeds it above. </summary>
    public const float Least = 0.2f, Most = 1.7f;

    /// <summary> How long a character takes to and from the pace as its loop begins and ends, in seconds. </summary>
    public const float EaseFor = 0.3f;

    /// <summary> A speed of the game outside this is no speed: the game has changed, and the whole part switches off. </summary>
    public const float SaneLeast = -4f, SaneMost = 4f;

    /// <summary> Something else puts its own value back over Entwine's every frame for this long, and at least this many frames: the pace does not hold. </summary>
    public const float ContestFor = 1.5f;
    public const int ContestFrames = 30;

    /// <summary> The same once it did not hold before in this place (<see cref="Wary"/>): given up on this much sooner. </summary>
    public const float WaryFor = 0.25f;
    public const int WaryFrames = 8;

    /// <summary>
    /// The pace did not hold the time before, in this place: if it still does not, it is given up on after
    /// <see cref="WaryFor"/> rather than <see cref="ContestFor"/>, so the two never fight for long each time. Set and
    /// cleared by whoever owns this; <see cref="Forget"/> leaves it as it is.
    /// </summary>
    public bool Wary { get; set; }

    // A pace this close to the game's own speed is no contest whoever writes.
    private const float ContestFrom = 0.02f;

    private sealed class Track
    {
        public bool Named, Live, HasWritten;
        public int Index;
        public ulong Id, Mark;
        public nint Place;
        public float Base = 1f, Written, Factor = 1f, U, ContestTime;
        public int ContestCount;

        public void Clear()
        {
            Named = Live = HasWritten = false;
            Index = -1;
            Id = Mark = 0;
            Place = 0;
            Base = Factor = 1f;
            Written = U = ContestTime = 0f;
            ContestCount = 0;
        }
    }

    private readonly Track[] tracks = [new(), new()];

    /// <summary> A speed was read that no speed can be. For good: nothing is read or written after it. </summary>
    public bool Fault { get; private set; }

    public string FaultWhy { get; private set; } = string.Empty;

    /// <summary> What Entwine wrote was gone again every frame for a while: the pace does not hold. Nothing is written until <see cref="Forget"/>. </summary>
    public bool Contested { get; private set; }

    /// <summary> True while either place is taken. </summary>
    public bool Tracking => tracks[0].Named || tracks[1].Named;

    /// <summary> Since the two places were last empty: frames; times the game worked a tracked speed out; times a value was found that neither that nor Entwine put there; and writes. </summary>
    public int Frames { get; private set; }
    public int GameCalls { get; private set; }
    public int Unseen { get; private set; }
    public int Writes { get; private set; }

    public PaceSeen Own => See(tracks[0]);

    public PaceSeen Partner => See(tracks[1]);

    private static PaceSeen See(Track t) => new(t.Named, t.Live ? t.Place : 0, t.Base, t.Factor, Shape(t.U), t.HasWritten, t.Written);

    /// <summary> True for a number the game's speed can be. </summary>
    public static bool Sane(float speed) => speed >= SaneLeast && speed <= SaneMost;

    /// <summary> The pace as it is applied: inside its range, and 1 for no number at all. </summary>
    public static float Clamp(float speed) => float.IsFinite(speed) ? Math.Clamp(speed, Least, Most) : 1f;

    /// <summary> What the game's own speed is multiplied by, for a pace and how far (0 to 1) a character has eased into it. </summary>
    public static float FactorAt(float pace, float u) => u >= 1f ? pace : u <= 0f ? 1f : 1f + (pace - 1f) * Shape(u);

    private static float Shape(float u)
    {
        u = Math.Clamp(u, 0f, 1f);
        return u * u * (3f - 2f * u);
    }

    private static bool Same(float a, float b) => BitConverter.SingleToInt32Bits(a) == BitConverter.SingleToInt32Bits(b);

    private void Fail(string why)
    {
        Fault = true;
        FaultWhy = why;
    }

    /// <summary>
    /// Once a frame, with the two characters as they are this frame and the pace both play at (1: as the game has
    /// it). A character that is not paced eases back to the game's own speed and is then left alone.
    /// </summary>
    public void Frame(in PaceWho own, in PaceWho partner, float speed, float dt, IPaceGame game)
    {
        if (Fault || Contested)
            return;

        if (!Tracking)
            Frames = GameCalls = Unseen = Writes = 0;

        dt = float.IsFinite(dt) ? Math.Clamp(dt, 0f, 0.25f) : 0f;
        var pace = Clamp(speed);

        // Never the same character in both places: the second sits out.
        var second = partner;
        if (own.Named && second.Named && ((second.Index == own.Index && second.Id == own.Id) || (second.Place != 0 && second.Place == own.Place)))
            second = PaceWho.Nobody;

        Frames++;
        Step(tracks[0], own, pace, dt, game);
        if (!Fault && !Contested)
            Step(tracks[1], second, pace, dt, game);
    }

    private void Step(Track track, in PaceWho who, float pace, float dt, IPaceGame game)
    {
        if (!who.Named)
        {
            Release(track, game);
            track.Clear();
            return;
        }

        // Somebody else has this place now: whoever had it gets their own speed back first.
        if (track.Named && (track.Index != who.Index || track.Id != who.Id))
        {
            Release(track, game);
            track.Clear();
        }

        track.Named = true;
        track.Index = who.Index;
        track.Id = who.Id;

        // Not drawn this frame: nothing is read and nothing written. What was written stays remembered.
        if (who.Place == 0)
        {
            track.Live = false;
            return;
        }

        // Another piece of the game's memory stands for this character now (in GPose, its copy): the old one gets
        // its own speed back, and this one starts from its own.
        if (track.Place != who.Place || track.Mark != who.Mark)
        {
            Release(track, game);
            track.Place = who.Place;
            track.Mark = who.Mark;
        }

        track.Live = true;
        var seen = game.Read(who.Place);

        // Whose value is in there? Exactly what Entwine wrote last is Entwine's, and says nothing new about the
        // game. Anything else is the game's own (or another tool's), and is what the pace multiplies from now on:
        // it has to be a number a speed can be.
        var ours = track.HasWritten && Same(seen, track.Written);
        if (!ours && !Sane(seen))
        {
            Fail($"an animation speed of {seen:G6} was read, which cannot be right");
            return;
        }

        var replaced = track.HasWritten && !ours;
        if (replaced)
            Unseen++;
        if (!ours)
            track.Base = seen;

        track.U = Math.Clamp(track.U + (who.Paced ? dt : -dt) / EaseFor, 0f, 1f);
        track.Factor = FactorAt(pace, track.U);
        if (track.U <= 0f)
        {
            // Back at the game's own speed: it goes in exactly as it was, once, and the character is left alone.
            if (ours && !Same(seen, track.Base))
            {
                game.Write(who.Place, track.Base);
                Writes++;
            }

            track.HasWritten = false;
            track.ContestCount = 0;
            track.ContestTime = 0f;
            return;
        }

        var value = track.Base * track.Factor;
        var write = !Same(value, seen);

        // What Entwine wrote was gone again, and it has to be written once more: frame after frame of that, for a
        // while, and the pace does not hold. A value the pace changes nothing about (a speed of 0) is no contest.
        if (replaced && write && MathF.Abs(track.Factor - 1f) > ContestFrom)
        {
            track.ContestCount++;
            track.ContestTime += dt;
            if (track.ContestCount >= (Wary ? WaryFrames : ContestFrames) && track.ContestTime >= (Wary ? WaryFor : ContestFor))
            {
                Contested = true;
                track.HasWritten = false;
                return;
            }
        }
        else
        {
            track.ContestCount = 0;
            track.ContestTime = 0f;
        }

        if (write)
        {
            game.Write(who.Place, value);
            Writes++;
        }

        track.Written = value;
        track.HasWritten = true;
    }

    /// <summary>
    /// The game has just worked out the speed of the character at this place, and its own value stands there. For one
    /// of the two that value is remembered, and the paced one written in its stead. True when the speed there is now
    /// another than the game left. Any other character is never touched.
    /// </summary>
    public bool Game(nint place, ulong mark, IPaceGame game)
    {
        if (Fault || Contested || place == 0)
            return false;

        Track? track = null;
        foreach (var t in tracks)
        {
            if (t.Named && t.Live && t.Place == place && t.Mark == mark)
            {
                track = t;
                break;
            }
        }

        if (track == null)
            return false;

        GameCalls++;
        var after = game.Read(place);

        // The game left what Entwine wrote: still in, nothing learned, and never multiplied a second time.
        if (track.HasWritten && Same(after, track.Written))
            return false;

        if (!Sane(after))
        {
            Fail($"an animation speed of {after:G6} was read after the game set it, which cannot be right");
            return false;
        }

        track.Base = after;
        if (track.U <= 0f)
        {
            track.HasWritten = false;
            return false;
        }

        var value = track.Base * track.Factor;
        track.Written = value;
        track.HasWritten = true;
        if (Same(value, after))
            return false;

        game.Write(place, value);
        Writes++;
        return true;
    }

    /// <summary> One character gets the game's own speed back, where Entwine's value is still the one in there and the place still holds that character. </summary>
    private void Release(Track track, IPaceGame game)
    {
        if (track.HasWritten && track.Place != 0 && game.Still(track.Place, track.Mark))
        {
            // What somebody else has set since is theirs: it stays.
            var seen = game.Read(track.Place);
            if (Same(seen, track.Written) && !Same(seen, track.Base))
            {
                game.Write(track.Place, track.Base);
                Writes++;
            }
        }

        track.HasWritten = false;
        track.Live = false;
    }

    /// <summary> The end of intimate mode, or of the plugin: every remembered speed goes back exactly as the game had it, and nobody is tracked. </summary>
    public void GiveBack(IPaceGame game)
    {
        foreach (var track in tracks)
        {
            Release(track, game);
            track.Clear();
        }
    }

    /// <summary> A change of zone or a logout: the characters are gone. Nothing is written, nobody is tracked, and a pace that did not hold may be tried again. </summary>
    public void Forget()
    {
        foreach (var track in tracks)
            track.Clear();
        Contested = false;
    }
}
