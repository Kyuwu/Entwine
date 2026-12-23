using System;

namespace Entwine.Deform;

/// <summary> The parts of the engine that nothing else needs: an error in one of them switches off that one and leaves the rest going. </summary>
internal enum EnginePart
{
    None,
    Kisses,
    Reaching,
    Things,
    Thrusts,
}

internal sealed partial class LinkEngine
{
    /// <summary> The part whose work goes on now, for whoever hears of an error in the middle of it; and those an error has switched off until the plugin is loaded again. </summary>
    private EnginePart doing;
    private readonly bool[] partOff = new bool[5];

    /// <summary> For the checks: the part that is to fail, once. </summary>
    internal EnginePart FailsIn;

    /// <summary> The work of a part begins, and that of the one before it has ended; false for a part that is switched off. </summary>
    private bool Begins(EnginePart part)
    {
        doing = part;
        if (part != EnginePart.None && FailsIn == part)
        {
            FailsIn = EnginePart.None;
            throw new InvalidOperationException("an error a check asked for");
        }

        return !partOff[(int)part];
    }

    /// <summary> After an error in the step: switches off the part it happened in and says which; none where it happened anywhere else. </summary>
    internal EnginePart SwitchOff()
    {
        var part = doing;
        doing = EnginePart.None;
        partOff[(int)part] = part != EnginePart.None;
        return part;
    }
}
