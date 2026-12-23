using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Entwine.Deform;
using FFXIVClientStructs.FFXIV.Common.Component.BGCollision;
using BgObject = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.BgObject;
using HousingManager = FFXIVClientStructs.FFXIV.Client.Game.HousingManager;
using ILayoutInstance = FFXIVClientStructs.FFXIV.Client.LayoutEngine.ILayoutInstance;
using InstanceType = FFXIVClientStructs.FFXIV.Client.LayoutEngine.InstanceType;
using OrientedBounds = FFXIVClientStructs.FFXIV.Common.Math.OrientedBounds;
using SceneObjectType = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.ObjectType;
using SharedGroup = FFXIVClientStructs.FFXIV.Client.LayoutEngine.Group.SharedGroupLayoutInstance;

namespace Entwine.Windows;

/// <summary> Placed furniture that has no collision for a ray to meet: each piece's parts as boxes round their loaded models. Only read, once a
/// frame, while touching things or with the trial on; the game's memory is never written and no game function but the box's own is called. </summary>
internal sealed partial class ActInput
{
    /// <summary> At most this many furnishings, parts and groups in all, and groups within groups, are read in a frame, so a bad count cannot run away. </summary>
    private const int FurnitureMost = 600, VisitsMost = 4096, GroupDeepest = 4;

    /// <summary> The state of a model's file once loaded, as the game's notes name it. </summary>
    private const byte ModelLoaded = 7;

    /// <summary> How far behind a furnishing's box the game's own surface may be and still be the one touched, in metres: next to nothing, as only furniture with none of its own has a box
    /// here, and what lies just behind it is the floor under a rug. </summary>
    private const float BoxBehind = 0.003f;

    /// <summary> Furniture whose own middle is further than this from the user is not read, in metres: past any reach, with half of a long partition to spare. </summary>
    private const float FurnitureFar = 10f;

    /// <summary> One part of a placed furnishing as read this frame: which furnishing, and the box round its loaded model. </summary>
    private readonly record struct FurniturePart(int Item, Matrix4x4 Box, Vector3 Half);

    /// <summary> What the trial says of one furnishing: its parts, those with a box, and its colliders, how many are on and open to rays, and their layers and own material. </summary>
    private struct FurnitureItem
    {
        public int Parts, Boxes, Colliders, On, Open;
        public ulong Layers, Value, Mask;
    }

    private readonly List<FurniturePart> furnitureParts = [];
    private readonly List<Vector3> bodyRoots = [];
    private readonly Dictionary<int, FurnitureItem> furnitureItems = new();
    private int furnitureFrame = -1, furnitureVisits;
    private (int Items, int Parts, int Boxes) furnitureCount;

    /// <summary> Reads the placed furniture, once a frame: each furnishing's parts and their boxes, and for the trial their colliders' plain fields. </summary>
    private unsafe void GatherFurniture()
    {
        var frame = ImGui.GetFrameCount();
        if (frame == furnitureFrame)
            return;

        furnitureFrame = frame;
        furnitureCount = default;
        furnitureVisits = 0;
        furnitureParts.Clear();
        furnitureItems.Clear();

        // While the zone changes its furniture is taken down piece by piece: nothing of it is read then.
        if (Plugin.Condition[ConditionFlag.BetweenAreas] || Plugin.Condition[ConditionFlag.BetweenAreas51])
            return;

        var near = WorldTrial || mine == null ? new Vector3(float.NaN) : ThingPick.MiddleOf(mine.Runtime);
        try
        {
            // The furniture's manager is there only while a house's inside or its yard is loaded.
            var housing = HousingManager.Instance();
            if (housing == null || (housing->IndoorTerritory == null && housing->OutdoorTerritory == null))
                return;

            var furniture = housing->GetFurnitureManager();
            if (furniture == null)
                return;

            var things = furniture->ObjectManager.ObjectArray.Objects;
            var count = Math.Min(Math.Min(things.Length, FurnitureMost), (int)furniture->ObjectManager.ObjectArray.ObjectCount);
            for (var i = 0; i < count && furnitureVisits < VisitsMost; i++)
            {
                var thing = things[i].Value;
                if (thing == null)
                    continue;

                // Asked so that a middle that is no number, as with nobody found, leaves nothing out.
                var place = thing->Position;
                if (Vector3.DistanceSquared(new Vector3(place.X, place.Y, place.Z), near) > FurnitureFar * FurnitureFar || !thing->IsSharedGroupLoaded())
                    continue;

                furnitureCount.Items++;
                var had = furnitureParts.Count;
                GatherGroup(thing->SharedGroupLayoutInstance, i, 0);

                // Furniture with some collision of its own goes by the game's ray, which has its real shape: its boxes are not kept.
                if (furnitureItems.GetValueOrDefault(i).Colliders > 0)
                    furnitureParts.RemoveRange(had, furnitureParts.Count - had);
            }
        }
        catch (Exception)
        {
            furnitureParts.Clear();
            furnitureItems.Clear();
            furnitureCount = default;
        }
    }

    /// <summary> Reads one group of a furnishing: its parts that are shown, and the groups within it. </summary>
    private unsafe void GatherGroup(SharedGroup* group, int item, int depth)
    {
        if (group == null || depth >= GroupDeepest)
            return;

        var children = group->Instances.Instances;
        var count = children.LongCount;
        if (count <= 0 || count > VisitsMost)
            return;

        for (var k = 0; k < (int)count && ++furnitureVisits <= VisitsMost; k++)
        {
            var child = children[k].Value;
            var part = child == null ? null : child->Instance;
            if (part == null)
                continue;

            var type = part->Id.Type;
            if (type == InstanceType.SharedGroup)
            {
                GatherGroup((SharedGroup*)part, item, depth + 1);
                continue;
            }

            // A part not shown, such as a door's other state, is no surface.
            if ((type != InstanceType.BgPart && type != InstanceType.CollisionBox) || !part->IsActive)
                continue;

            var seen = furnitureItems.GetValueOrDefault(item);
            seen.Parts++;
            var collider = part->IsColliderLoaded() ? part->GetCollider() : null;
            NoteCollider(collider, collider != null && part->IsColliderActive(), ref seen);
            if (type == InstanceType.BgPart && seen.Colliders == 0 && PartBox(part, out var box, out var half))
            {
                furnitureParts.Add(new FurniturePart(item, box, half));
                furnitureCount.Boxes++;
                seen.Boxes++;
            }

            furnitureCount.Parts++;
            furnitureItems[item] = seen;
        }
    }

    /// <summary> Counts a part's collider for the trial by its plain fields only: whether it is on, open to rays, and its layers and own material. </summary>
    private static unsafe void NoteCollider(Collider* collider, bool active, ref FurnitureItem seen)
    {
        if (collider == null)
            return;

        seen.Colliders++;
        seen.On += active ? 1 : 0;
        seen.Open += (collider->VisibilityFlags & 1) != 0 && collider->Scene != null ? 1 : 0;
        seen.Layers |= collider->LayerMask;
        (seen.Value, seen.Mask) = seen.Colliders == 1 ? (collider->ObjectMaterialValue, collider->ObjectMaterialMask) : (seen.Value, seen.Mask);
    }

    /// <summary> A part's box from its loaded model: its turn and middle, and half its size along its sides. False while the model is not loaded
    /// (the game's notes warn that bounds before then crash), for a part not shown, or when the box is not one to trust or not near the shape in it. </summary>
    private static unsafe bool PartBox(ILayoutInstance* part, out Matrix4x4 box, out Vector3 half)
    {
        box = default;
        half = default;
        if (!part->IsPrimaryReady())
            return false;

        var graphics = part->GetGraphics();
        if (graphics == null || graphics->GetObjectType() != SceneObjectType.BgObject)
            return false;

        var model = (BgObject*)graphics;
        if (model->ModelResourceHandle == null || model->ModelResourceHandle->LoadState != ModelLoaded)
            return false;

        var bounds = default(OrientedBounds);
        model->ComputeOrientedBounds(&bounds);
        box = bounds.Transform;
        half = bounds.HalfExtents;
        return WorldProbe.BoxFits(box, half) && WorldProbe.BoxClose(box, half);
    }

    /// <summary> The ray against the boxes of furniture that has no collision of its own; the nearest met from outside. Furniture with some goes by the
    /// game's ray, which has its real shape. A box with somebody's shoulders or hips in it, or wholly above the user's head, is no surface to touch. </summary>
    private WorldProbe.Met? FurnitureBoxRay(Vector3 from, Vector3 way, float reach, out int part)
    {
        part = -1;
        GatherFurniture();
        if (furnitureParts.Count == 0)
            return null;

        var above = BodyRoots();
        WorldProbe.Met? best = null;
        var nearest = float.PositiveInfinity;
        for (var i = 0; i < furnitureParts.Count; i++)
        {
            var piece = furnitureParts[i];
            if (WorldProbe.Box(from, way, reach, piece.Box, piece.Half) is not { } met || WorldProbe.BoxLowest(piece.Box, piece.Half) > above || HoldsBody(piece))
                continue;

            var along = Vector3.Dot(met.Point - from, way);
            if (!(along < nearest))
                continue;

            (nearest, best, part) = (along, met, i);
        }

        return best;
    }

    /// <summary> Gathers where every body's shoulders and hips are now; and says how high above the floor the top of the user's head is, endless with no body. </summary>
    private float BodyRoots()
    {
        bodyRoots.Clear();
        var (above, scene) = (float.PositiveInfinity, plugin.Deformer.Scene);
        for (var i = 0; i < scene.Count; i++)
        {
            var other = scene[i];
            if (!other.Present || other.Hidden)
                continue;

            foreach (var limb in other.Runtime.Limbs)
            {
                if (limb.Found && (limb.Foot || limb.Standard))
                    bodyRoots.Add(limb.ShoulderWorld);
            }

            // A lamp or a plant that hangs higher than that is out of the way.
            if (ReferenceEquals(other, mine))
                above = ThingPick.OverHead(other.Runtime);
        }

        return above;
    }

    /// <summary> True when a furnishing part's box holds somebody's shoulder or hip. </summary>
    private bool HoldsBody(in FurniturePart piece)
    {
        foreach (var root in bodyRoots)
        {
            if (WorldProbe.BoxHolds(piece.Box, piece.Half, root))
                return true;
        }

        return false;
    }

    /// <summary> What the trial's box way met, in a few words: the furnishing, and its parts, boxes and colliders by their plain fields. </summary>
    private string Describe(int part)
    {
        if (part < 0 || part >= furnitureParts.Count)
            return string.Empty;

        var item = furnitureParts[part].Item;
        var seen = furnitureItems.GetValueOrDefault(item);
        var colliders = seen.Colliders == 0
            ? "no collider"
            : $"{seen.Colliders} colliders, {seen.On} on, {seen.Open} open to rays, layers {seen.Layers:X}, own {seen.Value:X}/{seen.Mask:X}";
        return $" [item {item}: {seen.Parts} parts, {seen.Boxes} boxes, {colliders}]";
    }

    /// <summary> The furniture read this frame, counted: the trial's last line. </summary>
    private string FurnitureWords()
        => furnitureCount.Items == 0 ? "furniture: none read here" : $"furniture: {furnitureCount.Items} items, {furnitureCount.Parts} parts, {furnitureCount.Boxes} boxes";

    /// <summary> Outlines a box in the world as its twelve edges, for the trial to show how well it fits; nothing when a corner is off screen. </summary>
    private static void DrawBox(ImDrawListPtr list, Matrix4x4 box, Vector3 half, uint color)
    {
        Span<Vector2> at = stackalloc Vector2[8];
        for (var i = 0; i < 8; i++)
        {
            var corner = new Vector3((i & 1) != 0 ? half.X : -half.X, (i & 2) != 0 ? half.Y : -half.Y, (i & 4) != 0 ? half.Z : -half.Z);
            if (!Plugin.GameGui.WorldToScreen(Vector3.Transform(corner, box), out at[i], out _))
                return;
        }

        for (var i = 0; i < 8; i++)
        {
            for (var bit = 1; bit < 8; bit <<= 1)
            {
                if ((i & bit) == 0)
                    list.AddLine(at[i], at[i | bit], color, 1.5f);
            }
        }
    }
}
