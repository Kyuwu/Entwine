using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Clothes;

namespace Entwine.Windows;

/// <summary> The Clothes page of Body: what comes in place of the top and of the bottom when a hand pulls them off, when they go back on, and buttons that do it without a hand. </summary>
internal sealed partial class PartsEditor
{
    internal const string TopRow = "Top", TopAgainRow = "Top, second pull", BottomRow = "Bottom", BottomAgainRow = "Bottom, second pull", DressRow = "Back on by itself", PullRow = "Who may pull",
        StaysOn = "Stays on", NoSecond = "No second pull", GetDressed = "Get dressed";

    internal const string HowToPull = "By hand: hold and pull quickly, a top up, a bottom down.";
    private const string ClothesOff = "Clothes is off: switch it on above.";
    private const int ItemsShown = 60;

    private static readonly string[] DressChoices = ["Never", "After a round", "When I travel", "Both"];

    private string itemText = string.Empty;
    private readonly List<ClothItem> itemsFound = new();
    private (string Text, Piece Piece, int All)? itemsFor;

    /// <summary> What the page said last of a button that could not do it, for the line under them. </summary>
    private string clothesSaid = string.Empty;

    private void DrawClothesPage(in Drawn it)
    {
        var (name, mine, clothes) = (it.Name, it.Mine, it.Setup.Clothes);
        var on = clothes.On;
        var begun = BeginPage(it, Topic.Clothes, ref on, out var flipped);
        if (flipped)
        {
            clothes.On = on;
            clothesSaid = string.Empty;
            plugin.Clothes?.SettingChanged(name);
        }

        if (!begun || plugin.Clothes is not { } service)
        {
            TopicPages.End();
            return;
        }

        _ = service.Items.Ready;
        var why = !service.Present ? ClothesService.NoGlamourer : on ? string.Empty : ClothesOff;
        HelpLine.Because(why);
        DrawGarment(service, name, mine, TopRow, Piece.Top, second: false);
        HelpLine.Works();
        HelpLine.Because(why.Length > 0 ? why : clothes.Top.Stays ? "The top stays on." : string.Empty);
        DrawGarment(service, name, mine, TopAgainRow, Piece.Top, second: true);
        HelpLine.Works();
        HelpLine.Because(why);
        DrawGarment(service, name, mine, BottomRow, Piece.Bottom, second: false);
        HelpLine.Works();
        HelpLine.Because(why.Length > 0 ? why : clothes.Bottom.Stays ? "The bottom stays on." : string.Empty);
        DrawGarment(service, name, mine, BottomAgainRow, Piece.Bottom, second: true);
        HelpLine.Works();

        HelpLine.Because(why);
        var dress = (int)clothes.Dress;
        Ui.NotUsual = clothes.Dress != DressWhen.WhenTravel;
        if (Ui.ChoiceRow(DressRow, "Off the body the other way they go back on: a top down from the chest, a bottom up from the hips. So does Get dressed, or /entwine dress.", ref dress, DressChoices))
        {
            clothes.Dress = (DressWhen)Math.Clamp(dress, 0, DressChoices.Length - 1);
            service.SettingChanged(name);
        }

        if (mine)
        {
            const string pairs = "Pairs";
            Ui.BeginRow(PullRow, "You, and pairs you made yourself: they ask first. Always or Never is picked for each on Pairs.", Ui.ButtonWidth(pairs, FontAwesomeIcon.UserFriends));
            if (Ui.Button(pairs, FontAwesomeIcon.UserFriends))
                plugin.OpenSettings(SettingsWindow.Page.Pairs);
            Ui.EndRow();
        }

        HelpLine.Works();
        ImGui.Dummy(new Vector2(0f, 2f * S));
        Ui.RowLine();
        DrawClothesButtons(service, name, clothes, why);
        ImGui.TextColored(Theme.Faint, clothesSaid.Length > 0 ? clothesSaid : why.Length > 0 ? string.Empty : HowToPull);
        TopicPages.End();
    }

    /// <summary> What a pull leaves: nothing at all, smallclothes, something of the game's by name, or what is worn right now. </summary>
    private void DrawGarment(ClothesService service, string name, bool mine, string label, Piece piece, bool second)
    {
        var side = Config.SetupFor(name).Clothes.Of(piece);
        var (now, stays) = second ? (side.Then, side.Then == null) : (side.First, side.Stays);
        var word = Garments.Word(piece);
        var (frame, gap) = (ImGui.GetFrameHeight(), 4f * S);
        Ui.NotUsual = second ? side.Then != null : side.Stays || !side.First.Same(new Garment());
        Ui.BeginRow(label, second ? $"What is left when the {word} is pulled at once more." : $"What is on once the {word} was pulled off.", Ui.RowControl);
        ImGui.SetNextItemWidth(Ui.RowControl - frame - gap);

        // Kept before the names were read, it gets its name now.
        if (now is { Name.Length: 0, Item: not 0 } unnamed && service.Items.Ready && service.Items.NameOf(unnamed.Item, piece) is { Length: > 0 } known)
            unnamed.Name = known;
        var shown = stays ? second ? NoSecond : StaysOn : Garments.NameOf(now!.Item, now.Name, piece);
        if (ImGui.BeginCombo("##garment", shown, ImGuiComboFlags.HeightLarge))
        {
            if (PickGarment(service, piece, second ? NoSecond : StaysOn, stays, stays ? null : now!.Item) is { } picked)
            {
                SetGarment(side, second, picked.Stays ? null : picked.Garment);
                service.SettingChanged(name);
            }

            ImGui.EndCombo();
        }

        ImGui.SameLine(0f, gap);
        if (Ui.IconButton("worn", FontAwesomeIcon.Tshirt, mine ? $"Use the {word} you're wearing now, dyes too." : $"Use the {word} it is wearing now, dyes too."))
        {
            var worn = service.WornBy(name, piece, out var not);
            clothesSaid = worn != null ? $"{label}: {Garments.NameOf(worn.Item, worn.Name, piece)}." : not;
            if (worn != null)
            {
                SetGarment(side, second, worn);
                service.SettingChanged(name);
            }
        }

        Ui.EndRow();
    }

    private static void SetGarment(ClothesSide side, bool second, Garment? garment)
    {
        if (second)
            side.Then = garment;
        else
            (side.Stays, side.First) = (garment == null, garment ?? side.First);
    }

    /// <summary> Inside the open list: the three that are always there, then the game's own by name. </summary>
    private (bool Stays, Garment? Garment)? PickGarment(ClothesService service, Piece piece, string none, bool stays, ulong? now)
    {
        if (ImGui.IsWindowAppearing())
            (itemText, itemsFor) = (string.Empty, null);

        (bool, Garment?)? picked = null;
        if (ImGui.Selectable(none, stays))
            picked = (true, null);
        if (ImGui.Selectable(Garments.NothingName, now is 0))
            picked = (false, new Garment());
        if (ImGui.Selectable(Garments.SmallclothesName, now == Garments.Smallclothes(piece)))
            picked = (false, new Garment { Item = Garments.Smallclothes(piece), Name = Garments.SmallclothesName });

        ImGui.Spacing();
        ImGui.SetNextItemWidth(MathF.Max(ImGui.GetContentRegionAvail().X, 170f * S));
        ImGui.InputTextWithHint("##find", "find one by name", ref itemText, 48);
        if (!service.Items.Ready)
        {
            ImGui.TextColored(Theme.Muted, "Reading the names...");
            return picked;
        }

        if (itemsFor is not { } had || had.Text != itemText || had.Piece != piece)
            itemsFor = had = (itemText, piece, service.Items.Find(itemText, piece, itemsFound, ItemsShown));
        foreach (var item in itemsFound)
        {
            ImGui.PushID(unchecked((int)item.Id));
            if (ImGui.Selectable(item.Name, now == item.Id))
                picked = (false, new Garment { Item = item.Id, Name = item.Name });
            ImGui.PopID();
        }

        if (had.All > itemsFound.Count)
            ImGui.TextColored(Theme.Faint, $"{had.All - itemsFound.Count} more: type more of the name.");
        else if (had.All == 0)
            ImGui.TextColored(Theme.Muted, "Nothing by that name.");
        return picked;
    }

    /// <summary> The same as a hand does, to see how it looks, and the way back. </summary>
    private void DrawClothesButtons(ClothesService service, string name, ClothesSetup clothes, string why)
    {
        var (gap, offers) = (6f * S, clothes.Offers);
        var third = (ImGui.GetContentRegionAvail().X - gap * 2f) / 3f;
        foreach (var (label, piece, can) in ((string, Piece, Loose)[])[("Top off", Piece.Top, Loose.TopOff), ("Bottom off", Piece.Bottom, Loose.BottomOff)])
        {
            HelpLine.Because(why.Length > 0 ? why : offers.HasFlag(can) ? string.Empty : clothes.Of(piece).Stays ? $"The {Garments.Word(piece)} stays on." : ClothesService.NothingLeft);
            if (Ui.Button(label, width: third, tooltip: "As if pulled off by hand: to see how it looks."))
                clothesSaid = service.Do(name, piece, true, "you").Why;
            HelpLine.Works();
            ImGui.SameLine(0f, gap);
        }

        HelpLine.Because(clothes.Undressed ? string.Empty : ClothesService.NothingOff);
        if (Ui.Button(GetDressed, FontAwesomeIcon.Tshirt, primary: clothes.Undressed, width: third, tooltip: "Everything back on as it was. Also /entwine dress, and a key."))
            clothesSaid = service.DressAgain(name) is var said && said == ClothesService.Dressed ? string.Empty : said;
        HelpLine.Works();
    }
}
