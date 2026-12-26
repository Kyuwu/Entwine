namespace Entwine.Anims;

/// <summary> Who of the two has the giver's colour in the tab, and who the receiver's: the same two colours as on Body and Overview. </summary>
internal sealed partial class AnimService
{
    public bool Gives(AnimTile? tile)
    {
        if (tile != null)
            return AnimParts.Gives(tile, Mine(tile), me, other);

        // One that a pair chose has no tile here, but what came with it says as much.
        if (round == null && (coming ?? duo) is { Duet: { Parcel: { Adult: true } parcel } duet })
            return parcel.Unsaid ? AnimParts.Gives(me, other, alike: false) : (duet.Mine == 0) == parcel.FirstGives;
        return AnimParts.Gives(me, other);
    }
}
