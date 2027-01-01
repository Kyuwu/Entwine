using System;
using System.Numerics;

namespace Entwine.Portraits;

/// <summary> The colours somebody chose for themselves, as the game has them: made for light and not for a screen. </summary>
internal readonly record struct BodyColours(Vector3 Skin, Vector3 Hair, Vector3 Strands, Vector3 Iris);

/// <summary> The game's chart of the colours people can pick (human.cmp), by the numbers a character has them under. </summary>
internal static class ColourChart
{
    public const string File = "chara/xls/charamake/human.cmp";

    /// <summary> Where in what somebody picked each of these is. </summary>
    private const int Gender = 1, Clan = 4, Highlights = 7, Skin = 8, Eye = 9, Hair = 10, Streaks = 11;

    /// <summary> Each clan has a block for men and for women, of five charts each; those of skin and hair are the last two. Streaks have one chart for all, after that of the eyes. </summary>
    private const int Chart = 256, Charts = 5, SkinChart = 3, HairChart = 4;

    /// <summary> They have streaks in their hair. </summary>
    public static bool Streaked(ReadOnlySpan<byte> picked) => (picked[Highlights] & 0x80) != 0;

    public static BodyColours Of(ReadOnlySpan<byte> picked, ReadOnlySpan<byte> chart)
    {
        var block = (picked[Clan] * 2 + Math.Min((int)picked[Gender], 1)) * Charts;
        var hair = At(chart, (block + HairChart) * Chart + picked[Hair]);
        return new BodyColours(At(chart, (block + SkinChart) * Chart + picked[Skin]), hair, Streaked(picked) ? At(chart, Chart + picked[Streaks]) : hair, At(chart, picked[Eye]));
    }

    /// <summary> As light, where the chart has it as it is on a screen; grey for one that is not on it. </summary>
    private static Vector3 At(ReadOnlySpan<byte> chart, int place)
    {
        if (4 * place + 3 > chart.Length)
            return new Vector3(0.4f);
        var colour = new Vector3(chart[4 * place], chart[4 * place + 1], chart[4 * place + 2]) / 255f;
        return colour * colour;
    }
}
