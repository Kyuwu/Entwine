using System;
using System.Collections.Generic;
using System.Text;
using Entwine.Deform;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace Entwine.Interop;

/// <summary> While the good shot is on: the game's windows are out of the picture, and the mouse goes through them. None is closed, and nothing of it is saved. On the game's main thread. </summary>
internal sealed unsafe class ShotScreen
{
    /// <summary> Each window has twelve marks, and with any of them the game neither draws it nor finds it under the mouse. It uses 0x1, 0x4, 0x8, 0x10, 0x20 and 0x40 itself, and this one nowhere:
    /// read from its own code in January 2027. </summary>
    private const ushort Mark = 0x400;

    private readonly ShotWindows windows = new();
    private bool on, failed;

    /// <summary> Once a frame: the windows are hidden, with the chat or without it, or as the game has them. "all": also those the user opened since. </summary>
    public void Keep(bool hide, bool chat, bool all = false)
    {
        hide &= !failed;
        if (!hide && !on)
            return;

        try
        {
            var units = RaptureAtkUnitManager.Instance();
            if (units == null)
                return;

            var first = !on;
            on = hide;
            windows.Next(first);

            // Nobody types into a chat they do not see.
            chat |= hide && RaptureAtkModule.Instance() is var module && module != null && module->IsTextInputActive();
            var told = hide && first ? new List<string>() : null;
            ref var loaded = ref units->AllLoadedUnitsList;
            var entries = loaded.Entries;
            for (var i = 0; i < Math.Min((int)loaded.Count, entries.Length); i++)
                if (entries[i].Value is var window && window != null)
                    Put(window, hide, chat, all, told);

            if (told != null)
                FileLog.Write($"shot from outside: {told.Count} windows that were open are hidden{(told.Count > 0 ? $" ({string.Join(", ", told)})" : string.Empty)}, {(chat ? "the chat stays" : "the chat too")}");
        }
        catch (Exception e)
        {
            if (!failed)
                FileLog.Write($"shot from outside: the game's windows stay as they are: {e.GetType().Name}: {e.Message}");
            failed = true;
        }
    }

    private void Put(AtkUnitBase* window, bool hide, bool chat, bool all, List<string>? told)
    {
        var name = (ReadOnlySpan<byte>)window->Name;
        name = name.IndexOf((byte)0) is >= 0 and var end ? name[..end] : name;

        // Open, or opening.
        var shows = (window->Flags198 >> 20 & 0xE) == 2;
        if (!hide || !windows.Hides(window->Id, name, shows, chat, all))
        {
            window->VisibilityFlags &= unchecked((ushort)~Mark);
            return;
        }

        window->VisibilityFlags |= Mark;
        if (shows)
            told?.Add(Encoding.UTF8.GetString(name));
    }
}
