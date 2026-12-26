using System;

namespace Entwine.Companions;

/// <summary> Where the little thing that floats round the user is to be. </summary>
public enum OrbiterPlace
{
    /// <summary> It circles them. </summary>
    Round,

    /// <summary> It lies in a hand of theirs that is free. </summary>
    Hand,

    /// <summary> In a round of intimate mode, alone or with somebody, with adult content on, it goes into their vagina and in and out with the pace; it circles them the rest of the time.
    /// Only a model that says how it goes in (see <see cref="OrbiterModel.Fit"/>) does. </summary>
    Vagina,

    /// <summary> The same, into their anus. </summary>
    Anus,

    /// <summary> The same, into their mouth. </summary>
    Mouth,
}

/// <summary> The little thing that circles the user, as it is saved. It is on this screen alone: it is never sent to pairs. </summary>
[Serializable]
public class OrbiterConfig
{
    public const float SizeLeast = 0.5f, SizeMost = 2.5f, DistanceLeast = 0.4f, DistanceMost = 2.5f;
    public const float HeightLeast = -0.6f, HeightMost = 1f, SpeedLeast = 0.25f, SpeedMost = 3f;
    public const float SizeUsual = 1f, DistanceUsual = 0.85f, HeightUsual = 0.2f, SpeedUsual = 1f;

    /// <summary> How deep it goes into an opening, as a share of how far it can: at the least, and the most and usual. </summary>
    public const float DepthLeast = 0.2f, DepthMost = 1f;

    /// <summary> Which model it is, by the model's id (see OrbiterModels), or "own" for <see cref="OwnModel"/>; one that is not known shows as the first. </summary>
    public string Model { get; set; } = "heart";

    /// <summary> The model of the user's own: an .obj file on this computer, read from there each time. Only its path is saved; nothing of it is copied or sent. </summary>
    public string OwnModel { get; set; } = string.Empty;

    /// <summary> The user has none here: it is in no list, and New may take its place. </summary>
    public bool Unused { get; set; }

    /// <summary> Where it is as a rule, as its page has it: round the user, or in a hand of theirs. </summary>
    public OrbiterPlace Goes { get; set; } = OrbiterPlace.Round;

    /// <summary> The opening it goes into while a round of intimate mode is on, as the intimate menu sent it; <see cref="OrbiterPlace.Round"/> for none. The next round begins with it. </summary>
    public OrbiterPlace Into { get; set; } = OrbiterPlace.Round;

    /// <summary> For a model that cums: at the climax of a round it pulls out and cums over the opening it was in, instead of in it. </summary>
    public bool PullOut { get; set; }

    /// <summary> How deep it goes into an opening, as a share of how far it can; set in the intimate menu. As with the finish and the aim, the first one's goes for all of them. </summary>
    public float Depth { get; set; } = DepthMost;

    /// <summary> Pulled out, where it cums: straight ahead (0), or flown to the user's face, chest, belly or back (1 to 4), as a person's pull-out is aimed. </summary>
    public int Aim { get; set; }

    /// <summary> Times the model's own size. </summary>
    public float Size { get; set; } = SizeUsual;

    /// <summary> How far from the user's chest it goes round, in metres. </summary>
    public float Distance { get; set; } = DistanceUsual;

    /// <summary> How far above the user's chest its round lies, in metres. </summary>
    public float Height { get; set; } = HeightUsual;

    /// <summary> Times the usual pace of a round in seven seconds. </summary>
    public float Speed { get; set; } = SpeedUsual;

    /// <summary> Another one like it, that floats round the user. </summary>
    public OrbiterConfig Another()
    {
        var other = (OrbiterConfig)MemberwiseClone();
        (other.Goes, other.Into, other.Unused) = (OrbiterPlace.Round, OrbiterPlace.Round, true);
        return other;
    }

    /// <summary> Forces every value into a safe range, as for anything that comes from a file. </summary>
    public void Sanitize()
    {
        Model = (Model ?? string.Empty).Trim();
        if (Model.Length is 0 or > 40)
            Model = "heart";
        OwnModel = (OwnModel ?? string.Empty).Trim();
        if (OwnModel.Length > 400)
            OwnModel = string.Empty;
        if (Into is not (OrbiterPlace.Vagina or OrbiterPlace.Anus or OrbiterPlace.Mouth))
            Into = OrbiterPlace.Round;

        // Until it was the menu that sends it there, an opening was one of the card's places.
        if (Goes is OrbiterPlace.Vagina or OrbiterPlace.Anus or OrbiterPlace.Mouth)
            (Into, Goes) = (Goes, OrbiterPlace.Round);
        if (!Enum.IsDefined(Goes))
            Goes = OrbiterPlace.Round;
        Size = Within(Size, SizeLeast, SizeMost, SizeUsual);
        Distance = Within(Distance, DistanceLeast, DistanceMost, DistanceUsual);
        Height = Within(Height, HeightLeast, HeightMost, HeightUsual);
        Speed = Within(Speed, SpeedLeast, SpeedMost, SpeedUsual);
        Depth = Within(Depth, DepthLeast, DepthMost, DepthMost);
        if (Aim is < 0 or > 4)
            Aim = 0;
    }

    private static float Within(float value, float least, float most, float usual) => float.IsFinite(value) ? Math.Clamp(value, least, most) : usual;
}
