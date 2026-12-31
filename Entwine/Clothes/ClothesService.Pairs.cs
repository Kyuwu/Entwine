using System;
using System.Collections.Generic;
using Dalamud.Interface;
using Entwine.Companions;
using Entwine.Deform;
using Entwine.Pairing;
using Entwine.Windows;

namespace Entwine.Clothes;

/// <summary> Pulling at a pair's clothes, and a pair pulling at the user's. Whoever wears them decides, on their own computer: the other side only asks. </summary>
internal sealed partial class ClothesService
{
    private const string AskId = "entwine-clothes";

    /// <summary> How long the question stands, and how long after a no the same pair is not asked about again. </summary>
    private static readonly TimeSpan AskedFor = TimeSpan.FromSeconds(20);
    private const long QuietAfterNo = 120_000;

    /// <summary> Who got a yes for now, until the user is dressed again, and who a no: by the secret of the pair, so another character, or a pair made anew, starts with neither. </summary>
    private readonly HashSet<string> yesFor = new(StringComparer.Ordinal);
    private readonly Dictionary<string, long> noAt = new(StringComparer.Ordinal);

    /// <summary> What a pair asks right now. </summary>
    private sealed record Question(string Identity, string Secret, string Name, byte Number, Piece Piece);

    private Question? question;
    private Toast? asksNow;
    private ToastTick? always;

    /// <summary> For the checks: whether a question is up. </summary>
    internal bool Asking => question != null;

    /// <summary> The user pulled at a pair's clothes: their Entwine is asked. </summary>
    private void AskPair(int index, ulong id, string name, Piece piece, bool off)
    {
        if (plugin.Pairing?.RealPair(index, id) is not { } link || !plugin.Pairing.PullAt(link.Identity, piece, off))
            plugin.Toasts.Say("Clothes", $"Nothing went to {ToolsView.FirstName(name)}: try again.", ToastKind.Info, TimeSpan.FromSeconds(4));
    }

    /// <summary> What a pair's Entwine answered to the user's pull. </summary>
    public void Answered(string name, Piece piece, bool off, PullAnswer answer)
    {
        var first = ToolsView.FirstName(name);
        FileLog.Write($"clothes: {name} answered your pull at their {Garments.Word(piece)}: {answer}");
        if (off && answer == PullAnswer.Done)
            Learned();
        var words = answer switch
        {
            PullAnswer.Heard => $"{first} is asked first.",
            PullAnswer.Done => off ? $"{first}'s {Garments.Word(piece)} comes off." : $"{first}'s {Garments.Word(piece)} is on again.",
            PullAnswer.No => $"It stays {(off ? "on" : "off")}.",
            _ => string.Empty,
        };
        if (words.Length > 0)
            plugin.Toasts.Say("Clothes", words, ToastKind.Info, TimeSpan.FromSeconds(answer == PullAnswer.Heard ? 5 : 3));
    }

    /// <summary> What a pair may do to the user's clothes now, for the setup that goes to them: nothing for one who never may. </summary>
    public Loose OffersTo(PairLink link)
        => link.Clothes == PairClothes.Never || !Present || plugin.Deformer.Find(plugin.Deformer.LocalName) is { Runtime.NoAdult: true } ? Loose.None
            : Config.SavedSetup(plugin.Deformer.LocalName)?.Clothes.Offers ?? Loose.None;

    /// <summary> A pair pulls at the user's clothes; everything that has to do with pairing was looked at by whoever calls. Says what they are told at once. </summary>
    public PullAnswer Hear(PairLink link, string name, byte number, Piece piece, bool off)
    {
        // Other clothes by now: the user is dressed again, and a yes from before is over. And with nothing on already there is nothing to ask.
        if (Present && OffersTo(link) != Loose.None)
            SeeWhatIsLeft(plugin.Deformer.LocalName);

        var need = (piece, off) switch { (Piece.Top, true) => Loose.TopOff, (Piece.Top, false) => Loose.TopOn, (_, true) => Loose.BottomOff, _ => Loose.BottomOn };
        if (!Present || !(OffersTo(link) & ~OwnBare).HasFlag(need) || Plugin.ClientState.IsGPosing)
            return PullAnswer.No;

        // Putting something back on needs no question.
        if (!off || link.Clothes == PairClothes.Always || yesFor.Contains(link.Secret))
            return Do(plugin.Deformer.LocalName, piece, off, name).Done ? PullAnswer.Done : PullAnswer.No;

        var now = Clock();
        if (noAt.TryGetValue(link.Secret, out var no) && now - no < QuietAfterNo || question != null && question.Identity != link.Identity || Plugin.GameGui.GameUiHidden)
            return PullAnswer.No;

        // Pulled at again while the question stands: it stays up, now for this.
        always = question != null ? always : new ToastTick { Label = "Next time without asking", Tip = $"{ToolsView.FirstName(name)} may take your clothes off from now on. Changed on Pairs." };
        question = new Question(link.Identity, link.Secret, name, number, piece);
        var first = ToolsView.FirstName(name);
        asksNow = plugin.Toasts.Show(new Toast
        {
            Id = AskId, Title = $"{first} tugs at your {Garments.Word(piece)}", Message = "Let it come off? A yes counts until you're dressed again.", Kind = ToastKind.Request, Icon = FontAwesomeIcon.Tshirt, Duration = AskedFor,
            Actions =
            [
                new ToastAction { Label = "Yes", Icon = FontAwesomeIcon.Check, Primary = true, OnClick = () => Reply(true) },
                new ToastAction { Label = "No", Icon = FontAwesomeIcon.Times, OnClick = () => Reply(false) },
            ],
            RanOut = () => Reply(null),
            Tick = always,
        });
        FileLog.Write($"clothes: {name} tugs at your {Garments.Word(piece)}: you are asked");
        return PullAnswer.Heard;
    }

    /// <summary> The user's answer; null when the question ran out. </summary>
    internal void Reply(bool? yes)
    {
        if (question is not { } was)
            return;

        var (tick, pairing) = (always is { On: true }, plugin.Pairing);
        (question, always) = (null, null);
        FileLog.Write($"clothes: you {(yes switch { true => tick ? "said yes, and always from now on" : "said yes", false => "said no", _ => "did not answer" })} to {was.Name}");
        if (yes != true)
        {
            noAt[was.Secret] = Clock();
            pairing?.AnswerPull(was.Identity, was.Number, PullAnswer.No);
            return;
        }

        // They may be no pair any more by now, or may not come that close.
        if (pairing?.MayPull(was.Identity) is not { } link)
            return;

        if (tick)
            pairing.PickClothes(link, PairClothes.Always);

        // It counts for as long as something is off: for a pull of which nothing came it does not.
        var came = Do(plugin.Deformer.LocalName, was.Piece, true, was.Name).Done;
        if (came)
            yesFor.Add(link.Secret);
        pairing.AnswerPull(was.Identity, was.Number, came ? PullAnswer.Done : PullAnswer.No);
    }

    /// <summary> Something else than Always was picked for a pair: a yes they had is over. </summary>
    public void AskAgain(PairLink link) => yesFor.Remove(link.Secret);

    /// <summary> Every frame while a question stands: it goes when the one who asked may not any more. </summary>
    private void TickQuestion()
    {
        // Other toasts can push it out unanswered: that is as when it ran out.
        if (question != null && asksNow is { Leaving: true })
            Reply(null);
        if (question is not { } asks || plugin.Pairing?.MayPull(asks.Identity) is { Clothes: not PairClothes.Never } link && OffersTo(link) != Loose.None)
            return;

        FileLog.Write($"clothes: the question of {asks.Name} is gone: it can't be any more");
        (question, always) = (null, null);
        plugin.Toasts.Dismiss(AskId);
        plugin.Pairing?.AnswerPull(asks.Identity, asks.Number, PullAnswer.No);
    }
}
