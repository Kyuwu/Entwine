using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Dalamud.Game.ClientState.Conditions;
using Entwine.Companions;
using Entwine.Deform;
using Entwine.Pairing;
using Entwine.Pairs;
using Entwine.Windows;

namespace Entwine.Clothes;

/// <summary> What came of a pull: a piece is off, or on again, or nothing happened, and why not in words for the user. </summary>
internal readonly record struct Pulled(bool Done, Piece Piece, bool Off, string Why)
{
    public static Pulled No(Piece piece, bool off, string why) => new(false, piece, off, why);
}

/// <summary> Takes the clothes of the user's own character and their companions off, and puts them on again. Nobody else's are ever changed here:
/// a pair's pull is only asked of the user's own Entwine, which decides (ClothesService.Pairs.cs). Runs on the game's main thread. </summary>
internal sealed partial class ClothesService
{
    /// <summary> From one change of somebody's clothes to the next, at the least, in milliseconds. </summary>
    private const long Between = 400;

    /// <summary> How often it is looked whether what was put on is still there, while something is off, and how often on a body that takes no part, which is dressed at once. </summary>
    private const long LookEvery = 1_500, LookSmall = 100;

    /// <summary> For how long after a round or a journey clothes are tried to be put on again. </summary>
    private const long TryFor = 45_000;

    public const string NothingOff = "Nothing is off.", Dressed = "Dressed again.", NoGlamourer = "Glamourer is not here.", NotHere = "Not here right now.", NothingLeft = "Nothing more comes off.",
        NotInPose = "Not in group pose.", Small = "Not with this body.";

    private readonly Plugin plugin;
    private readonly IWardrobe wardrobe;
    private readonly ConcurrentQueue<Action> asked = new();
    private long changedAt = long.MinValue / 2, lookedAt = long.MinValue / 2, tryTill = long.MinValue / 2;
    private uint territory;
    private bool inRound;

    /// <summary> Who is still to be dressed by itself, and why: whoever had something off as a round ended or a journey began. What is pulled off after that stays off. </summary>
    private readonly Dictionary<string, string> toDress = new(StringComparer.Ordinal);
    private string saidNot = string.Empty;

    public ClothesService(Plugin plugin, IWardrobe? wardrobe = null, ItemBook? items = null)
        => (this.plugin, this.wardrobe, Items) = (plugin, wardrobe ?? new Wardrobe(), items ?? new ItemBook());

    private Configuration Config => plugin.Configuration;

    /// <summary> The game's tops and bottoms, to pick from. </summary>
    public ItemBook Items { get; }

    /// <summary> Glamourer is there: without it nothing of this can be. </summary>
    public bool Present => wardrobe.Present;

    /// <summary> The time, for the checks to move. </summary>
    internal Func<long> Clock { get; init; } = static () => Environment.TickCount64;

    // ---- what can be done, and to whom ----

    /// <summary> One of the characters whose clothes are the user's to change: their own, and their companions. </summary>
    private bool IsMine(string name) => name.Length > 0 && (name == plugin.Deformer.LocalName || Config.IsCompanion(name));

    /// <summary> Where that character is in the game's memory; -1 while it is not here. The user is found as well while Entwine is off or waits, as in a duty: clothes can always go back on. </summary>
    private int IndexOf(string name)
        => plugin.Deformer.Find(name) is { Present: true } member ? member.Slot.ObjectIndex
            : name == plugin.Deformer.LocalName && Plugin.ObjectTable.LocalPlayer is { } own ? own.ObjectIndex : -1;

    /// <summary> The user's own body is one that takes no part in anything for adults. </summary>
    private bool OwnSmall => plugin.Deformer.OwnTakesNoPart();

    /// <summary> What a hand of the one can do to the clothes of the other just now. Called with the scene's lock held. </summary>
    public Loose Offered(SceneMember actor, SceneMember target)
    {
        if (!Config.AdultContent || Plugin.ClientState.IsGPosing || !plugin.Deformer.MayUndress(actor, target))
            return Loose.None;
        if (target.Runtime.IsLocal || target.FromCompanion && Config.IsCompanion(target.Name))
            return Present ? (Config.SavedSetup(target.Name)?.Clothes.Offers ?? Loose.None) & ~bare.GetValueOrDefault(target.Name) : Loose.None;

        // A pair's own Entwine says what may be. A companion's hands are nothing a pair hears of.
        return actor.Runtime.IsLocal && target.Source == SetupSource.Pair ? (Loose)target.Runtime.Setup.Loose : Loose.None;
    }

    /// <summary> A hand took hold of one of the user's own: what they wear is read in the next frame, as there may be nothing left to come off. </summary>
    public void Held(SceneMember target)
    {
        var name = target.Name;
        if (IsMine(name) && Config.SavedSetup(name) is { Clothes.On: true })
            asked.Enqueue(() => SeeWhatIsLeft(name));
    }

    /// <summary> What can't come off somebody as they have nothing there already, by whatever plugin that is. </summary>
    private readonly ConcurrentDictionary<string, Loose> bare = new(StringComparer.Ordinal);
    private long bareAt = long.MinValue / 2;

    private void SeeWhatIsLeft(string name)
    {
        if (Config.SavedSetup(name) is not { } setup || IndexOf(name) is var index && index < 0 || wardrobe.Read(index, out var top, out var bottom, out _).Outcome != LookOutcome.Done)
            return;

        Forget(setup, Piece.Top, top);
        Forget(setup, Piece.Bottom, bottom);
        var before = bare.GetValueOrDefault(name);
        bare[name] = (StepOf(setup.Clothes, Piece.Top, top, bottom) == null ? Loose.TopOff : 0) | (StepOf(setup.Clothes, Piece.Bottom, top, bottom) == null ? Loose.BottomOff : 0);
        if (name == plugin.Deformer.LocalName && bare[name] != before)
            plugin.Pairing?.ClothesChanged();
    }

    /// <summary> What can't come off the user just now as there is nothing on, for what goes to pairs. </summary>
    public Loose OwnBare => bare.GetValueOrDefault(plugin.Deformer.LocalName);

    /// <summary> What the next pull at a piece leaves: which piece it is in the end, what comes in its place, and the how manieth pull that is. Null where nothing more comes off. </summary>
    private (Piece Piece, Garment Next, int Layer)? StepOf(ClothesSetup clothes, Piece piece, in WornNow top, in WornNow bottom)
    {
        // A robe is all one piece: there is no bottom to take hold of under it.
        if (piece == Piece.Bottom && clothes.Top is { Before: null, Stays: false } && Items.CoversLegs(top.Item))
            piece = Piece.Top;

        var (side, worn) = (clothes.Of(piece), piece == Piece.Top ? top : bottom);

        // With nothing on, or what the second pull leaves, a first pull would only put something on.
        if (side.Before == null && side.First.Item != 0 && (worn.Item == Garments.Nothing(piece) || side.Then != null && Garments.Worn(side.Then, piece) == worn.Item))
            return null;

        for (var layer = side.Before?.Layer ?? 0; layer < 2 && !side.Stays; layer++)
        {
            if ((layer == 0 ? side.First : side.Then) is not { } next)
                break;

            // What would come in its place and is on already is no step.
            if (Garments.Worn(next, piece) != worn.Item || next.Item != 0 && (next.Stain, next.Stain2) != (worn.Stain, worn.Stain2))
                return (piece, next, layer + 1);
        }

        return null;
    }

    /// <summary> Something came off by the user's hand: after a few times it is no longer said how (see Windows.ActInput.Lessons). </summary>
    private void Learned()
    {
        if (Config.PullsDone >= Windows.ActInput.Lessons)
            return;

        Config.PullsDone++;
        Config.Save();
    }

    /// <summary> A hand pulled something off, or back on. What comes of it is done in the next frame. </summary>
    public void Pull(SceneMember target, Piece piece, bool off)
    {
        var (name, index, id) = (target.Name, target.Slot.ObjectIndex, target.Slot.GameObjectId);
        if (IsMine(name))
            asked.Enqueue(() =>
            {
                var pulled = Do(name, piece, off, "your hand");
                Tell(pulled);
                if (pulled is { Done: true, Off: true })
                    Learned();
            });
        else
            asked.Enqueue(() => AskPair(index, id, name, piece, off));
    }

    private void Tell(Pulled pulled)
    {
        if (pulled is { Done: false, Why.Length: > 0 })
            plugin.Toasts.Say("Clothes", pulled.Why, ToastKind.Info, TimeSpan.FromSeconds(4));
    }

    // ---- off and on ----

    /// <summary> Takes a piece off one of the user's own, or puts it back on. "by" is for the log. </summary>
    internal Pulled Do(string name, Piece piece, bool off, string by)
    {
        if (Config.SavedSetup(name) is not { } setup || !IsMine(name) || !Config.AdultContent || !setup.Clothes.On)
            return Pulled.No(piece, off, string.Empty);
        if (!off)
            return setup.Clothes.Of(piece).Before == null ? Pulled.No(piece, false, NothingOff) : PutBack(setup, piece, by);
        if (plugin.Deformer.Find(name) is not { Present: true } member)
            return Pulled.No(piece, true, NotHere);
        if (member.Runtime.NoAdult || OwnSmall)
            return Pulled.No(piece, true, Small);
        if (Plugin.ClientState.IsGPosing)
            return Pulled.No(piece, true, NotInPose);

        var now = Clock();
        if (now - changedAt < Between)
            return Pulled.No(piece, true, string.Empty);

        var index = member.Slot.ObjectIndex;
        var read = wardrobe.Read(index, out var top, out var bottom, out var small);
        if (read.Outcome != LookOutcome.Done)
            return Pulled.No(piece, true, read.Problem.Length > 0 ? read.Problem : NoGlamourer);
        if (small)
            return Pulled.No(piece, true, Small);

        var clothes = setup.Clothes;
        Forget(setup, Piece.Top, top);
        Forget(setup, Piece.Bottom, bottom);

        if (StepOf(clothes, piece, top, bottom) is not { } step)
            return Pulled.No(piece, true, NothingLeft);

        (piece, var next, var layer) = step;
        var (side, worn) = (clothes.Of(piece), piece == Piece.Top ? top : bottom);

        // Written down before anything changes: after a crash the clothes can still go back on.
        var before = side.Before;
        side.Before = new WornBefore
        {
            Item = before?.Item ?? worn.Item, Stain = before?.Stain ?? worn.Stain, Stain2 = before?.Stain2 ?? worn.Stain2, Dyes = before?.Dyes ?? worn.Dyes,
            PutOn = Garments.Worn(next, piece), Layer = layer,
        };
        Config.SaveNow();
        var put = wardrobe.Put(index, piece, side.Before.PutOn, next.Stain, next.Stain2);
        if (put.Outcome != LookOutcome.Done)
        {
            side.Before = before;
            Config.SaveNow();
            FileLog.Write($"clothes: {name}'s {Garments.Word(piece)} stays on: {put.Outcome} {put.Problem}");
            return Pulled.No(piece, true, put.Problem.Length > 0 ? put.Problem : NoGlamourer);
        }

        changedAt = lookedAt = now;
        toDress.Remove(name);
        if (Config.IsCompanion(name))
            plugin.Companions?.ClothesChanged(name);
        FileLog.Write($"clothes: {by} pulled {name}'s {Garments.Word(piece)} off (pull {layer}): {worn.Item} gave way to {side.Before.PutOn}");
        Changed(setup);
        return new Pulled(true, piece, true, string.Empty);
    }

    /// <summary> Puts a piece back on as it was. Something else that is there by now was picked since, by the user or another plugin, and stays. </summary>
    private Pulled PutBack(CharacterSetup setup, Piece piece, string why)
    {
        var side = setup.Clothes.Of(piece);
        if (side.Before is not { } before)
            return Pulled.No(piece, false, NothingOff);

        var index = IndexOf(setup.Name);
        if (index < 0)
            return Pulled.No(piece, false, NotHere);

        var read = wardrobe.Read(index, out var top, out var bottom, out _);
        if (read.Outcome != LookOutcome.Done)
            return Pulled.No(piece, false, read.Problem.Length > 0 ? read.Problem : NoGlamourer);

        if (Forget(setup, piece, piece == Piece.Top ? top : bottom))
            return new Pulled(true, piece, false, string.Empty);

        var put = wardrobe.Put(index, piece, before.Item, before.Stain, before.Stain2);
        if (put.Outcome != LookOutcome.Done)
        {
            SayNot($"clothes: {setup.Name}'s {Garments.Word(piece)} can't go back on: {put.Outcome} {put.Problem}");
            return Pulled.No(piece, false, put.Problem.Length > 0 ? put.Problem : NoGlamourer);
        }

        if (before.Dyes.Length > 0 && wardrobe.Dye(index, piece, new WornNow(before.Item, before.Stain, before.Stain2, before.Dyes)) is { Outcome: not LookOutcome.Done } dyed)
            FileLog.Write($"clothes: the advanced dyes on {setup.Name}'s {Garments.Word(piece)} did not come back: {dyed.Outcome} {dyed.Problem}");
        side.Before = null;
        (changedAt, saidNot) = (Clock(), string.Empty);
        Config.SaveNow();
        FileLog.Write($"clothes: {setup.Name}'s {Garments.Word(piece)} is on again: {before.Item} ({why})");
        Changed(setup);
        return new Pulled(true, piece, false, string.Empty);
    }

    /// <summary> Tried again and again, the same problem is written down once. </summary>
    private void SayNot(string line)
    {
        if (saidNot == line)
            return;

        saidNot = line;
        FileLog.Write(line);
    }

    /// <summary> True when a piece no longer wears what was put on it: then what was worn before is of no use any more. </summary>
    private bool Forget(CharacterSetup setup, Piece piece, in WornNow now)
    {
        var side = setup.Clothes.Of(piece);
        if (side.Before is not { } before || before.PutOn == now.Item)
            return false;

        FileLog.Write($"clothes: {setup.Name}'s {Garments.Word(piece)} is another by now ({now.Item} in place of {before.PutOn}), so it is left as it is");
        side.Before = null;
        Config.SaveNow();
        Changed(setup);
        return true;
    }

    /// <summary> Puts everything back on: on the user, or with a name on that one, or with null on everybody of theirs. In words for the user. </summary>
    public string DressAgain(string? name = "", string why = "asked")
    {
        name = name?.Length == 0 ? plugin.Deformer.LocalName : name;
        var (any, not) = (false, string.Empty);
        foreach (var setup in Config.Setups ?? [])
        {
            if (!setup.Clothes.Undressed || !IsMine(setup.Name) || name != null && setup.Name != name)
                continue;

            foreach (var piece in (ReadOnlySpan<Piece>)[Piece.Top, Piece.Bottom])
            {
                if (setup.Clothes.Of(piece).Before == null)
                    continue;

                var put = PutBack(setup, piece, why);
                (any, not) = (any | put.Done, put.Done ? not : put.Why);
            }
        }

        return not.Length > 0 ? not : any ? Dressed : NothingOff;
    }

    /// <summary> What can be done to somebody's clothes changed: pairs who may do it hear of it, and with the user dressed again, however that came, every yes is over. </summary>
    private void Changed(CharacterSetup setup)
    {
        if (setup.Name != plugin.Deformer.LocalName)
            return;

        if (!setup.Clothes.Undressed)
            yesFor.Clear();
        plugin.Pairing?.ClothesChanged();
    }

    /// <summary> Something was changed on the page of a character's clothes. Switched off, what is off goes back on. </summary>
    public void SettingChanged(string name)
    {
        Config.Save();
        if (Config.SavedSetup(name) is not { } setup)
            return;

        if (!setup.Clothes.On && setup.Clothes.Undressed)
            DressAgain(name, "switched off");
        Changed(setup);
    }

    /// <summary> What one of the user's own wears now, as something to put on. Null with why not. </summary>
    public Garment? WornBy(string name, Piece piece, out string why)
    {
        why = string.Empty;
        var index = IndexOf(name);
        if (index < 0)
        {
            why = NotHere;
            return null;
        }

        var read = wardrobe.Read(index, out var top, out var bottom, out _);
        if (read.Outcome != LookOutcome.Done)
        {
            why = read.Problem.Length > 0 ? read.Problem : NoGlamourer;
            return null;
        }

        var worn = piece == Piece.Top ? top : bottom;
        return new Garment { Item = worn.Item == Garments.Nothing(piece) ? 0 : worn.Item, Stain = worn.Stain, Stain2 = worn.Stain2, Name = Items.NameOf(worn.Item, piece) };
    }

    // ---- every frame ----

    public void Tick()
    {
        while (asked.TryDequeue(out var what))
            what();

        TickQuestion();
        var now = Clock();

        // Pairs are not offered what is not on: with something on again they are.
        if (OwnBare != Loose.None && now - bareAt >= LookEvery && Config.SavedSetup(plugin.Deformer.LocalName) is { Clothes.On: true })
        {
            bareAt = now;
            SeeWhatIsLeft(plugin.Deformer.LocalName);
        }

        var round = plugin.Intimate?.State.Active == true;
        if (inRound && !round)
            ByItself(DressWhen.AfterRound, "the round is over", now);
        else if (round && !inRound)
            toDress.Clear();
        inRound = round;

        var here = Plugin.ClientState.TerritoryType;
        if (here != territory && here != 0)
        {
            if (territory != 0)
                ByItself(DressWhen.WhenTravel, "you travelled", now);
            territory = here;
        }

        // Read before a hand needs it: it takes a moment.
        if ((Config.Setups ?? []).Exists(static setup => setup.Clothes.On))
            _ = Items.Ready;
        if (!(Config.Setups ?? []).Exists(static setup => setup.Clothes.Undressed) || now - lookedAt < (AnySmall() ? LookSmall : LookEvery))
            return;

        lookedAt = now;
        if (Plugin.Condition[ConditionFlag.BetweenAreas] || Plugin.Condition[ConditionFlag.BetweenAreas51])
            tryTill = now + TryFor;
        else
            DressThose(now);
        Look();
    }

    /// <summary> Somebody of the user's has something off and takes no part in anything for adults by now, or the user themself does not. </summary>
    private bool AnySmall()
    {
        if (OwnSmall)
            return true;

        foreach (var setup in Config.Setups ?? [])
        {
            if (setup.Clothes.Undressed && IsMine(setup.Name) && plugin.Deformer.Find(setup.Name) is { Runtime.NoAdult: true })
                return true;
        }

        return false;
    }

    /// <summary> Something ended after which clothes go back on: whoever has that picked and something off is dressed, now or as soon as it can be. </summary>
    private void ByItself(DressWhen when, string why, long now)
    {
        foreach (var setup in Config.Setups ?? [])
        {
            if (setup.Clothes.Undressed && (setup.Clothes.Dress == when || setup.Clothes.Dress == DressWhen.Both))
                toDress[setup.Name] = why;
        }

        (tryTill, lookedAt) = (now + TryFor, long.MinValue / 2);
    }

    private void DressThose(long now)
    {
        if (toDress.Count == 0)
            return;

        foreach (var (name, why) in new List<KeyValuePair<string, string>>(toDress))
        {
            DressAgain(name, why);
            if (now > tryTill || Config.SavedSetup(name) is not { Clothes.Undressed: true })
                toDress.Remove(name);
        }
    }

    /// <summary> Now and then while something is off: whether it still is, and still may be. </summary>
    private void Look()
    {
        foreach (var setup in Config.Setups ?? [])
        {
            if (!setup.Clothes.Undressed || !IsMine(setup.Name))
                continue;

            // A companion that went home took its look with it: summoned again it wears what it is set to. One that is only away for a moment is not dressed by that.
            if (Config.IsCompanion(setup.Name) && plugin.Companions is { } companions && (Config.Companions ?? []).Find(one => one.Name == setup.Name) is { } companion && companions.View(companion) is { Out: false, ComingBack: false } && !companions.ComingBack(setup.Name))
            {
                (setup.Clothes.Top.Before, setup.Clothes.Bottom.Before) = (null, null);
                Config.SaveNow();
                continue;
            }

            var member = plugin.Deformer.Find(setup.Name);
            if (!setup.Clothes.On || !Config.AdultContent || member is { Runtime.NoAdult: true } || OwnSmall)
            {
                DressAgain(setup.Name, !Config.AdultContent ? "adult content is off" : !setup.Clothes.On ? "switched off" : "a body that takes no part");
                continue;
            }

            // One that was just made, or is given its look, wears something else for a moment: what was off comes off again after that.
            if (IndexOf(setup.Name) is var index && index < 0 || plugin.Companions?.Dressing(setup.Name) == true || wardrobe.Read(index, out var top, out var bottom, out var small).Outcome != LookOutcome.Done)
                continue;
            if (small)
            {
                DressAgain(setup.Name, "a body that takes no part");
                continue;
            }

            Forget(setup, Piece.Top, top);
            Forget(setup, Piece.Bottom, bottom);
        }
    }

    /// <summary> A companion's look was put on anew, as after it was made or drawn again: what was off is off again, and what is under it now is what goes back on later.
    /// "index" is its place in the game's memory: it may be in no scene yet. </summary>
    public void LookPutOn(string name, int index)
    {
        if (wardrobe.Read(index, out var top, out var bottom, out var small).Outcome != LookOutcome.Done)
            return;

        // A copy of the user has on what the user wears, not what is off the user just now.
        if (Config.Companions?.Find(one => one.Name == name) is { Look: CompanionLook.Me } && Config.SavedSetup(plugin.Deformer.LocalName)?.Clothes is { Undressed: true } own)
        {
            CopyWorn(index, Piece.Top, own, ref top);
            CopyWorn(index, Piece.Bottom, own, ref bottom);
        }

        if (Config.SavedSetup(name) is not { Clothes: { Undressed: true } clothes } setup)
            return;

        // The new look came dressed. On a body that takes no part, or where it may not be any more, it stays like that.
        if (small || !Config.AdultContent || !clothes.On || OwnSmall || plugin.Deformer.Find(name) is { Runtime.NoAdult: true })
        {
            (clothes.Top.Before, clothes.Bottom.Before) = (null, null);
            Config.SaveNow();
            FileLog.Write($"clothes: {setup.Name} was dressed anew, and stays dressed");
            return;
        }

        foreach (var piece in (ReadOnlySpan<Piece>)[Piece.Top, Piece.Bottom])
        {
            var (side, worn) = (clothes.Of(piece), piece == Piece.Top ? top : bottom);
            if (side.Before is not { } before || worn.Item == before.PutOn)
                continue;

            var on = before.Layer > 1 && side.Then != null ? side.Then : side.First;
            (before.Item, before.Stain, before.Stain2, before.Dyes) = (worn.Item, worn.Stain, worn.Stain2, worn.Dyes);
            if (wardrobe.Put(index, piece, before.PutOn, on.Stain, on.Stain2).Outcome != LookOutcome.Done)
                side.Before = null;
        }

        Config.Save();
        FileLog.Write($"clothes: {setup.Name} was dressed anew; what was off is off again");
    }

    /// <summary> Puts on a copy of the user what they wore where something is off them, when the copy came without it too. </summary>
    private void CopyWorn(int index, Piece piece, ClothesSetup own, ref WornNow worn)
    {
        if (own.Of(piece).Before is not { } before || worn.Item != before.PutOn || wardrobe.Put(index, piece, before.Item, before.Stain, before.Stain2).Outcome != LookOutcome.Done)
            return;

        worn = new WornNow(before.Item, before.Stain, before.Stain2, before.Dyes);
        if (before.Dyes.Length > 0)
            wardrobe.Dye(index, piece, worn);
    }
}
