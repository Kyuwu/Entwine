using System;
using System.Linq;
using System.Numerics;

namespace Entwine.Tests;

/// <summary>
/// A face skeleton of the game, as its own file has it (an Au Ra face, skl_c1401f0003.sklb): every bone with its parent
/// and where its reference pose puts it, in model space. Its lips are two rows on each lip, an outer one (ulip_01,
/// umlip_01, dlip_01, dmlip_01) and the edge where the lips meet (ulip_02, umlip_02, dlip_02, dmlip_02, each hung on the
/// outer bone above or below it), and a pair at each corner (uslip and dslip, both on the face, not on the jaw). It has
/// no j_f_lip_l/r, no j_f_ulip_a/b and no j_f_dlip_a/b.
/// </summary>
internal static partial class EnteringTests
{
    // Name, parent, position (metres) and turn of each bone in the reference pose, in the order of the file. The turns are
    // all taken against j_f_face's, so the face's own axes are the model's (X its left, Y up, Z its front) as on the
    // made-up faces; turning every bone by the same amount changes nothing about how they lie against each other.
    private static readonly (string Name, int Parent, float X, float Y, float Z, float Qx, float Qy, float Qz, float Qw)[] GameFace =
    [
        ("j_kao", -1, 0.00000f, 1.43362f, 0.03496f, -1.00000f, 0.00000f, 0.00000f, 0.00000f),
        ("j_ago", 0, 0.00000f, 1.42888f, 0.03157f, -0.99144f, 0.13053f, 0.00000f, 0.00000f),
        ("j_f_face", 0, 0.00000f, 1.43362f, 0.03496f, 0.00000f, 0.00000f, 0.00000f, 1.00000f),
        ("j_f_ago", 2, 0.00000f, 1.44728f, 0.03117f, 0.00000f, 0.00000f, 0.00000f, 1.00000f),
        ("j_f_dhoho_l", 2, 0.03458f, 1.41680f, 0.05480f, 0.05996f, 0.57043f, -0.08562f, 0.81466f),
        ("j_f_dhoho_r", 2, -0.03458f, 1.41680f, 0.05480f, -0.05996f, -0.57043f, -0.08562f, 0.81466f),
        ("j_f_dmemoto_l", 2, 0.01547f, 1.44415f, 0.08947f, -0.02618f, 0.00000f, 0.00000f, 0.99966f),
        ("j_f_dmemoto_r", 2, -0.01547f, 1.44415f, 0.08947f, 0.02618f, 0.00000f, 0.00000f, 0.99966f),
        ("j_f_dmiken_l", 2, 0.01114f, 1.45842f, 0.08712f, 0.00000f, 0.00000f, 0.00000f, 1.00000f),
        ("j_f_dmiken_r", 2, -0.01114f, 1.45842f, 0.08712f, 0.00000f, 0.00000f, 0.00000f, 1.00000f),
        ("j_f_dslip_l", 2, 0.01469f, 1.41314f, 0.08432f, 0.00000f, 0.42262f, 0.00000f, 0.90631f),
        ("j_f_dslip_r", 2, -0.01469f, 1.41314f, 0.08432f, 0.00000f, -0.42262f, 0.00000f, 0.90631f),
        ("j_f_eye_l", 2, 0.02601f, 1.46719f, 0.07372f, 0.00000f, 0.00000f, 0.00000f, 1.00000f),
        ("j_f_eye_r", 2, -0.02601f, 1.46719f, 0.07372f, 0.00000f, 0.00000f, 0.00000f, 1.00000f),
        ("j_f_eyeprm_01_l", 2, 0.00000f, 1.43362f, 0.02496f, 0.00000f, 0.00000f, 0.00000f, 1.00000f),
        ("j_f_eyeprm_01_r", 2, 0.00000f, 1.43362f, 0.02496f, 0.00000f, 0.00000f, 0.00000f, 1.00000f),
        ("j_f_eyeprmroll_l", 2, 0.02000f, 1.43362f, 0.03496f, 0.00000f, 0.00000f, 0.00000f, 1.00000f),
        ("j_f_eyeprmroll_r", 2, -0.02000f, 1.43362f, 0.03496f, 0.00000f, 0.00000f, 0.00000f, 1.00000f),
        ("j_f_hagukiup", 2, 0.00001f, 1.41909f, 0.08710f, 0.00000f, 0.00000f, 0.00000f, 1.00000f),
        ("j_f_hana_l", 2, 0.00513f, 1.43651f, 0.09886f, 0.00000f, 0.00000f, 0.00000f, 1.00000f),
        ("j_f_hana_r", 2, -0.00513f, 1.43651f, 0.09886f, 0.00000f, 0.00000f, 0.00000f, 1.00000f),
        ("j_f_hoho_l", 2, 0.03645f, 1.44888f, 0.07619f, 0.07249f, 0.38150f, -0.03003f, 0.92103f),
        ("j_f_hoho_r", 2, -0.03645f, 1.44888f, 0.07619f, -0.07249f, -0.38150f, -0.03003f, 0.92103f),
        ("j_f_mab_l", 2, 0.02601f, 1.46719f, 0.07372f, -0.02603f, 0.10449f, 0.00274f, 0.99418f),
        ("j_f_mab_r", 2, -0.02601f, 1.46719f, 0.07372f, 0.02603f, -0.10449f, 0.00274f, 0.99418f),
        ("j_f_mayu_l", 2, 0.04709f, 1.48023f, 0.07607f, 0.00000f, 0.42262f, 0.00000f, 0.90631f),
        ("j_f_mayu_r", 2, -0.04709f, 1.48023f, 0.07607f, 0.00000f, -0.42262f, 0.00000f, 0.90631f),
        ("j_f_miken_01_l", 2, 0.01633f, 1.47727f, 0.09221f, 0.00000f, 0.00000f, 0.00000f, 1.00000f),
        ("j_f_miken_01_r", 2, -0.01633f, 1.47727f, 0.09221f, 0.00000f, 0.00000f, 0.00000f, 1.00000f),
        ("j_f_mmayu_l", 2, 0.03178f, 1.48235f, 0.08727f, 0.00000f, 0.21644f, 0.00000f, 0.97630f),
        ("j_f_mmayu_r", 2, -0.03178f, 1.48235f, 0.08727f, 0.00000f, -0.21644f, 0.00000f, 0.97630f),
        ("j_f_shoho_l", 2, 0.02791f, 1.41476f, 0.07220f, 0.02712f, 0.50169f, -0.11567f, 0.85685f),
        ("j_f_shoho_r", 2, -0.02791f, 1.41476f, 0.07220f, -0.02712f, -0.50169f, -0.11567f, 0.85685f),
        ("j_f_uhana", 2, -0.00012f, 1.45040f, 0.10484f, 0.00000f, 0.00000f, 0.17365f, 0.98481f),
        ("j_f_ulip_01_l", 2, 0.00338f, 1.42839f, 0.09442f, 0.00000f, 0.00000f, -0.02618f, 0.99966f),
        ("j_f_ulip_01_r", 2, -0.00338f, 1.42839f, 0.09442f, 0.00000f, 0.00000f, -0.02618f, 0.99966f),
        ("j_f_umlip_01_l", 2, 0.00942f, 1.42470f, 0.09132f, 0.01312f, 0.30042f, -0.04160f, 0.95281f),
        ("j_f_umlip_01_r", 2, -0.00942f, 1.42470f, 0.09132f, -0.01312f, -0.30042f, -0.04160f, 0.95281f),
        ("j_f_uslip_l", 2, 0.01469f, 1.41514f, 0.08432f, 0.00000f, 0.42262f, 0.00000f, 0.90631f),
        ("j_f_uslip_r", 2, -0.01469f, 1.41514f, 0.08432f, 0.00000f, -0.42262f, 0.00000f, 0.90631f),
        ("j_f_bero_01", 3, 0.00029f, 1.41018f, 0.03722f, 0.00000f, 0.00000f, 0.11320f, 0.99357f),
        ("j_f_dago", 3, 0.00000f, 1.43728f, 0.03117f, 0.00000f, 0.00000f, 0.00000f, 1.00000f),
        ("j_f_dlip_01_l", 3, 0.00338f, 1.40203f, 0.08484f, 0.00000f, 0.00000f, -0.24192f, 0.97030f),
        ("j_f_dlip_01_r", 3, -0.00338f, 1.40203f, 0.08484f, 0.00000f, 0.00000f, -0.24192f, 0.97030f),
        ("j_f_dmlip_01_l", 3, 0.00976f, 1.40582f, 0.08334f, 0.08944f, 0.28807f, -0.21404f, 0.92909f),
        ("j_f_dmlip_01_r", 3, -0.00976f, 1.40582f, 0.08334f, -0.08944f, -0.28807f, -0.21404f, 0.92909f),
        ("j_f_eyeprm_02_l", 14, 0.00000f, 1.43362f, 0.02496f, 0.00000f, 0.00000f, 0.00000f, 1.00000f),
        ("j_f_eyeprm_02_r", 15, 0.00000f, 1.43362f, 0.02496f, 0.00000f, 0.00000f, 0.00000f, 1.00000f),
        ("j_f_eyepuru_l", 12, 0.02601f, 1.46719f, 0.07372f, 0.00000f, 0.00000f, 0.00000f, 1.00000f),
        ("j_f_eyepuru_r", 13, -0.02601f, 1.46719f, 0.07372f, 0.00000f, 0.00000f, 0.00000f, 1.00000f),
        ("j_f_hagukidn", 3, 0.00007f, 1.41212f, 0.08508f, 0.00000f, 0.00000f, 0.00000f, 1.00000f),
        ("j_f_irisprm_l", 14, 0.00000f, 1.43362f, 0.02496f, 0.00873f, 0.00000f, 0.00000f, 0.99996f),
        ("j_f_irisprm_r", 15, 0.00000f, 1.43362f, 0.02496f, 0.00873f, 0.00000f, 0.00000f, 0.99996f),
        ("j_f_mabdn_01_l", 23, 0.02628f, 1.46697f, 0.07264f, -0.04378f, 0.09838f, -0.16994f, 0.97955f),
        ("j_f_mabdn_01_r", 24, -0.02628f, 1.46697f, 0.07264f, 0.04378f, -0.09838f, -0.16994f, 0.97955f),
        ("j_f_mabup_01_l", 23, 0.02661f, 1.46737f, 0.07410f, -0.01683f, 0.10636f, 0.08937f, 0.99016f),
        ("j_f_mabup_01_r", 24, -0.02661f, 1.46737f, 0.07410f, 0.01683f, -0.10636f, 0.08937f, 0.99016f),
        ("j_f_miken_02_l", 27, 0.00966f, 1.47494f, 0.09221f, 0.00000f, 0.00000f, 0.00000f, 1.00000f),
        ("j_f_miken_02_r", 28, -0.00966f, 1.47494f, 0.09221f, 0.00000f, 0.00000f, 0.00000f, 1.00000f),
        ("j_f_ulip_02_l", 34, 0.00338f, 1.41840f, 0.09390f, 0.00000f, 0.00000f, -0.02618f, 0.99966f),
        ("j_f_ulip_02_r", 35, -0.00338f, 1.41840f, 0.09390f, 0.00000f, 0.00000f, -0.02618f, 0.99966f),
        ("j_f_umlip_02_l", 36, 0.00942f, 1.41773f, 0.09071f, 0.01312f, 0.30042f, -0.04160f, 0.95281f),
        ("j_f_umlip_02_r", 37, -0.00942f, 1.41773f, 0.09071f, -0.01312f, -0.30042f, -0.04160f, 0.95281f),
        ("j_f_bero_02", 40, 0.00029f, 1.41355f, 0.05183f, 0.00000f, 0.00000f, -0.00970f, 0.99995f),
        ("j_f_dlip_02_l", 42, 0.00338f, 1.41086f, 0.08953f, 0.00000f, 0.00000f, -0.24192f, 0.97030f),
        ("j_f_dlip_02_r", 43, -0.00338f, 1.41086f, 0.08953f, 0.00000f, 0.00000f, -0.24192f, 0.97030f),
        ("j_f_dmlip_02_l", 44, 0.00946f, 1.41207f, 0.08648f, 0.08944f, 0.28807f, -0.21404f, 0.92909f),
        ("j_f_dmlip_02_r", 45, -0.00946f, 1.41207f, 0.08648f, -0.08944f, -0.28807f, -0.21404f, 0.92909f),
        ("j_f_mabdn_02out_l", 53, 0.02530f, 1.46702f, 0.07285f, -0.05843f, 0.01264f, -0.16548f, 0.98440f),
        ("j_f_mabdn_02out_r", 54, -0.02530f, 1.46702f, 0.07285f, 0.05843f, -0.01264f, -0.16548f, 0.98440f),
        ("j_f_mabdn_03in_l", 53, 0.02433f, 1.46707f, 0.07305f, -0.05843f, 0.01264f, -0.16548f, 0.98440f),
        ("j_f_mabdn_03in_r", 54, -0.02433f, 1.46707f, 0.07305f, 0.05843f, -0.01264f, -0.16548f, 0.98440f),
        ("j_f_mabup_02out_l", 55, 0.02564f, 1.46742f, 0.07431f, -0.00897f, 0.01966f, 0.09050f, 0.99566f),
        ("j_f_mabup_02out_r", 56, -0.02564f, 1.46742f, 0.07431f, 0.00897f, -0.01966f, 0.09050f, 0.99566f),
        ("j_f_mabup_03in_l", 55, 0.02466f, 1.46747f, 0.07452f, -0.00897f, 0.01966f, 0.09050f, 0.99566f),
        ("j_f_mabup_03in_r", 56, -0.02466f, 1.46747f, 0.07452f, 0.00897f, -0.01966f, 0.09050f, 0.99566f),
        ("j_f_bero_03", 63, 0.00029f, 1.41326f, 0.06683f, 0.00000f, 0.00000f, -0.00970f, 0.99995f),
        ("j_f_noanim_ago", 1, 0.00000f, 1.42888f, 0.03157f, 0.99144f, -0.13053f, 0.00000f, 0.00000f),
        ("j_f_noanim_eyesize_l", 14, 0.00000f, 1.43362f, 0.02496f, 0.00873f, 0.00000f, 0.00000f, 0.99996f),
        ("j_f_noanim_eyesize_r", 15, 0.00000f, 1.43362f, 0.02496f, 0.00873f, 0.00000f, 0.00000f, 0.99996f),
    ];

    /// <summary> Where the game's face has the tip of its tongue, in model space: where its mouth takes a plug. </summary>
    private static readonly Vector3 GameTongueTip = new(0.00030f, 1.41330f, 0.06683f);

    /// <summary> Where the game's face has its lips meet, between the edges of the two lips, in model space. </summary>
    private const float GameMouthLine = 1.4145f;

    /// <summary>
    /// A body with the game's face skeleton (<see cref="GameFace"/>) on a made-up body like <see cref="FaceBody"/>'s: the
    /// face's own j_kao where the body's is.
    /// </summary>
    private static FakeCharacter GameFaceBody(Vector3 position, float yaw)
    {
        var kao = GameFace[0];
        var main = new FakePartial()
            .Add("n_root", -1, 0, 0, 0)
            .Add("n_hara", 0, 0, 0.90f, 0)
            .Add("j_kosi", 1, 0, 0.90f, 0)
            .Add("j_sebo_a", 1, 0, 1.00f, 0);
        main.Add("j_sebo_b", main.IndexOf("j_sebo_a"), 0, 1.12f, 0);
        main.Add("j_sebo_c", main.IndexOf("j_sebo_b"), 0, 1.24f, kao.Z * 0.5f);
        main.Add("j_kubi", main.IndexOf("j_sebo_c"), 0, kao.Y - 0.10f, kao.Z);
        main.Add("j_kao", main.IndexOf("j_kubi"), 0, kao.Y, kao.Z);
        main.Add("iv_omanko", main.IndexOf("j_kosi"), 0, 0.80f, 0.03f);
        main.Add("iv_koumon", main.IndexOf("j_kosi"), 0, 0.82f, -0.05f);
        Legs(main, plain: false);

        var face = new FakePartial { ConnectedParent = (short)main.IndexOf("j_kao"), ConnectedBone = 0 };
        foreach (var bone in GameFace)
        {
            face.Add(bone.Name, bone.Parent, bone.X, bone.Y, bone.Z);
            face.Bones[^1].Rot = Quaternion.Normalize(new Quaternion(bone.Qx, bone.Qy, bone.Qz, bone.Qw));
        }

        return new FakeCharacter(position, yaw, 1f, main, face);
    }

    /// <summary> Where to put a <see cref="GameFaceBody"/> so the tip of its tongue is this far in front of the plug's base, on the plug's line. </summary>
    private static Vector3 GameMouthAt(float distance) => new(GameTongueTip.X, 0.85f - GameTongueTip.Y, 0.05f + distance + GameTongueTip.Z);
}
