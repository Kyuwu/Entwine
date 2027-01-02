using System;

namespace Entwine.Recording;

/// <summary> What the two rows of record mode show, and what pressing them does. </summary>
internal sealed class RecordView
{
    /// <summary> What the camera does while it is filmed. </summary>
    public const int Still = 0, Drifts = 1, Glides = 2;

    /// <summary> Record with OBS is switched on in the settings: only then there is anything of it. </summary>
    public bool Offered { get; set; }

    /// <summary> Record mode is on: its rows and the frame show. </summary>
    public bool On { get; set; }

    /// <summary> A recording goes on, from the press to the saved video; and what is on the screen goes into it just now. </summary>
    public bool Busy { get; set; }
    public bool Filming { get; set; }

    /// <summary> The button: two words, what it says under the mouse, whether it does anything, whether it stops, and how much is done, 0 to 1. </summary>
    public string Word { get; set; } = "Record";
    public string Under { get; set; } = string.Empty;
    public string Tip { get; set; } = string.Empty;
    public bool May { get; set; } = true;
    public bool Stops { get; set; }
    public float Part { get; set; }

    /// <summary> The shape picked (<see cref="FrameBox.Shapes"/>), what the three switches say, and why the camera cannot be picked; empty while it can. </summary>
    public int Shape { get; set; }
    public string Length { get; set; } = string.Empty;
    public string Fade { get; set; } = string.Empty;
    public int Camera { get; set; }
    public string CameraNot { get; set; } = string.Empty;

    /// <summary> Told where the intimate menu lies, and the small window with the rows, each time it is drawn. </summary>
    public Action<System.Numerics.Vector2, System.Numerics.Vector2>? MenuLies { get; set; }
    public Action<System.Numerics.Vector2, System.Numerics.Vector2>? SmallLies { get; set; }

    /// <summary> Where the small window has to be now, as it takes the menu's place in the middle of a film; null for where the user has it. </summary>
    public System.Numerics.Vector2? SmallTo { get; set; }

    public Action<bool>? Turn { get; set; }
    public Action? Press { get; set; }
    public Action<int>? PickShape { get; set; }

    /// <summary> The next one (1) or the one before (-1). </summary>
    public Action<int>? StepLength { get; set; }
    public Action<int>? StepFade { get; set; }
    public Action<int>? StepCamera { get; set; }
}
