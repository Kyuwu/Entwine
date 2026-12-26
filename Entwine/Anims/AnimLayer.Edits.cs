using System;

namespace Entwine.Anims;

/// <summary> What a posing tool has otherwise on the bodies an animation plays on, told in the log. </summary>
internal sealed partial class AnimLayer
{
    /// <summary> Where a line for the log goes; nowhere while it is not set. </summary>
    public Action<string>? Log { get; init; }

    private readonly (int Count, string Most, float Degrees)[] toldEdits = new (int, string, float)[AnimPlay.Most];
    private readonly long[] toldEditsAt = new long[AnimPlay.Most];

    /// <summary> Not more often than this for one body, in milliseconds: who poses changes them every frame. </summary>
    private const long EditsEvery = 3000;

    private void SayEdits(int person)
    {
        var (now, was) = (play.EditsOn(person), toldEdits[person]);
        if (now.Count == was.Count && now.Most == was.Most && MathF.Abs(now.Degrees - was.Degrees) < 1f)
            return;

        var tick = Environment.TickCount64;
        if (tick - toldEditsAt[person] < EditsEvery)
            return;

        (toldEdits[person], toldEditsAt[person]) = (now, tick);
        Log?.Invoke(now.Count == 0 ? $"animations: nothing on {names[person]} is posed by hand any more"
            : $"animations: {now.Count} bone(s) on {names[person]} are posed by hand and stay so on the animation; the most is {now.Most}, by {now.Degrees:F1} degrees");
    }
}
