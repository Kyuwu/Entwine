namespace Entwine.Relay;

/// <summary> How many plugins with pairing on checked in lately: the "online" number the plugins show. </summary>
public sealed class Presence
{
    /// <summary> How long a token counts after it was last seen. </summary>
    public static readonly TimeSpan CountsFor = TimeSpan.FromSeconds(150);

    /// <summary> The most tokens kept at once. </summary>
    public const int MaxTokens = 200_000;

    /// <summary> The most tokens one caller (an internet address) may have counted at once, so one computer cannot make the number whatever it likes. </summary>
    public const int MaxPerCaller = 16;

    private readonly Func<long> ticks;
    private readonly object gate = new();

    private readonly Dictionary<(string Caller, string Token), long> tokens = new();
    private readonly Dictionary<string, int> perCaller = new(StringComparer.Ordinal);
    private long sweptAt = long.MinValue / 2;

    public Presence(Func<long>? ticks = null) => this.ticks = ticks ?? (() => Environment.TickCount64);

    /// <summary> A plugin checked in. </summary>
    public int Seen(string token, string caller)
    {
        lock (gate)
        {
            var now = ticks();
            SweepIfDue(now);
            var key = (caller, token);
            if (tokens.ContainsKey(key))
            {
                tokens[key] = now;
            }
            else if (tokens.Count < MaxTokens && perCaller.GetValueOrDefault(caller) < MaxPerCaller)
            {
                tokens[key] = now;
                perCaller[caller] = perCaller.GetValueOrDefault(caller) + 1;
            }

            return tokens.Count;
        }
    }

    /// <summary> A plugin switched pairing off: it no longer counts. </summary>
    public int Gone(string token, string caller)
    {
        lock (gate)
        {
            SweepIfDue(ticks());
            if (tokens.Remove((caller, token)))
                Drop(caller);

            return tokens.Count;
        }
    }

    /// <summary> How many plugins are online right now. </summary>
    public int Count
    {
        get
        {
            lock (gate)
            {
                SweepIfDue(ticks());
                return tokens.Count;
            }
        }
    }

    /// <summary> How many tokens are held in memory, run out or not; for the tests. </summary>
    public int Held
    {
        get
        {
            lock (gate)
                return tokens.Count;
        }
    }

    /// <summary> Forgets every token that has run out. </summary>
    public void Sweep()
    {
        lock (gate)
            SweepNow(ticks());
    }

    private void SweepIfDue(long now)
    {
        if (now - sweptAt >= 1000)
            SweepNow(now);
    }

    private void SweepNow(long now)
    {
        sweptAt = now;
        var limit = (long)CountsFor.TotalMilliseconds;
        List<(string Caller, string Token)>? gone = null;
        foreach (var (key, seen) in tokens)
        {
            if (now - seen >= limit)
                (gone ??= []).Add(key);
        }

        foreach (var key in gone ?? [])
        {
            if (tokens.Remove(key))
                Drop(key.Caller);
        }
    }

    private void Drop(string caller)
    {
        var left = perCaller.GetValueOrDefault(caller) - 1;
        if (left > 0)
            perCaller[caller] = left;
        else
            perCaller.Remove(caller);
    }
}
