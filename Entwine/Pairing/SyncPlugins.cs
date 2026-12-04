using System;
using System.Collections.Generic;

namespace Entwine.Pairing;

/// <summary>
/// Which characters the sync plugins (Lightless, Snowcloak, PlayerSync and the Mare forks) sync the user with right
/// now, by the address of each character in the game. Each is asked over Dalamud IPC for the addresses it handles,
/// as Slappy &amp; Grabby asks them. A plugin that is not there, answers with something else, or throws counts as
/// syncing nobody. Asked from the game's main thread, a few seconds apart; knows nothing of the game itself.
/// </summary>
internal sealed class SyncPlugins
{
    /// <summary> The sync plugins asked, and the IPC function each offers: a Func&lt;List&lt;nint&gt;&gt; of game object addresses. </summary>
    public static readonly (string Name, string Function)[] Known =
    [
        ("Lightless", "LightlessSync.GetHandledAddresses"),
        ("Snowcloak", "Snowcloak.GetHandledAddresses"),
        ("PlayerSync", "PlayerSync.GetHandledAddresses"),
        ("Mare Synchronos", "MareSynchronos.GetHandledAddresses"),
        ("Mare Sempiterne", "MareSempiterne.GetHandledAddresses"),
    ];

    /// <summary> How often the sync plugins are asked. </summary>
    public static TimeSpan AskEvery { get; set; } = TimeSpan.FromSeconds(3);

    /// <summary> More addresses than this from one plugin is no answer: nobody is synced with that many characters in sight. </summary>
    public const int MostAddresses = 1000;

    private const long LongAgo = long.MinValue / 2;

    private readonly Func<string, IReadOnlyList<nint>?> ask;
    private readonly Func<long> ticks;
    private readonly Dictionary<nint, string> handled = new();
    private readonly List<string> found = new();
    private long askedAt = LongAgo;

    /// <param name="ask">
    /// Asks one plugin by the name of its IPC function: the addresses it handles, or null when it is not there. It
    /// may throw; that counts as null.
    /// </param>
    /// <param name="ticks"> Milliseconds that only ever go up. </param>
    public SyncPlugins(Func<string, IReadOnlyList<nint>?> ask, Func<long>? ticks = null)
    {
        this.ask = ask;
        this.ticks = ticks ?? (() => Environment.TickCount64);
    }

    /// <summary> The sync plugins that answered the last time, by name. </summary>
    public IReadOnlyList<string> Found => found;

    /// <summary> How many characters the sync plugins sync the user with, as of the last time they were asked. </summary>
    public int Count => handled.Count;

    /// <summary> True when one of the sync plugins syncs the user with the character at this address. </summary>
    public bool Handles(nint address) => address != 0 && handled.ContainsKey(address);

    /// <summary> The name of the sync plugin that syncs the user with the character at this address (the first asked, when several do), or empty. </summary>
    public string WhoHandles(nint address) => address != 0 && handled.TryGetValue(address, out var name) ? name : string.Empty;

    /// <summary> Asks the sync plugins again when that is due, or at once with <paramref name="now"/>. </summary>
    public void Poll(bool now = false)
    {
        var tick = ticks();
        if (!now && tick - askedAt < (long)AskEvery.TotalMilliseconds)
            return;

        askedAt = tick;
        handled.Clear();
        found.Clear();
        foreach (var (name, function) in Known)
        {
            nint[] addresses;
            try
            {
                var answer = ask(function);
                if (answer == null || answer.Count > MostAddresses)
                    continue;

                addresses = [.. answer];
            }
            catch (Exception)
            {
                // Not there, another signature, or it broke: it syncs nobody, as far as Entwine goes.
                continue;
            }

            found.Add(name);
            foreach (var address in addresses)
            {
                if (address != 0)
                    handled.TryAdd(address, name);
            }
        }
    }

    /// <summary> Forgets everything, for when auto-pairing goes off; the next poll asks at once. </summary>
    public void Clear()
    {
        handled.Clear();
        found.Clear();
        askedAt = LongAgo;
    }
}
