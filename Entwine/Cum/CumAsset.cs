namespace Entwine.Cum;

/// <summary>
/// The host the cum stand-ins are made from, and the game paths whose files are swapped for ours on those stand-ins only.
/// The host is the wind-up cursor minion: a monster model (ModelChara type 3) with one body, a skeleton of three bones
/// (n_root, n_hara, j_hito), an idle with no effects or sounds, and no effect of its own on the body.
/// </summary>
internal static class CumAsset
{
    /// <summary> The ModelChara row a stand-in is given. </summary>
    public const uint HostRow = 469;

    public const byte HostType = 3;
    public const int HostModel = 8044;
    public const int HostBody = 1;

    /// <summary> Bones of the host's own skeleton; the cum bones come after them. </summary>
    public const int HostBones = 3;

    /// <summary> The skeleton id in the host's .sklb header: monsters have 1 in the high half and the model number in the low one. </summary>
    public const uint HostSkeletonId = 0x10000 | HostModel;

    public const string M = "m8044", B = "b0001";
    public const string Folder = $"chara/monster/{M}";

    public const string Model = $"{Folder}/obj/body/{B}/model/{M}{B}.mdl";
    public const string Skeleton = $"{Folder}/skeleton/base/{B}/skl_{M}{B}.sklb";
    public const string Material = $"{Folder}/obj/body/{B}/material/v0001/mt_{M}{B}_a.mtrl";

    /// <summary> Our textures get new paths, so nothing of the game's is in the way. </summary>
    public const string NormalTexture = $"{Folder}/obj/body/{B}/texture/entwine_cum_n.tex";
    public const string MaskTexture = $"{Folder}/obj/body/{B}/texture/entwine_cum_m.tex";
    public const string IdTexture = $"{Folder}/obj/body/{B}/texture/entwine_cum_id.tex";
}
