using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Entwine.Deform;
using FFXIVClientStructs.FFXIV.Common.Component.BGCollision;

namespace Entwine.Windows;

internal sealed partial class ActInput
{
    /// <summary> Developer trial for touching things: shows where the pointer's ray meets the world. Not kept between sessions. </summary>
    public bool WorldTrial;

    /// <summary> A ray may land this many pixels from the pointer when sent back to the screen; more and the trial says so. </summary>
    private const float WorldOffMost = 3f;

    /// <summary> The trial's print lying on the surface: half its length and half its width, and how long the line of the facing is, in metres. </summary>
    private const float TrialLong = 0.11f, TrialWide = 0.05f, TrialOut = 0.15f;

    /// <summary> The ways the trial tries, each with a first letter of its own: the game's usual ray, the same ray keeping any material or what blocks walking,
    /// and the boxes round placed furniture. A filter value of 0 keeps what has any of the mask's bits, so a mask of 0 keeps nothing. </summary>
    private static readonly string[] TrialNames = ["A usual", "E any material", "P what blocks walking", "O boxes of furniture with no collision"];

    /// <summary> Which of the trial's ways is the boxes, whose box the trial outlines. </summary>
    private const int TrialBoxes = 3;

    private readonly string[] trialSeen = new string[TrialNames.Length];

    /// <summary> For the preview: the ray from the camera through a point of the screen, in place of the game's camera. </summary>
    internal Func<Vector2, (Vector3 From, Vector3 Way)?>? PointerSource = null;

    /// <summary> For the preview: the world's collision, in place of the game's. </summary>
    internal WorldProbe.Ray? WorldSource = null;

    /// <summary> The ray for touching things keeps what the pointer meets and what stops a body: seen in game, a bench has only the second, so the
    /// game's usual ray goes through it. A filter value of 0 keeps what has any of the mask's bits. </summary>
    private const int ThingLayers = 1;
    private const ulong ThingMask = WorldProbe.CursorBit | WorldProbe.BodyBit, ThingValue = 0;

    internal static readonly WorldProbe.Ray SolidRay = static (from, way, reach) => GameRay(from, way, reach, ThingLayers, ThingMask, ThingValue);

    /// <summary> The pointer's ray, of length one: from the preview's hook or the game's camera. </summary>
    private bool Pointer(Vector2 screen, out Vector3 from, out Vector3 way)
    {
        if (PointerSource == null)
        {
            if (!PointerRay(screen, out from, out way))
                return false;
        }
        else if (PointerSource(screen) is { } ray)
        {
            (from, way) = ray;
        }
        else
        {
            (from, way) = (default, default);
            return false;
        }

        var length = way.Length();
        if (!(length > 1e-4f) || !float.IsFinite(length))
            return false;

        way /= length;
        return true;
    }

    /// <summary> One ray against the world for touching things: the preview's made-up world, or the game's collision, and the boxes round placed
    /// furniture that has none. </summary>
    private WorldProbe.Met? Cast(Vector3 from, Vector3 way, float reach)
        => WorldSource != null ? WorldSource(from, way, reach)
            : WorldProbe.Touched(WorldProbe.Seen(SolidRay, from, way, reach), FurnitureBoxRay(from, way, reach, out _), from, way, BoxBehind);

    /// <summary> The game's own surfaces alone, without the boxes round furniture: asked while the bodies are posed, when no list of furniture is read. </summary>
    internal WorldProbe.Met? Surface(Vector3 from, Vector3 way, float reach) => WorldSource != null ? WorldSource(from, way, reach) : WorldProbe.Seen(SolidRay, from, way, reach);

    /// <summary> The trial's way of the given number, as a ray; for the boxes, which part it met. </summary>
    private WorldProbe.Met? TrialRay(int which, Vector3 from, Vector3 way, float reach, out int part)
    {
        part = -1;
        return which switch
        {
            0 => GameRay(from, way, reach, 1, 0x4000, 0x4000),
            1 => GameRay(from, way, reach, 1, ulong.MaxValue, 0),
            2 => GameRay(from, way, reach, 1, 0x2000, 0),
            _ => FurnitureBoxRay(from, way, reach, out part),
        };
    }

    /// <summary> Draws the trial: a print lying where touching would land, a line the way it faces, and what each of the trial's rays met. </summary>
    private void DrawWorldTrial(ImDrawListPtr list, Vector2 mouse)
    {
        if (!WorldTrial || !plugin.Configuration.DeveloperTools || (!catcherHovered && ImGui.IsWindowHovered(ImGuiHoveredFlags.AnyWindow)))
            return;

        if (!PointerRay(mouse, out var from, out var way))
        {
            TrialWords(list, mouse, "no camera", Theme.Faint);
            return;
        }

        var boxPart = -1;
        for (var i = 0; i < TrialNames.Length; i++)
        {
            var (n, part) = (i, -1);
            var why = WorldProbe.Find((f, w, r) => TrialRay(n, f, w, r, out part), from, way, out var met);
            trialSeen[i] = $"{TrialNames[i]}: {(why ?? $"{met.Kind} {met.Distance:F2} m{(i == TrialBoxes ? Describe(part) : $", {met.Material:X}")}")}";
            boxPart = i == TrialBoxes && why == null ? part : boxPart;
        }

        // The box the boxes' way met, outlined, to show how well it fits the furnishing.
        if (boxPart >= 0 && boxPart < furnitureParts.Count)
            DrawBox(list, furnitureParts[boxPart].Box, furnitureParts[boxPart].Half, Theme.U32(Theme.Faint, 0.9f));

        // Where touching would land, as the touch itself looks for it, only further out.
        var each = $"{string.Join("\n", trialSeen)}\n{FurnitureWords()}";
        if (WorldProbe.Find(CastRay, from, way, out var spot) is { } none)
        {
            TrialWords(list, mouse, $"touch: {none}\n{each}", Theme.Faint);
            return;
        }

        var seen = Plugin.GameGui.WorldToScreen(spot.Point, out var back, out _);
        var off = seen ? Vector2.Distance(back, mouse) : float.NaN;
        var good = seen && off <= WorldOffMost;
        var tone = good ? Theme.Lilac : Theme.Warn;

        // On the ground the print points away from the camera, on anything steeper upward.
        WorldProbe.Lay(spot.Normal, spot.Tilt < WorldProbe.FloorTo ? way : Vector3.UnitY, out var along, out var across);
        var middle = spot.Point + spot.Normal * 0.004f;
        Span<Vector2> corners = stackalloc Vector2[4];
        var whole = true;
        for (var i = 0; i < 4; i++)
        {
            var corner = middle + along * (i is 0 or 3 ? TrialLong : -TrialLong) + across * (i < 2 ? TrialWide : -TrialWide);
            whole &= Plugin.GameGui.WorldToScreen(corner, out corners[i], out _);
        }

        if (whole)
        {
            list.AddQuadFilled(corners[0], corners[1], corners[2], corners[3], Theme.U32(tone, 0.14f));
            list.AddQuad(corners[0], corners[1], corners[2], corners[3], Dark(1f), 3f);
            list.AddQuad(corners[0], corners[1], corners[2], corners[3], Theme.U32(tone, 0.95f), 1.5f);
        }

        if (seen && Plugin.GameGui.WorldToScreen(spot.Point + spot.Normal * TrialOut, out var tip, out _))
        {
            list.AddLine(back, tip, Dark(1f), 3f);
            list.AddLine(back, tip, Theme.U32(tone, 0.95f), 1.5f);
            list.AddCircleFilled(back, 3.5f, Theme.U32(tone, 1f));
        }

        var words = $"touch: {spot.Kind}, tips {spot.Tilt:F0} deg, {spot.Distance:F2} m, by {(spot.Material == 0 ? "a box" : "the ray")}{(spot.ByCorners ? ", facing from its corners" : string.Empty)}";
        words = good ? words : seen ? $"{words}\nthe ray lands {off:F0} px from the pointer" : $"{words}\nthe spot is not on screen";
        TrialWords(list, mouse, $"{words}\n{each}", tone);
    }

    private static void TrialWords(ImDrawListPtr list, Vector2 mouse, string words, Vector4 tone)
    {
        var at = mouse + new Vector2(18f, 14f);
        list.AddText(at + Vector2.One, Dark(1.6f), words);
        list.AddText(at, Theme.U32(tone, 1f), words);
    }

    /// <summary> The ray from the game's camera through a point of the screen. </summary>
    private static unsafe bool PointerRay(Vector2 screen, out Vector3 from, out Vector3 way)
    {
        (from, way) = (default, default);
        try
        {
            var cameras = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.CameraManager.Instance();
            var camera = cameras == null ? null : cameras->CurrentCamera;
            if (camera == null)
                return false;

            var ray = camera->ScreenPointToRay(screen - ImGui.GetMainViewport().Pos);
            (from, way) = (ray.Origin, ray.Direction);
            return float.IsFinite(from.X + from.Y + from.Z) && way.LengthSquared() > 1e-6f;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary> The game's own ray against the world's collision, asking the given layers and material filter (mask and value). </summary>
    private static unsafe WorldProbe.Met? GameRay(Vector3 from, Vector3 way, float reach, int layers, ulong mask, ulong value)
    {
        try
        {
            var framework = FFXIVClientStructs.FFXIV.Client.System.Framework.Framework.Instance();
            var module = framework == null ? null : framework->BGCollisionModule;
            if (module == null || module->SceneManager == null)
                return null;

            var hit = default(RaycastHit);
            var filter = stackalloc ulong[2];
            (filter[0], filter[1]) = (mask, value);
            return module->RaycastMaterialFilter(&hit, &from, &way, reach, layers, (int*)filter)
                ? new WorldProbe.Met(hit.Point, hit.Normal, hit.V1, hit.V2, hit.V3, hit.Material)
                : null;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
