using System;

namespace Entwine.Deform;

/// <summary> The game as <see cref="PaceModel"/> needs it: one character's animation speed, read and written, and whether a place still holds who it held. </summary>
internal interface IPaceGame
{
    /// <summary> The speed the character at this place plays its animations at, as it stands right now. </summary>
    float Read(nint place);

    void Write(nint place, float speed);

    /// <summary> True when a place kept from an earlier frame still holds the same character. </summary>
    bool Still(nint place, ulong mark);
}

/// <summary> One of the two characters as a frame hands it in. </summary>
internal readonly record struct PaceWho(nint Place, int Index, ulong Id, ulong Mark, bool Paced)
{
    public static readonly PaceWho Nobody = new(0, -1, 0, 0, false);

    public bool Named => Index >= 0;
}

/// <summary> One character a frame hands in, with the speed it is to play at (1: as the game has it). </summary>
internal readonly record struct PaceWant(PaceWho Who, float Speed);

/// <summary> One of the two as the model has it, for the checks and the log. </summary>
internal readonly record struct PaceSeen(bool Named, nint Place, float Base, float Factor, float Share, bool Holds, float Written);

/// <summary> Remembers the game's own animation speed of a few characters and says what to write over it. </summary>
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

    /// <summary> The pace did not hold the time before, in this place: if it still does not. </summary>
    public bool Wary { get; set; }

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

    /// <summary> How many characters it keeps at once: the two of intimate mode and those with a speed of their own. </summary>
    public const int MostTracks = 8;

    private readonly Track[] tracks = MakeTracks();
    private readonly int[] taken = new int[MostTracks];
    private readonly bool[] used = new bool[MostTracks];

    private static Track[] MakeTracks()
    {
        var made = new Track[MostTracks];
        for (var i = 0; i < made.Length; i++)
            made[i] = new Track();
        return made;
    }

    /// <summary> Where the character a track keeps is, while it is there; 0 for none. </summary>
    public nint PlaceAt(int track) => track >= 0 && track < tracks.Length && tracks[track].Named && tracks[track].Live ? tracks[track].Place : 0;

    /// <summary> How many characters it keeps right now. </summary>
    public int Count
    {
        get
        {
            var count = 0;
            foreach (var track in tracks)
                count += track.Named ? 1 : 0;
            return count;
        }
    }

    /// <summary> A speed was read that no speed can be. </summary>
    public bool Fault { get; private set; }

    public string FaultWhy { get; private set; } = string.Empty;

    /// <summary> What Entwine wrote was gone again every frame for a while: the pace does not hold. </summary>
    public bool Contested { get; private set; }

    /// <summary> True while either place is taken. </summary>
    public bool Tracking
    {
        get
        {
            foreach (var track in tracks)
            {
                if (track.Named)
                    return true;
            }

            return false;
        }
    }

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

    /// <summary> Once a frame, with the two characters as they are this frame and the pace both play at (1: as the game has it). </summary>
    public void Frame(in PaceWho own, in PaceWho partner, float speed, float dt, IPaceGame game)
        => Frame([new PaceWant(own, speed), new PaceWant(partner, speed)], dt, game);

    /// <summary> Once a frame, with every character that plays at a speed of its own this frame. Each keeps its track from frame to frame; the first two prefer the first two tracks. </summary>
    public void Frame(ReadOnlySpan<PaceWant> wants, float dt, IPaceGame game)
    {
        if (Fault || Contested)
            return;

        if (!Tracking)
            Frames = GameCalls = Unseen = Writes = 0;

        dt = float.IsFinite(dt) ? Math.Clamp(dt, 0f, 0.25f) : 0f;
        var count = Math.Min(wants.Length, MostTracks);
        Array.Fill(taken, -1);
        Array.Fill(used, false);

        for (var i = 0; i < count; i++)
        {
            var who = wants[i].Who;
            if (!who.Named || Twice(wants, i))
                continue;

            for (var t = 0; t < tracks.Length; t++)
            {
                if (!used[t] && tracks[t].Named && tracks[t].Index == who.Index && tracks[t].Id == who.Id)
                {
                    (taken[i], used[t]) = (t, true);
                    break;
                }
            }
        }

        for (var i = 0; i < count; i++)
        {
            var who = wants[i].Who;
            if (taken[i] >= 0 || !who.Named || Twice(wants, i))
                continue;

            var pick = -1;
            if (i < tracks.Length && !used[i] && !Wanted(wants, count, tracks[i]))
                pick = i;
            for (var t = 0; pick < 0 && t < tracks.Length; t++)
            {
                if (!used[t] && !tracks[t].Named)
                    pick = t;
            }

            for (var t = 0; pick < 0 && t < tracks.Length; t++)
            {
                if (!used[t] && !Wanted(wants, count, tracks[t]))
                    pick = t;
            }

            if (pick >= 0)
                (taken[i], used[pick]) = (pick, true);
        }

        Frames++;
        for (var i = 0; i < count && !Fault && !Contested; i++)
        {
            if (taken[i] >= 0)
                Step(tracks[taken[i]], wants[i].Who, Clamp(wants[i].Speed), dt, game);
        }

        for (var t = 0; t < tracks.Length && !Fault && !Contested; t++)
        {
            if (!used[t] && tracks[t].Named)
                Step(tracks[t], PaceWho.Nobody, 1f, dt, game);
        }
    }

    /// <summary> True when an earlier one in the list is the same character. </summary>
    private static bool Twice(ReadOnlySpan<PaceWant> wants, int i)
    {
        var who = wants[i].Who;
        for (var j = 0; j < i; j++)
        {
            var other = wants[j].Who;
            if (other.Named && ((other.Index == who.Index && other.Id == who.Id) || (other.Place != 0 && other.Place == who.Place)))
                return true;
        }

        return false;
    }

    /// <summary> True when the character a track keeps is in the list this frame. </summary>
    private static bool Wanted(ReadOnlySpan<PaceWant> wants, int count, Track track)
    {
        if (!track.Named)
            return false;

        for (var i = 0; i < count; i++)
        {
            if (wants[i].Who.Named && wants[i].Who.Index == track.Index && wants[i].Who.Id == track.Id)
                return true;
        }

        return false;
    }

    private void Step(Track track, in PaceWho who, float pace, float dt, IPaceGame game)
    {
        if (!who.Named)
        {
            Release(track, game);
            track.Clear();
            return;
        }

        if (track.Named && (track.Index != who.Index || track.Id != who.Id))
        {
            Release(track, game);
            track.Clear();
        }

        track.Named = true;
        track.Index = who.Index;
        track.Id = who.Id;

        if (who.Place == 0)
        {
            track.Live = false;
            return;
        }

        if (track.Place != who.Place || track.Mark != who.Mark)
        {
            Release(track, game);
            track.Place = who.Place;
            track.Mark = who.Mark;
        }

        track.Live = true;
        var seen = game.Read(who.Place);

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

    /// <summary> The game has just worked out the speed of the character at this place, and its own value stands there. </summary>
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

    /// <summary> A change of zone or a logout: the characters are gone. </summary>
    public void Forget()
    {
        foreach (var track in tracks)
            track.Clear();
        Contested = false;
    }
}
