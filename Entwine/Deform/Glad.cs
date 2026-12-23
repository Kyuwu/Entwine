using System;

namespace Entwine.Deform;

internal sealed partial class Member
{
    /// <summary> How glad its ears and its tail show it, 0 to 1, eased: for a kiss, a hug, and what is done to it and by it. </summary>
    public float Glad, GladVelocity;

    /// <summary> Its clock while glad, in seconds, and how far its tail's wag has come, in turns: the wag gets quicker without a jump. </summary>
    public float GladClock, WagTurns;

    /// <summary> When its ears twitch next on that clock, and how long ago they last did, in seconds. </summary>
    public float EarsNext, EarsTwitched = 10f;

    /// <summary> Which ear twitched last, 0 left, 1 right, 2 both; and how many twitches there were. </summary>
    public int EarsWhich, EarsCount;
}

/// <summary> Ears and a tail that show it: the ears fold back a little and twitch now and then, the tail wags, for a kiss, a hug, and for what the faces are made for. </summary>
internal sealed partial class LinkEngine
{
    /// <summary> How long it takes to come and go, in seconds; and how glad a kiss and a hug make it at the most. </summary>
    public const float GladTime = 0.7f, GladForKiss = 0.7f, GladForHug = 0.35f;

    /// <summary> The wag: how far each bone of the tail sways, in degrees, how often when calm and when it is most excited, in turns a second, and how far the tail lifts at a climax, in degrees a bone. </summary>
    public const float WagSway = 3.5f, WagHertz = 1.1f, WagHertzMost = 2.4f, WagLift = 3f;

    /// <summary> The ears: how far they fold back and how far one twitches, in degrees; and the least and the most time between two twitches, in seconds. </summary>
    public const float GladEarFold = 4f, GladEarTwitch = 8f, EarsApartLeast = 1.4f, EarsApartMost = 4.2f;

    /// <summary> Settles how glad a character's ears and tail are this frame, from the frame before. With "Reacts" off, or in an emote, not at all. </summary>
    private void SettleGlad(Member member, float dt)
    {
        var react = member.React;
        var (want, quick) = (0f, 0f);
        if (AutoReactions && member.Setup.Reacts && !member.InEmote)
        {
            want = MathF.Max(GladForKiss * MathF.Max(member.KissFace, member.KissEyes), GladForHug * member.HugWeight);
            if (!member.NoAdult)
            {
                quick = Math.Clamp(MathF.Max(0.5f * react.Excite, react.Peak), 0f, 1f);
                want = MathF.Max(want, MathF.Max(MathF.Max(react.Face, react.Peak), MathF.Max(MathF.Min(react.Excite, 1f), 0.7f * MathF.Min(react.Level, 1f))));
            }
        }

        want = float.IsFinite(want) ? Math.Clamp(want, 0f, 1f) : 0f;
        if (want <= 0f && member.Glad <= 0f)
            return;

        member.Glad = DeformMath.Ease(member.Glad, want, ref member.GladVelocity, dt, GladTime);
        if (!float.IsFinite(member.Glad) || (want <= 0f && member.Glad < 1e-3f))
        {
            member.Glad = member.GladVelocity = member.GladClock = member.WagTurns = member.EarsNext = 0f;
            member.EarsTwitched = 10f;
            return;
        }

        member.GladClock += dt;
        member.WagTurns = (member.WagTurns + dt * (WagHertz + (WagHertzMost - WagHertz) * quick)) % 1f;
        member.EarsTwitched += dt;
        if (member.GladClock < member.EarsNext)
            return;

        // Now one ear, now the other, now both, and never at an even pace: each character its own, by its name.
        var chance = (PaceOf(member.Label) ^ unchecked((uint)(member.EarsCount * 19349663))) % 1000u / 1000f;
        if (member.EarsNext > 0f)
            (member.EarsTwitched, member.EarsWhich) = (0f, member.EarsCount % 3);
        member.EarsCount++;
        member.EarsNext = member.GladClock + (EarsApartLeast + (EarsApartMost - EarsApartLeast) * chance) * (1f - 0.4f * quick);
    }

    /// <summary> A number for a name, the same in every run and on every screen: not how many characters came before this one. </summary>
    private static uint PaceOf(string? name)
    {
        var pace = 2166136261u;
        foreach (var letter in name ?? string.Empty)
            pace = unchecked((pace ^ letter) * 16777619u);
        return pace;
    }
}
