using System;
using System.Collections.Generic;

namespace Entwine.Pops;

/// <summary> The user's own moodles, in the plugin Moodles or in the checks. Never throws. On the game's main thread. </summary>
internal interface IMoodles
{
    /// <summary> Those the user saved, with the folder path and the title as Moodles has them; null while Moodles is not there. </summary>
    IReadOnlyList<(Guid Id, string Path, string Title)>? Saved();

    /// <summary> Whether the user's character has it on; null where that cannot be told. </summary>
    bool? IsOn(Guid moodle);

    /// <summary> Puts one they saved on their character, or takes it off; one that is not saved any more stays as it is. False when Moodles could not be asked. </summary>
    bool Set(Guid moodle, bool on);
}
