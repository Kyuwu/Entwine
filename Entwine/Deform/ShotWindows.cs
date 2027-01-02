using System;
using System.Collections.Generic;

namespace Entwine.Deform;

/// <summary> Which of the game's windows a good shot goes without: whatever is always on the screen, and every window that was open as it began. One that opens later was
/// asked for, and shows. </summary>
internal sealed class ShotWindows
{
    /// <summary> Those that were open as it began, and still are; and the same as far as this frame has come. </summary>
    private HashSet<ushort> open = [], now = [];
    private bool first;

    /// <summary> Before the windows of a frame are asked for; first: of the first frame it hides any. </summary>
    public void Next(bool first)
    {
        (this.first, open, now) = (first, now, open);
        now.Clear();
    }

    /// <summary> Whether this one is hidden now. "name" is the game's own, "shows": the game has it open, "chat": the chat stays,
    /// "all": it is filmed, so those that opened later are hidden too and show again after it. </summary>
    public bool Hides(ushort id, ReadOnlySpan<byte> name, bool shows, bool chat, bool all = false)
    {
        if (name.StartsWith("ChatLog"u8))
            return !chat;
        if (Waits(name) || Covers(name))
            return false;
        if (Always(name))
            return true;
        if (!shows)
            return false;
        if (!first && !open.Contains(id))
            return all;

        now.Add(id);
        return true;
    }

    /// <summary> It waits for an answer, which a key may give unseen; and the menu of a gamepad. </summary>
    private static bool Waits(ReadOnlySpan<byte> name)
        => name.SequenceEqual("SelectYesno"u8) || name.SequenceEqual("SelectOk"u8) || name.SequenceEqual("SelectString"u8) || name.SequenceEqual("SelectIconString"u8)
           || name.SequenceEqual("InputNumeric"u8) || name.SequenceEqual("InputString"u8) || name.SequenceEqual("ContentsFinderConfirm"u8) || name.SequenceEqual("Trade"u8)
           || name.SequenceEqual("Talk"u8) || name.SequenceEqual("_MainCross"u8);

    /// <summary> No window, but what the game lays over the whole picture, such as the dark of a loading screen. </summary>
    private static bool Covers(ReadOnlySpan<byte> name)
        => name.SequenceEqual("FadeBack"u8) || name.SequenceEqual("FadeMiddle"u8) || name.SequenceEqual("LetterBox"u8) || name.SequenceEqual("FilterSystem"u8)
           || name.SequenceEqual("ScreenFrameSystem"u8) || name.SequenceEqual("NowLoading"u8);

    /// <summary> The bars, the map, the lists and all the rest that is on the screen without being opened. </summary>
    private static bool Always(ReadOnlySpan<byte> name)
        => name.StartsWith("_"u8) || name.StartsWith("JobHud"u8) || name.SequenceEqual("NamePlate"u8) || name.SequenceEqual("OperationGuide"u8);
}
