using System.Numerics;

namespace Entwine.Cum;

/// <summary> Where a stand-in is in its life. </summary>
internal enum StandInStage : byte
{
    /// <summary> Made in the object table; Penumbra does not know it yet. </summary>
    Made,

    /// <summary> It has its look's collection and waits to be drawn. </summary>
    Assigned,

    /// <summary> Drawn; its model and bones are not checked yet. </summary>
    Drawing,

    /// <summary> Its model is ours and has all 256 cum bones: its pieces are posed and shown. </summary>
    Ready,
}

/// <summary> One stand-in: a character made on this computer alone, drawn with the cum model, posed piece by piece. </summary>
internal sealed class StandIn
{
    public int Look;

    /// <summary> Which of its look's stand-ins it is: the look's k-th pose of a frame goes on it. </summary>
    public int K;

    /// <summary> Its slot with the game's client objects, and its place in the object table. </summary>
    public ushort Slot, Index;

    /// <summary> Where it was made in memory: a slot holding anything else is not it any more. </summary>
    public nint Address;

    public StandInStage Stage;
    public long MadeAt, StageAt, LastWantedAt, CheckedAt;

    /// <summary> Frames seen since it was drawn: it is checked a few frames in. </summary>
    public int Frames;

    /// <summary> Redraws asked for because its model was not right. </summary>
    public int Tries;

    /// <summary> The drawn model's file as last seen, for Diagnostics. </summary>
    public string ModelFile = string.Empty;

    public bool ModelRight;

    /// <summary> How many of the 256 cum bones its skeleton had when last checked. </summary>
    public int BonesFound;

    /// <summary> Pieces shown in the last frame, and whether it was. </summary>
    public int Used;

    public bool Visible;

    public string LastError = string.Empty;

    /// <summary> Its own bone writer, with the bone places of the skeleton it has. </summary>
    public readonly StandInBones Bones = new();

    /// <summary> Given a pose in this frame's render pass. </summary>
    public bool Posed;

    /// <summary> When the log last said the game's culling sphere missed pieces, or that there was no pose to write into. </summary>
    public long CullToldAt = long.MinValue / 2, NoPoseToldAt = long.MinValue / 2;
}

/// <summary> What a stand-in's body shows, as read from the game. </summary>
internal struct StandInSeen
{
    /// <summary> It has a body (a draw object) at all. </summary>
    public bool Body;

    /// <summary> The game hides it for a redraw (its render flags say so). </summary>
    public bool Hidden;

    /// <summary> The model it was given, as the game has it now. </summary>
    public int ModelChara;

    /// <summary> The drawn model's file: a Penumbra path ends with our file's name. Null when there is no model to read. </summary>
    public string? ModelFile;

    /// <summary> Cum bones its skeleton has (0 to 256). </summary>
    public int Bones;
}

/// <summary> A new stand-in as the game made it: its slot, place in memory and in the object table; Slot is <see cref="NoSlot"/> when none was free. </summary>
internal readonly record struct MadeStandIn(uint Slot, nint Address, ushort Index)
{
    public const uint NoSlot = 0xFFFFFFFF;

    public bool Made => Slot != NoSlot && Address != 0;
}

/// <summary> When a stand-in was last made and last drawn, shared by everything that makes them:
/// two loading at once took each other's files, so they take turns (see <see cref="CumStandIns.MakeEveryMs"/>). </summary>
internal sealed class StandInTurns
{
    public long MadeAt = long.MinValue / 2, DrawnAt = long.MinValue / 2;
}

/// <summary> What the stand-ins need from the game; the checks use a made-up one.
/// Called on the game's main thread only. </summary>
internal interface IStandInWorld
{
    /// <summary> Milliseconds, as Environment.TickCount64. </summary>
    long Now { get; }

    bool InGPose { get; }

    uint Territory { get; }

    /// <summary> Logged in, standing in the world with a body, not between areas or in a cutscene: objects can be made. </summary>
    bool Steady { get; }

    /// <summary> The user's character: where it stands and which way it faces (radians, as the game's rotation). </summary>
    bool Player(out Vector3 at, out float facing);

    /// <summary> A new client character set up as a stand-in at <paramref name="at"/>: the host model, no name, not targetable. In GPose not in the slot posing tools skip. </summary>
    MadeStandIn Make(Vector3 at, bool gpose);

    /// <summary> The stand-in's slot still holds the very character that was made there. </summary>
    bool Still(StandIn standIn);

    /// <summary> Every tick: not targetable, no name, never the game's target. </summary>
    void Keep(StandIn standIn);

    bool ReadyToDraw(StandIn standIn);

    /// <summary> Gives it the host model again and draws it. </summary>
    void Draw(StandIn standIn);

    /// <summary> Takes its body away (DisableDraw). </summary>
    void Hide(StandIn standIn);

    /// <summary> Deletes it from the game's client objects. </summary>
    void Delete(StandIn standIn);

    StandInSeen Look(StandIn standIn);

    /// <summary> Places the stand-in, writes its bones and shows it; with no pose it is hidden.
    /// False when it has no skeleton to write to. </summary>
    bool Pose(StandIn standIn, CumStandInPose? pose);

    /// <summary> Where a piece's middle is in the world as the stand-in's skeleton holds it now. </summary>
    bool ReadBack(StandIn standIn, int bone, out Vector3 world);
}
