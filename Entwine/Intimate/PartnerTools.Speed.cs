using System;
using System.Collections.Generic;
using Entwine.Deform;

namespace Entwine.Intimate;

/// <summary> The animation speed a character's setup asks for: the user's own and their companions', as they set it, and their pairs', as their pairs set it. Played on this screen; each pair plays it on theirs. </summary>
internal sealed partial class PartnerTools
{
    private readonly List<PaceAsk> speedAsks = new();
    private readonly HashSet<string> speedsSaid = new(StringComparer.Ordinal);
    private bool speedHeld;
    private volatile bool speedAsked;
    private string? speedFailure;

    /// <summary> True while some character here has a speed of its own, so the speed writer may run. </summary>
    public bool SpeedAsked => speedFailure == null && speedAsked;

    /// <summary> The speed a character plays its looping animations at, as its setup or its owner asks: 1 is the game's own. </summary>
    public float SpeedOf(SceneMember member)
    {
        var asked = plugin.Companions?.MirrorSpeed(member.Name) ?? member.Runtime.Setup.AnimSpeed;
        return HandSpeed.Clamp(asked);
    }

    /// <summary> Once a frame: every character here with a speed of its own plays at it, beside intimate mode's pace while that runs; the game's own speed comes back when none is asked for. </summary>
    private void FrameSpeedSafely(IReadOnlyList<SceneMember> scene, SceneMember? own, bool live, float dt)
    {
        if (speedFailure != null)
            return;

        try
        {
            speedAsks.Clear();
            for (var i = 0; live && i < scene.Count; i++)
            {
                var member = scene[i];
                var held = Held.Has(member.Address, member.Slot.IsSet ? member.Slot.ObjectIndex : -1);
                if (held && Held.Follows && plugin.Intimate is { Busy: true } && member.Slot.IsSet && speedAsks.Count < PaceModel.MostTracks - 2)
                    speedAsks.Add(Held.Ask(TargetOf(member), PaceTarget.None, 1f));

                // Under an animation of Entwine's own the game's goes on as it is: that one takes the user's speed itself.
                var speed = held || member.Runtime.Animated ? 1f : SpeedOf(member);

                // In a round of their own with somebody else their loop goes at that round's pace, as on their own screen.
                var round = !held && !member.Runtime.Animated && !ReferenceEquals(member, own) ? member.Runtime.WatchedShare : 0f;
                if (round > 0f)
                    speed = PaceModel.Clamp(speed + (member.Runtime.WatchedPace - speed) * round);
                var set = HandSpeed.Set(speed);
                if (set && member.Slot.IsSet && speedAsks.Count < PaceModel.MostTracks - 2)
                    speedAsks.Add(new PaceAsk(TargetOf(member), speed));
                if (set == speedsSaid.Contains(member.Name))
                    continue;

                if (set)
                {
                    speedsSaid.Add(member.Name);
                    FileLog.Write($"animation speed: {member.Name} plays at {speed * 100f:F0} %{(ReferenceEquals(member, own) ? string.Empty : member.FromCompanion ? " (a companion)" : round > 0f ? " (their round's pace)" : " (as their setup says)")}");
                }
                else
                {
                    speedsSaid.Remove(member.Name);
                    FileLog.Write($"animation speed: {member.Name} plays at the game's own speed again");
                }
            }

            speedAsked = speedAsks.Count > 0;
            var service = plugin.Intimate;
            var pace = service?.Pace;
            if (pace is not { Works: true })
                return;

            if (service is { Busy: true })
            {
                pace.Beside(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(speedAsks));
                speedHeld = false;
            }
            else if (speedAsks.Count > 0)
            {
                pace.WriteAll(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(speedAsks), dt);
                speedHeld = true;
            }
            else if (speedHeld)
            {
                speedHeld = false;
                pace.GiveBack();
            }
        }
        catch (Exception e)
        {
            speedFailure = $"{e.GetType().Name}: {e.Message}";
            (speedAsked, speedHeld) = (false, false);
            FileLog.Write($"animation speed: speeds from setups switched off for this session ({speedFailure})");
        }
    }
}
