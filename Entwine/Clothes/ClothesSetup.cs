using System;
using Entwine.Deform;

namespace Entwine.Clothes;

/// <summary> What a hand can pull off. </summary>
internal enum Piece : byte
{
    Top = 1,
    Bottom = 2,
}

/// <summary> When clothes go back on by themselves. The user can always put them on again. </summary>
public enum DressWhen
{
    ByHand,
    AfterRound,
    WhenTravel,
    Both,
}

/// <summary> What can be done to somebody's clothes just now: each piece off, or back on. As it goes to a pair, in one number. </summary>
[Flags]
internal enum Loose : byte
{
    None = 0,
    TopOff = 1,
    BottomOff = 2,
    TopOn = 4,
    BottomOn = 8,

    All = TopOff | BottomOff | TopOn | BottomOn,
}

/// <summary> Something to wear, by Glamourer's number of it; 0 is nothing on. </summary>
[Serializable]
public class Garment
{
    public ulong Item { get; set; }
    public byte Stain { get; set; }
    public byte Stain2 { get; set; }

    /// <summary> What it was called when it was picked, for the settings. </summary>
    public string Name { get; set; } = string.Empty;

    internal bool Same(Garment? other) => other != null && (Item, Stain, Stain2) == (other.Item, other.Stain, other.Stain2);
    internal Garment Copy() => (Garment)MemberwiseClone();
}

/// <summary> What was worn before a hand pulled at it, kept in the settings so it can be put back after a restart too. </summary>
[Serializable]
public class WornBefore
{
    public ulong Item { get; set; }
    public byte Stain { get; set; }
    public byte Stain2 { get; set; }

    /// <summary> The advanced dyes it had, as Glamourer writes them; empty for none. </summary>
    public string Dyes { get; set; } = string.Empty;

    /// <summary> What Entwine put on in its place. Anything else there by now was picked by somebody else, and stays. </summary>
    public ulong PutOn { get; set; }

    /// <summary> How many times it was pulled at: 1 or 2. </summary>
    public int Layer { get; set; } = 1;
}

/// <summary> The top, or the bottom: what comes in its place when it is pulled off, once and twice. </summary>
[Serializable]
public class ClothesSide
{
    /// <summary> It can't be pulled off. </summary>
    public bool Stays { get; set; }

    public Garment First { get; set; } = new();

    /// <summary> What a second pull leaves; null while there is no second one. </summary>
    public Garment? Then { get; set; }

    /// <summary> What was on before; null while nothing was pulled off. </summary>
    public WornBefore? Before { get; set; }

    internal bool AsItComes => !Stays && Then == null && First.Same(new Garment());

    internal void Sanitize()
    {
        First ??= new Garment();
        First.Name ??= string.Empty;
        if (Then != null)
            Then.Name ??= string.Empty;
        if (Before != null)
            (Before.Dyes, Before.Layer) = (Before.Dyes ?? string.Empty, Math.Clamp(Before.Layer, 1, 2));
    }
}

/// <summary> How one character's clothes come off under a hand that pulls. Off to begin with. All of it stays on this computer. </summary>
[Serializable]
public class ClothesSetup
{
    public bool On { get; set; }
    public ClothesSide Top { get; set; } = new();
    public ClothesSide Bottom { get; set; } = new();
    public DressWhen Dress { get; set; } = DressWhen.WhenTravel;

    internal ClothesSide Of(Piece piece) => piece == Piece.Top ? Top : Bottom;

    /// <summary> Something of it is off right now. </summary>
    internal bool Undressed => Top.Before != null || Bottom.Before != null;

    /// <summary> What can be done to them now, as far as this character's own settings go. </summary>
    internal Loose Offers
        => !On ? Loose.None
            : (Can(Top) ? Loose.TopOff : 0) | (Can(Bottom) ? Loose.BottomOff : 0) | (Top.Before != null ? Loose.TopOn : 0) | (Bottom.Before != null ? Loose.BottomOn : 0);

    private static bool Can(ClothesSide side) => !side.Stays && (side.Before == null || side.Before.Layer == 1 && side.Then != null);

    internal void Sanitize()
    {
        (Top, Bottom) = (Top ?? new ClothesSide(), Bottom ?? new ClothesSide());
        Top.Sanitize();
        Bottom.Sanitize();
        if (!Enum.IsDefined(Dress))
            Dress = DressWhen.WhenTravel;
    }
}

/// <summary> Glamourer's numbers of the two slots, and of what is worn when nothing is. </summary>
internal static class Garments
{
    public static byte Slot(Piece piece) => piece == Piece.Top ? (byte)4 : (byte)7;

    /// <summary> Where the piece stands in a body drawn by the game, by which Glamourer's advanced dyes name it. </summary>
    public static byte Drawn(Piece piece) => piece == Piece.Top ? (byte)1 : (byte)3;

    public static ulong Nothing(Piece piece) => uint.MaxValue - 128 - Slot(piece);
    public static ulong Smallclothes(Piece piece) => uint.MaxValue - 256 - Slot(piece);

    /// <summary> What Glamourer says is worn once this was put on. </summary>
    public static ulong Worn(Garment garment, Piece piece) => garment.Item == 0 ? Nothing(piece) : garment.Item;

    public const string NothingName = "Nothing on", SmallclothesName = "Smallclothes";

    public static string NameOf(ulong item, string name, Piece piece)
        => item == 0 || item == Nothing(piece) ? NothingName : item == Smallclothes(piece) ? SmallclothesName : name.Length > 0 ? name : "Something of yours";

    public static string Word(Piece piece) => piece == Piece.Top ? "top" : "bottom";
}

/// <summary> Where on a body a hand has hold of which clothes, and what a pull that way means. </summary>
internal static class Grip
{
    /// <summary> A pull counts as up or down the body from here on: 1 is straight along it, 0 is across. </summary>
    public const float Along = 0.35f;

    /// <summary> The piece at a ready-made place; both for one in the middle, where the way of the pull says which. None where there are no clothes to take hold of, or a hand does something else. </summary>
    public static (bool Top, bool Bottom) At(string? template) => template switch
    {
        PartTemplates.Shoulders or PartTemplates.UpperArms or PartTemplates.Chest or PartTemplates.Back => (true, false),
        PartTemplates.Hips or PartTemplates.Butt or PartTemplates.Thighs or PartTemplates.InnerThighs or PartTemplates.LowerLegs => (false, true),
        PartTemplates.Waist or PartTemplates.Belly => (true, true),
        _ => (false, false),
    };

    /// <summary> What a pull means. "up" is how far it goes along the body, 1 for straight to the head and -1 for straight to the feet; 0 when that can't be told.
    /// A top comes off up or to a side and goes back on down, a bottom the other way round. Null when nothing can come of it. </summary>
    public static (Piece Piece, bool Off)? Means((bool Top, bool Bottom) at, float up, Loose can)
    {
        if (!at.Top && !at.Bottom)
            return null;

        var piece = at is { Top: true, Bottom: true }
            ? up > Along ? Piece.Top : up < -Along ? Piece.Bottom : can.HasFlag(Loose.TopOff) || !can.HasFlag(Loose.BottomOff) ? Piece.Top : Piece.Bottom
            : at.Top ? Piece.Top : Piece.Bottom;
        var (off, on) = piece == Piece.Top ? (Loose.TopOff, Loose.TopOn) : (Loose.BottomOff, Loose.BottomOn);
        var against = piece == Piece.Top ? up < -Along : up > Along;
        if (against && can.HasFlag(on))
            return (piece, false);
        return can.HasFlag(off) ? (piece, true) : null;
    }
}

/// <summary> Cloth in a hand that pulls: how far the mouse has to go before it lets go, and how tight it is on the way there. </summary>
internal sealed class Tug
{
    /// <summary> How far a quick pull goes, in metres: the way the piece comes off, a top up and a bottom down; across; and right against it, where it has to be a real tug. </summary>
    public const float Short = 0.22f, Long = 0.32f, Against = 0.48f;

    /// <summary> How far it goes the way it comes off when it is pulled slowly. </summary>
    public const float Slow = 0.40f;

    /// <summary> What took no longer than this is quick, from the second on it is slow, and further back nothing counts, in seconds. </summary>
    public const float QuickFor = 0.6f, SlowFrom = 1.6f, Remembers = 2.5f;

    /// <summary> Pulled off the body, however slowly, it goes so far from the edge of it. </summary>
    public const float Edge = 0.10f;

    /// <summary> Putting it back on takes more: so far from the hand, and from the edge of the body. </summary>
    public const float Back = 0.30f, BackEdge = 0.165f;

    /// <summary> However near or far the camera is, <see cref="Short"/> is at least and at most this share of the screen's height; the others go along. </summary>
    public const float LeastOfScreen = 0.05f, MostOfScreen = 0.27f;

    /// <summary> How long it has to be pulled that far, in seconds. </summary>
    public const float For = 0.04f;

    private const float Eases = 18f;

    /// <summary> Up to this share of the way it only gives a little. </summary>
    private const float Gives = 0.35f;

    /// <summary> How tight it is, 0 to 1, as it shows. </summary>
    public float Tight { get; private set; }

    private float full;

    public void Drop() => (Tight, full) = (0f, 0f);

    /// <summary> How far a pull over the body has to go that took so many seconds, in metres. "along" is how much of it goes the piece's own way, 1 to -1. Slowly any way but its own it is stroking, and never enough. </summary>
    public static float Need(float seconds, float along)
        => along > Grip.Along ? Short + (Slow - Short) * Math.Clamp((seconds - QuickFor) / (SlowFrom - QuickFor), 0f, 1f) : (along < -Grip.Along ? Against : Long) * MathF.Max(1f, seconds / QuickFor);

    /// <summary> How tight a pull of so many pixels is where it takes so many metres. "scale" is how many pixels a metre is there, "screen" how high the screen is. </summary>
    public static float Of(float pixels, float metres, float scale, float screen)
    {
        if (!float.IsFinite(pixels) || !(scale > 0f) || !(metres > 0f))
            return 0f;

        var share = metres / Short * screen;
        var to = Math.Clamp(metres * scale, LeastOfScreen * share, MostOfScreen * share);
        return Math.Clamp((pixels / to - Gives) / (1f - Gives), 0f, 1f);
    }

    /// <summary> One frame of it; true in the one in which it lets go. </summary>
    public bool Step(float tight, float dt)
    {
        dt = Math.Clamp(dt, 0f, 0.1f);
        Tight += (tight - Tight) * MathF.Min(1f, dt * Eases);
        full = tight >= 1f ? full + dt : 0f;
        if (full < For)
            return false;

        Drop();
        return true;
    }
}
