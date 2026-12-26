using System;
using System.Collections.Generic;
using System.Numerics;

namespace Entwine.Anims;

/// <summary> Lets several animations show effects at once, the user's own and those of pairs who dance near them: the files of all of them are known to the game together. On the game's main thread. </summary>
internal sealed class EffectShare(IEffectOut real)
{
    private readonly List<One> all = new();

    /// <summary> A way out for one more; it has to be let go of (<see cref="Drop"/>). </summary>
    public IEffectOut Take()
    {
        var one = new One(this);
        all.Add(one);
        return one;
    }

    public void Drop(IEffectOut one)
    {
        if (one is One mine && all.Remove(mine) && mine.Files.Count > 0)
            Tell();
    }

    private bool Tell()
    {
        var files = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var one in all)
        {
            foreach (var (path, file) in one.Files)
                files.TryAdd(path, file);
        }

        return real.Carry(files);
    }

    private sealed class One(EffectShare share) : IEffectOut
    {
        public Dictionary<string, string> Files = new(StringComparer.Ordinal);

        public bool Carry(IReadOnlyDictionary<string, string> files)
        {
            // A name that somebody else uses for another file already: rather none of these than the wrong one.
            foreach (var one in share.all)
            {
                foreach (var (path, file) in ReferenceEquals(one, this) ? [] : one.Files)
                {
                    if (files.TryGetValue(path, out var mine) && mine != file)
                        return false;
                }
            }

            Files = new Dictionary<string, string>(files, StringComparer.Ordinal);
            return share.Tell();
        }

        public nint Show(string path, Vector3 at, Quaternion turn, Vector3 size, float seconds) => share.Real.Show(path, at, turn, size, seconds);
        public bool Move(nint effect, Vector3 at, Quaternion turn, Vector3 size) => share.Real.Move(effect, at, turn, size);
        public void End(nint effect) => share.Real.End(effect);
    }

    private IEffectOut Real => real;
}
