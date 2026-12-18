using System;
using System.Collections.Generic;

namespace Entwine.Cum;

/// <summary> The Penumbra calls that give one object its own files: make a collection, add a mod, assign it.
/// Each returns Penumbra's code (0 done, 1 nothing to change) and throws when Penumbra is not there. </summary>
internal interface IPenumbraTemp
{
    /// <summary> Penumbra is there and speaks the API these calls are made for (5). </summary>
    bool Answers();

    /// <summary> A new temporary collection, empty, under Entwine's name. </summary>
    int CreateCollection(string name, out Guid collection);

    /// <summary> Puts files in a temporary collection: game path to a file on this computer. </summary>
    int AddMod(string tag, Guid collection, Dictionary<string, string> files, string meta, int priority);

    int RemoveMod(string tag, Guid collection, int priority);

    /// <summary> Gives the object at this place in the object table the collection, and nothing else. </summary>
    int Assign(Guid collection, int objectIndex, bool force);

    int DeleteCollection(Guid collection);

    /// <summary> Tells Penumbra the object is nobody's copy, so the mods of the character it was made from (or a sync plugin's) are not put on it. </summary>
    int Unparent(int objectIndex);

    /// <summary> Draws the object anew, with the files its collection has now. </summary>
    void Redraw(int objectIndex);
}
