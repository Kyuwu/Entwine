using System.Numerics;
using Entwine.Deform;

namespace Entwine.Sound;

/// <summary> What is heard on this screen of one round of somebody else's: the strokes of the one who gives, the pulses of its climax and a moan now and then, all from this
/// screen's own sounds, files and switches. Kept by the round it is of (<see cref="WatchedRound.Voice"/>) and gone with it. With the deformer's gate held. </summary>
internal sealed class RoundVoice
{
    /// <summary> The strokes, where no animation of the tab has them heard already. </summary>
    public SoundDirector Strokes { get; } = new();

    /// <summary> Which pulses of its climax reached the tip since the last step. </summary>
    public PulseCues Cues { get; } = new();

    public RoundMoans Moans { get; } = new();

    /// <summary> The socket the strokes were heard in at the last step (see LinkEngine.StrokeHeard). </summary>
    public SocketState? In;

    /// <summary> Where its sounds came from last; null before anything was heard. </summary>
    public Vector3? At;

    /// <summary> Whose round is heard right now, and who it is with: with nobody named, the body the plug was with last on this screen. Null for either while nothing of it is heard,
    /// and for the other one in a round alone. </summary>
    public Member? Of, With;

    /// <summary> The pulses of its climax have their sound from here right now: whatever else shows them, as the cum, plays none of its own for them. </summary>
    public bool Pulses;

    /// <summary> Nothing of it is heard this frame: the strokes are forgotten, and it begins anew when it is heard again. </summary>
    public void Hush(float dt)
    {
        Strokes.Rest(dt);
        Cues.Reset();
        Moans.Reset();
        (In, At, Of, With, Pulses) = (null, null, null, null, false);
    }
}
