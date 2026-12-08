using System;

namespace Entwine.Pairing;

/// <summary>
/// Where the pairing pieces that know nothing of the game leave a line for entwine.log. The plugin points it there;
/// the offline checks listen. A line says what went wrong and why, never what a key, secret, nonce, token or box holds.
/// </summary>
internal static class PairLog
{
    private static readonly Faults Repeats = new();

    public static Action<string>? To { get; set; }

    public static void Write(string line)
    {
        try
        {
            To?.Invoke(line);
        }
        catch
        {
            // A log must never get in the way of pairing.
        }
    }

    /// <summary> A failure that can come again every round, as a box that will not open: said the first time, then at most once a minute. </summary>
    public static void Fault(string what, Exception e)
    {
        if (Repeats.Due(what, out var more))
            Write($"pairing: {Faults.Words(what, more)}: {Describe(e)}");
    }

    /// <summary> An exception as the log says it: its type, its message and its code, which is what tells one system's failure from another. </summary>
    public static string Describe(Exception e) => $"{e.GetType().Name}: {e.Message} (0x{e.HResult:x8})";
}
