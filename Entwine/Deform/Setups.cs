using System;
using System.Collections.Generic;
using System.Numerics;

namespace Entwine.Deform;

/// <summary> Who the parts of the user's own character may link with. </summary>
public enum LinkWith
{
    /// <summary> Everybody in the scene: whoever the user added, the party, and pairs. </summary>
    Everyone,

    /// <summary> Pairs, and the members of the user's party. </summary>
    PairsAndParty,

    /// <summary> Only characters whose own player sent their setup: the user's pairs. </summary>
    PairsOnly,
}

/// <summary> Where a character's arms go in a hug. </summary>
public enum HugArms
{
    /// <summary> The taller of the two goes over the shoulders, the other round the waist. </summary>
    Automatic,

    /// <summary> Over the other's shoulders, round the upper back. </summary>
    High,

    /// <summary> Round the other's waist. </summary>
    Low,
}

/// <summary> What a character in the scene is to the user. </summary>
public enum Kin
{
    /// <summary> Neither a pair nor in the party: added by hand, set up by hand. </summary>
    Other,

    /// <summary> In the user's party. </summary>
    Party,

    /// <summary> Its own player sent its setup: a pair, in Entwine or in a sync plugin. </summary>
    Pair,
}

/// <summary> Which way leads into a socket. </summary>
public enum WayIn
{
    /// <summary> Halfway between the plug's line of approach and the direction into the body. </summary>
    Auto,

    /// <summary> Along the plug's line of approach; the socket has no direction of its own. </summary>
    Straight,

    /// <summary> From the socket bone toward the bone it hangs on. </summary>
    IntoBody,
    PlusX,
    MinusX,
    PlusY,
    MinusY,
    PlusZ,
    MinusZ,
}

public enum SocketKind
{
    /// <summary> Has a depth: bones react more the deeper the plug is. </summary>
    Hole,

    /// <summary> The plug passes through: bones react while something is in it. </summary>
    Ring,
}

public enum ReactionShape
{
    /// <summary> Grows from nothing at <c>From</c> to full at <c>To</c>, then stays. </summary>
    Ramp,

    /// <summary> Grows from <c>From</c>, peaks halfway, and is gone again at <c>To</c>: a bulge that travels. </summary>
    Bump,
}

/// <summary> One bone on the socket's character that reacts to depth. </summary>
[Serializable]
public class Reaction
{
    public string Bone { get; set; } = string.Empty;

    /// <summary> Scale at full effect, per axis of the bone; 1 = unchanged. </summary>
    public Vector3 Scale { get; set; } = Vector3.One;

    /// <summary> Shift at full effect in metres, along the bone's own axes. </summary>
    public Vector3 Offset { get; set; } = Vector3.Zero;

    /// <summary> Depth, as a share of full depth, where the effect starts. </summary>
    public float From { get; set; } = 0f;

    /// <summary> Depth, as a share of full depth, where the effect is complete. </summary>
    public float To { get; set; } = 1f;

    public ReactionShape Shape { get; set; } = ReactionShape.Ramp;

    /// <summary> A thicker plug (wider chain bones) widens the effect, a thinner one narrows it. </summary>
    public bool FollowGirth { get; set; } = true;
}

/// <summary> A chain of bones that bends toward sockets. </summary>
[Serializable]
public class PlugSetup
{
    public string Name { get; set; } = "Plug";

    /// <summary> In use: switched on, and allowed by the character's role. Only <see cref="PartTemplates"/> writes it; the link engine and pairs read it. </summary>
    public bool Enabled { get; set; } = true;

    /// <summary> Switched on by the player while the role leaves it out, so it comes back with a role that takes it in; null when it is just as <see cref="Enabled"/> says (see <see cref="PartTemplates.ApplyRole"/>). </summary>
    [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public bool? Wanted { get; set; }

    /// <summary> Which ready-made part this is, or empty for one the user put together. </summary>
    public string Template { get; set; } = string.Empty;

    /// <summary> Chain bones, base first, separated by commas. </summary>
    public string Bones { get; set; } = PartTemplates.PlugBones;

    /// <summary> Length past the last bone, as a multiple of the last segment. </summary>
    public float TipLength { get; set; } = 1.0f;

    /// <summary> Reach, in chain lengths from the chain's base. </summary>
    public float Reach { get; set; } = 1.6f;

    /// <summary> Widest angle between where the chain points and the socket. </summary>
    public float MaxAngle { get; set; } = 70f;

    /// <summary> How far the chain stretches before it lets go while being pulled out; 1 = never. </summary>
    public float MaxStretch { get; set; } = 1.2f;

    /// <summary> Most bend per joint in degrees. </summary>
    public float MaxBend { get; set; } = 50f;

    /// <summary> 0 = follows the socket exactly; higher = trails and settles a little, until it is inside. </summary>
    public float Softness { get; set; } = 0.25f;

    /// <summary> A ready-made plug in no socket bends out of the way of a body it bumps into, and trails its body's moves a little. </summary>
    public bool FreeBend { get; set; } = true;
}

/// <summary> A place on the body that another character's hand may rest on: a shoulder, the waist, the top of the head. </summary>
[Serializable]
public class SpotSetup
{
    public string Name { get; set; } = "Spot";

    /// <summary> Another character's hand may rest here. </summary>
    public bool Enabled { get; set; } = true;

    /// <summary> Another character's hand may take hold here and pull. </summary>
    public bool Grab { get; set; }

    /// <summary> Another character's hand may pet here. </summary>
    [Newtonsoft.Json.JsonProperty("Slap")]
    [System.Text.Json.Serialization.JsonPropertyName("Slap")]
    public bool Pet { get; set; }

    /// <summary> True when anything at all may be done here: resting, taking hold, or a pet. </summary>
    public bool IsOffered() => Enabled || Grab || Pet;

    /// <summary> Which ready-made spot this is. </summary>
    public string Template { get; set; } = string.Empty;

    /// <summary> The bone the spot sits by. </summary>
    public string Bone { get; set; } = string.Empty;

    /// <summary> A second bone, for a spot on a limb: the spot sits on the line between the two. </summary>
    public string Toward { get; set; } = string.Empty;

    /// <summary> How far along that line, 0 at the first bone and 1 at the second. </summary>
    public float Along { get; set; }

    /// <summary> Which way the skin faces there, in the character's own directions: +X its left, +Y up, +Z its front. </summary>
    public Vector3 Out { get; set; } = Vector3.UnitZ;

    /// <summary> How far the skin lies out from the bone, in metres. </summary>
    public float Depth { get; set; } = 0.08f;

    /// <summary> Where the spot sits next to the bone before that, in the character's own directions, metres. </summary>
    public Vector3 Shift { get; set; } = Vector3.Zero;

    /// <summary> Moved by the user, in the character's own directions, metres. </summary>
    public Vector3 Offset { get; set; } = Vector3.Zero;
}

/// <summary> A bone that plugs go into. </summary>
[Serializable]
public class SocketSetup
{
    public string Name { get; set; } = "Socket";

    /// <inheritdoc cref="PlugSetup.Enabled"/>
    public bool Enabled { get; set; } = true;

    /// <inheritdoc cref="PlugSetup.Wanted"/>
    [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public bool? Wanted { get; set; }

    /// <summary> Which ready-made part this is, or empty for one the user put together. </summary>
    public string Template { get; set; } = string.Empty;
    public string Bone { get; set; } = string.Empty;
    public WayIn WayIn { get; set; } = WayIn.Auto;
    public SocketKind Kind { get; set; } = SocketKind.Hole;

    /// <summary> Share of the plug's length that counts as fully in. </summary>
    public float FullDepth { get; set; } = 1.0f;

    /// <summary> Moves the spot plugs aim for away from the bone, in metres along the bone's own axes, for bodies whose bone does not sit exactly at the opening. </summary>
    public Vector3 Offset { get; set; } = Vector3.Zero;

    public List<Reaction>? Reactions { get; set; }

    /// <summary> A ready-made socket opens by itself: a little as a tip comes close, by the plug's thickness once it is in, and slowly shut after. </summary>
    public bool AutoOpen { get; set; } = true;

    /// <summary> A vagina or anus opens as wide as what is in it is thick, instead of a set amount. </summary>
    public bool OpenToFit { get; set; }

    /// <summary> With <see cref="OpenToFit"/>: how wide it opens against what is in it, 1 for just as wide. </summary>
    public float FitWidth { get; set; } = 1f;

    /// <summary> The belly, or the throat for a mouth, bulges where the tip is inside. </summary>
    public bool Bulge { get; set; } = true;

    /// <summary> How big that bulge is: 1 is usual, 0 none. </summary>
    public float BulgeSize { get; set; } = 1f;

    /// <summary> How much of a bulge stays on the belly while this vagina or anus is full of loads: 0 none, 1 all of it. At 0 the opening shows nothing of it either. </summary>
    public float BulgeStays { get; set; } = CharacterSetup.UsualBulgeStays;

    /// <summary> Every stroke of a plug that is in makes the soft parts of the body jiggle where the stroke turns: as hard as the stroke is, and the more the nearer the two skins come. </summary>
    public bool Impacts { get; set; } = true;
}

/// <summary> An arm whose hand can take hold of another character's hand. </summary>
[Serializable]
public class HandSetup
{
    public string Name { get; set; } = "Hand";
    public bool Enabled { get; set; } = true;

    /// <summary> Which ready-made part this is, or empty for one the user put together. </summary>
    public string Template { get; set; } = string.Empty;

    /// <summary> The upper arm bone. </summary>
    public string Upper { get; set; } = string.Empty;

    /// <summary> The forearm bone. </summary>
    public string Lower { get; set; } = string.Empty;

    /// <summary> The hand bone, which sits at the wrist. </summary>
    public string End { get; set; } = string.Empty;

    /// <summary> A bone further into the hand. </summary>
    public string Grip { get; set; } = string.Empty;

    /// <summary> Hands take hold when they come within this many metres of each other. </summary>
    public float GrabDistance { get; set; } = 0.20f;

    /// <summary> While holding, the palm turns to face the other hand's palm. </summary>
    public bool FacePalms { get; set; } = true;

    /// <summary> How far the fingers close while holding: 0 leaves them as the animation has them, 1 is a firm grip. </summary>
    public float FingerCurl { get; set; } = 0.6f;

    /// <summary> Moves the spot that meets the other hand away from where the bones put it, in metres along the hand bone's own axes. </summary>
    public Vector3 Offset { get; set; } = Vector3.Zero;

    /// <summary> The hand reaches out to rest on a spot another character offers: a shoulder, the waist. </summary>
    public bool Touch { get; set; }

    /// <summary> How far the hand reaches out from where the animation has it to touch a spot, in metres. </summary>
    public float TouchDistance { get; set; } = 0.35f;

    /// <summary> The character this hand was put on by dragging it there, by name; empty for none. </summary>
    public string PinTo { get; set; } = string.Empty;

    /// <summary> The place on that character, by its name. </summary>
    public string PinSpot { get; set; } = string.Empty;

    /// <summary> That place is one for adults. </summary>
    public bool PinAdult { get; set; }

    /// <summary> Where on that place the hand was let go, in metres along the skin from its middle, across and along (as an act's "where on the place"); both 0 for the middle, as hands placed before 1.7 are. </summary>
    public float PinAcross { get; set; }
    public float PinAlong { get; set; }

    /// <summary> A copy to change without changing this one: every value in it is a plain value. </summary>
    public HandSetup Copy() => (HandSetup)MemberwiseClone();

    public static HandSetup Right() => new() { Name = "Right hand", Upper = "j_ude_a_r", Lower = "j_ude_b_r", End = "j_te_r", Grip = "j_naka_a_r" };

    public static HandSetup Left() => new() { Name = "Left hand", Upper = "j_ude_a_l", Lower = "j_ude_b_l", End = "j_te_l", Grip = "j_naka_a_l" };

    /// <summary> A foot as a limb that touches: thigh, knee, the foot at the ankle, and the toes. </summary>
    public static HandSetup RightFoot() => new() { Name = "Right foot", Upper = "j_asi_a_r", Lower = "j_asi_b_r", End = "j_asi_d_r", Grip = "j_asi_e_r" };

    public static HandSetup LeftFoot() => new() { Name = "Left foot", Upper = "j_asi_a_l", Lower = "j_asi_b_l", End = "j_asi_d_l", Grip = "j_asi_e_l" };
}

/// <summary> How a player's squirt looks, as it goes to their pairs: as <see cref="CumShare"/>, with how far it sprays (0 to 1) in place of how thick. </summary>
[Serializable]
public class SquirtShare
{
    public string Colour { get; set; } = "#ebf2fa";
    public float Amount { get; set; } = 0.6f;
    public float Far { get; set; } = 0.5f;
    public float SeeThrough { get; set; } = 0.9f;
    public int Stays { get; set; } = 1;

    public void Sanitize()
    {
        Colour = CumShare.ReadColour(Colour, out var colour) ? CumShare.WriteColour(colour) : "#ebf2fa";
        Amount = float.IsFinite(Amount) ? Math.Clamp(Amount, 0f, 1f) : 0.6f;
        Far = float.IsFinite(Far) ? Math.Clamp(Far, 0f, 1f) : 0.5f;
        SeeThrough = float.IsFinite(SeeThrough) ? Math.Clamp(SeeThrough, 0f, 1f) : 0.9f;
        Stays = Math.Clamp(Stays, 0, CumShare.StaysMost);
    }

    public SquirtShare Copy() => (SquirtShare)MemberwiseClone();
}

/// <summary> How a player's cum looks, as it goes to their pairs: the colour as "#rrggbb", how much and how thick (0 to 1 each), and how long it stays (a place in Cum.CumLook.StaysFor). </summary>
[Serializable]
public class CumShare
{
    public string Colour { get; set; } = "#f2f0e6";
    public float Amount { get; set; } = 0.6f;
    public float Thickness { get; set; } = 0.5f;
    public float SeeThrough { get; set; } = 0.5f;
    public int Stays { get; set; } = 2;

    /// <summary> What they come from with both on their body: 0 the penis, 1 the pussy. Plugins from before squirt send neither this nor <see cref="Squirt"/>. </summary>
    public int From { get; set; }

    /// <summary> Their squirt; null from a plugin that has none, and while they switched theirs off. </summary>
    public SquirtShare? Squirt { get; set; }

    /// <summary> Nothing comes out of their penis: they switched it off. Left out while it does, and plugins from before 1.12 do not know it. </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool NoShots { get; set; }

    /// <summary> The places in Cum.CumLook.StaysFor. </summary>
    public const int StaysMost = 5;

    public void Sanitize()
    {
        From = Math.Clamp(From, 0, 1);
        Squirt?.Sanitize();
        Colour = ReadColour(Colour, out var colour) ? WriteColour(colour) : "#f2f0e6";
        Amount = float.IsFinite(Amount) ? Math.Clamp(Amount, 0f, 1f) : 0.6f;
        Thickness = float.IsFinite(Thickness) ? Math.Clamp(Thickness, 0f, 1f) : 0.5f;
        SeeThrough = float.IsFinite(SeeThrough) ? Math.Clamp(SeeThrough, 0f, 1f) : 0.5f;
        Stays = Math.Clamp(Stays, 0, StaysMost);
    }

    /// <summary> "#rrggbb" for a colour of 0 to 1 a channel. </summary>
    public static string WriteColour(Vector3 colour)
    {
        static int Channel(float value) => float.IsFinite(value) ? Math.Clamp((int)MathF.Round(value * 255f), 0, 255) : 255;
        return $"#{Channel(colour.X):x2}{Channel(colour.Y):x2}{Channel(colour.Z):x2}";
    }

    /// <summary> A colour from "#rrggbb"; false for anything else. </summary>
    public static bool ReadColour(string? text, out Vector3 colour)
    {
        colour = Vector3.One;
        if (text is not { Length: 7 } || text[0] != '#' || !int.TryParse(text.AsSpan(1), System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out var rgb))
            return false;

        colour = new Vector3((rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255) / 255f;
        return true;
    }
}

/// <summary> Everything set up for one character, saved under the character's name. </summary>
[Serializable]
public class CharacterSetup
{
    public string Name { get; set; } = string.Empty;
    public List<PlugSetup>? Plugs { get; set; }
    public List<SocketSetup>? Sockets { get; set; }
    public List<HandSetup>? Hands { get; set; }

    /// <summary> Places on this body other characters' hands may rest on. </summary>
    public List<SpotSetup>? Spots { get; set; }

    /// <summary> As many places as a setup holds: every ready-made one, with room to spare. </summary>
    public const int MaxSpots = 40;

    /// <summary> How soft the body is where a hand holds or pets it: 0 does not give at all, 1 is usual, more is softer. </summary>
    public float Give { get; set; } = 1f;

    /// <summary> The player's other pairs may see it when somebody holds or pets this character. </summary>
    public bool Watched { get; set; } = true;

    /// <summary> Whoever sent this setup has adult content on. </summary>
    public bool Adult { get; set; } = true;

    /// <summary> This character hugs, and may be hugged, by somebody who has hugs on too. On in every new setup (<see cref="CreateOpen"/>), as holding hands is; a saved setup keeps what it had. </summary>
    public bool Hugs { get; set; }

    /// <summary> This character kisses, and may be kissed, by somebody who has kisses on too: standing close, face to face, as for a hug. Off in every new setup. </summary>
    public bool Kiss { get; set; }

    /// <summary> This character holds somebody from behind, and may be held so, by somebody who has this on too. Off in every new setup. </summary>
    public bool HugBehind { get; set; }

    /// <summary> This character puts an arm round somebody who stands beside it, and may be held so, by somebody who has this on too. Off in every new setup. </summary>
    public bool HugSide { get; set; }

    /// <summary> This character's eyes shut in a kiss, as the lips come near. On unless switched off. </summary>
    public bool KissEyes { get; set; } = true;

    /// <summary> What this character does in play for adults; the parts it leaves out stay off (see <see cref="PartTemplates.ApplyRole"/>). Goes to pairs only with adult content on. </summary>
    public PlayRole Role { get; set; } = PlayRole.Unset;

    /// <summary> The role was worked out from the parts of a setup from before roles, and the player has not looked at it yet. Stays on this computer. </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool RoleGuessed { get; set; }

    /// <summary> This character's hands take hold of other hands that come close. </summary>
    public bool Holding { get; set; } = true;

    /// <summary> Others may pet and hold this character with their feet too, wherever their hands may. </summary>
    public bool FeetToo { get; set; } = true;

    /// <summary> This character's upper body leans over when a place is further than its arm reaches. Off: its hands go only as far as the arm does. </summary>
    public bool LeanOver { get; set; } = true;

    /// <summary> How the character bends for its hands and feet on things: as anybody would, or teasing (see <see cref="BendPose"/>). A body kept out of what is for adults never teases. </summary>
    public BendPose Bend { get; set; } = BendPose.Neutral;

    /// <summary> Where this character's arms go in a hug. </summary>
    public HugArms HugArms { get; set; } = HugArms.Automatic;

    /// <summary> The body moves a little by itself while something is in one of its sockets, and lightly while its own plug is in one. </summary>
    public bool Reacts { get; set; } = true;

    /// <summary> How much it moves: 1 is usual, 0 not at all. </summary>
    public float ReactStrength { get; set; } = 1f;

    /// <summary> The Jiggle card's own switch. Off: no jiggle from moving or from thrusts, whatever is picked under it. </summary>
    public bool Jiggles { get; set; } = true;

    /// <summary> The Face card's own switch. Off: none of the faces under it show, and what is picked there is kept. </summary>
    public bool Faces { get; set; } = true;

    /// <summary> The soft parts of this body move with its own motion: walking, jumping, dancing. </summary>
    public bool Sway { get; set; }

    /// <summary> How much each part moves with the body: 1 is usual, 0 not at all. The chest is 0 to begin with, as the game moves it already. </summary>
    public float SwayChest { get; set; }
    public float SwayButt { get; set; } = 1f;
    public float SwayThighs { get; set; } = 1f;
    public float SwayBelly { get; set; } = 1f;

    /// <summary> How they move: firm, soft or heavy. </summary>
    public SwayFeel SwayFeel { get; set; } = SwayFeel.Soft;

    /// <summary> The face this character makes while something is in it (see <see cref="Expressions"/>): none to begin with. </summary>
    public string Expression { get; set; } = string.Empty;

    /// <summary> How much of that face shows: 1 is usual. </summary>
    public float ExpressionStrength { get; set; } = 1f;

    /// <summary> The voice this character moans with (Sound.Voices): empty for one that is always its own. Goes to pairs only with adult content on. </summary>
    public string Voice { get; set; } = string.Empty;

    /// <summary> How often this character moans and how loud and wild, both 0 to 1, and whether that keeps one mood whatever the pace: out of its profile (Sound.VoiceProfile).
    /// Goes to pairs with the voice. </summary>
    public float VoiceMuch { get; set; } = 0.5f;
    public float VoiceIntense { get; set; } = 0.5f;
    public bool VoiceByVibe { get; set; }

    /// <summary> Which profile was picked for it: for this computer's own list only. </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string VoiceProfile { get; set; } = string.Empty;

    internal Sound.VoiceWays VoiceWays => new(Sound.VoiceWays.Sane(VoiceMuch), Sound.VoiceWays.Sane(VoiceIntense), VoiceByVibe);

    /// <summary> A face this character keeps on whatever happens (see <see cref="Expressions"/>): none to begin with. </summary>
    public string HeldFace { get; set; } = string.Empty;

    /// <summary> How much of the kept face shows: 1 is usual. </summary>
    public float HeldFaceStrength { get; set; } = 1f;

    /// <summary> How fast this character plays its looping animations: 1 is the game's own. Pairs play it at this speed too. </summary>
    public float AnimSpeed { get; set; } = 1f;

    /// <summary> This character trembles a little while something is in it, and while a hand is at one of its places for adults. </summary>
    public bool Excited { get; set; }

    /// <summary> How much it trembles: 1 is usual. </summary>
    public float ExcitedStrength { get; set; } = 1f;

    /// <summary> While a plug is in this character's mouth, its face goes round it by itself: lips and jaw open as wide as the plug is thick (see MouthFace.cs). </summary>
    public bool MouthFace { get; set; } = true;

    /// <summary> With the mouth face: the head turns to meet a plug that comes into the mouth at a slant (see HeadMeets.cs). </summary>
    public bool MouthLean { get; set; }

    /// <summary> Intimate mode: this character's body takes part in the climax (its plug swells, or its body opens and trembles, and it breathes deep afterwards). </summary>
    public bool Climax { get; set; } = true;

    /// <summary> Intimate mode: this character makes the face of the climax. </summary>
    public bool ClimaxFace { get; set; } = true;

    /// <summary> Intimate mode: how much this character's body moves in the climax: 1 is usual, 0 not at all. </summary>
    public float ClimaxStrength { get; set; } = 1f;

    /// <summary> How this character's cum looks, as its player set it; only in a setup that goes to pairs, and only with adult content and cum on. Not saved with the settings. </summary>
    [Newtonsoft.Json.JsonIgnore]
    public CumShare? Cum { get; set; }

    /// <summary> How far the cum of whoever gets this setup may go on this character, as <see cref="Pairing.PairCum"/> counts it; only in a setup that goes to pairs (since 1.11.0). </summary>
    [Newtonsoft.Json.JsonIgnore]
    public int CumUpTo { get; set; } = CumAnywhere;

    public const int CumAnywhere = 3;

    /// <summary> How this character's clothes come off under a hand that pulls. Stays on this computer: what a pair may do goes as <see cref="Loose"/>. </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public Clothes.ClothesSetup Clothes { get; set; } = new();

    /// <summary> What whoever gets this setup may do to this character's clothes just now (<see cref="Entwine.Clothes.Loose"/>); only in a setup that goes to a pair (since 1.11.0). </summary>
    [Newtonsoft.Json.JsonIgnore]
    public int Loose { get; set; }

    /// <summary> A setup that fits any body built on the IVCS skeleton: what every new character starts with, hugs, the mouth and the tongue on. </summary>
    public static CharacterSetup CreateOpen(string name)
    {
        var setup = CreateDefault(name);
        PartTemplates.AllowEverywhere(setup);
        setup.Hugs = true;
        PartTemplates.SetMouthTakes(setup, true);
        PartTemplates.SetTongueGives(setup, true);
        return setup;
    }

    public static CharacterSetup CreateDefault(string name) => new()
    {
        Name = name,
        Plugs = [PartTemplates.NewPlug(PartTemplates.Plug)],
        Sockets = [PartTemplates.NewSocket(PartTemplates.Vagina), PartTemplates.NewSocket(PartTemplates.Anus)],
        Hands = [PartTemplates.NewHand(PartTemplates.RightHand), PartTemplates.NewHand(PartTemplates.LeftHand)],
    };

    /// <summary> Forces every value into a safe range. </summary>
    public void Sanitize()
    {
        Name = Clean(Name, 64);
        CumUpTo = Math.Clamp(CumUpTo, 0, CumAnywhere);
        Loose &= (int)Entwine.Clothes.Loose.All;
        Clothes ??= new Clothes.ClothesSetup();
        Clothes.Sanitize();
        Plugs ??= [];
        Sockets ??= [];

        Plugs.RemoveAll(p => p == null);
        Sockets.RemoveAll(s => s == null);
        if (Sockets.Count > 8)
            Sockets = Sockets.GetRange(0, 8);

        Hands ??= [HandSetup.Right(), HandSetup.Left()];
        Hands.RemoveAll(h => h == null);
        if (Hands.Count > 4)
            Hands = Hands.GetRange(0, 4);
        foreach (var hand in Hands)
        {
            hand.Name = Clean(hand.Name, 32);
            hand.Upper = Clean(hand.Upper, 64);
            hand.Lower = Clean(hand.Lower, 64);
            hand.End = Clean(hand.End, 64);
            hand.Grip = Clean(hand.Grip, 64);
            hand.Template = Tag(hand.Template, PartKind.Hand, PartTemplates.Infer(hand));
            hand.GrabDistance = Range(hand.GrabDistance, 0.02f, 0.6f, 0.20f);
            hand.FingerCurl = Range(hand.FingerCurl, 0f, 1f, 0.6f);
            hand.Offset = Spot(hand.Offset);
            hand.TouchDistance = Range(hand.TouchDistance, 0.05f, 0.8f, 0.35f);
            hand.PinTo = Clean(hand.PinTo, 64);
            hand.PinSpot = Clean(hand.PinSpot, 32);
            (hand.PinAcross, hand.PinAlong) = (Range(hand.PinAcross, -SkinMap.OnMost, SkinMap.OnMost, 0f), Range(hand.PinAlong, -SkinMap.OnMost, SkinMap.OnMost, 0f));
            if (hand.PinTo.Length == 0 || hand.PinSpot.Length == 0)
            {
                hand.PinTo = hand.PinSpot = string.Empty;
                hand.PinAdult = false;
                hand.PinAcross = hand.PinAlong = 0f;
            }
        }

        if (!Enum.IsDefined(HugArms))
            HugArms = HugArms.Automatic;
        if (!Enum.IsDefined(Role))
            Role = PlayRole.Unset;

        Give = Range(Give, 0f, 1.5f, 1f);
        ReactStrength = Range(ReactStrength, 0f, MaxReactStrength, 1f);
        SwayChest = Range(SwayChest, 0f, MaxSway, 0f);
        SwayButt = Range(SwayButt, 0f, MaxSway, 1f);
        SwayThighs = Range(SwayThighs, 0f, MaxSway, 1f);
        SwayBelly = Range(SwayBelly, 0f, MaxSway, 1f);
        if (!Enum.IsDefined(SwayFeel))
            SwayFeel = SwayFeel.Soft;
        if (!Enum.IsDefined(Bend))
            Bend = BendPose.Neutral;
        Expression = Expressions.Known(Expression) ? Expression : string.Empty;
        ExpressionStrength = Range(ExpressionStrength, 0f, MaxFaceStrength, 1f);
        HeldFace = Expressions.Known(HeldFace) ? HeldFace : string.Empty;
        Voice = Sound.Voices.Known(Voice) ? Voice : string.Empty;
        (VoiceMuch, VoiceIntense, VoiceProfile) = (Range(VoiceMuch, 0f, 1f, 0.5f), Range(VoiceIntense, 0f, 1f, 0.5f), Clean(VoiceProfile, 16));
        HeldFaceStrength = Range(HeldFaceStrength, 0f, MaxFaceStrength, 1f);
        AnimSpeed = Range(AnimSpeed, MinAnimSpeed, MaxAnimSpeed, 1f);
        ExcitedStrength = Range(ExcitedStrength, 0f, MaxExcitedStrength, 1f);
        ClimaxStrength = Range(ClimaxStrength, 0f, MaxClimaxStrength, 1f);
        Cum?.Sanitize();

        Spots ??= [];
        Spots.RemoveAll(s => s == null);
        if (Spots.Count > MaxSpots)
            Spots = Spots.GetRange(0, MaxSpots);
        foreach (var spot in Spots)
        {
            spot.Name = Clean(spot.Name, 32);
            spot.Template = Tag(spot.Template, PartKind.Spot, string.Empty);
            spot.Bone = Clean(spot.Bone, 64);
            spot.Toward = Clean(spot.Toward, 64);
            spot.Along = Range(spot.Along, 0f, 1f, 0f);
            spot.Depth = Range(spot.Depth, 0f, 0.4f, 0.08f);
            spot.Shift = new Vector3(Range(spot.Shift.X, -0.3f, 0.3f, 0f), Range(spot.Shift.Y, -0.3f, 0.3f, 0f), Range(spot.Shift.Z, -0.3f, 0.3f, 0f));
            spot.Offset = Spot(spot.Offset);
            var outward = new Vector3(Range(spot.Out.X, -1f, 1f, 0f), Range(spot.Out.Y, -1f, 1f, 0f), Range(spot.Out.Z, -1f, 1f, 1f));
            spot.Out = outward.LengthSquared() > 1e-4f ? Vector3.Normalize(outward) : Vector3.UnitZ;

            if (PartTemplates.Find(spot.Template) is { Rests: false })
                spot.Enabled = false;
            if (spot.Template == PartTemplates.Shaft)
                (spot.Bone, spot.Toward, spot.Along, spot.Depth, spot.Shift, spot.Offset, spot.Out) = (string.Empty, string.Empty, 0f, 0f, Vector3.Zero, Vector3.Zero, Vector3.UnitY);
        }

        foreach (var plug in Plugs)
        {
            plug.Name = Clean(plug.Name, 32);
            plug.Bones = Clean(plug.Bones, 512);
            plug.Template = Tag(plug.Template, PartKind.Plug, PartTemplates.Infer(plug));

            if (plug.Template == PartTemplates.Plug && plug.Name == "Plug")
                plug.Name = PartTemplates.Find(PartTemplates.Plug)!.Label;
            plug.TipLength = Range(plug.TipLength, 0f, 3f, 1f);
            plug.Reach = Range(plug.Reach, 0.5f, 4f, 1.6f);
            plug.MaxAngle = Range(plug.MaxAngle, 10f, 150f, 70f);
            plug.MaxStretch = Range(plug.MaxStretch, 1f, 2f, 1.2f);
            plug.MaxBend = Range(plug.MaxBend, 5f, 180f, 50f);
            plug.Softness = Range(plug.Softness, 0f, 1f, 0.25f);
        }

        // Only now, as it goes by which plugs are ready-made.
        if (PartTemplates.OwnPlugs(Plugs) > PartTemplates.MostOwnPlugs)
            Plugs = PartTemplates.WithinMost(Plugs);

        foreach (var socket in Sockets)
        {
            socket.Name = Clean(socket.Name, 32);
            socket.Bone = Clean(socket.Bone, 64);
            socket.Template = Tag(socket.Template, PartKind.Socket, PartTemplates.Infer(socket));
            socket.FullDepth = Range(socket.FullDepth, 0.1f, 1f, 1f);
            socket.Offset = Spot(socket.Offset);
            socket.BulgeSize = Range(socket.BulgeSize, 0f, MaxBulgeSize, 1f);
            socket.BulgeStays = Range(socket.BulgeStays, 0f, 1f, UsualBulgeStays);
            socket.FitWidth = Range(socket.FitWidth, MinFitWidth, MaxFitWidth, 1f);
            if (!Enum.IsDefined(socket.WayIn))
                socket.WayIn = WayIn.Auto;
            if (!Enum.IsDefined(socket.Kind))
                socket.Kind = SocketKind.Hole;

            socket.Reactions ??= [];
            socket.Reactions.RemoveAll(r => r == null);
            if (socket.Reactions.Count > 12)
                socket.Reactions = socket.Reactions.GetRange(0, 12);

            foreach (var reaction in socket.Reactions)
            {
                reaction.Bone = Clean(reaction.Bone, 64);
                reaction.Scale = new Vector3(
                    Range(reaction.Scale.X, MinReactionScale, MaxReactionScale, 1f),
                    Range(reaction.Scale.Y, MinReactionScale, MaxReactionScale, 1f),
                    Range(reaction.Scale.Z, MinReactionScale, MaxReactionScale, 1f));
                reaction.Offset = new Vector3(Range(reaction.Offset.X, -0.2f, 0.2f, 0f), Range(reaction.Offset.Y, -0.2f, 0.2f, 0f), Range(reaction.Offset.Z, -0.2f, 0.2f, 0f));
                reaction.From = Range(reaction.From, 0f, 1f, 0f);
                reaction.To = Range(reaction.To, 0f, 1f, 1f);
                if (!Enum.IsDefined(reaction.Shape))
                    reaction.Shape = ReactionShape.Ramp;
            }
        }

        PartTemplates.ApplyRole(this);
    }

    /// <summary> A part keeps its template name only if that template exists and is of the right kind. </summary>
    private static string Tag(string? current, PartKind kind, string inferred)
    {
        var known = PartTemplates.Find(Clean(current, 32));
        return known != null && known.Kind == kind ? known.Id : inferred;
    }

    private static float Range(float value, float min, float max, float fallback)
        => float.IsFinite(value) ? Math.Clamp(value, min, max) : fallback;

    /// <summary> How far a part's spot may be moved off its bone, each way. </summary>
    public const float SpotLimit = 0.15f;

    /// <summary> How far a socket's reactions may narrow and widen a bone, on each of its axes. </summary>
    public const float MinReactionScale = 0.1f, MaxReactionScale = 4f;

    /// <summary> The most a body's own reactions and a socket's bulge may be turned up to. </summary>
    public const float MaxReactStrength = 2f, MaxBulgeSize = 2f, MaxExcitedStrength = 2f;

    /// <summary> How much of a bulge stays while loads are held inside, as it comes. </summary>
    public const float UsualBulgeStays = 0.5f;

    /// <summary> How wide an opening that fits what is in it may be set against it, at the least and the most. </summary>
    public const float MinFitWidth = 0.5f, MaxFitWidth = 1.5f;

    /// <summary> The most a body's part in the climax may be turned up to. </summary>
    public const float MaxClimaxStrength = 2f;

    /// <summary> How much a soft part may move with the body at the most. </summary>
    public const float MaxSway = 2f;

    /// <summary> How much of a face may show at the most. </summary>
    public const float MaxFaceStrength = 1.5f;

    /// <summary> The slowest and the fastest a character's animations may be set to play. </summary>
    public const float MinAnimSpeed = 0.4f, MaxAnimSpeed = 1.7f;

    private static Vector3 Spot(Vector3 offset)
        => new(Range(offset.X, -SpotLimit, SpotLimit, 0f), Range(offset.Y, -SpotLimit, SpotLimit, 0f), Range(offset.Z, -SpotLimit, SpotLimit, 0f));

    private static string Clean(string? text, int max)
    {
        text = WithoutStrays(text ?? string.Empty).Trim();
        return text.Length > max ? text[..max] : text;
    }

    /// <summary> The text with every character that has no place in a name turned into a space. </summary>
    private static string WithoutStrays(string text)
    {
        var first = 0;
        while (first < text.Length && !Stray(text[first]))
            first++;
        if (first == text.Length)
            return text;

        var chars = text.ToCharArray();
        for (var i = first; i < chars.Length; i++)
        {
            if (Stray(chars[i]))
                chars[i] = ' ';
        }

        return new string(chars);
    }

    private static bool Stray(char c)
        => char.IsControl(c) || c is '\u2028' or '\u2029' or (>= '\u202A' and <= '\u202E') or (>= '\u2066' and <= '\u2069');
}

public static class WayInExtensions
{
    /// <summary> The bone axis this choice names, or zero when it is not an axis. </summary>
    public static Vector3 Axis(this WayIn way) => way switch
    {
        WayIn.PlusX => Vector3.UnitX,
        WayIn.MinusX => -Vector3.UnitX,
        WayIn.PlusY => Vector3.UnitY,
        WayIn.MinusY => -Vector3.UnitY,
        WayIn.PlusZ => Vector3.UnitZ,
        WayIn.MinusZ => -Vector3.UnitZ,
        _ => Vector3.Zero,
    };

    public static string Label(this WayIn way) => way switch
    {
        WayIn.Auto => "automatic",
        WayIn.Straight => "straight in",
        WayIn.IntoBody => "into the body",
        WayIn.PlusX => "bone +X",
        WayIn.MinusX => "bone -X",
        WayIn.PlusY => "bone +Y",
        WayIn.MinusY => "bone -Y",
        WayIn.PlusZ => "bone +Z",
        _ => "bone -Z",
    };
}
