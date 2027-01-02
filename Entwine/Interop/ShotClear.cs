using System;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Entwine.Intimate;
using FFXIVClientStructs.FFXIV.Client.Graphics.Render;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace Entwine.Interop;

/// <summary> While the good shot is on: no names over anybody, no circle round the target or arrow over it, and none of the other windows unless the user wants them. Only what the game draws by is
/// changed, never the user's settings, so nothing of it is saved. On the game's main thread. </summary>
internal sealed unsafe class ShotClear : IShotClear
{
    /// <summary> What the game marks as it takes over another setting for the circle and the lines of targets. Read from the game's own code in December 2026. </summary>
    private const uint TargetsChanged = 0x40;

    /// <summary> The game's own windows that are hidden: the names, the arrow over the target, and the one for a target on the ground. </summary>
    private static readonly string[] Windows = ["NamePlate", "_TargetCursor", "_TargetCursorGround"];

    /// <summary> Which of those this hid, and not the game. </summary>
    private readonly bool[] gone = new bool[Windows.Length];
    private bool listens, circleGone, failed;
    private byte circleWas;
    private readonly ShotScreen screen = new();

    /// <inheritdoc/>
    public void Keep(bool clear, bool windows = false, bool chat = true, bool all = false)
    {
        screen.Keep(clear && windows, chat, all);
        clear &= !failed;
        if (!clear && !listens && !circleGone)
            return;

        try
        {
            Listen(clear);
            for (var i = 0; i < Windows.Length; i++)
                Show(i, Find(Windows[i]), !clear);
            Circle(clear);
        }
        catch (Exception e)
        {
            if (!failed)
                FileLog.Write($"shot from outside: names, the arrow and the target circle stay as they are: {e.GetType().Name}: {e.Message}");
            failed = true;
        }
    }

    /// <summary> Also hidden right before they are drawn, whatever the game did to them in this frame. With no target it closes the arrow's window as a whole, which this leaves alone. </summary>
    private void Listen(bool clear)
    {
        if (clear == listens)
            return;

        listens = clear;
        if (clear)
            Plugin.AddonLifecycle.RegisterListener(AddonEvent.PreDraw, Windows, BeforeDrawn);
        else
            Plugin.AddonLifecycle.UnregisterListener(AddonEvent.PreDraw, Windows, BeforeDrawn);
    }

    private void BeforeDrawn(AddonEvent type, AddonArgs args)
    {
        if (listens && !failed && Array.IndexOf(Windows, args.AddonName) is >= 0 and var which)
            Show(which, (AtkUnitBase*)args.Addon.Address, false);
    }

    /// <summary> Looked up each time: the game makes them anew after a loading screen. </summary>
    private static AtkUnitBase* Find(string window)
    {
        var units = RaptureAtkUnitManager.Instance();
        return units == null ? null : units->GetAddonByName(window);
    }

    /// <summary> Everything in a window hangs from one node. It is shown again only where this hid it. </summary>
    private void Show(int which, AtkUnitBase* window, bool on)
    {
        var root = window == null ? null : window->RootNode;
        if (root == null)
        {
            gone[which] &= !on;
            return;
        }

        if (on ? !gone[which] : (root->NodeFlags & NodeFlags.Visible) == 0)
            return;

        gone[which] = !on;
        root->ToggleVisibility(on);
    }

    /// <summary> As the game does itself when "Display target ring" is switched; put back to what the user has there now. </summary>
    private void Circle(bool clear)
    {
        var graphics = GraphicsConfig.Instance();
        if (graphics == null)
            return;

        if (clear && graphics->TargetCircleType != 0)
        {
            (circleWas, circleGone) = (graphics->TargetCircleType, true);
            Set(graphics, 0);
        }
        else if (!clear && circleGone)
        {
            circleGone = false;
            Set(graphics, Plugin.GameConfig.TryGet(Dalamud.Game.Config.UiControlOption.TargetCircleType, out uint has) ? (byte)has : circleWas);
        }
    }

    private static void Set(GraphicsConfig* graphics, byte to)
    {
        graphics->TargetCircleType = to;
        graphics->UpdateFlags |= TargetsChanged;
    }
}
