using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Bones;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> Turning a click on the body into a setup, and the ready-made parts. </summary>
internal static class TreeTests
{
    private static BoneTree Body()
    {
        var tree = new BoneTree();
        int Add(string name, string? parent, int partial = 0) => tree.Add(name, partial, tree.Count, parent == null ? -1 : tree.Find(parent));

        Add("n_root", null);
        Add("n_hara", "n_root");
        Add("j_kosi", "n_hara");
        Add("j_sebo_a", "n_hara");
        Add("j_kubi", "j_sebo_a");
        Add("j_kao", "j_kubi");
        foreach (var letter in "abcdef")
            Add($"iv_ochinko_{letter}", letter == 'a' ? "j_kosi" : $"iv_ochinko_{(char)(letter - 1)}");
        Add("iv_kougan_l", "iv_ochinko_a");
        Add("iv_kougan_r", "iv_ochinko_a");
        foreach (var letter in "abcde")
            Add($"n_sippo_{letter}", letter == 'a' ? "j_kosi" : $"n_sippo_{(char)(letter - 1)}");
        foreach (var letter in "abcde")
            Add($"j_asi_{letter}_l", letter == 'a' ? "j_kosi" : $"j_asi_{(char)(letter - 1)}_l");

        Add("j_sako_r", "j_sebo_a");
        Add("j_ude_a_r", "j_sako_r");
        Add("n_hkata_r", "j_ude_a_r");
        Add("j_ude_b_r", "j_ude_a_r");
        Add("n_hte_r", "j_ude_b_r");
        Add("j_te_r", "n_hte_r");
        Add("j_oya_a_r", "j_te_r");
        Add("j_naka_a_r", "j_te_r");
        Add("j_naka_b_r", "j_naka_a_r");

        // a paw with no middle finger, to see the fallback
        Add("j_ude_a_l", "j_sebo_a");
        Add("j_ude_b_l", "j_ude_a_l");
        Add("j_te_l", "j_ude_b_l");
        Add("n_buki_l", "j_te_l");
        Add("j_hito_a_l", "j_te_l");

        // the face skeleton repeats the head bone it hangs on
        Add("j_kao", null, partial: 1);
        tree.Add("j_f_face", 1, 1, tree.Count - 1);
        return tree;
    }

    private static string[] Names(BoneTree tree, IEnumerable<int>? nodes) => nodes == null ? [] : nodes.Select(n => tree[n].Name).ToArray();

    public static void Run(T t)
    {
        var tree = Body();

        // ---- the naming series ----
        t.Check("series: a to b", BoneTree.NextInSeries("iv_ochinko_a") == "iv_ochinko_b");
        t.Check("series: keeps the side", BoneTree.NextInSeries("j_asi_a_l") == "j_asi_b_l" && BoneTree.NextInSeries("j_ko_a_r") == "j_ko_b_r");
        t.Check("series: bones outside it", BoneTree.NextInSeries("j_kao") == null && BoneTree.NextInSeries("j_te_r") == null && BoneTree.NextInSeries("n_root") == null);
        t.Check("series: numbered bones", BoneTree.NextInSeries("j_f_bero_01") == "j_f_bero_02" && BoneTree.NextInSeries("j_f_ulip_01_l") == "j_f_ulip_02_l"
                                          && BoneTree.NextInSeries("x_09") == "x_10" && BoneTree.NextInSeries("x_99") == null && BoneTree.NextInSeries("j_ex_h0103") == null);
        t.Check("series: nothing after z, nothing for short names", BoneTree.NextInSeries("x_z") == null && BoneTree.NextInSeries("_a") == null && BoneTree.NextInSeries("") == null);

        // ---- one click on the base gives the whole chain ----
        t.Check("auto chain: the full chain from its base", Names(tree, tree.AutoChain(tree.Find("iv_ochinko_a"))).SequenceEqual(["iv_ochinko_a", "iv_ochinko_b", "iv_ochinko_c", "iv_ochinko_d", "iv_ochinko_e", "iv_ochinko_f"]));
        t.Check("auto chain: from the middle on", Names(tree, tree.AutoChain(tree.Find("iv_ochinko_d"))).SequenceEqual(["iv_ochinko_d", "iv_ochinko_e", "iv_ochinko_f"]));
        t.Check("auto chain: a tail", Names(tree, tree.AutoChain(tree.Find("n_sippo_a"))).Length == 5);
        t.Check("auto chain: a leg, side kept", Names(tree, tree.AutoChain(tree.Find("j_asi_a_l"))).SequenceEqual(["j_asi_a_l", "j_asi_b_l", "j_asi_c_l", "j_asi_d_l", "j_asi_e_l"]));
        t.Check("auto chain: a bone that starts no series is a chain of one", Names(tree, tree.AutoChain(tree.Find("j_kao"))).SequenceEqual(["j_kao"]));
        t.Check("auto chain: side bones are not swept in", !Names(tree, tree.AutoChain(tree.Find("iv_ochinko_a"))).Contains("iv_kougan_l"));

        var face = new BoneTree();
        face.Add("j_f_face", 1, 0, -1);
        face.Add("j_f_ago", 1, 1, 0);
        face.Add("j_f_bero_01", 1, 2, 1);
        face.Add("j_f_bero_02", 1, 3, 2);
        face.Add("j_f_bero_03", 1, 4, 3);
        t.Check("auto chain: a tongue, by number", Names(face, face.AutoChain(face.Find("j_f_bero_01"))).SequenceEqual(["j_f_bero_01", "j_f_bero_02", "j_f_bero_03"]));

        // ---- shift-click sets the other end ----
        t.Check("path: base then tip", Names(tree, tree.PathDown(tree.Find("iv_ochinko_b"), tree.Find("iv_ochinko_e"))).SequenceEqual(["iv_ochinko_b", "iv_ochinko_c", "iv_ochinko_d", "iv_ochinko_e"]));
        t.Check("path: tip then base gives the same, base first", Names(tree, tree.PathDown(tree.Find("iv_ochinko_e"), tree.Find("iv_ochinko_b"))).SequenceEqual(["iv_ochinko_b", "iv_ochinko_c", "iv_ochinko_d", "iv_ochinko_e"]));
        t.Check("path: fills in what lies between", Names(tree, tree.PathDown(tree.Find("j_kosi"), tree.Find("iv_ochinko_c"))).SequenceEqual(["j_kosi", "iv_ochinko_a", "iv_ochinko_b", "iv_ochinko_c"]));
        t.Check("path: one bone", Names(tree, tree.PathDown(tree.Find("j_kao"), tree.Find("j_kao"))).SequenceEqual(["j_kao"]));
        t.Check("path: bones on different branches cannot work together", tree.PathDown(tree.Find("iv_kougan_l"), tree.Find("iv_ochinko_c")) == null && tree.PathDown(tree.Find("j_te_r"), tree.Find("j_asi_a_l")) == null);
        t.Check("chain check", tree.IsChain([tree.Find("j_kosi"), tree.Find("iv_ochinko_a"), tree.Find("iv_ochinko_d")]) && !tree.IsChain([tree.Find("iv_ochinko_d"), tree.Find("iv_ochinko_a")]));

        // ---- one click on a hand gives the arm ----
        t.Check("arm: found from the hand", tree.ArmFor(tree.Find("j_te_r"), out var upper, out var lower, out var grip));
        t.Check("arm: upper arm and forearm, helper bones skipped", tree[upper].Name == "j_ude_a_r" && tree[lower].Name == "j_ude_b_r");
        t.Check("arm: the middle finger marks the palm", grip >= 0 && tree[grip].Name == "j_naka_a_r");
        t.Check("arm: without a middle finger another finger does", tree.ArmFor(tree.Find("j_te_l"), out _, out _, out var other) && tree[other].Name == "j_hito_a_l");
        t.Check("arm: a bone with nothing above it is no hand", !tree.ArmFor(tree.Find("n_root"), out _, out _, out _) && !tree.ArmFor(tree.Find("n_hara"), out _, out _, out _));

        // ---- repeats and groups ----
        t.Check("repeat: the face skeleton's copy of the head is recognised", tree.IsRepeat(tree.Count - 2) && !tree.IsRepeat(tree.Find("j_kao")) && tree[tree.Find("j_kao")].Partial == 0);
        t.Check("groups", BoneTree.Classify("iv_omanko", 0) == BoneGroup.Ivcs && BoneTree.Classify("ya_shiri_phys_l", 0) == BoneGroup.Ivcs
                          && BoneTree.Classify("j_te_r", 0) == BoneGroup.Body && BoneTree.Classify("j_ko_a_l", 0) == BoneGroup.Body && BoneTree.Classify("n_sippo_c", 0) == BoneGroup.Body
                          && BoneTree.Classify("j_f_face", 1) == BoneGroup.Face && BoneTree.Classify("j_kami_a", 2) == BoneGroup.Hair
                          && BoneTree.Classify("j_sk_b_c_l", 0) == BoneGroup.Other && BoneTree.Classify("n_buki_r", 0) == BoneGroup.Other && BoneTree.Classify("j_kosode", 0) == BoneGroup.Other);

        // ---- ready-made parts ----
        var setup = CharacterSetup.CreateDefault("Someone");
        t.Check("templates: a new setup has the five everyday parts, switched on", PartTemplates.All.Count == 8 && PartTemplates.All.Where(p => p.OnByDefault).Count() == 5
                                                                                     && PartTemplates.All.All(p => PartTemplates.IsOn(setup, p.Id) == p.OnByDefault));
        t.Check("templates: mouth and tongue wait to be ticked", !PartTemplates.IsOn(setup, PartTemplates.Mouth) && !PartTemplates.IsOn(setup, PartTemplates.Tongue) && setup.Sockets!.Count == 2 && setup.Plugs!.Count == 1);
        PartTemplates.Set(setup, PartTemplates.Mouth, true);
        PartTemplates.Set(setup, PartTemplates.Tongue, true);
        var mouth = setup.Sockets!.Last();
        t.Check("templates: ticking the mouth makes a socket behind the lips that leads inward and widens nothing", mouth.Template == PartTemplates.Mouth && mouth.Bone == "j_f_bero_03"
                                                                                                                     && mouth.WayIn == WayIn.IntoBody && mouth.Reactions!.Count == 0 && PartTemplates.GetOpening(mouth) == 0f);
        var tongue = setup.Plugs!.Last();
        t.Check("templates: ticking the tongue makes a three-bone plug", tongue.Template == PartTemplates.Tongue && tongue.Bones == "j_f_bero_01, j_f_bero_02, j_f_bero_03");
        setup = CharacterSetup.CreateDefault("Someone");
        t.Check("templates: every part needs bones", PartTemplates.All.All(p => p.Needs.Length > 0 && p.Label.Length > 0 && p.Description.Length > 0));

        // the penis: a hard one and a soft one with bones of its own, never both
        t.Check("penis: listed by name", PartTemplates.Find(PartTemplates.Plug)!.Label == "Penis" && PartTemplates.Find(PartTemplates.SoftPlug)!.Label == "Penis (soft)" && setup.Plugs![0].Name == "Penis");
        PartTemplates.Set(setup, PartTemplates.SoftPlug, true);
        var soft = setup.Plugs!.Last();
        t.Check("penis: ticking the soft one makes it from its own bones", soft.Template == PartTemplates.SoftPlug && soft.Bones == "iv_funyachin_phy_a, iv_funyachin_phy_b, iv_funyachin_phy_c, iv_funyachin_phy_d" && soft.Enabled);
        t.Check("penis: and unticks the hard one", !PartTemplates.IsOn(setup, PartTemplates.Plug) && setup.Plugs!.Count == 2);
        PartTemplates.Set(setup, PartTemplates.Plug, true);
        t.Check("penis: ticking the hard one unticks the soft one", PartTemplates.IsOn(setup, PartTemplates.Plug) && !PartTemplates.IsOn(setup, PartTemplates.SoftPlug) && setup.Plugs!.Count == 2);
        PartTemplates.Set(setup, PartTemplates.Plug, false);
        t.Check("penis: both can be off", !PartTemplates.IsOn(setup, PartTemplates.Plug) && !PartTemplates.IsOn(setup, PartTemplates.SoftPlug));
        setup = CharacterSetup.CreateDefault("Someone");

        var plug = setup.Plugs![0];
        PartTemplates.Set(setup, PartTemplates.Plug, false);
        t.Check("templates: unticking switches off but keeps the part", !plug.Enabled && setup.Plugs.Count == 1 && !PartTemplates.IsOn(setup, PartTemplates.Plug));
        plug.Reach = 3.3f;
        PartTemplates.Set(setup, PartTemplates.Plug, true);
        t.Check("templates: ticking again brings it back with its settings", plug.Enabled && ReferenceEquals(setup.Plugs[0], plug) && plug.Reach == 3.3f);

        var before = setup.Plugs;
        setup.Plugs = [];
        PartTemplates.Set(setup, PartTemplates.Plug, false);
        t.Check("templates: unticking a missing part makes nothing", setup.Plugs.Count == 0);
        PartTemplates.Set(setup, PartTemplates.Plug, true);
        t.Check("templates: ticking a missing part makes it", setup.Plugs.Count == 1 && setup.Plugs[0].Template == PartTemplates.Plug && setup.Plugs[0].Bones.StartsWith("iv_ochinko_a") && !ReferenceEquals(setup.Plugs, before));

        PartTemplates.Apply(setup, SetupPreset.HandsOnly);
        t.Check("presets: hands only", !PartTemplates.IsOn(setup, PartTemplates.Plug) && !PartTemplates.IsOn(setup, PartTemplates.Vagina) && !PartTemplates.IsOn(setup, PartTemplates.Anus)
                                       && PartTemplates.IsOn(setup, PartTemplates.RightHand) && PartTemplates.IsOn(setup, PartTemplates.LeftHand));
        PartTemplates.Apply(setup, SetupPreset.Nothing);
        t.Check("presets: nothing", PartTemplates.All.All(p => !PartTemplates.IsOn(setup, p.Id)) && setup.Sockets!.Count == 2);
        setup.Hands = [];
        PartTemplates.Apply(setup, SetupPreset.Everything);
        t.Check("presets: everything, missing parts made again, mouth and tongue too", PartTemplates.All.All(p => PartTemplates.IsOn(setup, p.Id) == (p.Id != PartTemplates.SoftPlug)) && setup.Hands.Count == 2 && setup.Sockets!.Count == 3 && setup.Plugs!.Count == 3);
        t.Check("presets: everything picks the hard one of the two", PartTemplates.IsOn(setup, PartTemplates.Plug) && !PartTemplates.IsOn(setup, PartTemplates.SoftPlug));
        setup.Sockets = setup.Sockets!.Where(s => s.Template != PartTemplates.Mouth).ToList();
        setup.Plugs = setup.Plugs!.Where(p => p.Template == PartTemplates.Plug).ToList();

        // a custom part is never touched by ticking, only by the presets' on and off
        setup.Sockets = new List<SocketSetup>(setup.Sockets!) { PartTemplates.SocketOn("j_te_l", "Left hand grip") };
        PartTemplates.Set(setup, PartTemplates.Vagina, false);
        t.Check("templates: a part of your own stays as it is", setup.Sockets[2].Enabled && setup.Sockets[2].Template.Length == 0 && setup.Sockets[2].Reactions!.Count == 1);

        // ---- how far a socket opens ----
        var socket = setup.Sockets[0];
        t.Near("opening: a quarter by default", PartTemplates.GetOpening(socket), 0.25f, 1e-6f);
        PartTemplates.SetOpening(socket, 0.6f);
        t.Check("opening: set", socket.Reactions![0].Scale == new Vector3(1.6f) && System.MathF.Abs(PartTemplates.GetOpening(socket) - 0.6f) < 1e-6f);
        PartTemplates.SetOpening(socket, 99f);
        t.Near("opening: at most twice as wide", PartTemplates.GetOpening(socket), 1f, 1e-6f);
        PartTemplates.SetOpening(socket, float.NaN);
        t.Near("opening: nonsense gives the default", PartTemplates.GetOpening(socket), 0.25f, 1e-6f);
        var bare = new SocketSetup { Bone = "some_bone" };
        t.Near("opening: a socket with no reacting bone does not open", PartTemplates.GetOpening(bare), 0f, 0f);
        PartTemplates.SetOpening(bare, 0.4f);
        t.Check("opening: setting it gives the socket's own bone a reaction", bare.Reactions!.Count == 1 && bare.Reactions[0].Bone == "some_bone" && bare.Reactions[0].Scale == new Vector3(1.4f));

        // ---- setups from before parts had template names ----
        var old = new CharacterSetup
        {
            Plugs = [new PlugSetup { Bones = "iv_ochinko_a,iv_ochinko_b ,  iv_ochinko_c" }, new PlugSetup { Bones = "n_sippo_a, n_sippo_b" }],
            Sockets = [new SocketSetup { Bone = "iv_omanko" }, new SocketSetup { Bone = "iv_koumon" }, new SocketSetup { Bone = "j_te_l" }, new SocketSetup { Bone = "iv_omanko", Template = "plug.ivcs" }],
            Hands = [HandSetup.Right(), HandSetup.Left(), new HandSetup { Upper = "j_asi_a_l", Lower = "j_asi_b_l", End = "j_te_l" }],
        };
        old.Sanitize();
        t.Check("old setups: plugs recognised", old.Plugs![0].Template == PartTemplates.Plug && old.Plugs[1].Template.Length == 0);
        var renamed = new CharacterSetup { Plugs = [new PlugSetup { Name = "Plug", Template = "plug.ivcs" }, new PlugSetup { Name = "Plug", Bones = "n_sippo_a, n_sippo_b" }, new PlugSetup { Bones = "iv_funyachin_phy_a, iv_funyachin_phy_b" }] };
        renamed.Sanitize();
        t.Check("old setups: the ready-made part takes its plain name, your own parts keep theirs", renamed.Plugs![0].Name == "Penis" && renamed.Plugs[1].Name == "Plug" && renamed.Plugs[2].Template == PartTemplates.SoftPlug);
        var faces = new CharacterSetup { Plugs = [new PlugSetup { Bones = "j_f_bero_01, j_f_bero_02, j_f_bero_03" }], Sockets = [new SocketSetup { Bone = "j_f_bero_03" }] };
        faces.Sanitize();
        t.Check("old setups: tongue and mouth recognised", faces.Plugs![0].Template == PartTemplates.Tongue && faces.Sockets![0].Template == PartTemplates.Mouth);
        t.Check("old setups: sockets recognised", old.Sockets![0].Template == PartTemplates.Vagina && old.Sockets[1].Template == PartTemplates.Anus && old.Sockets[2].Template.Length == 0);
        t.Check("old setups: a tag of the wrong kind is replaced", old.Sockets[3].Template == PartTemplates.Vagina);
        t.Check("old setups: hands recognised", old.Hands![0].Template == PartTemplates.RightHand && old.Hands[1].Template == PartTemplates.LeftHand && old.Hands[2].Template.Length == 0);
        var untidy = new CharacterSetup
        {
            Sockets = [new SocketSetup { Bone = " iv_koumon\t" }],
            Hands = [new HandSetup { Upper = "j_ude_a_r ", Lower = "j_ude_b_r", End = " j_te_r" }],
        };
        untidy.Sanitize();
        t.Check("old setups: bones with spaces round them are recognised on the first pass", untidy.Sockets![0].Template == PartTemplates.Anus && untidy.Hands![0].Template == PartTemplates.RightHand);

        // ---- template names travel in setup codes ----
        t.Check("codes: template names survive", ShareCode.TryDecode(ShareCode.Encode(CharacterSetup.CreateDefault("x")), out var back, out _)
                                                 && PartTemplates.All.All(p => PartTemplates.IsOn(back, p.Id) == p.OnByDefault));
    }
}
