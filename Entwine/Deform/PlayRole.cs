using System.Collections.Generic;

namespace Entwine.Deform;

/// <summary> What a character does in play for adults: the one choice over its parts (see <see cref="PartTemplates.ApplyRole"/>). </summary>
public enum PlayRole
{
    /// <summary> Not chosen yet: works as <see cref="Both"/>, which is how every setup worked before there were roles. </summary>
    Unset,

    /// <summary> Hands, hugs and petting. Nothing goes in. </summary>
    Touch,

    /// <summary> Goes into others with a penis, or with a part from a mod. </summary>
    Give,

    /// <summary> Others go into the vagina and anus. </summary>
    Receive,

    /// <summary> Gives and receives. </summary>
    Both,
}

/// <summary> What a body has for adults, read from its bones (and its skin for whether a penis shows). Used only to guess a role and to say what is missing; it never switches a part. </summary>
public readonly record struct BodyHas(bool Read, bool NoAdult, bool HardPenis, bool PenisHidden, bool PenisUnknown, bool SoftPenis, bool Vagina, bool Anus)
{
    /// <summary> Nothing known: the body is not in the scene or could not be read. </summary>
    public static readonly BodyHas Unknown = default;

    /// <summary> A penis that shows, or that may show: its body was not measured yet. </summary>
    public bool Penis => HardPenis;

    /// <summary> The body has the hard and the soft penis both, so either can be picked. </summary>
    public bool BothPenises => (HardPenis || PenisHidden) && SoftPenis;

    /// <summary> What a body has, from the names of its bones. <paramref name="shaftHidden"/>: the skin was measured and shows no erect penis; null while it was not measured. </summary>
    public static BodyHas From(IReadOnlySet<string>? bones, bool? shaftHidden, bool noAdult)
    {
        if (bones == null)
            return Unknown;

        var hard = Fits(bones, PartTemplates.Plug);
        return new BodyHas(
            Read: true,
            NoAdult: noAdult,
            HardPenis: hard && shaftHidden != true,
            PenisHidden: hard && shaftHidden == true,
            PenisUnknown: hard && shaftHidden == null,
            SoftPenis: Fits(bones, PartTemplates.SoftPlug),
            Vagina: Fits(bones, PartTemplates.Vagina),
            Anus: Fits(bones, PartTemplates.Anus));
    }

    /// <summary> True when the body has every bone a ready-made part needs. </summary>
    public static bool Fits(IReadOnlySet<string> bones, string templateId)
        => PartTemplates.Find(templateId) is { } template && HasAll(bones, template.Needs);

    public static bool HasAll(IReadOnlySet<string> bones, string[] needs)
    {
        foreach (var need in needs)
        {
            if (!bones.Contains(need))
                return false;
        }

        return true;
    }
}

/// <summary> A role picked from a body, for the player to confirm with one press; never applied by itself. <paramref name="MouthOn"/>: "Penis in my mouth" goes on with it, for a body with nothing else to take part with. </summary>
public readonly record struct RoleGuess(PlayRole Role, bool MouthOn, string Because);

/// <summary> The rules round <see cref="PlayRole"/> that need no game: a guess from the body, the role from before roles, and what a pair's setup says. </summary>
public static class PlayRoles
{
    /// <summary> True when the role lets a character go into others. </summary>
    public static bool Gives(PlayRole role) => role is PlayRole.Give or PlayRole.Both or PlayRole.Unset;

    /// <summary> True when the role lets others go into the character. </summary>
    public static bool Receives(PlayRole role) => role is PlayRole.Receive or PlayRole.Both or PlayRole.Unset;

    /// <summary> The role as it is used: one not chosen yet works as Both. </summary>
    public static PlayRole Effective(PlayRole role) => role == PlayRole.Unset ? PlayRole.Both : role;

    /// <summary> The role the parts that are on add up to, as setups were before roles: a penis or other plug gives, a vagina, anus or other socket receives. The tongue and the mouth count only when nothing else is on. </summary>
    public static PlayRole FromParts(CharacterSetup setup)
    {
        bool plug = false, socket = false, tongue = false, mouth = false;
        foreach (var p in setup.Plugs ?? [])
        {
            if (p is not { Enabled: true })
                continue;
            if (PartTemplates.IsOral(p))
                tongue = true;
            else
                plug = true;
        }

        foreach (var s in setup.Sockets ?? [])
        {
            if (s is not { Enabled: true })
                continue;
            if (PartTemplates.IsOral(s))
                mouth = true;
            else
                socket = true;
        }

        if (plug && socket)
            return PlayRole.Both;
        if (plug)
            return PlayRole.Give;
        if (socket)
            return PlayRole.Receive;
        if (mouth)
            return PlayRole.Receive;
        return tongue ? PlayRole.Give : PlayRole.Touch;
    }

    /// <summary> What a pair's setup says they do: the role they sent, or for a pair on an older Entwine the role their parts add up to. <see cref="PlayRole.Unset"/> while their adult content is off: then nothing is said at all. </summary>
    public static PlayRole Seen(CharacterSetup setup)
    {
        if (!setup.Adult)
            return PlayRole.Unset;
        return setup.Role != PlayRole.Unset ? setup.Role : FromParts(setup);
    }

    /// <summary> Gives a setup from before roles its role, worked out from the parts it has on. Runs once.
    /// Turns nothing on: only new setups start with the oral parts on. </summary>
    public static void Migrate(CharacterSetup setup, bool companion)
    {
        if (setup.Role != PlayRole.Unset)
            return;

        setup.Role = FromParts(setup);
        setup.RoleGuessed = !companion;
        if (setup.Role == PlayRole.Touch)
            WantBack(setup);

        PartTemplates.ApplyRole(setup);
    }

    /// <summary> Old "Hands only" and "Nothing" setups had every part off. Marks penis, vagina and anus as wanted,
    /// so they come back when the player picks another role. Oral parts stay off. </summary>
    private static void WantBack(CharacterSetup setup)
    {
        foreach (var plug in setup.Plugs ?? [])
        {
            if (plug is { Template: PartTemplates.Plug })
                plug.Wanted = true;
        }

        foreach (var socket in setup.Sockets ?? [])
        {
            if (socket is { Template: PartTemplates.Vagina or PartTemplates.Anus })
                socket.Wanted = true;
        }
    }

    /// <summary> Sets the role the player picked on Body. If no part fits that role yet, switches on the ones the body has.
    /// A soft penis counts as a part that is on. </summary>
    public static void Pick(CharacterSetup setup, PlayRole role, BodyHas body)
    {
        if ((role is PlayRole.Give or PlayRole.Both) && !WantsKind(setup, giving: true) && (!body.Read || body.HardPenis || body.PenisHidden))
            PartTemplates.Set(setup, PartTemplates.Plug, true);
        if ((role is PlayRole.Receive or PlayRole.Both) && !WantsKind(setup, giving: false))
        {
            if (!body.Read || body.Vagina)
                PartTemplates.Set(setup, PartTemplates.Vagina, true);
            if (!body.Read || body.Anus)
                PartTemplates.Set(setup, PartTemplates.Anus, true);
        }

        PartTemplates.SetRole(setup, role);
    }

    /// <summary> True when a plug (giving) or socket (receiving) other than the tongue and the mouth is switched on. </summary>
    private static bool WantsKind(CharacterSetup setup, bool giving)
    {
        if (giving)
        {
            foreach (var plug in setup.Plugs ?? [])
            {
                if (plug != null && !PartTemplates.IsOral(plug) && PartTemplates.IsWanted(plug))
                    return true;
            }

            return false;
        }

        foreach (var socket in setup.Sockets ?? [])
        {
            if (socket != null && !PartTemplates.IsOral(socket) && PartTemplates.IsWanted(socket))
                return true;
        }

        return false;
    }

    /// <summary> The role a body suggests, for the player to confirm; null when there is nothing to go by: the body was not read, or it takes no part in anything for adults. </summary>
    public static RoleGuess? Guess(BodyHas body, CharacterSetup setup)
    {
        if (!body.Read || body.NoAdult)
            return null;

        bool ownPlug = false, ownSocket = false;
        foreach (var plug in setup.Plugs ?? [])
        {
            if (plug != null && plug.Template.Length == 0 && PartTemplates.IsWanted(plug))
                ownPlug = true;
        }

        foreach (var socket in setup.Sockets ?? [])
        {
            if (socket != null && socket.Template.Length == 0 && PartTemplates.IsWanted(socket))
                ownSocket = true;
        }

        if (body.Penis)
        {
            if (body.Vagina)
                return new RoleGuess(PlayRole.Both, false, "penis and vagina");
            return ownSocket ? new RoleGuess(PlayRole.Both, false, "penis and a part from a mod") : new RoleGuess(PlayRole.Give, false, "penis");
        }

        if (body.Vagina || body.Anus || ownSocket)
        {
            var holes = body.Vagina && body.Anus ? "vagina and anus" : body.Vagina ? "vagina" : body.Anus ? "anus" : "a part from a mod";
            return ownPlug ? new RoleGuess(PlayRole.Both, false, $"{holes} and a part from a mod") : new RoleGuess(PlayRole.Receive, false, holes);
        }

        if (ownPlug)
            return new RoleGuess(PlayRole.Give, false, "a part from a mod");

        return new RoleGuess(PlayRole.Receive, true, "no penis, vagina or anus, so the mouth");
    }

    /// <summary> The role's name as the window shows it for the user's own character. </summary>
    public static string Name(PlayRole role) => Effective(role) switch
    {
        PlayRole.Touch => "Just touch",
        PlayRole.Give => "I give",
        PlayRole.Receive => "I receive",
        _ => "Both",
    };

    /// <summary> The role's name for the user's own character (I give) or for someone else, as a companion (Gives): the same words as the pills on the cards. </summary>
    public static string NameFor(PlayRole role, bool mine) => mine ? Name(role) : Effective(role) switch
    {
        PlayRole.Touch => "Just touch",
        PlayRole.Give => "Gives",
        PlayRole.Receive => "Receives",
        _ => "Both",
    };

    /// <summary> One line that says what a role means for this body, naming only parts it has and that are on.
    /// Mouth and tongue are named only when nothing else gives or takes. </summary>
    public static string Says(PlayRole role, BodyHas body, CharacterSetup setup, bool mine = true)
    {
        role = Effective(role);
        if (role == PlayRole.Touch)
            return "Hands, hugs and petting. Nothing goes in.";

        var whose = mine ? "your" : "its";
        var with = Gives(role) ? GivesWith(body, setup, whose) : null;
        var into = Receives(role) ? TakesIn(body, setup, whose) : null;
        var goes = mine ? "You go into others" : "Goes into others";
        if (with != null && into != null)
            return $"{goes} with {with}, and others go into {into}.";

        // Both on a body that can do only one side: say it works as that one, so it is clear what Both changes.
        if (role == PlayRole.Both && into != null && body.Read && !body.HardPenis && !body.PenisHidden)
            return $"Others go into {into}. This body has no penis, so {(mine ? "it is the same as I receive" : "it only receives")}.";
        if (role == PlayRole.Both && with != null && body.Read && !body.Vagina && !body.Anus)
            return $"{goes} with {with}. This body has no vagina or anus, so {(mine ? "it is the same as I give" : "it only gives")}.";
        if (into != null)
            return $"Others go into {into}.";
        if (with != null)
            return $"{goes} with {with}.";
        return role switch
        {
            PlayRole.Give => mine ? "Nothing goes into others yet." : "It has nothing to go into others with yet.",
            PlayRole.Receive => mine ? "Nothing can go into you yet." : "Nothing can go into it yet.",
            _ => mine ? "Nothing goes in either way yet." : "Nothing of it goes in either way yet.",
        };
    }

    /// <summary> True when something is on that this body can take in: a vagina or anus it has (or may have, not read yet), a part from a mod, or the mouth. </summary>
    public static bool CanReceive(BodyHas body, CharacterSetup setup) => TakesIn(body, setup, "your") != null;

    /// <summary> True when something is on that this body can give with: a penis it has, a part from a mod, or the tongue. </summary>
    public static bool CanGive(BodyHas body, CharacterSetup setup)
    {
        var (penis, mod, tongue) = GiveParts(body, setup);
        return penis || mod || tongue;
    }

    private static string? GivesWith(BodyHas body, CharacterSetup setup, string whose)
    {
        var (penis, mod, tongue) = GiveParts(body, setup);
        if (penis && mod)
            return $"{whose} penis, or a part from a mod";
        if (penis)
            return $"{whose} penis";
        if (mod)
            return "a part from a mod";
        return tongue ? $"{whose} tongue" : null;
    }

    /// <summary> What is on to give with: the hard penis on a body that has it (or may have, not read yet), a part from a mod, the tongue. A soft penis goes in nowhere. </summary>
    private static (bool Penis, bool Mod, bool Tongue) GiveParts(BodyHas body, CharacterSetup setup)
    {
        var penis = PartTemplates.IsWanted(setup, PartTemplates.Plug) && (!body.Read || body.HardPenis || body.PenisHidden);
        bool mod = false, tongue = false;
        foreach (var plug in setup.Plugs ?? [])
        {
            if (plug == null || !PartTemplates.IsWanted(plug))
                continue;
            if (PartTemplates.IsOral(plug))
                tongue = true;
            else if (plug.Template.Length == 0)
                mod = true;
        }

        return (penis, mod, tongue);
    }

    private static string? TakesIn(BodyHas body, CharacterSetup setup, string whose)
    {
        var vagina = PartTemplates.IsWanted(setup, PartTemplates.Vagina) && (!body.Read || body.Vagina);
        var anus = PartTemplates.IsWanted(setup, PartTemplates.Anus) && (!body.Read || body.Anus);
        bool mod = false, mouth = false;
        foreach (var socket in setup.Sockets ?? [])
        {
            if (socket == null || !PartTemplates.IsWanted(socket))
                continue;
            if (PartTemplates.IsOral(socket))
                mouth = true;
            else if (socket.Template.Length == 0)
                mod = true;
        }

        var holes = vagina && anus ? $"{whose} vagina and anus" : vagina ? $"{whose} vagina" : anus ? $"{whose} anus" : null;
        if (holes != null && mod)
            return $"{holes}, or a part from a mod";
        if (holes != null)
            return holes;
        if (mod)
            return "a part from a mod";
        return mouth ? $"{whose} mouth" : null;
    }

    /// <summary> The player's own pick, or their press on a guess: the role is theirs from now on. </summary>
    public static void Choose(CharacterSetup setup, PlayRole role, bool mouthOn = false)
    {
        setup.Role = role;
        setup.RoleGuessed = false;
        if (mouthOn)
            PartTemplates.Set(setup, PartTemplates.Mouth, true);
        PartTemplates.ApplyRole(setup);
    }
}
