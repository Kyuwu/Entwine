using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Entwine.Anims;

namespace Entwine.Pops;

/// <summary> Shows effects on a person in the game, or in the checks. On the game's main thread. </summary>
internal interface IPopOut
{
    /// <summary> As <see cref="IEffectOut.Carry"/>. </summary>
    public bool Carry(IReadOnlyDictionary<string, string> files);

    /// <summary> Puts one on somebody, as the game itself does: it goes along with their body and ends by itself. False when it cannot be. </summary>
    public bool Show(string path, nint who);
}

/// <summary> The effects the user's keys and moments put on their own character, apart from those of an animation. The game ends each by itself. With the deformer's gate held. </summary>
internal sealed class PopShow
{
    public const string ModGone = "Its mod is gone.", NotShown = "It can't be shown.", NeedsPenumbra = "It needs Penumbra.";
    public const string NotNow = "It can't be shown now. Are your mods on in Penumbra?", NotRead = "Its mod is still being read. Try again in a moment.";

    /// <summary> So many are there at once. </summary>
    public const int Most = 8;

    /// <summary> How long one may take to be read and to find the body, and how long the files stay after the last one, in seconds. </summary>
    private const float Waits = 20f, Stays = 3f;

    private sealed class Pop
    {
        public required string Id;
        public required Task<PopOpened> Opening;

        /// <summary> For how long it is still there, in seconds; null while it is not shown yet. </summary>
        public float? Left;
        public float Waited;
    }

    private readonly List<Pop> pops = new();
    private readonly Dictionary<string, string> carried = new(StringComparer.Ordinal);
    private bool told;
    private float idle;

    /// <summary> How many there are right now, with those that are still being read. </summary>
    public int Count => pops.Count;

    /// <summary> One with this id is still there, or on its way. </summary>
    public bool Has(string id) => pops.Exists(p => p.Id == id);

    /// <summary> Shows one as soon as it is read. Nothing happens while the one with this id is still there, or too many are. </summary>
    public void Begin(string id, Func<Task<PopOpened>> opening)
    {
        if (!Has(id) && pops.Count < Most)
            pops.Add(new Pop { Id = id, Opening = opening() });
    }

    /// <summary> Those that are not shown yet do not come any more, as when Entwine is switched off. The game ends the others within seconds. </summary>
    public void Clear() => pops.RemoveAll(static p => p.Left == null);

    /// <summary> Once a frame. "who": the user's character, 0 while it is not there. "sorry" hears of one that cannot be shown, by its id and with why. </summary>
    public void Tick(IPopOut effects, nint who, float dt, Action<string, string> sorry)
    {
        for (var i = pops.Count - 1; i >= 0; i--)
        {
            var pop = pops[i];
            if (pop.Left is { } left)
            {
                if ((pop.Left = left - dt) <= 0f)
                    pops.RemoveAt(i);
                continue;
            }

            var why = pop.Opening.IsCompleted && who != 0 ? Show(pop, effects, who) : string.Empty;
            if (why.Length == 0 && pop.Left == null && (pop.Waited += dt) > Waits)
                why = NotRead;
            if (why.Length == 0)
                continue;
            sorry(pop.Id, why);
            pops.RemoveAt(i);
        }

        idle = pops.Count > 0 ? 0f : idle + dt;
        if (!told || idle <= Stays)
            return;
        carried.Clear();
        effects.Carry(carried);
        told = false;
    }

    /// <summary> Why it cannot be shown; empty when it is. </summary>
    private string Show(Pop pop, IPopOut effects, nint who)
    {
        if (!pop.Opening.IsCompletedSuccessfully)
            return NotShown;
        var opened = pop.Opening.Result;
        if (opened.Gone)
            return ModGone;
        // The mod may have changed since it was picked. One without an end would stay on them: nothing can take it off.
        if (opened.Effect is not { Parts: [var file, ..], Ends: > 0f and <= PopFinder.Longest } effect)
            return NotShown;
        if (!Carries(file.Files, effects) || !effects.Show(file.Path, who))
            return NotNow;
        pop.Left = effect.Ends;
        return string.Empty;
    }

    private bool Carries(IReadOnlyDictionary<string, string> files, IPopOut effects)
    {
        var more = !told;
        foreach (var (path, file) in files)
        {
            more |= !carried.TryGetValue(path, out var before) || before != file;
            carried[path] = file;
        }

        return !more || (told = effects.Carry(carried));
    }
}
