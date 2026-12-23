using System;
using System.Collections.Generic;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using Lumina.Excel.Sheets;

namespace Entwine.Deform;

/// <summary> Tells which characters play an emote, by reading the animations they play. </summary>
internal sealed unsafe class EmoteWatch
{
    private volatile EmoteSorter? sorter;
    private int tried;

    /// <summary> The animations of the faces of /shuteyes and /straightface, 0 until the sheets are read or where they have none. </summary>
    public (ushort Shut, ushort Plain) Faces => sorter is { } known ? (known.ShutEyesTimeline, known.StraightFaceTimeline) : default;

    /// <summary> Sorts the emotes, once: whoever calls first does the work, on its own thread, and every other call returns at once. </summary>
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
            FileLog.Write($"emotes: the shut-eyes face is animation {sorted.ShutEyesTimeline}, the plain face {sorted.StraightFaceTimeline} (0: not found, and a kiss turns the lids itself)");
        }
        catch (Exception e)
        {
            Plugin.Log.Warning(e, "Entwine could not read the emotes; hands hold on through them.");
            FileLog.Write($"emotes: could not be read, so hands hold on through them: {e.GetType().Name}: {e.Message}");
        }
    }

    /// <summary> The emote a character plays right now, read from its animation slots. </summary>
    public EmoteSeen Playing(GameObject* actor)
    {
        var known = sorter;
        if (known == null || actor == null)
            return default;

        if (actor->ObjectKind is not (ObjectKind.Pc or ObjectKind.BattleNpc or ObjectKind.EventNpc or ObjectKind.Retainer or ObjectKind.Companion))
            return default;

        return known.Read(((Character*)actor)->Timeline.TimelineSequencer.TimelineIds);
    }
}
