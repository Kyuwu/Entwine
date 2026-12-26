using System;
using System.Numerics;
using System.Text;
using Dalamud.Game.ClientState.Conditions;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.Graphics.Render;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;
using FFXIVClientStructs.FFXIV.Client.System.Resource.Handle;

namespace Entwine.Cum;

/// <summary> The game itself, for the cum stand-ins and the thing that circles the user: the client object table, the characters made there, and their bodies. </summary>
/// <param name="name"> What the characters are named, before their slot: no real player can have it, as a number follows. </param>
/// <param name="log"> What the log lines begin with. </param>
internal sealed unsafe class GameStandInWorld(string name = "Entwine Cum", string log = "cum", Func<bool>? waits = null) : IStandInWorld
{
    /// <summary> Object 200: the first client slot. Posing tools leave it alone in GPose, so a stand-in made there is moved on. </summary>
    private const int SkippedInGPose = 200;

    /// <summary> The same trouble with a stand-in goes in the log at most this often. </summary>
    private const long TellEveryMs = 10_000;

    private byte[] lastFile = [];
    private string lastFileText = string.Empty;

    public long Now => Environment.TickCount64;

    public bool InGPose => Plugin.ClientState.IsGPosing;

    public uint Territory => Plugin.ClientState.TerritoryType;

    public bool Steady
    {
        get
        {
            var local = Plugin.ObjectTable.LocalPlayer;
            if (local == null || waits?.Invoke() == true || !Plugin.ClientState.IsLoggedIn || Plugin.Condition[ConditionFlag.BetweenAreas] || Plugin.Condition[ConditionFlag.BetweenAreas51])
                return false;

            var cutscene = !InGPose && (Plugin.Condition[ConditionFlag.OccupiedInCutSceneEvent] || Plugin.Condition[ConditionFlag.WatchingCutscene]
                                        || Plugin.Condition[ConditionFlag.WatchingCutscene78]);
            return !cutscene;
        }
    }

    public bool Player(out Vector3 at, out float facing)
    {
        var local = Plugin.ObjectTable.LocalPlayer;
        (at, facing) = local != null ? (local.Position, local.Rotation) : (default, 0f);
        return local != null;
    }

    public MadeStandIn Make(Vector3 at, bool gpose)
    {
        var manager = ClientObjectManager.Instance();
        if (manager == null)
            return new MadeStandIn(MadeStandIn.NoSlot, 0, 0);

        var id = manager->CreateBattleCharacter();
        if (id == MadeStandIn.NoSlot)
            return new MadeStandIn(MadeStandIn.NoSlot, 0, 0);

        if (gpose && manager->GetObjectByIndex((ushort)id) is var first && first != null && ((GameObject*)first)->ObjectIndex == SkippedInGPose)
        {
            var next = manager->CreateBattleCharacter();
            manager->DeleteObjectByIndex((ushort)id, 0);
            FileLog.Write($"{log}: in GPose the game gave object #{SkippedInGPose}, which posing tools skip; made the stand-in in slot {(next == MadeStandIn.NoSlot ? "none" : next.ToString())} instead");
            id = next;
            if (id == MadeStandIn.NoSlot)
                return new MadeStandIn(MadeStandIn.NoSlot, 0, 0);
        }

        var chara = manager->GetObjectByIndex((ushort)id);
        if (chara == null)
            return new MadeStandIn(MadeStandIn.NoSlot, 0, 0);

        // Penumbra gives a temporary collection to one object only by its name and world, as a player: named so no real player can be (a digit in
        // it), and made from the user's own character for the world, as companions are. A nameless one it keys as every nameless NPC, and refuses.
        chara->GameObject.SetName(NameOf(id));
        if (Plugin.ObjectTable.LocalPlayer is { } local)
        {
            chara->CharacterSetup.CopyFromCharacter((Character*)local.Address, CharacterSetupContainer.CopyFlags.WeaponHiding);
            chara->CharacterSetup.CopyFromCharacter(chara, CharacterSetupContainer.CopyFlags.None);
        }

        if (chara->GameObject.NameString != NameOf(id))
            chara->GameObject.SetName(NameOf(id));
        SetUp(chara, at);
        return new MadeStandIn(id, (nint)chara, chara->GameObject.ObjectIndex);
    }

    /// <summary> The host's model and nothing of anybody: no body of its own, no gear, no name, not targetable, where it was asked to stand. </summary>
    private static void SetUp(Character* chara, Vector3 at)
    {
        chara->ModelContainer.ModelCharaId = (int)CumAsset.HostRow;
        chara->ModelContainer.ModelSkeletonId = 0;

        // A valid body all the same (a clan of 0 has crashed Penumbra's height hook).
        ref var body = ref chara->DrawData.CustomizeData;
        body.Data.Clear();
        (body.Race, body.Sex, body.BodyType, body.Height, body.Tribe) = (1, 0, 1, 50, 1);
        chara->DrawData.EquipmentModelIds.Clear();
        foreach (ref var weapon in chara->DrawData.WeaponData)
            weapon.ModelId = default;

        Nameless(chara);
        chara->GameObject.Position = at;
        chara->GameObject.DefaultPosition = at;
        chara->GameObject.Rotation = 0f;
    }

    /// <summary> A stand-in's own name: what Penumbra knows it by. </summary>
    private string NameOf(uint slot) => $"{name} {slot}";

    /// <summary> Nobody's: no name ids, not targetable. The name itself stays, for Penumbra. </summary>
    private static void Nameless(Character* chara)
    {
        chara->NameId = 0;
        chara->EventHandlerNameId = 0;
        chara->TransformationNameId = 0;
        chara->GameObject.BaseId = 0;
        chara->GameObject.LayoutId = 0;
        chara->GameObject.TargetableStatus &= ~ObjectTargetableFlags.IsTargetable;
    }

    /// <summary> Keeps the stand-in from floating, and returns how far up the game had it. The game lifts its creatures to hover or swim,
    /// and culls by that place: lifted, the cum vanishes while it is in view. </summary>
    private static float NoFloat(Character* chara)
    {
        var height = chara->Effects.CurrentFloatHeight;
        chara->Effects.CurrentFloatHeight = 0f;
        chara->Effects.TargetFloatHeight = 0f;
        chara->GameObject.DrawOffset = default;
        return height;
    }

    private static Character* Of(StandIn standIn)
    {
        var manager = ClientObjectManager.Instance();
        if (manager == null || standIn.Address == 0)
            return null;

        var there = manager->GetObjectByIndex(standIn.Slot);
        return there != null && (nint)there == standIn.Address ? there : null;
    }

    public bool Still(StandIn standIn) => Of(standIn) != null;

    public void Keep(StandIn standIn)
    {
        var chara = Of(standIn);
        if (chara == null)
            return;

        Nameless(chara);
        NoFloat(chara);
        var system = TargetSystem.Instance();
        if (system != null && system->Target == &chara->GameObject)
            Plugin.Targets.Target = null;
    }

    public bool ReadyToDraw(StandIn standIn)
    {
        var chara = Of(standIn);
        return chara != null && chara->GameObject.IsReadyToDraw();
    }

    public void Draw(StandIn standIn)
    {
        var chara = Of(standIn);
        if (chara == null)
            return;

        chara->ModelContainer.ModelCharaId = (int)CumAsset.HostRow;
        chara->GameObject.EnableDraw();
    }

    public void Hide(StandIn standIn)
    {
        var chara = Of(standIn);
        if (chara != null && chara->GameObject.DrawObject != null)
            chara->GameObject.DisableDraw();
    }

    public void Delete(StandIn standIn)
    {
        var manager = ClientObjectManager.Instance();
        if (manager != null && Of(standIn) != null)
            manager->DeleteObjectByIndex(standIn.Slot, 0);
    }

    private static CharacterBase* BodyOf(Character* chara)
    {
        var draw = chara == null ? null : chara->GameObject.DrawObject;
        return draw != null && draw->GetObjectType() == FFXIVClientStructs.FFXIV.Client.Graphics.Scene.ObjectType.CharacterBase ? (CharacterBase*)draw : null;
    }

    public StandInSeen Look(StandIn standIn)
    {
        var seen = new StandInSeen();
        var chara = Of(standIn);
        if (chara == null)
            return seen;

        seen.ModelChara = chara->ModelContainer.ModelCharaId;
        seen.Hidden = (chara->GameObject.RenderFlags & VisibilityFlags.Model) != 0;
        seen.Body = chara->GameObject.DrawObject != null;
        var body = BodyOf(chara);
        if (body == null)
            return seen;

        if (body->SlotCount > 0 && body->Models != null && body->Models[0] != null && body->Models[0]->ModelResourceHandle != null)
            seen.ModelFile = FileName(((ResourceHandle*)body->Models[0]->ModelResourceHandle)->FileName.AsSpan());

        seen.Bones = standIn.Bones.Find(body->Skeleton);
        return seen;
    }

    /// <summary> The file's name as text, made anew only when it changed. </summary>
    private string FileName(ReadOnlySpan<byte> name)
    {
        if (!name.SequenceEqual(lastFile))
        {
            lastFile = name.ToArray();
            lastFileText = Encoding.UTF8.GetString(name);
        }

        return lastFileText;
    }

    public bool Pose(StandIn standIn, CumStandInPose? pose)
    {
        var chara = Of(standIn);
        var draw = chara == null ? null : chara->GameObject.DrawObject;
        var body = BodyOf(chara);
        if (draw == null)
            return false;

        if (pose == null || body == null)
        {
            draw->IsVisible = false;
            return false;
        }

        var (middle, scale, shown) = StandInBones.Placement(pose);
        if (shown == 0)
        {
            draw->IsVisible = false;
            return false;
        }

        var skeleton = body->Skeleton;
        var own = OwnScale(draw, skeleton);
        var floated = NoFloat(chara);

        // Still as the game worked it out this frame, from what was written in the last one.
        if (standIn.Visible)
            CheckCulling(standIn, body, pose, own, floated);

        chara->GameObject.Position = middle;
        draw->Object.Position = middle;
        draw->Object.Scale = new Vector3(StandInBones.DrawScale(scale, own));
        if (skeleton != null)
        {
            skeleton->Transform.Position = middle;
            skeleton->Transform.Scale = new Vector3(scale);
        }

        var written = standIn.Bones.Write(skeleton, pose);
        draw->IsVisible = written;
        if (!written && Now - standIn.NoPoseToldAt > TellEveryMs)
        {
            standIn.NoPoseToldAt = Now;
            FileLog.Write($"{log}: stand-in #{standIn.Index} is hidden with {shown} pieces on it: its skeleton has no pose in step");
        }

        return written;
    }

    /// <summary> What the game makes the skeleton's scale of the draw object's by: the model's own scale and its global one together. Read before either is written. </summary>
    private static float OwnScale(DrawObject* draw, Skeleton* skeleton)
        => skeleton == null ? 1f : ((Vector3)skeleton->Transform.Scale).Y / ((Vector3)draw->Object.Scale).Y;

    /// <summary> Says in the log when the sphere the game culls the stand-in by does not hold its pieces: they can then vanish while in view. </summary>
    private void CheckCulling(StandIn standIn, CharacterBase* body, CumStandInPose pose, float own, float floated)
    {
        if (Now - standIn.CullToldAt <= TellEveryMs)
            return;

        FFXIVClientStructs.FFXIV.Common.Math.SphereBounds sphere = default;
        body->ComputeSphereBounds(&sphere);
        Vector3 centre = sphere.CenterPoint;
        var outside = StandInBones.Outside(pose, centre, sphere.Radius);
        if (outside == 0)
            return;

        standIn.CullToldAt = Now;
        var (middle, scale, shown) = StandInBones.Placement(pose);
        var off = centre - middle;
        FileLog.Write($"{log}: stand-in #{standIn.Index}: {outside} of {shown} pieces are outside the sphere the game culls it by (radius {sphere.Radius:F2} m, "
                      + $"{off.Length():F2} m off their middle: {off.X:F2} {off.Y:F2} {off.Z:F2}, floated {floated:F2}; scale {scale:F2}, the model's own {own:F2}; zone {Territory})");
    }

    public bool ReadBack(StandIn standIn, int bone, out Vector3 world)
    {
        world = default;
        var body = BodyOf(Of(standIn));
        return body != null && standIn.Bones.ReadBack(body->Skeleton, bone, out world);
    }
}
