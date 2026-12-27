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
    /// <summary> Whether hands of somebody the user does not know may go on a place, by its ready-made one: as the step Friendly has it. One a player made themself is for people they know. </summary>
    public static bool ForStrangers(string? template) => PartTemplates.Find(template ?? string.Empty) is { } place && Allows(Closeness.Friendly, place);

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
