using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Entwine.Anims;
using Entwine.Windows;

namespace Entwine.Pops;

/// <summary> The moodles and effects with a key, and those that come by themselves. On the game's main thread. "copies": Entwine's own folder for copies of effects;
/// "game": a file of the game itself, null for one it does not have, asked by workers. </summary>
internal sealed partial class PopService(Plugin plugin, IMoodles moodles, string copies, Func<string?> modsFolder, Func<string, byte[]?> game, Func<string, bool> inGame)
{
    public const string NoMoodles = "Moodles is not there.", MoodleGone = "That moodle is gone from Moodles.", NoPart = "This character takes no part in it.";
    public const string NotTaken = "Moodles did not take it. Try it in Moodles itself.";

    private readonly HashSet<Guid> lastOn = new();
    private PopFinder? finder;
    private string folder = string.Empty;
    private string? failed;

    /// <summary> Where the effects are shown; null for nowhere. </summary>
    public IPopOut? EffectOut { get; init; }

    /// <summary> Nothing may be shown right now: between two zones, in a cutscene, or not logged in. </summary>
    public Func<bool> Away { get; init; } = static () => Plugin.NoHeldEffectsNow;

    /// <summary> For the checks, which have no game: who the user's character is in its memory. </summary>
    public nint Pretends { get; init; }

    private Configuration Config => plugin.Configuration;

    /// <summary> Those the user added, in their order. </summary>
    public List<KeyPop> All => Config.KeyPops ??= [];

    /// <summary> The moodles the user saved, by title, each with where it lies in Moodles; null while Moodles is not there. </summary>
    public IReadOnlyList<(Guid Id, string Title, string Lies)>? Moodles()
        => moodles.Saved()?.Select(m => (m.Id, Title: KeyPop.Clean(m.Title), Lies: LiesIn(m.Path, KeyPop.Clean(m.Title))))
            .OrderBy(m => m.Title, StringComparer.OrdinalIgnoreCase).ThenBy(m => m.Lies, StringComparer.OrdinalIgnoreCase).ToArray();

    /// <summary> A moodle's place in Moodles without its title once more: "Party/Shy" is "Party", and one called Shy in no folder has none. </summary>
    private static string LiesIn(string path, string title)
    {
        var clean = path.Length > 0 ? KeyPop.Clean(path) : string.Empty;
        return clean == title ? string.Empty : clean.EndsWith($"/{title}", StringComparison.Ordinal) ? clean[..^(title.Length + 1)] : clean;
    }

    /// <summary> Looks through the mods for effects, aside. False without Penumbra. </summary>
    public bool LookForEffects() => Finder() is { } found && found.Look() != null;

    /// <summary> The effects found last, by name; null before that. </summary>
    public IReadOnlyList<PopEffect>? Effects => finder?.Found;

    /// <summary> The mods could not be looked through the last time, as with their folder on a drive that is away. </summary>
    public bool EffectsFailed => finder?.Failed != null;

    /// <summary> Adds one, or gives the one that is there already; null when there is no room. </summary>
    public KeyPop? Add(KeyPop one)
    {
        if (All.Find(one.Same) is { } there)
            return there;
        if (All.Count >= KeyPop.Most)
            return null;

        All.Add(one);
        Config.Save();
        return one;
    }

    /// <summary> Takes one away, with its key. </summary>
    public void Remove(KeyPop one)
    {
        All.Remove(one);
        Config.KeyBinds?.Remove(Hotkeys.PopPrefix + one.Id);
        Config.Save();
    }

    /// <summary> The key of one was pressed. </summary>
    public void Press(string id)
    {
        if (All.Find(one => one.Id == id) is not { } one)
            return;
        var why = one.Kind == KeyPopKind.Moodle ? Flip(one) : Config.AdultContent ? Show(one.Id, one) : string.Empty;
        if (why.Length > 0)
            Say(one.Title, why);
    }

    private void Say(string title, string why) => plugin.Toasts.Say(title, why, ToastKind.Info, TimeSpan.FromSeconds(3));

    /// <summary> On, or off again. What could not be done, in words; empty when it went well. </summary>
    private string Flip(KeyPop one)
    {
        if (Away())
            return string.Empty;
        if (moodles.Saved() is not { } saved)
            return NoMoodles;
        if (!saved.Any(m => m.Id == one.Moodle))
            return MoodleGone;

        // Moodles knows whether it is on; where it does not say, it goes by what the key did last.
        var on = !(moodles.IsOn(one.Moodle) ?? lastOn.Contains(one.Moodle));

        // Moodles takes one by the time it answers, and says nothing when it does not want to. One taken off is still there for a moment.
        if (!moodles.Set(one.Moodle, on) || on && moodles.IsOn(one.Moodle) == false)
            return NotTaken;
        ByHand(one.Moodle);
        if (on)
            lastOn.Add(one.Moodle);
        else
            lastOn.Remove(one.Moodle);
        return string.Empty;
    }

    /// <summary> Shows one once. Why it cannot be, in words; empty when it is on its way. </summary>
    private string Show(string id, KeyPop one)
    {
        if (!Config.Works)
            return Config.OffWords;
        if (EffectOut == null || Finder() is not { } found)
            return PopShow.NeedsPenumbra;

        // After a patch of the game its effects may be off, whatever Penumbra does.
        if (plugin.Vfx is { CanPut: false })
            return PopShow.NotShown;

        lock (plugin.Deformer.Gate)
        {
            if (Away() || Own() is not { } own)
                return string.Empty;
            if (own.Runtime.NoAdult)
                return NoPart;
            plugin.Deformer.Pops.Begin(id, () => found.Open(one.Mod, one.Path));
            return string.Empty;
        }
    }

    private Deform.SceneMember? Own() => plugin.Deformer is { LocalName.Length: > 0 } scene ? scene.Find(scene.LocalName) : null;

    /// <summary> Once a game frame, also while nothing is drawn. </summary>
    public void Tick(float dt)
    {
        StepMoments(dt);
        StepEffects(dt);
    }

    private void StepEffects(float dt)
    {
        if (finder?.Failed is { } kind && kind != failed)
            FileLog.Write($"keys: the mods could not be looked through for effects ({failed = kind})");
        if (EffectOut is not { } effects)
            return;

        List<(string Id, string Why)>? sorry = null;
        lock (plugin.Deformer.Gate)
        {
            var pops = plugin.Deformer.Pops;
            var own = Own();
            if (!Config.Works || !Config.AdultContent || own is null or { Runtime.NoAdult: true } || Away())
                pops.Clear();
            pops.Tick(effects, Pretends != 0 ? Pretends : own?.Address ?? 0, dt, (id, why) => (sorry ??= []).Add((id, why)));
        }

        foreach (var (id, why) in sorry ?? [])
        {
            if (id.StartsWith(Moments.IdPrefix, StringComparison.Ordinal))
                Note(id[Moments.IdPrefix.Length..], why);
            else
                Say(All.Find(one => one.Id == id)?.Title ?? "Effect", why);
        }
    }

    private PopFinder? Finder()
    {
        if (modsFolder() is not { Length: > 0 } now)
            return null;
        if (finder == null || now != folder)
            (finder, folder) = (new PopFinder(now, copies, game, inGame), now);
        return finder;
    }
}
