using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Game.Gui.Dtr;
using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Utility;
using Entwine.Windows;

namespace Entwine;

/// <summary> Entwine in the game's server info bar, at the top right: two linked rings, the name, and how many pairs are near. </summary>
internal sealed class ServerBar : IDisposable
{
    private const string Title = "Entwine";

    /// <summary> Two rings linked together: the game's own sign for merged instances. </summary>
    private const SeIconChar Rings = SeIconChar.InstanceMerged;

    /// <summary> As many names of pairs near as the tooltip says at the most. </summary>
    private const int MostNames = 8;

    private static readonly Vector4 Off = new(0.62f, 0.62f, 0.66f, 1f);
    private static readonly Vector4 TouchColour = new(0.42f, 0.78f, 1f, 1f);

    private readonly Plugin plugin;
    private IDtrBarEntry? entry;

    private bool failed;

    private (bool Show, bool On, bool Touch, bool Hidden, string Waits, IReadOnlyList<string>? Near)? shown;

    public ServerBar(Plugin plugin) => this.plugin = plugin;

    /// <summary> Every framework update: shown or hidden as its setting says, and its words when the switches change. </summary>
    public void Tick()
    {
        var config = plugin.Configuration;
        if (failed || (entry == null && !config.ServerBar))
            return;

        if (entry == null)
        {
            try
            {
                entry = Plugin.DtrBar.Get(Title);
                entry.OnClick = OnClick;
            }
            catch (Exception e)
            {
                failed = true;
                Plugin.Log.Warning(e, "Entwine could not add itself to the server info bar.");
                FileLog.Write($"server info bar entry not added: {e.Message}");
                return;
            }
        }

        (bool Show, bool On, bool Touch, bool Hidden, string Waits, IReadOnlyList<string>? Near) now = (config.ServerBar, config.Works, config.Works && plugin.Acts.KeepOn, plugin.Hidden, config.Enabled ? config.Paused : string.Empty,
            config.PairingEnabled ? plugin.Pairing.NamesHere : null);
        if (shown == now)
            return;

        shown = now;
        entry.Shown = now.Show;
        entry.Text = Words(now.On, now.Touch, now.Hidden, now.Near?.Count);
        entry.Tooltip = now.Hidden ? "Everything of Entwine is hidden on screen.\nClick: show it again." : Tip(now.On, now.Touch, now.Waits, now.Near);
    }

    /// <summary> What it says: with how many pairs are near, unless pairing is off. </summary>
    internal static SeString Words(bool on, bool touch, bool hidden, int? near)
    {
        var words = new Lumina.Text.SeStringBuilder();
        words.PushColorRgba(on ? Theme.MainSwitch : Off);
        words.Append($"{Rings.ToIconString()} Entwine{(near is { } count ? $" {count}" : string.Empty)}");
        words.PopColor();
        if (touch)
        {
            words.PushColorRgba(TouchColour);
            words.Append(" touch");
            words.PopColor();
        }

        if (hidden)
        {
            words.PushColorRgba(Off);
            words.Append(" hidden");
            words.PopColor();
        }

        return words.ToReadOnlySeString().ToDalamudString();
    }

    internal static string Tip(bool on, bool touch, string waits, IReadOnlyList<string>? near)
    {
        var state = waits.Length > 0 ? $"Entwine waits while you're {waits}." : !on ? "Entwine is off: it changes nothing."
            : touch ? "Entwine is on. Pet and hold without a key is on: a click on someone pets, holding the button holds."
            : "Entwine is on.";
        var who = near == null ? string.Empty : near.Count == 0 ? "\nNone of your pairs are near you."
            : $"\nPairs near you: {string.Join(", ", near.Take(MostNames))}{(near.Count > MostNames ? $" and {near.Count - MostNames} more" : string.Empty)}.";
        return $"{state}{who}\nClick: switch it {(on || waits.Length > 0 ? "off" : "on")}. Right-click: the main window.\nShift-click: pet and hold without a key {(touch ? "off" : "on")}.";
    }

    private void OnClick(DtrInteractionEvent click)
    {
        if (plugin.Hidden)
        {
            plugin.FlipHidden(inChat: false);
            return;
        }

        if (click.ClickType == MouseClickType.Right)
        {
            plugin.ToggleMainUi();
            return;
        }

        if (click.ModifierKeys.HasFlag(ClickModifierKeys.Shift))
        {
            plugin.FlipTouch(inChat: false);
            return;
        }

        plugin.SetEnabled(!plugin.Configuration.Enabled, announce: false);
    }

    public void Dispose()
    {
        entry?.Remove();
        entry = null;
    }
}
