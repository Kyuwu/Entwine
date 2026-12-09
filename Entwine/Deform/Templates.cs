using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Entwine.Deform;

public enum PartKind
{
    Plug,
    Socket,
    Hand,

    /// <summary> A place on the body other characters' hands may rest on. One ready-made part can be two spots, left and right. </summary>
    Spot,
}

/// <summary> What another character's hand may do at a place on a body. Whose body it is says which. </summary>
public enum Allow
{
    /// <summary> Rest there. </summary>
    Rest,

    /// <summary> Take hold there and pull. </summary>
    Grab,

    /// <summary> Pet there. </summary>
    Pet,
}

/// <summary> A ready-made part: everything needed to use it without knowing a single bone name. </summary>
public sealed class PartTemplate
{
    public string Id { get; init; } = string.Empty;
    public string Label { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public PartKind Kind { get; init; }

    /// <summary> Bones a body must have for this part to work on it. </summary>
    public string[] Needs { get; init; } = [];

    /// <summary> For sockets: widening the socket's own bone makes sense. Not so for a mouth, whose jaw opens instead. </summary>
    public bool Opens { get; init; } = true;

    /// <summary> Part of a new character's setup from the start. The rest wait until they are ticked. </summary>
    public bool OnByDefault { get; init; } = true;

    /// <summary> A part that cannot be on together with this one; ticking one unticks the other. </summary>
    public string Excludes { get; init; } = string.Empty;

    /// <summary> For a place: a hand may rest there, as well as pet and hold. Off for one that is only for petting and holding. </summary>
    public bool Rests { get; init; } = true;

    /// <summary> For a place: the user may move it on the body. Off for one that follows a part of its own, such as a plug. </summary>
    public bool Movable { get; init; } = true;

    /// <summary> Shown, and working, only while adult content is switched on. Every plug and socket is. </summary>
    public bool Adult
    {
        get => adult || Kind is PartKind.Plug or PartKind.Socket;
        init => adult = value;
    }

    private readonly bool adult;
}

/// <summary> Quick choices for a whole character. </summary>
public enum SetupPreset
{
    /// <summary> Every ready-made part, on. Parts the body has no bones for stay idle. </summary>
    Everything,
    HandsOnly,
    Nothing,
}

/// <summary>
/// The catalogue of ready-made parts and the plain-worded operations the window offers on a setup: tick a part,
/// pick a preset, set how far a socket opens. Pure data handling, no game types.
/// </summary>
public static class PartTemplates
{
    public const string Plug = "plug.ivcs";
    public const string Vagina = "socket.vagina";
    public const string Anus = "socket.anus";
    public const string RightHand = "hand.right";
    public const string LeftHand = "hand.left";
    public const string Mouth = "socket.mouth";
    public const string Tongue = "plug.tongue";
    public const string SoftPlug = "plug.ivcs.soft";

    public const string Shoulders = "spot.shoulders";
    public const string UpperArms = "spot.upperarms";
    public const string Waist = "spot.waist";
    public const string Hips = "spot.hips";
    public const string Back = "spot.back";
    public const string Head = "spot.head";
    public const string Cheeks = "spot.cheeks";
    public const string Thighs = "spot.thighs";
    public const string Belly = "spot.belly";
    public const string Ears = "spot.ears";
    public const string Tail = "spot.tail";
    public const string Nose = "spot.nose";
    public const string Chest = "spot.chest";
    public const string Butt = "spot.butt";
    public const string Crotch = "spot.crotch";
    public const string InnerThighs = "spot.innerthighs";
    public const string Feet = "spot.feet";

    /// <summary> Along a plug's chain, base to tip: it goes wherever the chain bends. See SpotState.IsShaft. </summary>
    public const string Shaft = "spot.shaft";

    private const string SoftPlugBones = "iv_funyachin_phy_a, iv_funyachin_phy_b, iv_funyachin_phy_c, iv_funyachin_phy_d";

    private const string TongueBones = "j_f_bero_01, j_f_bero_02, j_f_bero_03";

    /// <summary> The IVCS chain, base first. Also what a plug made from scratch starts with. </summary>
    internal const string PlugBones = "iv_ochinko_a, iv_ochinko_b, iv_ochinko_c, iv_ochinko_d, iv_ochinko_e, iv_ochinko_f";

    // The bone each ready-made socket sits on: what it needs, what it is made with, and what it is known by.
    private const string VaginaBone = "iv_omanko";
    private const string AnusBone = "iv_koumon";
    private const string MouthBone = "j_f_bero_03";

    public static readonly IReadOnlyList<PartTemplate> All =
    [
        new PartTemplate
        {
            Id = Plug, Label = "Penis", Kind = PartKind.Plug, Excludes = SoftPlug,
            Description = "Bends toward a socket on another character and goes in. Needs IVCS bones.",
            Needs = ["iv_ochinko_a", "iv_ochinko_b"],
        },
        new PartTemplate
        {
            Id = SoftPlug, Label = "Penis (soft)", Kind = PartKind.Plug, OnByDefault = false, Excludes = Plug,
            Description = "The soft, hanging one. Only one of the two can be on.",
            Needs = ["iv_funyachin_phy_a", "iv_funyachin_phy_b"],
        },
        new PartTemplate
        {
            Id = Vagina, Label = "Vagina", Kind = PartKind.Socket,
            Description = "Opens as a plug goes in. Needs IVCS bones.",
            Needs = [VaginaBone],
        },
        new PartTemplate
        {
            Id = Anus, Label = "Anus", Kind = PartKind.Socket,
            Description = "Opens as a plug goes in. Needs IVCS bones.",
            Needs = [AnusBone],
        },
        new PartTemplate
        {
            Id = RightHand, Label = "Right hand", Kind = PartKind.Hand,
            Description = "Takes hold of another hand that comes close.",
            Needs = ["j_ude_a_r", "j_ude_b_r", "j_te_r"],
        },
        new PartTemplate
        {
            Id = LeftHand, Label = "Left hand", Kind = PartKind.Hand,
            Description = "Takes hold of another hand that comes close.",
            Needs = ["j_ude_a_l", "j_ude_b_l", "j_te_l"],
        },
        new PartTemplate
        {
            Id = Mouth, Label = "Mouth", Kind = PartKind.Socket, Opens = false, OnByDefault = false,
            Description = "Just behind the lips. The jaw opens by itself as something goes in.",
            Needs = ["j_f_bero_02", MouthBone],
        },
        new PartTemplate
        {
            Id = Tongue, Label = "Tongue", Kind = PartKind.Plug, OnByDefault = false,
            Description = "The tongue as a short plug, for a socket a few centimetres away.",
            Needs = ["j_f_bero_01", "j_f_bero_02", "j_f_bero_03"],
        },
    ];

    /// <summary>
    /// The places on the body other characters' hands may rest on, in the order the window shows them. None is
    /// on by default: whose body it is decides.
    /// </summary>
    public static readonly IReadOnlyList<PartTemplate> Spots =
    [
        new PartTemplate { Id = Shoulders, Label = "Shoulders", Kind = PartKind.Spot, OnByDefault = false, Needs = ["j_ude_a_l", "j_ude_a_r"],
            Description = "A hand on top of either shoulder." },
        new PartTemplate { Id = UpperArms, Label = "Upper arms", Kind = PartKind.Spot, OnByDefault = false, Needs = ["j_ude_a_l", "j_ude_b_l", "j_ude_a_r", "j_ude_b_r"],
            Description = "A hand on the outside of the upper arm, as when walking arm in arm." },
        new PartTemplate { Id = Waist, Label = "Waist", Kind = PartKind.Spot, OnByDefault = false, Needs = ["j_sebo_a"],
            Description = "A hand on either side of the waist." },
        new PartTemplate { Id = Hips, Label = "Hips", Kind = PartKind.Spot, OnByDefault = false, Needs = ["j_kosi"],
            Description = "A hand on either hip." },
        new PartTemplate { Id = Back, Label = "Back", Kind = PartKind.Spot, OnByDefault = false, Needs = ["j_sebo_b"],
            Description = "A hand on the back, either side of the spine." },
        new PartTemplate { Id = Head, Label = "Head", Kind = PartKind.Spot, OnByDefault = false, Needs = ["j_kao"],
            Description = "A hand on top of the head: a pat." },
        new PartTemplate { Id = Cheeks, Label = "Cheeks", Kind = PartKind.Spot, OnByDefault = false, Needs = ["j_f_hoho_l", "j_f_hoho_r"],
            Description = "A hand against either cheek." },
        new PartTemplate { Id = Thighs, Label = "Thighs", Kind = PartKind.Spot, OnByDefault = false, Needs = ["j_asi_a_l", "j_asi_b_l", "j_asi_a_r", "j_asi_b_r"],
            Description = "A hand on the outside of either thigh." },
        new PartTemplate { Id = Belly, Label = "Belly", Kind = PartKind.Spot, OnByDefault = false, Needs = ["j_sebo_a"],
            Description = "A hand on the belly." },
        new PartTemplate { Id = Ears, Label = "Ears", Kind = PartKind.Spot, OnByDefault = false, Needs = ["j_mimi_l", "j_mimi_r"],
            Description = "A hand on either ear." },
        new PartTemplate { Id = Tail, Label = "Tail", Kind = PartKind.Spot, OnByDefault = false, Needs = ["n_sippo_a", "n_sippo_b", "n_sippo_c", "n_sippo_d"],
            Description = "A hand on the tail, about halfway along." },
        new PartTemplate { Id = Nose, Label = "Nose", Kind = PartKind.Spot, OnByDefault = false, Needs = ["j_kao"],
            Description = "A finger on the tip of the nose." },
        new PartTemplate { Id = Feet, Label = "Feet", Kind = PartKind.Spot, OnByDefault = false, Needs = ["j_asi_d_l", "j_asi_e_l", "j_asi_d_r", "j_asi_e_r"],
            Description = "A hand on the top of either foot." },

        // Only with adult content on.
        new PartTemplate { Id = Chest, Label = "Chest", Kind = PartKind.Spot, OnByDefault = false, Adult = true, Needs = ["j_mune_l", "j_mune_r"],
            Description = "A hand on either side of the chest." },
        new PartTemplate { Id = Butt, Label = "Butt", Kind = PartKind.Spot, OnByDefault = false, Adult = true, Needs = ["j_kosi"],
            Description = "A hand on either buttock." },
        new PartTemplate { Id = Crotch, Label = "Crotch", Kind = PartKind.Spot, OnByDefault = false, Adult = true, Needs = ["j_kosi"],
            Description = "A hand between the legs, from the front." },
        new PartTemplate { Id = InnerThighs, Label = "Inner thighs", Kind = PartKind.Spot, OnByDefault = false, Adult = true, Needs = ["j_asi_a_l", "j_asi_b_l", "j_asi_a_r", "j_asi_b_r"],
            Description = "A hand on the inside of either thigh, high up." },
        new PartTemplate { Id = Shaft, Label = "Penis", Kind = PartKind.Spot, OnByDefault = false, Adult = true, Rests = false, Movable = false, Needs = ["iv_ochinko_a", "iv_ochinko_b"],
            Description = "A hand round the penis, to stroke or hold it with the mouse (Pet and hold). It follows the penis as it bends. Hands aren't placed here and don't rest here by themselves. Needs the penis part on." },
    ];

    /// <summary> True for a ready-made part that is for adults only; see <see cref="PartTemplate.Adult"/>. </summary>
    public static bool IsAdult(string? id) => Find(id) is { Adult: true };

    public static PartTemplate? Find(string? id)
    {
        // By number, not foreach: walking these lists through their interface makes garbage every time.
        for (var i = 0; i < Spots.Count; i++)
        {
            if (Spots[i].Id == id)
                return Spots[i];
        }

        for (var i = 0; i < All.Count; i++)
        {
            if (All[i].Id == id)
                return All[i];
        }

        return null;
    }

    // ---- making parts ----

    public static PlugSetup NewPlug(string id) => new()
    {
        Template = id,
        Name = Find(id)?.Label ?? "Plug",
        Bones = id == Tongue ? TongueBones : id == SoftPlug ? SoftPlugBones : PlugBones,

        // A hanging one swings; a little more give suits it.
        Softness = id == SoftPlug ? 0.5f : 0.25f,
    };

    public static SocketSetup NewSocket(string id)
    {
        if (id == Mouth)
        {
            // The tongue's tip sits just behind the lips, and the bone it hangs on lies further back in the mouth,
            // so "into the body" is the way in. Nothing widens: the jaw opens instead (see Entering.cs).
            return new SocketSetup { Template = id, Name = "Mouth", Bone = MouthBone, WayIn = WayIn.IntoBody, Reactions = [] };
        }

        // The others are sockets on one bone like any the user makes, that know which ready-made part they are.
        var socket = SocketOn(id == Anus ? AnusBone : VaginaBone, Find(id)?.Label ?? "Socket");
        socket.Template = id;
        return socket;
    }

    /// <summary>
    /// The spots a ready-made spot part is made of: one in the middle, or one on each side. Sides are named from
    /// the character's own left and right. Distances are for a body of usual build; the user can move each spot.
    /// </summary>
    public static List<SpotSetup> NewSpots(string id)
    {
        var label = Find(id)?.Label ?? "Spot";
        SpotSetup Make(string name, string bone, Vector3 outward, float depth, Vector3 shift = default, string toward = "", float along = 0f) => new()
        {
            Name = name,
            Template = id,
            Bone = bone,
            Toward = toward,
            Along = along,
            Out = Vector3.Normalize(outward),
            Depth = depth,
            Shift = shift,
        };

        var spots = new List<SpotSetup>();
        foreach (var (side, sign, word) in new[] { ("l", 1f, "Left"), ("r", -1f, "Right") })
        {
            switch (id)
            {
                case Shoulders:
                    spots.Add(Make($"{word} shoulder", $"j_ude_a_{side}", Vector3.UnitY, 0.055f, new Vector3(-sign * 0.035f, 0f, 0f)));
                    break;
                case UpperArms:
                    spots.Add(Make($"{word} upper arm", $"j_ude_a_{side}", new Vector3(sign, 0f, 0f), 0.045f, toward: $"j_ude_b_{side}", along: 0.45f));
                    break;
                case Waist:
                    spots.Add(Make($"{word} side of the waist", "j_sebo_a", new Vector3(sign, 0f, 0.15f), 0.115f));
                    break;
                case Hips:
                    spots.Add(Make($"{word} hip", "j_kosi", new Vector3(sign, 0f, 0f), 0.15f, new Vector3(0f, -0.05f, 0f)));
                    break;
                case Back:
                    spots.Add(Make($"Back, {word.ToLowerInvariant()} side", "j_sebo_b", -Vector3.UnitZ, 0.11f, new Vector3(sign * 0.07f, 0f, 0f)));
                    break;
                case Cheeks:
                    spots.Add(Make($"{word} cheek", $"j_f_hoho_{side}", new Vector3(sign * 0.75f, 0f, 0.66f), 0.015f));
                    break;
                case Thighs:
                    spots.Add(Make($"{word} thigh", $"j_asi_a_{side}", new Vector3(sign, 0f, 0.35f), 0.075f, toward: $"j_asi_b_{side}", along: 0.4f));
                    break;
                case Chest:
                    spots.Add(Make($"{word} side of the chest", $"j_mune_{side}", new Vector3(sign * 0.35f, 0.1f, 1f), 0.06f));
                    break;
                case Butt:
                    spots.Add(Make($"{word} buttock", "j_kosi", new Vector3(sign * 0.3f, -0.1f, -1f), 0.12f, new Vector3(sign * 0.075f, -0.09f, 0f)));
                    break;
                case InnerThighs:
                    spots.Add(Make($"Inside of the {word.ToLowerInvariant()} thigh", $"j_asi_a_{side}", new Vector3(-sign * 0.7f, 0f, 0.7f), 0.06f, toward: $"j_asi_b_{side}", along: 0.25f));
                    break;
                case Ears:
                    spots.Add(Make($"{word} ear", $"j_mimi_{side}", new Vector3(sign * 0.8f, 0.6f, 0f), 0.03f));
                    break;
                case Feet:
                    // On the top of the foot, from the ankle toward the toes: the skin faces up there, whichever way the foot points.
                    spots.Add(Make($"{word} foot", $"j_asi_d_{side}", new Vector3(0f, 1f, 0.3f), 0.035f, toward: $"j_asi_e_{side}", along: 0.45f));
                    break;
            }
        }

        if (id == Head)
            spots.Add(Make(label, "j_kao", Vector3.UnitY, 0.17f, new Vector3(0f, 0f, 0.01f)));
        if (id == Crotch)
            spots.Add(Make(label, "j_kosi", new Vector3(0f, -0.2f, 1f), 0.075f, new Vector3(0f, -0.11f, 0f)));
        if (id == Belly)
            spots.Add(Make(label, "j_sebo_a", Vector3.UnitZ, 0.11f, new Vector3(0f, -0.04f, 0f)));
        if (id == Tail)
            spots.Add(Make(label, "n_sippo_b", -Vector3.UnitZ, 0.03f, toward: "n_sippo_d", along: 0.5f));
        if (id == Nose)
            spots.Add(Make(label, "j_kao", Vector3.UnitZ, 0.115f, new Vector3(0f, 0.065f, 0f)));

        // No bones of its own: it lies along whichever plug of the body is the penis, as that chain is this frame. A
        // plugin that does not know it finds no bone for it, and leaves it alone.
        if (id == Shaft)
            spots.Add(Make(label, string.Empty, Vector3.UnitY, 0f));

        return spots;
    }

    public static HandSetup NewHand(string id)
    {
        var hand = id == LeftHand ? HandSetup.Left() : HandSetup.Right();
        hand.Template = id;
        return hand;
    }

    /// <summary> A socket made from one bone the user clicked. </summary>
    public static SocketSetup SocketOn(string bone, string name) => new()
    {
        Name = name,
        Bone = bone,
        Reactions = [new Reaction { Bone = bone, Scale = new Vector3(1.25f) }],
    };

    /// <summary> A ready-made penis, hard or soft: the plugs that bend out of a body's way by themselves while in no socket (PlugFree.cs). </summary>
    public static bool BendsFree(PlugSetup plug)
    {
        var template = plug.Template.Length > 0 ? plug.Template : Infer(plug);
        return template is Plug or SoftPlug;
    }

    // ---- recognising parts made before templates had names ----

    public static string Infer(PlugSetup plug)
    {
        var bones = Normalise(plug.Bones);
        if (bones.StartsWith("iv_ochinko_a,iv_ochinko_b", StringComparison.Ordinal))
            return Plug;
        if (bones.StartsWith("iv_funyachin_phy_a,iv_funyachin_phy_b", StringComparison.Ordinal))
            return SoftPlug;
        return bones.StartsWith("j_f_bero_01,j_f_bero_02", StringComparison.Ordinal) ? Tongue : string.Empty;
    }

    public static string Infer(SocketSetup socket) => socket.Bone switch
    {
        VaginaBone => Vagina,
        AnusBone => Anus,
        MouthBone => Mouth,
        _ => string.Empty,
    };

    public static string Infer(HandSetup hand) => hand.End switch
    {
        "j_te_r" when hand.Upper == "j_ude_a_r" => RightHand,
        "j_te_l" when hand.Upper == "j_ude_a_l" => LeftHand,
        _ => string.Empty,
    };

    private static string Normalise(string bones)
        => string.Join(',', (bones ?? string.Empty).Split([',', ';', ' ', '\t', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

    // ---- what the window does ----

    /// <summary> True when the setup has this ready-made part and it is switched on. </summary>
    public static bool IsOn(CharacterSetup setup, string id)
    {
        foreach (var plug in setup.Plugs ?? [])
            if (plug.Template == id) return plug.Enabled;
        foreach (var socket in setup.Sockets ?? [])
            if (socket.Template == id) return socket.Enabled;
        foreach (var hand in setup.Hands ?? [])
            if (hand.Template == id) return hand.Enabled;
        foreach (var spot in setup.Spots ?? [])
            if (spot.Template == id) return spot.Enabled;
        return false;
    }

    /// <summary> True when anything at all may be done at this ready-made place: resting, taking hold, or a pet. </summary>
    public static bool IsOffered(CharacterSetup setup, string id)
    {
        foreach (var spot in setup.Spots ?? [])
            if (spot.Template == id && spot.IsOffered()) return true;
        return false;
    }

    /// <summary> Switches every ready-made place on, for resting, taking hold and petting alike. </summary>
    public static void AllowEverywhere(CharacterSetup setup)
    {
        foreach (var template in Spots)
        {
            SetAllow(setup, template.Id, Allow.Rest, true);
            SetAllow(setup, template.Id, Allow.Grab, true);
            SetAllow(setup, template.Id, Allow.Pet, true);
        }
    }

    /// <summary>
    /// Switches a ready-made place on or off for everything a hand may do there at once: resting (where a hand can
    /// rest on it), holding and petting. Places are one switch each; what is done there is not chosen apart.
    /// </summary>
    public static void SetOffered(CharacterSetup setup, string id, bool on)
    {
        SetAllow(setup, id, Allow.Rest, on);
        SetAllow(setup, id, Allow.Grab, on);
        SetAllow(setup, id, Allow.Pet, on);
    }

    /// <summary> A setup whose places allow some things and not others: every place that allows anything allows everything. </summary>
    public static void OfferWholePlaces(CharacterSetup setup)
    {
        foreach (var template in Spots)
        {
            if (IsOffered(setup, template.Id))
                SetOffered(setup, template.Id, true);
        }
    }

    /// <summary> True when this may be done at this ready-made place. </summary>
    public static bool Allows(CharacterSetup setup, string id, Allow what)
    {
        foreach (var spot in setup.Spots ?? [])
            if (spot.Template == id) return Allowed(spot, what);
        return false;
    }

    /// <summary> True when this may be done at this spot. </summary>
    public static bool Allowed(SpotSetup spot, Allow what) => what switch
    {
        Allow.Grab => spot.Grab,
        Allow.Pet => spot.Pet,
        _ => spot.Enabled,
    };

    /// <summary>
    /// Says what may be done at a ready-made place, making the place first when the setup does not have it yet: a
    /// place made for taking hold or for pets alone is not one a hand may rest on. The list is replaced, never
    /// changed in place.
    /// </summary>
    public static void SetAllow(CharacterSetup setup, string id, Allow what, bool on)
    {
        if (what == Allow.Rest)
        {
            // A place only for petting and holding is never one to rest on.
            if (Find(id) is not { Rests: false })
                Set(setup, id, on);
            return;
        }

        if (Find(id) is not { Kind: PartKind.Spot })
            return;

        var found = false;
        foreach (var spot in setup.Spots ?? [])
        {
            if (spot.Template != id)
                continue;

            found = true;
            if (what == Allow.Grab)
                spot.Grab = on;
            else
                spot.Pet = on;
        }

        if (found || !on)
            return;

        var made = NewSpots(id);
        if ((setup.Spots?.Count ?? 0) + made.Count > CharacterSetup.MaxSpots)
            return;

        foreach (var spot in made)
        {
            spot.Enabled = false;
            spot.Grab = what == Allow.Grab;
            spot.Pet = what == Allow.Pet;
        }

        setup.Spots = new List<SpotSetup>(setup.Spots ?? []).Concat(made).ToList();
    }

    /// <summary>
    /// Switches a ready-made part on or off, making it first when the setup does not have it yet. Switching off
    /// keeps the part and its settings. Lists are replaced, never changed in place.
    /// </summary>
    public static void Set(CharacterSetup setup, string id, bool on)
    {
        var template = Find(id);
        if (template == null)
            return;

        if (on && template.Excludes.Length > 0 && IsOn(setup, template.Excludes))
            Set(setup, template.Excludes, false);

        switch (template.Kind)
        {
            case PartKind.Plug:
                foreach (var plug in setup.Plugs ?? [])
                {
                    if (plug.Template != id)
                        continue;
                    plug.Enabled = on;
                    return;
                }

                if (on && (setup.Plugs?.Count ?? 0) < 4)
                    setup.Plugs = new List<PlugSetup>(setup.Plugs ?? []) { NewPlug(id) };
                return;

            case PartKind.Spot:
                // A place only for petting and holding is never one to rest on: switched on, it is only made.
                var found = false;
                foreach (var spot in setup.Spots ?? [])
                {
                    if (spot.Template != id)
                        continue;
                    spot.Enabled = on && template.Rests;
                    found = true;
                }

                if (!found && on)
                {
                    var made = NewSpots(id);
                    foreach (var spot in made)
                        spot.Enabled = template.Rests;
                    if ((setup.Spots?.Count ?? 0) + made.Count <= CharacterSetup.MaxSpots)
                        setup.Spots = new List<SpotSetup>(setup.Spots ?? []).Concat(made).ToList();
                }

                return;

            case PartKind.Socket:
                foreach (var socket in setup.Sockets ?? [])
                {
                    if (socket.Template != id)
                        continue;
                    socket.Enabled = on;
                    return;
                }

                if (on && (setup.Sockets?.Count ?? 0) < 8)
                    setup.Sockets = new List<SocketSetup>(setup.Sockets ?? []) { NewSocket(id) };
                return;

            default:
                foreach (var hand in setup.Hands ?? [])
                {
                    if (hand.Template != id)
                        continue;
                    hand.Enabled = on;
                    return;
                }

                if (on && (setup.Hands?.Count ?? 0) < 4)
                    setup.Hands = new List<HandSetup>(setup.Hands ?? []) { NewHand(id) };
                return;
        }
    }

    public static void Apply(CharacterSetup setup, SetupPreset preset)
    {
        foreach (var plug in setup.Plugs ?? [])
            plug.Enabled = preset == SetupPreset.Everything;
        foreach (var socket in setup.Sockets ?? [])
            socket.Enabled = preset == SetupPreset.Everything;
        foreach (var hand in setup.Hands ?? [])
            hand.Enabled = preset != SetupPreset.Nothing;

        // Nothing is nothing: no hugs either.
        if (preset == SetupPreset.Nothing)
        {
            setup.Hugs = false;
            return;
        }

        // The everyday parts go last, so where two parts exclude each other the everyday one ends up on.
        foreach (var everyday in new[] { false, true })
        {
            foreach (var template in All)
            {
                if (template.OnByDefault == everyday && (preset == SetupPreset.Everything || template.Kind == PartKind.Hand))
                    Set(setup, template.Id, true);
            }
        }
    }

    /// <summary> How far a socket opens at full depth: 0 is not at all, 0.25 is a quarter wider, 1 is twice as wide. </summary>
    public static float GetOpening(SocketSetup socket)
    {
        var reaction = OwnReaction(socket);
        if (reaction == null)
            return 0f;

        var scale = reaction.Scale;
        return Math.Clamp((scale.X + scale.Y + scale.Z) / 3f - 1f, 0f, 1f);
    }

    public static void SetOpening(SocketSetup socket, float opening)
    {
        opening = float.IsFinite(opening) ? Math.Clamp(opening, 0f, 1f) : 0.25f;
        var reaction = OwnReaction(socket);
        if (reaction == null)
        {
            if (string.IsNullOrWhiteSpace(socket.Bone))
                return;

            reaction = new Reaction { Bone = socket.Bone };
            socket.Reactions = new List<Reaction>(socket.Reactions ?? []) { reaction };
        }

        reaction.Scale = new Vector3(1f + opening);
    }

    /// <summary> The reaction that widens the socket's own bone, or failing that the first one. </summary>
    private static Reaction? OwnReaction(SocketSetup socket)
    {
        Reaction? first = null;
        foreach (var reaction in socket.Reactions ?? [])
        {
            if (reaction == null)
                continue;
            if (reaction.Bone == socket.Bone)
                return reaction;
            first ??= reaction;
        }

        return first;
    }
}
