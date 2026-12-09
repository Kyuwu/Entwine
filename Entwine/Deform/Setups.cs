using System;
using System.Collections.Generic;
using System.Numerics;

namespace Entwine.Deform;

/// <summary> Who the parts of the user's own character may link with. Between two other characters, their own setups decide. </summary>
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
    public bool Enabled { get; set; } = true;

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

    /// <summary>
    /// A ready-made plug in no socket bends out of the way of a body it bumps into, and trails its body's moves a
    /// little. Off, it keeps to its animation. On to begin with, also for a setup from before the switch.
    /// </summary>
    public bool FreeBend { get; set; } = true;
}

/// <summary>
/// A place on the body that another character's hand may rest on: a shoulder, the waist, the top of the head.
/// It sits by a bone, or on the line between two, and lies out from there by the depth of the body, on the side
/// the skin faces. Whoever owns the body decides which places are on.
/// </summary>
[Serializable]
public class SpotSetup
{
    public string Name { get; set; } = "Spot";

    /// <summary> Another character's hand may rest here. </summary>
    public bool Enabled { get; set; } = true;

    /// <summary> Another character's hand may take hold here and pull. Off until whose body it is switches it on. </summary>
    public bool Grab { get; set; }

    /// <summary>
    /// Another character's hand may pet here. Off until whose body it is switches it on. Saved and sent as "Slap", its
    /// name from when it was for pats and slaps, so older settings and older pairs' plugins read it as before.
    /// </summary>
    [Newtonsoft.Json.JsonProperty("Slap")]
    [System.Text.Json.Serialization.JsonPropertyName("Slap")]
    public bool Pet { get; set; }

    /// <summary> True when anything at all may be done here: resting, taking hold, or a pet. </summary>
    public bool IsOffered() => Enabled || Grab || Pet;

    /// <summary> Which ready-made spot this is. Spots come only ready-made for now. </summary>
    public string Template { get; set; } = string.Empty;

    /// <summary> The bone the spot sits by. </summary>
    public string Bone { get; set; } = string.Empty;

    /// <summary> A second bone, for a spot on a limb: the spot sits on the line between the two. Empty for none. </summary>
    public string Toward { get; set; } = string.Empty;

    /// <summary> How far along that line, 0 at the first bone and 1 at the second. </summary>
    public float Along { get; set; }

    /// <summary>
    /// Which way the skin faces there, in the character's own directions: +X its left, +Y up, +Z its front. On a
    /// limb, only the part across the limb counts.
    /// </summary>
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
    public bool Enabled { get; set; } = true;

    /// <summary> Which ready-made part this is, or empty for one the user put together. </summary>
    public string Template { get; set; } = string.Empty;
    public string Bone { get; set; } = string.Empty;
    public WayIn WayIn { get; set; } = WayIn.Auto;
    public SocketKind Kind { get; set; } = SocketKind.Hole;

    /// <summary> Share of the plug's length that counts as fully in. </summary>
    public float FullDepth { get; set; } = 1.0f;

    /// <summary>
    /// Moves the spot plugs aim for away from the bone, in metres along the bone's own axes, for bodies whose
    /// bone does not sit exactly at the opening. The way in is still told from the bone itself.
    /// </summary>
    public Vector3 Offset { get; set; } = Vector3.Zero;

    public List<Reaction>? Reactions { get; set; }

    /// <summary>
    /// A ready-made socket opens by itself: a little as a tip comes close, by the plug's thickness once it is in,
    /// and slowly shut after. Off, it follows depth as a socket made by hand does. The mouth opens its jaw.
    /// </summary>
    public bool AutoOpen { get; set; } = true;

    /// <summary> The belly, or the throat for a mouth, bulges where the tip is inside. </summary>
    public bool Bulge { get; set; } = true;

    /// <summary> How big that bulge is: 1 is usual, 0 none. </summary>
    public float BulgeSize { get; set; } = 1f;

    /// <summary> A plug that meets the body at its base with speed makes the soft parts of the body jiggle. </summary>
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

    /// <summary> The upper arm bone. It turns; where it starts stays put. </summary>
    public string Upper { get; set; } = string.Empty;

    /// <summary> The forearm bone. </summary>
    public string Lower { get; set; } = string.Empty;

    /// <summary> The hand bone, which sits at the wrist. </summary>
    public string End { get; set; } = string.Empty;

    /// <summary> A bone further into the hand. The point halfway between it and the wrist is what meets the other hand. Optional. </summary>
    public string Grip { get; set; } = string.Empty;

    /// <summary> Hands take hold when they come within this many metres of each other. </summary>
    public float GrabDistance { get; set; } = 0.20f;

    /// <summary> While holding, the palm turns to face the other hand's palm. </summary>
    public bool FacePalms { get; set; } = true;

    /// <summary> How far the fingers close while holding: 0 leaves them as the animation has them, 1 is a firm grip. </summary>
    public float FingerCurl { get; set; } = 0.6f;

    /// <summary>
    /// Moves the spot that meets the other hand away from where the bones put it, in metres along the hand
    /// bone's own axes. The spot stays part of the hand and turns with it.
    /// </summary>
    public Vector3 Offset { get; set; } = Vector3.Zero;

    /// <summary> The hand reaches out to rest on a spot another character offers: a shoulder, the waist. </summary>
    public bool Touch { get; set; }

    /// <summary> How far the hand reaches out from where the animation has it to touch a spot, in metres. </summary>
    public float TouchDistance { get; set; } = 0.35f;

    /// <summary>
    /// The character this hand was put on by dragging it there, by name; empty for none. It rests on <see cref="PinSpot"/>
    /// of that character whenever the two are near enough, however far the animation has the hand.
    /// </summary>
    public string PinTo { get; set; } = string.Empty;

    /// <summary> The place on that character, by its name. </summary>
    public string PinSpot { get; set; } = string.Empty;

    /// <summary> That place is one for adults. Such a pin goes nowhere, and shows nowhere, while adult content is off. </summary>
    public bool PinAdult { get; set; }

    /// <summary> A copy to change without changing this one: every value in it is a plain value. </summary>
    public HandSetup Copy() => (HandSetup)MemberwiseClone();

    public static HandSetup Right() => new() { Name = "Right hand", Upper = "j_ude_a_r", Lower = "j_ude_b_r", End = "j_te_r", Grip = "j_naka_a_r" };

    public static HandSetup Left() => new() { Name = "Left hand", Upper = "j_ude_a_l", Lower = "j_ude_b_l", End = "j_te_l", Grip = "j_naka_a_l" };
}

/// <summary> Everything set up for one character, saved under the character's name. </summary>
[Serializable]
public class CharacterSetup
{
    public string Name { get; set; } = string.Empty;
    public List<PlugSetup>? Plugs { get; set; }
    public List<SocketSetup>? Sockets { get; set; }
    public List<HandSetup>? Hands { get; set; }

    /// <summary> Places on this body other characters' hands may rest on. Older setups have none. </summary>
    public List<SpotSetup>? Spots { get; set; }

    /// <summary> As many places as a setup holds: every ready-made one, with room to spare. </summary>
    public const int MaxSpots = 32;

    /// <summary> How soft the body is where a hand holds or pets it: 0 does not give at all, 1 is usual, more is softer. </summary>
    public float Give { get; set; } = 1f;

    /// <summary>
    /// The player's other pairs may see it when somebody holds or pets this character. Off, only whoever does it and
    /// this character's own player see it.
    /// </summary>
    public bool Watched { get; set; } = true;

    /// <summary>
    /// Whoever sent this setup has adult content on. A pair's plugin keeps that player's hands off adult places
    /// when it is off. Setups from before the switch, and every setup made on this computer, count as on: this
    /// computer's own switch looks after those.
    /// </summary>
    public bool Adult { get; set; } = true;

    /// <summary> This character hugs, and may be hugged, by somebody who has hugs on too. Off to begin with. </summary>
    public bool Hugs { get; set; }

    /// <summary>
    /// This character's hands take hold of other hands that come close. On to begin with; off, its hands hold
    /// nobody's and nobody's hold them, while placed hands, hugs, reaching out and acts go on as they are.
    /// </summary>
    public bool Holding { get; set; } = true;

    /// <summary>
    /// The hands put on places by dragging them there are used. On to begin with, also for a setup from before the
    /// switch; off, they stay saved but rest nowhere, and none of them goes to pairs.
    /// </summary>
    public bool PlacedHands { get; set; } = true;

    /// <summary> Where this character's arms go in a hug. </summary>
    public HugArms HugArms { get; set; } = HugArms.Automatic;

    /// <summary> The body moves a little by itself while something is in one of its sockets, and lightly while its own plug is in one. </summary>
    public bool Reacts { get; set; } = true;

    /// <summary> How much it moves: 1 is usual, 0 not at all. </summary>
    public float ReactStrength { get; set; } = 1f;

    /// <summary> The face this character makes while something is in it (see <see cref="Expressions"/>): none to begin with. Only its face's own bones move, on each screen. </summary>
    public string Expression { get; set; } = string.Empty;

    /// <summary> This character trembles a little while something is in it, and while a hand is at one of its places for adults. Off to begin with. </summary>
    public bool Excited { get; set; }

    /// <summary> How much it trembles: 1 is usual. </summary>
    public float ExcitedStrength { get; set; } = 1f;

    /// <summary>
    /// While a plug is in this character's mouth, its face goes round it by itself: lips and jaw open as wide as the plug
    /// is thick (see MouthFace.cs). On to begin with, also for a setup from before it.
    /// </summary>
    public bool MouthFace { get; set; } = true;

    /// <summary>
    /// Intimate mode: this character's body takes part in the climax (its plug swells, or its body opens and
    /// trembles, and it breathes deep afterwards). On to begin with, also for a setup from before the mode.
    /// </summary>
    public bool Climax { get; set; } = true;

    /// <summary> Intimate mode: this character makes the face of the climax. On to begin with, also for a setup from before the mode. </summary>
    public bool ClimaxFace { get; set; } = true;

    /// <summary>
    /// Intimate mode: how much this character's body moves in the climax: 1 is usual, 0 not at all. The one setting
    /// that scales all of it (the swelling of its plug, its hips, the arch and the shiver, the trembling on top, the
    /// breath after); the face is not scaled. A setup from before the mode has 1.
    /// </summary>
    public float ClimaxStrength { get; set; } = 1f;

    /// <summary>
    /// A setup that fits any body built on the IVCS skeleton. Parts whose bones a character does not have simply
    /// stay idle, so the same defaults work for everyone.
    /// </summary>
    /// <summary>
    /// A setup as a character gets it the first time: the usual parts, and every ready-made place switched on for
    /// everything a hand may do there, so touching works without anybody setting it up first. The places for adults
    /// only count while adult content is on. Whose body it is switches off what they do not want.
    /// </summary>
    public static CharacterSetup CreateOpen(string name)
    {
        var setup = CreateDefault(name);
        PartTemplates.AllowEverywhere(setup);
        return setup;
    }

    public static CharacterSetup CreateDefault(string name) => new()
    {
        Name = name,
        Plugs = [PartTemplates.NewPlug(PartTemplates.Plug)],
        Sockets = [PartTemplates.NewSocket(PartTemplates.Vagina), PartTemplates.NewSocket(PartTemplates.Anus)],
        Hands = [PartTemplates.NewHand(PartTemplates.RightHand), PartTemplates.NewHand(PartTemplates.LeftHand)],
    };

    /// <summary>
    /// Forces every value into a safe range. Run on anything that comes from a file or from a pasted code,
    /// so a bad setup can at worst look wrong.
    /// </summary>
    public void Sanitize()
    {
        Name = Clean(Name, 64);
        Plugs ??= [];
        Sockets ??= [];

        // Empty entries go first, so they cannot take up places that real parts are counted against.
        Plugs.RemoveAll(p => p == null);
        Sockets.RemoveAll(s => s == null);
        if (Plugs.Count > 4)
            Plugs = Plugs.GetRange(0, 4);
        if (Sockets.Count > 8)
            Sockets = Sockets.GetRange(0, 8);

        // A setup from before hands existed gets the two standard hands; an emptied list stays empty.
        Hands ??= [HandSetup.Right(), HandSetup.Left()];
        Hands.RemoveAll(h => h == null);
        if (Hands.Count > 4)
            Hands = Hands.GetRange(0, 4);
        foreach (var hand in Hands)
        {
            // The names are tidied first, so the ready-made part is recognised by its bones on the first pass.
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
            if (hand.PinTo.Length == 0 || hand.PinSpot.Length == 0)
            {
                hand.PinTo = hand.PinSpot = string.Empty;
                hand.PinAdult = false;
            }
        }

        if (!Enum.IsDefined(HugArms))
            HugArms = HugArms.Automatic;

        Give = Range(Give, 0f, 1.5f, 1f);
        ReactStrength = Range(ReactStrength, 0f, MaxReactStrength, 1f);
        Expression = Expressions.Known(Expression) ? Expression : string.Empty;
        ExcitedStrength = Range(ExcitedStrength, 0f, MaxExcitedStrength, 1f);
        ClimaxStrength = Range(ClimaxStrength, 0f, MaxClimaxStrength, 1f);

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

            // A place only for petting and holding is never one to rest on, whatever a setup says; one that lies along a
            // plug has no bones or offsets of its own (see SpotState.IsShaft).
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

            // The ready-made part was first called "Plug"; it carries its plain name now.
            if (plug.Template == PartTemplates.Plug && plug.Name == "Plug")
                plug.Name = PartTemplates.Find(PartTemplates.Plug)!.Label;
            plug.TipLength = Range(plug.TipLength, 0f, 3f, 1f);
            plug.Reach = Range(plug.Reach, 0.5f, 4f, 1.6f);
            plug.MaxAngle = Range(plug.MaxAngle, 10f, 150f, 70f);
            plug.MaxStretch = Range(plug.MaxStretch, 1f, 2f, 1.2f);
            plug.MaxBend = Range(plug.MaxBend, 5f, 180f, 50f);
            plug.Softness = Range(plug.Softness, 0f, 1f, 0.25f);
        }

        foreach (var socket in Sockets)
        {
            socket.Name = Clean(socket.Name, 32);
            socket.Bone = Clean(socket.Bone, 64);
            socket.Template = Tag(socket.Template, PartKind.Socket, PartTemplates.Infer(socket));
            socket.FullDepth = Range(socket.FullDepth, 0.1f, 1f, 1f);
            socket.Offset = Spot(socket.Offset);
            socket.BulgeSize = Range(socket.BulgeSize, 0f, MaxBulgeSize, 1f);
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
    }

    /// <summary>
    /// A part keeps its template name only if that template exists and is of the right kind; a part without one
    /// gets the name its bones call for, so setups from before templates fit the tick list too.
    /// </summary>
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

    /// <summary> The most a body's part in the climax may be turned up to. </summary>
    public const float MaxClimaxStrength = 2f;

    private static Vector3 Spot(Vector3 offset)
        => new(Range(offset.X, -SpotLimit, SpotLimit, 0f), Range(offset.Y, -SpotLimit, SpotLimit, 0f), Range(offset.Z, -SpotLimit, SpotLimit, 0f));

    private static string Clean(string? text, int max)
    {
        text = WithoutStrays(text ?? string.Empty).Trim();
        return text.Length > max ? text[..max] : text;
    }

    /// <summary>
    /// The text with every character that has no place in a name turned into a space: control characters (NUL,
    /// line breaks, tabs and the like), the line and paragraph separators, and the marks that make text run the
    /// other way. In a list of chain bones a space still keeps two names apart, as a line break or tab did.
    /// </summary>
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
