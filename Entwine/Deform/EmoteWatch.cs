using System;
using System.Collections.Generic;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using Lumina.Excel.Sheets;

namespace Entwine.Deform;

/// <summary>
/// Tells which characters play an emote, by reading the animations they play. The game plays an emote as one or more
/// ActionTimeline rows, and keeps each animation a character plays in one of the slots of its timeline sequencer
/// (Character.Timeline.TimelineSequencer.TimelineIds). Once, from the Emote sheet, every ActionTimeline row an emote
/// can play is sorted into one that is over by itself or one that loops (<see cref="EmoteSorter"/>); then each frame a
/// character's slots are looked up in that. Only game memory is read, never written; anything that cannot be read
/// counts as no emote.
/// </summary>
internal sealed unsafe class EmoteWatch
{
    // Made once, read from the render thread afterwards: it is never changed once set.
    private volatile EmoteSorter? sorter;
    private int tried;

    /// <summary>
    /// Sorts the emotes, once: whoever calls first does the work, on its own thread, and every other call returns at
    /// once. Until it is done, and if the emotes could not be read, nobody plays one.
    /// </summary>
    public void Build()
    {
        if (System.Threading.Interlocked.Exchange(ref tried, 1) != 0)
            return;

        try
        {
            var rows = new List<EmoteRow>();
            var animations = new List<(ushort, string, bool)>();
            foreach (var emote in Plugin.Data.GetExcelSheet<Emote>())
            {
                animations.Clear();
                foreach (var timeline in emote.ActionTimeline)
                {
                    if (timeline.RowId == 0 || timeline.RowId > ushort.MaxValue || !timeline.IsValid)
                        continue;

                    var row = timeline.Value;
                    animations.Add(((ushort)timeline.RowId, row.Key.ToString(), row.Pause));
                }

                if (animations.Count > 0)
                    rows.Add(new EmoteRow(emote.RowId, emote.Name.ToString(), emote.EmoteMode.RowId, animations.ToArray()));
            }

            var sorted = EmoteSorter.Sort(rows);
            sorter = sorted;
            FileLog.Write($"emotes: {sorted.Once.Count} animations of emotes that are over by themselves make hands let go; {sorted.Loops.Count} of looping emotes do not");
        }
        catch (Exception e)
        {
            // Without the table nobody ever plays an emote: hands simply hold on through them, as before.
            Plugin.Log.Warning(e, "Entwine could not read the emotes; hands hold on through them.");
            FileLog.Write($"emotes: could not be read, so hands hold on through them: {e.GetType().Name}: {e.Message}");
        }
    }

    /// <summary>
    /// The emote a character plays right now, read from its animation slots. None for a null pointer, for anything
    /// that is not a character, and while the emotes are not known.
    /// </summary>
    public EmoteSeen Playing(GameObject* actor)
    {
        var known = sorter;
        if (known == null || actor == null)
            return default;

        // Only characters have a timeline sequencer to read.
        if (actor->ObjectKind is not (ObjectKind.Pc or ObjectKind.BattleNpc or ObjectKind.EventNpc or ObjectKind.Retainer or ObjectKind.Companion))
            return default;

        return known.Read(((Character*)actor)->Timeline.TimelineSequencer.TimelineIds);
    }
}
