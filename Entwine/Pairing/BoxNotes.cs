using System;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Entwine.Pairing;

/// <summary> What a live box can have in it, as the page of what pairs get tells it apart (PairService.Report). </summary>
[Flags]
internal enum BoxParts : ushort
{
    None = 0,

    /// <summary> A hand or foot of the writer's on the one who reads it, on somebody else, on the writer's own body, and on a thing. </summary>
    OnReader = 1,
    OnOthers = 2,
    OnSelf = 4,
    OnThings = 8,

    Intimate = 16,
    Cum = 32,

    /// <summary> A press of Sync; and Adjust while it is on: one that says it is off counts as nothing. </summary>
    Sync = 64,
    Adjust = 128,

    /// <summary> An animation played together: one that is on, or a question for one. </summary>
    Anim = 256,

    Hands = OnReader | OnOthers | OnSelf,
}

/// <summary> Why something that came in a box was not taken up: it was on its way for too long, or whoever it is done to is not in sight here. </summary>
internal enum BoxWhy : byte
{
    None,
    TooOld,
    NotInSight,
}

/// <summary> What was in one box. </summary>
/// <param name="Held"> Of the hands in it, those that hold; the others only petted. </param>
/// <param name="Adult"> Of the hands in it, those at a place for adults, as far as the writer knows. </param>
/// <param name="Left"> What was to be in it and is not: written, there was no room; read, it was not taken up, and <paramref name="Why"/>. </param>
internal readonly record struct BoxNote(BoxParts In, BoxParts Held = 0, BoxParts Adult = 0, BoxParts Left = 0, BoxWhy Why = BoxWhy.None);

/// <summary> What is remembered of one pair's live boxes, one way: the newest one, and when each thing was in one last. Written as a box gets there or is opened, and never anywhere else. </summary>
internal struct BoxNotes
{
    /// <summary> Longer ago than anything: never. </summary>
    public const long Never = long.MinValue / 2;

    private const int Parts = 9;

    [InlineArray(Parts)]
    private struct Times
    {
        private long first;
    }

    private Times times;
    private bool any;

    /// <summary> Of the hands noted, those whose last one was at a place for adults, and those whose last one only petted: that is over at once. </summary>
    public BoxParts Adult { get; private set; }
    public BoxParts Pets { get; private set; }

    /// <summary> What came too late to be taken up last, and when: a pet that did is in no box after it. </summary>
    public BoxParts Late { get; private set; }
    public long LateAt { get; private set; }

    /// <summary> What the newest box had in it, and when it got there or was written. </summary>
    public BoxNote Newest { get; private set; }
    public long At { readonly get => any ? field : Never; private set; }

    public void Take(in BoxNote note, long at)
    {
        if (!any)
        {
            for (var i = 0; i < Parts; i++)
                times[i] = Never;
        }

        (Newest, At, any) = (note, at, true);
        (Adult, Pets) = ((Adult & ~note.In) | note.Adult, (Pets & ~note.In) | (note.In & BoxParts.Hands & ~note.Held));
        if (note is { Left: not 0, Why: BoxWhy.TooOld })
            (Late, LateAt) = (note.Left, at);
        for (var i = 0; i < Parts; i++)
        {
            if (((int)note.In & (1 << i)) != 0)
                times[i] = at;
        }
    }

    /// <summary> When this one was in a box last. </summary>
    public readonly long When(BoxParts part) => any ? times[BitOperations.TrailingZeroCount((int)part)] : Never;

    /// <summary> True while the newest box has it in. </summary>
    public readonly bool Has(BoxParts part) => any && (Newest.In & part) != 0;
}

/// <summary> How things stand between the user and one pair in the live boxes, both ways: a copy, so whoever reads it holds up nobody. </summary>
internal struct LiveLook
{
    /// <summary> What went to them and what came from them. </summary>
    public BoxNotes To, From;

    /// <summary> What is on right now that their box is to say; and when the user last pressed Sync for them, and had cum news. </summary>
    public BoxParts On;
    public long PressedAt, CumAt;

    /// <summary> The mailbox did not take the last box for them. </summary>
    public bool Failed;

    /// <summary> Their clock and this one are too far apart for either to believe the other's boxes. </summary>
    public bool ClocksApart;

    /// <summary> Adjust is further off than some older ones read (LineUpWire.OlderReads), which are told it is off; and whether theirs reads it, as their own word of it shows: null before they said any. </summary>
    public bool AdjustFar;
    public bool? ReadsFar;


    public Deform.IntimateShared FlowTo, FlowFrom;
    public AnimShared? AnimTo, AnimFrom;
}
