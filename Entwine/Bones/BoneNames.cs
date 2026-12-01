using System;
using System.Collections.Generic;

namespace Entwine.Bones;

/// <summary> Plain-word names for the bones people look for most, and the grouped list the picker shows. </summary>
/// <remarks> The plain names follow the ones Customize+ shows for the same bones, so both plugins speak the same language. </remarks>
internal static class BoneNames
{
    private static readonly Dictionary<string, string> Plain = Build();

    // Shown first in the picker, in this order, when the character has them.
    private static readonly string[] CommonOrder =
    [
        "j_kao", "j_kubi", "j_sebo_c", "j_sebo_b", "j_sebo_a", "j_kosi", "n_hara",
        "j_te_r", "j_te_l", "j_ude_b_r", "j_ude_b_l", "j_asi_d_r", "j_asi_d_l", "j_asi_b_r", "j_asi_b_l",
    ];

    public static string? PlainName(string bone) => Plain.GetValueOrDefault(bone);

    /// <summary> Bones added by the IVCS skeleton and its Yet Another additions. </summary>
    public static bool IsIvcs(string bone)
        => bone.StartsWith("iv_", StringComparison.Ordinal) || bone.StartsWith("ya_", StringComparison.Ordinal);

    public static PickList BuildPickList(List<string> bonesOnCharacter)
    {
        var list = new PickList();
        var present = new HashSet<string>(bonesOnCharacter, StringComparer.Ordinal);

        foreach (var bone in CommonOrder)
        {
            if (present.Contains(bone))
                list.Common.Add(new PickEntry(bone));
        }

        var sorted = new List<string>(bonesOnCharacter);
        sorted.Sort(StringComparer.OrdinalIgnoreCase);
        foreach (var bone in sorted)
        {
            var entry = new PickEntry(bone);
            list.All.Add(entry);
            if (IsIvcs(bone))
                list.Ivcs.Add(entry);
        }

        return list;
    }

    private static Dictionary<string, string> Build()
    {
        var names = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["n_root"] = "Root",
            ["n_hara"] = "Abdomen",
            ["j_kosi"] = "Waist",
            ["j_sebo_a"] = "Spine A",
            ["j_sebo_b"] = "Spine B",
            ["j_sebo_c"] = "Spine C",
            ["j_kubi"] = "Neck",
            ["j_kao"] = "Head",
            ["j_ago"] = "Jaw",
            ["j_f_bero_01"] = "Tongue A",
            ["j_f_bero_02"] = "Tongue B",
            ["j_f_bero_03"] = "Tongue C",
            ["n_sippo_a"] = "Tail A",
            ["n_sippo_b"] = "Tail B",
            ["n_sippo_c"] = "Tail C",
            ["n_sippo_d"] = "Tail D",
            ["n_sippo_e"] = "Tail E",
            ["iv_ochinko_a"] = "Penis A",
            ["iv_ochinko_b"] = "Penis B",
            ["iv_ochinko_c"] = "Penis C",
            ["iv_ochinko_d"] = "Penis D",
            ["iv_ochinko_e"] = "Penis E",
            ["iv_ochinko_f"] = "Penis F",
            ["iv_funyachin_phy_a"] = "Penis (soft) A",
            ["iv_funyachin_phy_b"] = "Penis (soft) B",
            ["iv_funyachin_phy_c"] = "Penis (soft) C",
            ["iv_funyachin_phy_d"] = "Penis (soft) D",
            ["iv_omanko"] = "Vagina",
            ["iv_kuritto"] = "Clitoris",
            ["iv_koumon"] = "Anus",
            ["iv_fukubu_phys"] = "Upper Belly",
            ["ya_fukubu_phys"] = "Lower Belly",
        };

        // Bones that come as a left and a right one.
        (string Bone, string Name)[] sided =
        [
            ("j_mimi", "Ear"),
            ("j_sako", "Clavicle"),
            ("j_mune", "Breast"),
            ("iv_c_mune", "Breast B"),
            ("j_ude_a", "Arm"),
            ("iv_nitoukin", "Bicep"),
            ("j_ude_b", "Forearm"),
            ("n_hte", "Wrist"),
            ("j_te", "Hand"),
            ("j_oya_a", "Thumb A"),
            ("j_oya_b", "Thumb B"),
            ("j_hito_a", "Index A"),
            ("j_hito_b", "Index B"),
            ("j_naka_a", "Middle A"),
            ("j_naka_b", "Middle B"),
            ("j_kusu_a", "Ring A"),
            ("j_kusu_b", "Ring B"),
            ("j_ko_a", "Pinky A"),
            ("j_ko_b", "Pinky B"),
            ("j_asi_a", "Leg"),
            ("j_asi_b", "Knee"),
            ("j_asi_c", "Calf"),
            ("j_asi_d", "Foot"),
            ("j_asi_e", "Toes"),
            ("ya_daitai_phys", "Front Thigh"),
            ("iv_daitai_phys", "Back Thigh"),
            ("iv_shiri", "Buttock"),
            ("ya_shiri_phys", "Lower Buttock"),
            ("iv_kougan", "Scrotum"),
            ("iv_kintama_phys", "Scrotum (soft)"),
            ("iv_inshin", "Labia"),
            ("iv_koumon", "Anus B"),
        ];

        foreach (var (bone, name) in sided)
        {
            names[bone + "_l"] = name + " Left";
            names[bone + "_r"] = name + " Right";
        }

        return names;
    }

    internal readonly struct PickEntry
    {
        public readonly string Bone;
        public readonly string? PlainName;
        public readonly string Label;

        public PickEntry(string bone)
        {
            Bone = bone;
            PlainName = BoneNames.PlainName(bone);
            Label = PlainName != null ? $"{bone}   ({PlainName})" : bone;
        }

        /// <summary> True when the text is part of the bone name or of its plain name. </summary>
        public bool Matches(string filter)
            => Bone.Contains(filter, StringComparison.OrdinalIgnoreCase)
               || (PlainName != null && PlainName.Contains(filter, StringComparison.OrdinalIgnoreCase));
    }

    internal sealed class PickList
    {
        public readonly List<PickEntry> Common = [];
        public readonly List<PickEntry> Ivcs = [];
        public readonly List<PickEntry> All = [];
    }
}
