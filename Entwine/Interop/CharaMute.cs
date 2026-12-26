using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading.Tasks;
using Entwine.Bones;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.Sound;

namespace Entwine.Interop;

/// <summary> Silences what the game plays for a character, the sounds in its animations above all, on this computer only. The game asks each character how its sounds count (yours, your party's,
/// somebody else's) right before it plays one, and a character can carry an answer of its own that goes before that: here "do not play". Nothing is hooked; the answer is taken off again after. </summary>
internal sealed unsafe class CharaMute
{
    /// <summary> The beginning of the game's own look at that answer: below 7 it is taken as it is, else the usual one is worked out anew when a mark says so. The places of both are read from here. </summary>
    private const string Look = "0F B6 81 ?? ?? ?? ?? 48 8B D9 3C 07 72 ?? F6 81 ?? ?? ?? ?? 40 74 ?? E8";

    private const byte None = 7, Silent = (byte)SoundVolumeCategory.NoPlay;

    /// <summary> Slower than this it stands still: steps are heard, an animation's sounds are not. Metres a second. </summary>
    private const float Still = 0.5f;

    private sealed class Muted
    {
        /// <summary> What stood where its own answer is and where the usual one is, which goes back. </summary>
        public byte Own = None, Usual;
        public bool Seen;
    }

    private readonly Dictionary<nint, Muted> muted = new();
    private readonly Dictionary<nint, Vector3> was = new(), now = new();
    private readonly List<nint> gone = new();
    private Task<int>? search;
    private int place;
    private bool failed;

    /// <summary> Where in a character the answer is; 0 while it is looked for, or where the game no longer does this the way it is known. </summary>
    private int Place()
    {
        if (place > 0 || failed)
            return place;

        search ??= Task.Run(Find);
        if (!search.IsCompleted)
            return 0;

        place = search.IsCompletedSuccessfully ? search.Result : 0;
        failed = place == 0;
        var why = search.Exception?.InnerException is { } e ? $"the search failed ({e.GetType().Name}: {e.Message})" : "the game looks at a character's sounds in another way than is known (it was probably patched)";
        FileLog.Write(failed ? $"animation sounds: {why}, so they are not muted" : $"animation sounds: can be muted (0x{place:X})");
        return place;
    }

    private static int Find()
    {
        if (!Plugin.SigScanner.TryScanText(Look, out var at) || at == nint.Zero)
            return 0;

        var (answer, mark) = (*(int*)(at + 3), *(int*)(at + 16));
        return mark == answer + 1 && answer is > 0 and < 0x10000 ? answer : 0;
    }

    /// <summary> Before the characters of a frame are gone through. </summary>
    public void Begin()
    {
        foreach (var one in muted.Values)
            one.Seen = false;
        now.Clear();
    }

    /// <summary> One character this frame: silent while that is wanted, it stands still and is in no fight. </summary>
    public void Step(GameObject* actor, bool wanted, float dt)
    {
        if (actor == null || !IsCharacter(actor))
            return;

        var key = (nint)actor;
        Vector3 at = actor->Position;
        now[key] = at;

        // The game gives a copy it makes of a character, as for group pose, the answer that one has then as its own: "do not play" there is Entwine's, and goes again.
        var copy = actor->ObjectIndex >= ActorSlot.GPoseFirst;
        if (copy && place > 0 && !muted.ContainsKey(key) && *((byte*)actor + place) == Silent)
            *((byte*)actor + place) = None;

        if (!wanted || ((Character*)actor)->InCombat || !was.TryGetValue(key, out var before) || Vector3.Distance(at, before) > Still * MathF.Max(dt, 1e-3f))
            return;

        var there = Place();
        if (there == 0)
            return;

        // Right before it lies the usual answer, which Dalamud's own library knows the place of: told from a character that is there.
        var answer = (byte*)actor + there;
        if (&((Character*)actor)->SoundVolumeCategoryOverride != answer - 1)
        {
            (place, failed) = (0, true);
            FileLog.Write("animation sounds: a character's sounds lie elsewhere than Dalamud has them, so they are not muted");
            return;
        }

        if (muted.TryGetValue(key, out var one))
            one.Seen = true;

        // Anything else than none is the game's own answer for it: that stays. On a copy it is only the one the other had, and goes back after.
        if (*answer == Silent || (*answer != None && !copy))
            return;

        muted[key] = new Muted { Own = *answer, Usual = *(answer - 1), Seen = true };
        (*answer, *(answer - 1)) = (Silent, Silent);
    }

    /// <summary> After them: whoever was silent and was not asked for this frame is heard again. </summary>
    public void End()
    {
        gone.Clear();
        foreach (var (key, one) in muted)
        {
            if (!one.Seen)
                gone.Add(key);
        }

        foreach (var key in gone)
            Release(key);

        was.Clear();
        foreach (var (key, at) in now)
            was[key] = at;
    }

    /// <summary> Everybody is heard again. </summary>
    public void ReleaseAll()
    {
        if (muted.Count == 0)
            return;

        Begin();
        End();
    }

    /// <summary> Only these have an answer of their own; anything else of the game may be smaller than where it lies. </summary>
    private static bool IsCharacter(GameObject* actor) => actor->ObjectKind is ObjectKind.Pc or ObjectKind.BattleNpc or ObjectKind.EventNpc;

    private void Release(nint key)
    {
        if (!muted.Remove(key, out var one) || place == 0)
            return;

        // Only on a character that is still there. A new one made in the same place begins with no answer of its own: "do not play" there is Entwine's, whatever id it has by now.
        var manager = GameObjectManager.Instance();
        if (manager == null)
            return;

        foreach (var entry in manager->Objects.IndexSorted)
        {
            if ((nint)entry.Value != key)
                continue;

            var answer = (byte*)key + place;
            if (IsCharacter(entry.Value) && *answer == Silent)
            {
                // The usual one first. Where it has changed meanwhile, the game's own mark still says so: it is looked at only once there is no answer that goes before. The mark
                // is not Entwine's to set: it shares its byte with others, which the game may write on other threads.
                *(answer - 1) = one.Usual;
                *answer = one.Own;
            }

            return;
        }
    }
}
