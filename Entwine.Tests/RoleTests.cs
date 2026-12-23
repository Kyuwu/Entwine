using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> What a player does (Just touch, Giver, Receiver, Both) over the parts: the one rule, the wish kept under it, the step from setups before roles, and what goes to pairs old and new. </summary>
internal static class RoleTests
{
    private static readonly PlayRole[] Roles = [PlayRole.Unset, PlayRole.Touch, PlayRole.Give, PlayRole.Receive, PlayRole.Both];

    public static void Run(T t)
    {
        Defaults(t);
        Rule(t);
        WishKept(t);
        PenisAndOral(t);
        Switches(t);
        Presets(t);
        Migration(t);
        PickBringsBack(t);
        Guess(t);
        Lines(t);
        ToPairs(t);
        OldReaders(t);
        Saved(t);
        OnlyTemplatesWrite(t);
        Most(t);
    }

    /// <summary> How many plugs fit: four of the user's own, with the ready-made ones on top. </summary>
    private static void Most(T t)
    {
        PlugSetup Own(int n) => new() { Name = $"Own {n}", Bones = $"own_{n}_a, own_{n}_b" };
        var setup = CharacterSetup.CreateDefault("Someone");
        setup.Plugs = [Own(0), PartTemplates.NewPlug(PartTemplates.Plug), Own(1), Own(2), Own(3), PartTemplates.NewPlug(PartTemplates.Tongue)];
        setup.Sanitize();
        t.Check("most plugs: four own ones and the ready-made ones all stay", setup.Plugs!.Count == 6 && PartTemplates.OwnPlugs(setup.Plugs) == 4);

        setup.Plugs.Add(Own(4));
        setup.Sanitize();
        t.Check("most plugs: a fifth own one does not", setup.Plugs!.Count == 6 && setup.Plugs.TrueForAll(p => p.Name != "Own 4"));

        // Someone else's setup may hold the same ready-made one many times.
        for (var n = 0; n < 50; n++)
            setup.Plugs.Add(PartTemplates.NewPlug(PartTemplates.Tongue));
        setup.Sanitize();
        t.Check("most plugs: nor do more of the same ready-made one", setup.Plugs!.Count == 6);
    }

    /// <summary> A setup with every ready-made part and one of the user's own of each kind, all switched on. </summary>
    private static CharacterSetup Full()
    {
        var setup = CharacterSetup.CreateOpen("Someone");
        PartTemplates.Apply(setup, SetupPreset.Everything);
        setup.Plugs!.Add(new PlugSetup { Name = "Tail", Bones = "n_sippo_a, n_sippo_b" });
        setup.Sockets!.Add(PartTemplates.SocketOn("j_te_l", "Left hand grip"));
        setup.Role = PlayRole.Unset;
        PartTemplates.ApplyRole(setup);
        return setup;
    }

    private static PlugSetup Plug(CharacterSetup setup, string id) => setup.Plugs!.First(p => p.Template == id);

    private static SocketSetup Socket(CharacterSetup setup, string id) => setup.Sockets!.First(s => s.Template == id);

    private static PlugSetup OwnPlug(CharacterSetup setup) => setup.Plugs!.First(p => p.Template.Length == 0);

    private static SocketSetup OwnSocket(CharacterSetup setup) => setup.Sockets!.First(s => s.Template.Length == 0);

    private static void Defaults(T t)
    {
        var setup = CharacterSetup.CreateOpen("Someone");
        setup.Sanitize();
        t.Check("role defaults: a new setup has no role yet and works as Both", setup.Role == PlayRole.Unset && PlayRoles.Effective(setup.Role) == PlayRole.Both && !setup.RoleGuessed);
        t.Check("role defaults: penis, vagina and anus on, as before",
            PartTemplates.IsOn(setup, PartTemplates.Plug) && PartTemplates.IsOn(setup, PartTemplates.Vagina) && PartTemplates.IsOn(setup, PartTemplates.Anus));
        t.Check("role defaults: \"Penis in my mouth\" and \"My tongue in them\" start on",
            PartTemplates.MouthTakes(setup) && PartTemplates.TongueGives(setup) && PartTemplates.IsOn(setup, PartTemplates.Mouth) && PartTemplates.IsOn(setup, PartTemplates.Tongue));
        t.Check("role defaults: hugs are on in a new setup, like holding hands", setup.Hugs && setup.Holding);
        t.Check("role defaults: no part keeps a wish apart from what is on", setup.Plugs!.All(p => p.Wanted == null) && setup.Sockets!.All(s => s.Wanted == null));
    }

    private static void Rule(T t)
    {
        foreach (var role in Roles)
        {
            var setup = Full();
            PartTemplates.SetRole(setup, role);
            var gives = role is PlayRole.Give or PlayRole.Both or PlayRole.Unset;
            var takes = role is PlayRole.Receive or PlayRole.Both or PlayRole.Unset;
            t.Check($"role {role}: the penis and a plug of the user's own are {(gives ? "on" : "off")}",
                Plug(setup, PartTemplates.Plug).Enabled == gives && OwnPlug(setup).Enabled == gives);
            t.Check($"role {role}: vagina, anus and a socket of the user's own are {(takes ? "on" : "off")}",
                Socket(setup, PartTemplates.Vagina).Enabled == takes && Socket(setup, PartTemplates.Anus).Enabled == takes && OwnSocket(setup).Enabled == takes);
            t.Check($"role {role}: mouth and tongue are {(takes ? "on" : "off")}, as they go with receiving",
                Socket(setup, PartTemplates.Mouth).Enabled == takes && Plug(setup, PartTemplates.Tongue).Enabled == takes);
            t.Check($"role {role}: hands are left alone", setup.Hands!.All(h => h.Enabled));
            t.Check($"role {role}: every part is still wanted", setup.Plugs!.Where(p => p.Template != PartTemplates.SoftPlug).All(PartTemplates.IsWanted) && setup.Sockets!.All(PartTemplates.IsWanted));
            t.Check($"role {role}: a wish is kept apart only where the role leaves the part out",
                setup.Plugs!.All(p => p.Wanted == (p.Enabled || !PartTemplates.IsWanted(p) ? null : true)) && setup.Sockets!.All(s => s.Wanted == (s.Enabled || !PartTemplates.IsWanted(s) ? null : true)));

            var before = Snapshot(setup);
            PartTemplates.ApplyRole(setup);
            setup.Sanitize();
            t.Check($"role {role}: applying the rule again changes nothing", Snapshot(setup) == before);
        }
    }

    private static void WishKept(T t)
    {
        var setup = Full();
        PartTemplates.SetRole(setup, PlayRole.Give);
        PartTemplates.Set(setup, PartTemplates.Anus, false);
        t.Check("wish: switching the anus off while only giving is kept", !PartTemplates.IsWanted(setup, PartTemplates.Anus) && PartTemplates.IsWanted(setup, PartTemplates.Vagina));
        PartTemplates.SetRole(setup, PlayRole.Both);
        t.Check("wish: back to Both, the vagina comes back and the anus stays off",
            PartTemplates.IsOn(setup, PartTemplates.Vagina) && !PartTemplates.IsOn(setup, PartTemplates.Anus) && PartTemplates.IsOn(setup, PartTemplates.Plug));
        PartTemplates.SetRole(setup, PlayRole.Touch);
        t.Check("wish: Just touch turns every plug and socket off", setup.Plugs!.All(p => !p.Enabled) && setup.Sockets!.All(s => !s.Enabled));
        PartTemplates.Set(setup, PartTemplates.Anus, true);
        t.Check("wish: switching on under Just touch is kept but not used", !PartTemplates.IsOn(setup, PartTemplates.Anus) && PartTemplates.IsWanted(setup, PartTemplates.Anus));
        PartTemplates.SetRole(setup, PlayRole.Receive);
        t.Check("wish: Receiver then uses it", PartTemplates.IsOn(setup, PartTemplates.Anus) && PartTemplates.IsOn(setup, PartTemplates.Vagina) && !PartTemplates.IsOn(setup, PartTemplates.Plug));

        var role = Full();
        role.Role = PlayRole.Give;
        role.RoleGuessed = true;
        PartTemplates.SetRole(role, PlayRole.Receive);
        t.Check("wish: picking a role clears the one-time line", role.Role == PlayRole.Receive && !role.RoleGuessed);
    }

    private static void PenisAndOral(T t)
    {
        var setup = Full();
        t.Check("penis: hard to begin with", !PartTemplates.SoftPenis(setup) && PartTemplates.IsOn(setup, PartTemplates.Plug) && !PartTemplates.IsOn(setup, PartTemplates.SoftPlug));
        PartTemplates.SetSoftPenis(setup, true);
        t.Check("penis: Soft puts the soft one on and the hard one off", PartTemplates.SoftPenis(setup) && PartTemplates.IsOn(setup, PartTemplates.SoftPlug) && !PartTemplates.IsOn(setup, PartTemplates.Plug));
        PartTemplates.SetRole(setup, PlayRole.Receive);
        PartTemplates.SetSoftPenis(setup, false);
        t.Check("penis: Hard while only receiving is picked but not used",
            !PartTemplates.SoftPenis(setup) && PartTemplates.IsWanted(setup, PartTemplates.Plug) && !PartTemplates.IsWanted(setup, PartTemplates.SoftPlug) && !PartTemplates.IsOn(setup, PartTemplates.Plug));
        PartTemplates.SetRole(setup, PlayRole.Both);
        t.Check("penis: and comes on with Both", PartTemplates.IsOn(setup, PartTemplates.Plug) && !PartTemplates.IsOn(setup, PartTemplates.SoftPlug));

        var oral = WithoutOral(CharacterSetup.CreateOpen("Someone"));
        PartTemplates.SetMouthTakes(oral, true);
        t.Check("oral: Penis in my mouth makes the mouth and switches it on", PartTemplates.MouthTakes(oral) && PartTemplates.IsOn(oral, PartTemplates.Mouth) && !PartTemplates.TongueGives(oral));
        PartTemplates.SetTongueGives(oral, true);
        PartTemplates.SetRole(oral, PlayRole.Give);
        t.Check("oral: both off in Giver, still picked", !PartTemplates.IsOn(oral, PartTemplates.Mouth) && !PartTemplates.IsOn(oral, PartTemplates.Tongue) && PartTemplates.MouthTakes(oral) && PartTemplates.TongueGives(oral));
        PartTemplates.Switch(oral, PartTemplates.Tongue, true);
        t.Check("oral: the tongue switched on in Giver widens to Both", oral.Role == PlayRole.Both && PartTemplates.IsOn(oral, PartTemplates.Tongue) && PartTemplates.IsOn(oral, PartTemplates.Mouth));
        PartTemplates.SetRole(oral, PlayRole.Touch);
        t.Check("oral: both off with Just touch, still picked", !PartTemplates.IsOn(oral, PartTemplates.Mouth) && !PartTemplates.IsOn(oral, PartTemplates.Tongue) && PartTemplates.MouthTakes(oral) && PartTemplates.TongueGives(oral));
        PartTemplates.SetMouthTakes(oral, false);
        PartTemplates.SetRole(oral, PlayRole.Receive);
        t.Check("oral: one switched off stays off", !PartTemplates.IsOn(oral, PartTemplates.Mouth) && PartTemplates.IsOn(oral, PartTemplates.Tongue));
    }

    private static void Switches(T t)
    {
        var setup = Full();
        PartTemplates.SetRole(setup, PlayRole.Give);
        PartTemplates.Switch(setup, PartTemplates.Vagina, false);
        PartTemplates.Switch(setup, PartTemplates.Anus, false);
        PartTemplates.Switch(setup, PartTemplates.Vagina, true);
        t.Check("switch: a part's own switch on while giving widens to Both, and only that part comes on",
            setup.Role == PlayRole.Both && PartTemplates.IsOn(setup, PartTemplates.Vagina) && !PartTemplates.IsOn(setup, PartTemplates.Anus) && PartTemplates.IsOn(setup, PartTemplates.Plug));
        PartTemplates.Switch(setup, PartTemplates.Vagina, false);
        t.Check("switch: switching off never changes the role", setup.Role == PlayRole.Both && !PartTemplates.IsOn(setup, PartTemplates.Vagina));

        var touch = CharacterSetup.CreateOpen("Someone");
        PartTemplates.Apply(touch, SetupPreset.HandsOnly);
        PartTemplates.Switch(touch, PartTemplates.Plug, true);
        t.Check("switch: the penis on from Just touch gives, and nothing else comes on",
            touch.Role == PlayRole.Give && PartTemplates.IsOn(touch, PartTemplates.Plug) && !PartTemplates.IsOn(touch, PartTemplates.Vagina) && !PartTemplates.IsOn(touch, PartTemplates.Anus));
        var mouth = CharacterSetup.CreateOpen("Someone");
        PartTemplates.Apply(mouth, SetupPreset.HandsOnly);
        PartTemplates.Switch(mouth, PartTemplates.Mouth, true);
        t.Check("switch: the mouth on from Just touch receives", mouth.Role == PlayRole.Receive && PartTemplates.IsOn(mouth, PartTemplates.Mouth) && !PartTemplates.IsOn(mouth, PartTemplates.Vagina));

        var own = Full();
        PartTemplates.SetRole(own, PlayRole.Receive);
        var tail = OwnPlug(own);
        PartTemplates.Switch(own, tail, false);
        PartTemplates.Switch(own, tail, true);
        t.Check("switch: a plug of the user's own on while receiving widens to Both", own.Role == PlayRole.Both && tail.Enabled);
        var hand = own.Hands![0];
        PartTemplates.Switch(own, hand, false);
        t.Check("switch: a hand switches without touching the role", !hand.Enabled && own.Role == PlayRole.Both);
        PartTemplates.SetOn(hand, true);
        t.Check("switch: and back on", hand.Enabled);
    }

    private static void Presets(T t)
    {
        var setup = Full();
        PartTemplates.Apply(setup, SetupPreset.HandsOnly);
        t.Check("presets: Hands only is Just touch with every plug and socket off, hands on",
            setup.Role == PlayRole.Touch && setup.Plugs!.All(p => !PartTemplates.IsWanted(p)) && setup.Sockets!.All(s => !PartTemplates.IsWanted(s)) && setup.Hands!.All(h => h.Enabled));
        PartTemplates.Apply(setup, SetupPreset.Nothing);
        t.Check("presets: Nothing is Just touch, hands and hugs off too", setup.Role == PlayRole.Touch && setup.Hands!.All(h => !h.Enabled) && !setup.Hugs);
        PartTemplates.Apply(setup, SetupPreset.Everything);
        t.Check("presets: Everything is Both with every part on", setup.Role == PlayRole.Both
            && PartTemplates.All.All(p => PartTemplates.IsOn(setup, p.Id) == (p.Id != PartTemplates.SoftPlug)));
    }

    /// <summary> Setups from before roles: the role their parts add up to, and every part in use as it was. </summary>
    private static void Migration(T t)
    {
        (string Name, Action<CharacterSetup> Make, PlayRole Role)[] rows =
        [
            ("penis, vagina and anus", _ => { }, PlayRole.Both),
            ("penis and anus", s => PartTemplates.Set(s, PartTemplates.Vagina, false), PlayRole.Both),
            ("penis only", s => { PartTemplates.Set(s, PartTemplates.Vagina, false); PartTemplates.Set(s, PartTemplates.Anus, false); }, PlayRole.Give),
            ("vagina and anus", s => PartTemplates.Set(s, PartTemplates.Plug, false), PlayRole.Receive),
            ("a soft penis and a tongue", s => { PartTemplates.Set(s, PartTemplates.SoftPlug, true); PartTemplates.Set(s, PartTemplates.Tongue, true); PartTemplates.Set(s, PartTemplates.Vagina, false); PartTemplates.Set(s, PartTemplates.Anus, false); }, PlayRole.Both),
            ("the mouth only", s => { PartTemplates.Apply(s, SetupPreset.HandsOnly); PartTemplates.Set(s, PartTemplates.Mouth, true); }, PlayRole.Receive),
            ("the mouth and the tongue", s => { PartTemplates.Apply(s, SetupPreset.HandsOnly); PartTemplates.Set(s, PartTemplates.Mouth, true); PartTemplates.Set(s, PartTemplates.Tongue, true); }, PlayRole.Receive),
            ("the tongue only", s => { PartTemplates.Apply(s, SetupPreset.HandsOnly); PartTemplates.Set(s, PartTemplates.Tongue, true); }, PlayRole.Receive),
            ("hands only", s => PartTemplates.Apply(s, SetupPreset.HandsOnly), PlayRole.Touch),
            ("nothing at all", s => PartTemplates.Apply(s, SetupPreset.Nothing), PlayRole.Touch),
            ("a vagina and a plug of the user's own", s => { PartTemplates.Set(s, PartTemplates.Plug, false); PartTemplates.Set(s, PartTemplates.Anus, false); s.Plugs!.Add(new PlugSetup { Name = "Toy", Bones = "a, b" }); }, PlayRole.Both),
            ("a socket of the user's own only", s => { PartTemplates.Apply(s, SetupPreset.HandsOnly); s.Sockets!.Add(PartTemplates.SocketOn("j_te_l", "Grip")); }, PlayRole.Receive),
        ];

        foreach (var (name, make, role) in rows)
        {
            var setup = Old(make);
            var before = Snapshot(setup);
            PlayRoles.Migrate(setup, companion: false);
            t.Check($"migration: {name} becomes {role}", setup.Role == role);
            t.Check($"migration: {name}: every part in use as before", Snapshot(setup) == before);
            t.Check($"migration: {name}: the player is asked about it once", setup.RoleGuessed);

            // Existing companions stay as saved: only new setups start with the mouth and the tongue on, so kneeling emotes do not link to the mouth after the update.
            var companion = Old(make);
            var companionBefore = Snapshot(companion);
            var (mouthBefore, tongueBefore) = (PartTemplates.MouthTakes(companion), PartTemplates.TongueGives(companion));
            PlayRoles.Migrate(companion, companion: true);
            t.Check($"migration: {name}: a companion keeps every part as saved, and gets no oral choice it did not have",
                companion.Role == role && Snapshot(companion) == companionBefore && PartTemplates.MouthTakes(companion) == mouthBefore && PartTemplates.TongueGives(companion) == tongueBefore && !companion.RoleGuessed);
        }

        var mouthOff = Old(s => { PartTemplates.Set(s, PartTemplates.Mouth, true); PartTemplates.Set(s, PartTemplates.Mouth, false); });
        PlayRoles.Migrate(mouthOff, companion: true);
        t.Check("migration: a companion with the mouth there but off keeps it off, and gets no tongue",
            !PartTemplates.MouthTakes(mouthOff) && !PartTemplates.IsOn(mouthOff, PartTemplates.Mouth) && mouthOff.Sockets!.Count(PartTemplates.IsOral) == 1
            && !PartTemplates.TongueGives(mouthOff) && !PartTemplates.IsOn(mouthOff, PartTemplates.Tongue));

        var tongueOff = Old(s => { PartTemplates.Set(s, PartTemplates.Tongue, true); PartTemplates.Set(s, PartTemplates.Tongue, false); });
        PlayRoles.Migrate(tongueOff, companion: true);
        t.Check("migration: a companion with the tongue there but off keeps it off, and gets no mouth",
            !PartTemplates.TongueGives(tongueOff) && !PartTemplates.IsOn(tongueOff, PartTemplates.Tongue) && tongueOff.Plugs!.Count(PartTemplates.IsOral) == 1
            && !PartTemplates.MouthTakes(tongueOff) && !PartTemplates.IsOn(tongueOff, PartTemplates.Mouth));

        var done = Old(_ => { });
        PlayRoles.Migrate(done, companion: false);
        PartTemplates.SetRole(done, PlayRole.Receive);
        PlayRoles.Migrate(done, companion: false);
        t.Check("migration: runs once: a role already there is kept", done.Role == PlayRole.Receive && !done.RoleGuessed);

        var random = new Random(15);
        var same = 0;
        const int tries = 300;
        for (var i = 0; i < tries; i++)
        {
            var setup = Old(s =>
            {
                foreach (var id in new[] { PartTemplates.Plug, PartTemplates.SoftPlug, PartTemplates.Vagina, PartTemplates.Anus, PartTemplates.Mouth, PartTemplates.Tongue })
                    PartTemplates.Set(s, id, random.Next(2) == 0);
                if (random.Next(3) == 0)
                    s.Plugs!.Add(new PlugSetup { Name = "Own", Bones = "a, b", Enabled = random.Next(2) == 0 });
                if (random.Next(3) == 0)
                    s.Sockets!.Add(new SocketSetup { Name = "Own", Bone = "c", Enabled = random.Next(2) == 0 });
            });
            var before = Snapshot(setup);
            PlayRoles.Migrate(setup, companion: false);
            setup.Sanitize();
            if (Snapshot(setup) == before && setup.Role == PlayRoles.FromParts(setup))
                same++;
        }

        t.Check($"migration: {same} of {tries} made-up setups use every part as before and keep the role their parts add up to", same == tries);
    }

    /// <summary> Hands only and Nothing from before roles: picking a role after the update brings the parts back; a pick on Body switches on what the body has when nothing of that kind is on. </summary>
    private static void PickBringsBack(T t)
    {
        var handsOnly = Old(s => PartTemplates.Apply(s, SetupPreset.HandsOnly));
        PlayRoles.Migrate(handsOnly, companion: false);
        t.Check("role pick: Hands only from before stays Just touch, every plug and socket still off for older Entwine",
            handsOnly.Role == PlayRole.Touch && handsOnly.Plugs!.All(p => !p.Enabled) && handsOnly.Sockets!.All(s => !s.Enabled));
        PartTemplates.SetRole(handsOnly, PlayRole.Give);
        t.Check("role pick: ...then Giver: the penis is on, the mouth and the tongue stay off",
            PartTemplates.IsOn(handsOnly, PartTemplates.Plug) && !PartTemplates.IsOn(handsOnly, PartTemplates.Mouth) && !PartTemplates.IsOn(handsOnly, PartTemplates.Tongue)
            && !PartTemplates.IsOn(handsOnly, PartTemplates.Vagina));

        var nothing = Old(s => PartTemplates.Apply(s, SetupPreset.Nothing));
        PlayRoles.Migrate(nothing, companion: false);
        PartTemplates.SetRole(nothing, PlayRole.Receive);
        t.Check("role pick: Nothing from before, then Receiver: vagina and anus are on",
            PartTemplates.IsOn(nothing, PartTemplates.Vagina) && PartTemplates.IsOn(nothing, PartTemplates.Anus) && !PartTemplates.IsOn(nothing, PartTemplates.Plug));

        var full = BodyHas.From(Bones(), false, false);
        var allOff = CharacterSetup.CreateOpen("Someone");
        allOff.Sanitize();
        foreach (var id in new[] { PartTemplates.Plug, PartTemplates.Vagina, PartTemplates.Anus })
            PartTemplates.Set(allOff, id, false);
        PartTemplates.SetRole(allOff, PlayRole.Touch);
        PlayRoles.Pick(allOff, PlayRole.Give, full);
        t.Check("role pick: Giver on Body with nothing to give switched on: the penis goes on", allOff.Role == PlayRole.Give && PartTemplates.IsOn(allOff, PartTemplates.Plug));
        PlayRoles.Pick(allOff, PlayRole.Both, BodyHas.From(Bones("iv_omanko"), false, false));
        t.Check("role pick: ...then Both on a body with no vagina: only the anus goes on",
            PartTemplates.IsOn(allOff, PartTemplates.Anus) && !PartTemplates.IsWanted(allOff, PartTemplates.Vagina));

        var noParts = CharacterSetup.CreateOpen("Someone");
        noParts.Sanitize();
        noParts.Plugs = noParts.Plugs!.Where(p => p.Template != PartTemplates.Plug).ToList();
        PlayRoles.Pick(noParts, PlayRole.Give, BodyHas.Unknown);
        t.Check("role pick: a setup without the penis at all gets it, on", PartTemplates.IsOn(noParts, PartTemplates.Plug));

        var softPicked = CharacterSetup.CreateOpen("Someone");
        softPicked.Sanitize();
        PartTemplates.SetSoftPenis(softPicked, true);
        PartTemplates.SetRole(softPicked, PlayRole.Receive);
        PlayRoles.Pick(softPicked, PlayRole.Give, full);
        t.Check("role pick: a soft penis picked by hand is kept", PartTemplates.SoftPenis(softPicked));

        var vaginaOff = CharacterSetup.CreateOpen("Someone");
        vaginaOff.Sanitize();
        PartTemplates.Set(vaginaOff, PartTemplates.Vagina, false);
        PartTemplates.SetRole(vaginaOff, PlayRole.Give);
        PlayRoles.Pick(vaginaOff, PlayRole.Both, full);
        t.Check("role pick: a hole switched off by hand stays off while another one is on", !PartTemplates.IsWanted(vaginaOff, PartTemplates.Vagina) && PartTemplates.IsOn(vaginaOff, PartTemplates.Anus));
    }

    /// <summary> With the mouth and the tongue taken out again, as setups were before both started on. </summary>
    private static CharacterSetup WithoutOral(CharacterSetup setup)
    {
        setup.Plugs!.RemoveAll(PartTemplates.IsOral);
        setup.Sockets!.RemoveAll(PartTemplates.IsOral);
        return setup;
    }

    /// <summary> A setup as an Entwine from before roles saved it: no role, every switch written straight onto its parts. </summary>
    private static CharacterSetup Old(Action<CharacterSetup> make)
    {
        var setup = WithoutOral(CharacterSetup.CreateOpen("Someone"));
        make(setup);
        setup.Role = PlayRole.Unset;
        setup.RoleGuessed = false;
        foreach (var plug in setup.Plugs!)
            (plug.Enabled, plug.Wanted) = (PartTemplates.IsWanted(plug), null);
        foreach (var socket in setup.Sockets!)
            (socket.Enabled, socket.Wanted) = (PartTemplates.IsWanted(socket), null);
        setup.Sanitize();
        return setup;
    }

    private static string Snapshot(CharacterSetup setup)
        => string.Join(",", setup.Plugs!.Select(p => $"{p.Name}:{p.Enabled}")) + "|" + string.Join(",", setup.Sockets!.Select(s => $"{s.Name}:{s.Enabled}"))
           + "|" + string.Join(",", setup.Hands!.Select(h => h.Enabled));

    private static readonly string[] Ivcs =
    [
        "iv_ochinko_a", "iv_ochinko_b", "iv_funyachin_phy_a", "iv_funyachin_phy_b", "iv_omanko", "iv_koumon", "j_f_bero_01", "j_f_bero_02", "j_f_bero_03",
    ];

    private static HashSet<string> Bones(params string[] leftOut) => new(Ivcs.Where(b => !leftOut.Contains(b)).Append("j_kosi"));

    private static void Guess(T t)
    {
        var setup = CharacterSetup.CreateOpen("Someone");
        var penis = new[] { "iv_ochinko_a", "iv_ochinko_b" };
        var soft = new[] { "iv_funyachin_phy_a", "iv_funyachin_phy_b" };

        (string Name, BodyHas Body, PlayRole? Role, bool Mouth)[] rows =
        [
            ("a shown penis and a vagina", BodyHas.From(Bones(), false, false), PlayRole.Both, false),
            ("a penis not measured yet counts as shown", BodyHas.From(Bones(), null, false), PlayRole.Both, false),
            ("a shown penis, an anus and no vagina", BodyHas.From(Bones("iv_omanko"), false, false), PlayRole.Give, false),
            ("a shown penis only", BodyHas.From(Bones("iv_omanko", "iv_koumon"), false, false), PlayRole.Give, false),
            ("the penis bones but no penis shown, and a vagina", BodyHas.From(Bones(), true, false), PlayRole.Receive, false),
            ("an anus only", BodyHas.From(Bones([.. penis, .. soft, "iv_omanko"]), null, false), PlayRole.Receive, false),
            ("no IVCS bones", BodyHas.From(Bones([.. penis, .. soft, "iv_omanko", "iv_koumon"]), null, false), PlayRole.Receive, true),
            ("a Lalafell", BodyHas.From(Bones(), false, true), null, false),
            ("a body that could not be read", BodyHas.Unknown, null, false),
        ];

        foreach (var (name, body, role, mouth) in rows)
        {
            var guess = PlayRoles.Guess(body, setup);
            t.Check($"guess: {name}: {(role?.ToString() ?? "no guess")}{(mouth ? ", with the mouth" : "")}", guess?.Role == role && (guess?.MouthOn ?? false) == mouth);
        }

        var toy = CharacterSetup.CreateOpen("Someone");
        toy.Plugs!.Add(new PlugSetup { Name = "Strap-on", Bones = "j_toy_a, j_toy_b" });
        t.Check("guess: a vagina and a strap-on from a mod is Both", PlayRoles.Guess(BodyHas.From(Bones(), true, false), toy)?.Role == PlayRole.Both);
        var grip = CharacterSetup.CreateOpen("Someone");
        grip.Sockets!.Add(PartTemplates.SocketOn("j_te_l", "Grip"));
        t.Check("guess: a shown penis and a socket from a mod is Both", PlayRoles.Guess(BodyHas.From(Bones("iv_omanko"), false, false), grip)?.Role == PlayRole.Both);

        var hidden = BodyHas.From(Bones(), true, false);
        t.Check("body: the penis bones with no penis shown are told apart", !hidden.Penis && hidden.PenisHidden && hidden.BothPenises && hidden.Vagina && hidden.Anus);
        t.Check("body: a penis not measured yet is said to be unknown", BodyHas.From(Bones(), null, false) is { Penis: true, PenisUnknown: true });

        var before = Snapshot(setup);
        PlayRoles.Guess(BodyHas.From(Bones(penis), null, false), setup);
        t.Check("guess: guessing never switches a part or sets the role", Snapshot(setup) == before && setup.Role == PlayRole.Unset);

        var chosen = CharacterSetup.CreateOpen("Someone");
        chosen.RoleGuessed = true;
        var bare = PlayRoles.Guess(BodyHas.From(new HashSet<string> { "j_kosi" }, null, false), chosen)!.Value;
        PlayRoles.Choose(chosen, bare.Role, bare.MouthOn);
        t.Check("guess: one press takes it, with the mouth for a body with nothing else",
            chosen.Role == PlayRole.Receive && !chosen.RoleGuessed && PartTemplates.IsOn(chosen, PartTemplates.Mouth) && !PartTemplates.IsOn(chosen, PartTemplates.Plug));
    }

    /// <summary> The grey line under the role on Body: what each role means for this body, naming only what it has and what is switched on. </summary>
    private static void Lines(T t)
    {
        var penis = new[] { "iv_ochinko_a", "iv_ochinko_b" };
        var soft = new[] { "iv_funyachin_phy_a", "iv_funyachin_phy_b" };
        var full = BodyHas.From(Bones(), false, false);
        var setup = CharacterSetup.CreateOpen("Someone");
        setup.Sanitize();

        (string Name, PlayRole Role, BodyHas Body, string Line)[] rows =
        [
            ("Just touch", PlayRole.Touch, full, "Hands, hugs and petting. Nothing goes in."),
            ("Giver", PlayRole.Give, full, "You go into others with your penis."),
            ("Receiver", PlayRole.Receive, full, "Others go into your vagina, anus and mouth."),
            ("Both", PlayRole.Both, full, "You go into others with your penis, and others go into your vagina, anus and mouth."),
            ("not chosen yet works as Both", PlayRole.Unset, full, "You go into others with your penis, and others go into your vagina, anus and mouth."),
            ("Receiver, a body with only an anus", PlayRole.Receive, BodyHas.From(Bones([.. penis, .. soft, "iv_omanko"]), null, false), "Others go into your anus and mouth."),
            ("Both, a body with a penis and an anus", PlayRole.Both, BodyHas.From(Bones("iv_omanko"), false, false), "You go into others with your penis, and others go into your anus and mouth."),
            ("a body that could not be read names everything", PlayRole.Both, BodyHas.Unknown, "You go into others with your penis, and others go into your vagina, anus and mouth."),
        ];

        foreach (var (name, role, body, line) in rows)
        {
            var said = PlayRoles.Says(role, body, setup);
            t.Check($"role line: {name}: \"{said}\"", said == line);
        }

        var none = BodyHas.From(Bones([.. penis, .. soft, "iv_omanko", "iv_koumon"]), null, false);
        var bare = WithoutOral(CharacterSetup.CreateOpen("Someone"));
        bare.Sanitize();
        t.Check("role line: Giver on a body with no IVCS bones and no tongue has nothing to give with, and says so", !PlayRoles.CanGive(none, bare) && PlayRoles.Says(PlayRole.Give, none, bare) == "Nothing goes into others yet.");
        t.Check("role line: Receiver on it with nothing ticked has nothing to take in, and says so, for others too",
            !PlayRoles.CanReceive(none, bare) && PlayRoles.Says(PlayRole.Receive, none, bare) == "Nothing can go into you yet." && PlayRoles.Says(PlayRole.Receive, none, bare, mine: false) == "Nothing can go into it yet.");
        var penisOnly = BodyHas.From(Bones("iv_omanko", "iv_koumon"), false, false);
        t.Check("role line: Both on a body with only a penis names the mouth, on in a new setup",
            PlayRoles.Says(PlayRole.Both, penisOnly, setup) == "You go into others with your penis, and others go into your mouth.");
        WithoutOral(setup);
        t.Check($"role line: ...and with the mouth off says it is the same as Giver (\"{PlayRoles.Says(PlayRole.Both, penisOnly, setup)}\")",
            PlayRoles.Says(PlayRole.Both, penisOnly, setup) == "You go into others with your penis. This body has no vagina or anus, so it is the same as Giver.");
        PartTemplates.SetTongueGives(bare, true);
        PartTemplates.SetMouthTakes(bare, true);
        t.Check("role line: ...also with My tongue in them ticked, as that goes with receiving", !PlayRoles.CanGive(none, bare) && PlayRoles.Says(PlayRole.Give, none, bare) == "Nothing goes into others yet.");
        t.Check("role line: Receiver on it, with Penis in my mouth ticked, the mouth", PlayRoles.Says(PlayRole.Receive, none, bare) == "Others go into your mouth.");

        var noAnus = CharacterSetup.CreateOpen("Someone");
        noAnus.Sanitize();
        PartTemplates.Set(noAnus, PartTemplates.Anus, false);
        t.Check("role line: a hole switched off under Fine-tune is not named", PlayRoles.Says(PlayRole.Receive, full, noAnus) == "Others go into your vagina and mouth.");

        var toy = CharacterSetup.CreateOpen("Someone");
        toy.Sanitize();
        toy.Plugs!.Add(new PlugSetup { Name = "Strap-on", Bones = "j_toy_a, j_toy_b" });
        t.Check("role line: a part from a mod is named after the penis", PlayRoles.Says(PlayRole.Give, full, toy) == "You go into others with your penis, or a part from a mod.");
        PartTemplates.Set(toy, PartTemplates.Plug, false);
        t.Check("role line: ...and alone once the penis is off", PlayRoles.Says(PlayRole.Give, full, toy) == "You go into others with a part from a mod.");

        var softOnly = WithoutOral(CharacterSetup.CreateOpen("Someone"));
        softOnly.Sanitize();
        PartTemplates.SetSoftPenis(softOnly, true);
        t.Check("role line: a soft penis goes in nowhere: Giver with only it has nothing to give with",
            !PlayRoles.CanGive(full, softOnly) && PlayRoles.Says(PlayRole.Give, full, softOnly) == "Nothing goes into others yet.");
        PartTemplates.SetSoftPenis(softOnly, false);
        t.Check("role line: ...and Hard again, the penis", PlayRoles.Says(PlayRole.Give, full, softOnly) == "You go into others with your penis.");

        t.Check("role names: as the window shows them", PlayRoles.Name(PlayRole.Touch) == "Just touch" && PlayRoles.Name(PlayRole.Give) == "Giver"
            && PlayRoles.Name(PlayRole.Receive) == "Receiver" && PlayRoles.Name(PlayRole.Both) == "Both" && PlayRoles.Name(PlayRole.Unset) == "Both");
    }

    private static void ToPairs(T t)
    {
        foreach (var role in Roles)
        {
            foreach (var adult in new[] { true, false })
            {
                foreach (var small in new[] { false, true })
                {
                    var setup = Full();
                    PartTemplates.SetRole(setup, role);
                    // A Lalafell body goes out as without adult content, as the plugin sends it (Deformer.SetupForPairs).
                    var sent = ShareCode.Trimmed(setup, adult && !small);
                    var said = adult && !small ? role : PlayRole.Unset;
                    var name = $"to pairs: {role}, adult content {(adult ? "on" : "off")}{(small ? ", a Lalafell" : "")}";
                    t.Check($"{name}: the role goes {(said == PlayRole.Unset ? "not at all" : "along")}", sent.Role == said);
                    t.Check($"{name}: only parts in use go", sent.Plugs!.All(p => p.Enabled && p.Wanted == null) && sent.Sockets!.All(s => s.Enabled && s.Wanted == null)
                        && sent.Plugs!.Count == (adult && !small ? setup.Plugs!.Count(p => p.Enabled) : 0) && sent.Sockets!.Count == (adult && !small ? setup.Sockets!.Count(s => s.Enabled) : 0));

                    var code = ShareCode.EncodeForPairs(setup, adult && !small);
                    var json = JsonNode.Parse(Unpacked(code))!.AsObject();
                    t.Check($"{name}: the code has a Role field only with a role to say", json.ContainsKey("Role") == (said != PlayRole.Unset));
                    t.Check($"{name}: nothing that stays home goes in the code", !json.ContainsKey("RoleGuessed") && !Unpacked(code).Contains("Wanted"));
                    // With no role chosen the parts say it: here every part is on, so Both.
                    var seen = !adult || small ? PlayRole.Unset : role == PlayRole.Unset ? PlayRole.Both : role;
                    t.Check($"{name}: read back, the pair is seen as {(seen == PlayRole.Unset ? "nothing said" : seen.ToString())}",
                        ShareCode.TryDecode(code, out var back, out _) && back.Role == said && PlayRoles.Seen(back) == seen);
                }
            }
        }

        var guessed = Full();
        guessed.RoleGuessed = true;
        t.Check("to pairs: the one-time line stays on this computer, also in a backup code", !Unpacked(ShareCode.Encode(guessed)).Contains("RoleGuessed"));
    }

    /// <summary> Codes between this Entwine and one from before roles, both ways. </summary>
    private static void OldReaders(T t)
    {
        var options = new JsonSerializerOptions { IncludeFields = true };
        foreach (var role in Roles)
        {
            var setup = Full();
            PartTemplates.SetRole(setup, role);
            var json = Unpacked(ShareCode.EncodeForPairs(setup));
            OldSetup? old = null;
            try
            {
                old = JsonSerializer.Deserialize<OldSetup>(json, options);
            }
            catch (JsonException)
            {
            }

            t.Check($"older Entwine: reads a {role} code without trouble", old != null);
            t.Check($"older Entwine: sees the same parts in use as this one does",
                old != null && old.Plugs!.Count == setup.Plugs!.Count(p => p.Enabled) && old.Sockets!.Count == setup.Sockets!.Count(s => s.Enabled)
                && old.Plugs.All(p => p.Enabled) && old.Sockets.All(s => s.Enabled) && old.Hands!.Count == 2 && old.Hugs);
        }

        // A code an older Entwine sends: no role, the parts in use only.
        var olderJson = JsonSerializer.Serialize(new OldSetup
        {
            Plugs = [new OldPart { Name = "Penis", Template = PartTemplates.Plug, Bones = "iv_ochinko_a, iv_ochinko_b" }],
            Sockets = [],
            Hands = [],
            Adult = true,
        }, options);
        t.Check("older Entwine: its code reads, with no role", ShareCode.TryDecode(Pack(olderJson), out var read, out _) && read.Role == PlayRole.Unset && read.Plugs!.Count == 1 && read.Plugs[0].Enabled);
        t.Check("older Entwine: a penis only is seen as giving", PlayRoles.Seen(read) == PlayRole.Give);
        (string Json, PlayRole Seen)[] seen =
        [
            ("{\"Adult\":true,\"Sockets\":[{\"Bone\":\"iv_omanko\"}]}", PlayRole.Receive),
            ("{\"Adult\":true,\"Plugs\":[{\"Bones\":\"iv_ochinko_a, iv_ochinko_b\"}],\"Sockets\":[{\"Bone\":\"iv_koumon\"}]}", PlayRole.Both),
            ("{\"Adult\":true,\"Plugs\":[],\"Sockets\":[]}", PlayRole.Touch),
            ("{\"Adult\":true,\"Sockets\":[{\"Bone\":\"j_f_bero_03\"}]}", PlayRole.Receive),
            ("{\"Adult\":false,\"Plugs\":[],\"Sockets\":[]}", PlayRole.Unset),
            ("{\"Adult\":true,\"Role\":3,\"Plugs\":[],\"Sockets\":[]}", PlayRole.Receive),
            ("{\"Adult\":true,\"Role\":77,\"Sockets\":[{\"Bone\":\"iv_omanko\"}]}", PlayRole.Receive),
        ];
        foreach (var (json, role) in seen)
            t.Check($"seen: {json} is {(role == PlayRole.Unset ? "nothing said" : role.ToString())}", ShareCode.TryDecode(Pack(json), out var back, out _) && PlayRoles.Seen(back) == role);
    }

    /// <summary> The saved settings: Dalamud writes them with Newtonsoft. </summary>
    private static void Saved(T t)
    {
        var setup = Full();
        PlayRoles.Migrate(setup, companion: false);
        PartTemplates.SetRole(setup, PlayRole.Give);
        setup.RoleGuessed = true;
        var text = Newtonsoft.Json.JsonConvert.SerializeObject(setup);
        var back = Newtonsoft.Json.JsonConvert.DeserializeObject<CharacterSetup>(text)!;
        back.Sanitize();
        t.Check("saved: the role, the one-time line and what the role leaves out are kept",
            back.Role == PlayRole.Give && back.RoleGuessed && PartTemplates.IsWanted(back, PartTemplates.Vagina) && !PartTemplates.IsOn(back, PartTemplates.Vagina) && PartTemplates.IsOn(back, PartTemplates.Plug));
        t.Check("saved: a part used as it is wanted writes no extra field", Regex.Matches(text, "\"Wanted\"").Count == back.Sockets!.Count(s => !s.Enabled && PartTemplates.IsWanted(s)) + back.Plugs!.Count(p => !p.Enabled && PartTemplates.IsWanted(p)));

        var older = Newtonsoft.Json.JsonConvert.DeserializeObject<CharacterSetup>("{\"Name\":\"Someone\",\"Hugs\":false,\"Plugs\":[{\"Bones\":\"iv_ochinko_a, iv_ochinko_b\",\"Enabled\":false}],\"Sockets\":[{\"Bone\":\"iv_omanko\",\"Enabled\":true}]}")!;
        older.Sanitize();
        t.Check("saved: settings from before roles read with no role and hugs as they were",
            older.Role == PlayRole.Unset && !older.Hugs && !older.Plugs![0].Enabled && older.Sockets![0].Enabled && older.Plugs[0].Wanted == null);
        PlayRoles.Migrate(older, companion: false);
        t.Check("saved: and become Receiver, the penis still off", older.Role == PlayRole.Receive && !older.Plugs![0].Enabled && older.Sockets![0].Enabled && older.RoleGuessed);
    }

    /// <summary> No part is switched anywhere but through PartTemplates, so the role is never passed by. </summary>
    private static void OnlyTemplatesWrite(T t)
    {
        var assembly = typeof(RoleTests).Assembly;
        var writes = new Regex(@"(\w+)\s*\.\s*Enabled\s*=(?![=>])");
        var found = new List<string>();
        var files = 0;
        foreach (var name in assembly.GetManifestResourceNames().Where(n => n.StartsWith("source/", StringComparison.Ordinal) && n.EndsWith(".cs", StringComparison.Ordinal)))
        {
            var file = name["source/".Length..].Replace('\\', '/');
            if (file == "Deform/Templates.cs")
                continue;

            files++;
            using var stream = assembly.GetManifestResourceStream(name)!;
            using var reader = new StreamReader(stream);
            var lineNo = 0;
            while (reader.ReadLine() is { } line)
            {
                lineNo++;
                foreach (Match match in writes.Matches(line))
                {
                    // The main switch, a toy's own switch and the places on the body are not parts a role governs.
                    if (match.Groups[1].Value is "Configuration" or "Config" or "setting" or "spot")
                        continue;
                    found.Add($"{file}:{lineNo}");
                }
            }
        }

        t.Check($"one rule: no plug, socket or hand is switched outside PartTemplates ({files} files read){(found.Count > 0 ? ": " + string.Join(", ", found) : "")}", files > 50 && found.Count == 0);
    }

    private static string Unpacked(string code)
    {
        var packed = Convert.FromBase64String(code["ENT1:".Length..]);
        using var input = new DeflateStream(new MemoryStream(packed), CompressionMode.Decompress);
        using var reader = new StreamReader(input);
        return reader.ReadToEnd();
    }

    private static string Pack(string json)
    {
        var bytes = Encoding.UTF8.GetBytes(json);
        using var packed = new MemoryStream();
        using (var deflate = new DeflateStream(packed, CompressionLevel.SmallestSize, leaveOpen: true))
            deflate.Write(bytes, 0, bytes.Length);
        return "ENT1:" + Convert.ToBase64String(packed.ToArray());
    }

    /// <summary> A setup as an Entwine from before roles knows it: no role and no wish on its parts. </summary>
    private sealed class OldSetup
    {
        public string Name { get; set; } = string.Empty;
        public List<OldPart>? Plugs { get; set; }
        public List<OldPart>? Sockets { get; set; }
        public List<HandSetup>? Hands { get; set; }
        public bool Adult { get; set; } = true;
        public bool Hugs { get; set; }
    }

    private sealed class OldPart
    {
        public string Name { get; set; } = string.Empty;
        public bool Enabled { get; set; } = true;
        public string Template { get; set; } = string.Empty;
        public string Bones { get; set; } = string.Empty;
        public string Bone { get; set; } = string.Empty;
    }
}
