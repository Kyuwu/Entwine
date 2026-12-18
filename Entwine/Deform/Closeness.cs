namespace Entwine.Deform;

/// <summary> How close others may get to a character: four steps over the places, each allowing more than the one before. </summary>
public enum Closeness
{
    /// <summary> No other hand goes anywhere. </summary>
    Nobody,

    /// <summary> Head, shoulders, arms and back. </summary>
    Friendly,

    /// <summary> Every place but the adult ones. </summary>
    Cosy,

    /// <summary> Every place. </summary>
    Intimate,
}

/// <summary> The steps of <see cref="Closeness"/> over a setup's places. Nothing extra is saved: the step is read from the places that are on. </summary>
public static class ClosenessRules
{
    /// <summary> Whether a step allows a place. </summary>
    public static bool Allows(Closeness step, PartTemplate place) => step switch
    {
        Closeness.Nobody => false,
        Closeness.Friendly => place.Id is PartTemplates.Head or PartTemplates.Shoulders or PartTemplates.UpperArms or PartTemplates.Back,
        Closeness.Cosy => !place.Adult,
        _ => true,
    };

    /// <summary> The lowest step that allows every place that is on. Places it allows that are off are exceptions. Without <paramref name="adult"/> the adult places do not count. </summary>
    public static Closeness Of(CharacterSetup setup, bool adult)
    {
        var step = Closeness.Nobody;
        foreach (var place in PartTemplates.Spots)
        {
            if ((place.Adult && !adult) || !PartTemplates.IsOffered(setup, place.Id))
                continue;
            while (!Allows(step, place))
                step++;
        }

        return step;
    }

    /// <summary> Puts a setup on a step: exactly its places on, with no exceptions. Others may use their feet too from Cosy on. </summary>
    public static void Set(CharacterSetup setup, Closeness step)
    {
        foreach (var place in PartTemplates.Spots)
            PartTemplates.SetOffered(setup, place.Id, Allows(step, place));
        setup.FeetToo = step >= Closeness.Cosy;
    }
}
