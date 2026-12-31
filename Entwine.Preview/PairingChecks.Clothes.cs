using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Clothes;
using Entwine.Companions;
using Entwine.Deform;
using Entwine.Pairing;
using Entwine.Pairs;
using Entwine.Tests;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> Clothes that come off under a hand: the rules by themselves, the mouse that pulls, and two whole plugins that are paired. </summary>
internal static partial class PairingChecks
{
    /// <summary> Returns how many checks failed. </summary>
    public static int RunClothes(string output, string fonts)
    {
        var (passedBefore, failedBefore) = (passed, failed);
        var (pause, round, fetch, settle, away, hold) = (PairingSession.Pause, PairService.RoundEvery, PairSync.FetchEvery, PairSync.SettleFor, PairSync.AwaySettleFor, PairLive.HoldFor);
        (PairingSession.Pause, PairService.RoundEvery, PairSync.FetchEvery) = (TimeSpan.FromMilliseconds(15), TimeSpan.FromMilliseconds(20), TimeSpan.FromMilliseconds(60));
        (PairSync.SettleFor, PairSync.AwaySettleFor, PairLive.HoldFor) = (TimeSpan.FromMilliseconds(20), TimeSpan.FromMilliseconds(40), TimeSpan.FromSeconds(1));
        var pullsIn = PairService.PullsIn;
        try
        {
            ClothesThroughDalamud();
            ClothesRules();
            ClothesWire();
            ClothesMouse(output, fonts);
            ClothesMouseMore(fonts);
            ClothesMovedOn(fonts);
            ClothesPairs();
        }
        finally
        {
            (PairingSession.Pause, PairService.RoundEvery, PairSync.FetchEvery, PairSync.SettleFor, PairSync.AwaySettleFor, PairLive.HoldFor) = (pause, round, fetch, settle, away, hold);
            PairService.PullsIn = pullsIn;
        }

        Console.WriteLine($"clothes: {passed - passedBefore} passed, {failed - failedBefore} failed");
        return failed - failedBefore;
    }

    /// <summary> The calls to Glamourer through Dalamud's own way of passing them on, to one with the same calls as the real one: what it can't hand over never arrives there. </summary>
    private static void ClothesThroughDalamud()
    {
        const System.Reflection.BindingFlags all = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static;
        var channel = typeof(Dalamud.Plugin.IDalamudPluginInterface).Assembly.GetType("Dalamud.Plugin.Ipc.Internal.CallGateChannel")!;
        var gates = new Dictionary<string, object>();
        void Offer(string name, Delegate does) => channel.GetProperty("Func", all)!.SetValue(gates[name] = Activator.CreateInstance(channel, all, null, [name], null)!, does);
        object? Ask(string name, Type back, object?[]? given)
        {
            try
            {
                if (!gates.TryGetValue(name, out var gate))
                    gate = Activator.CreateInstance(channel, all, null, [name], null)!;
                return channel.GetMethod("InvokeFunc", all)!.MakeGenericMethod(back).Invoke(gate, [given ?? []]);
            }
            catch (System.Reflection.TargetInvocationException e)
            {
                throw e.InnerException!;
            }
        }

        var worn = Newtonsoft.Json.Linq.JObject.Parse("""
            {"FileVersion":1,"Equipment":{"Head":{"ItemId":1,"Stain":0,"Stain2":0,"Apply":true,"ApplyStain":true},"Body":{"ItemId":5001,"Stain":7,"Stain2":9,"Apply":true,"ApplyStain":true},"Legs":{"ItemId":6001,"Stain":4,"Stain2":5,"Apply":true,"ApplyStain":true}},
            "Customize":{"Race":{"Value":4,"Apply":true},"BodyType":{"Value":1,"Apply":true}},"Materials":{"0000000001010000":{"Enabled":true,"Gloss":0.5}}}
            """);
        var flags = new List<ulong>();
        Offer("Glamourer.ApiVersion.V2", new Func<(int, int)>(static () => (1, 8)));
        Offer("Glamourer.GetState", new Func<int, uint, (int, Newtonsoft.Json.Linq.JObject?)>((_, _) => (0, (Newtonsoft.Json.Linq.JObject)worn.DeepClone())));
        Offer("Glamourer.SetItem.V3", new Func<int, byte, ulong, IReadOnlyList<byte>, uint, ulong, int>((_, slot, item, stains, _, how) =>
        {
            var on = worn["Equipment"]![slot == 4 ? "Body" : slot == 7 ? "Legs" : "Head"]!;
            (on["ItemId"], on["Stain"], on["Stain2"]) = (item, stains[0], stains[1]);
            worn["Materials"] = new Newtonsoft.Json.Linq.JObject();
            flags.Add(how);
            return 0;
        }));
        Offer("Glamourer.ApplyState", new Func<object, int, uint, ulong, int>((state, _, _, how) =>
        {
            worn["Materials"] = ((Newtonsoft.Json.Linq.JObject)state)["Materials"]!.DeepClone();
            flags.Add(how);
            return 0;
        }));
        var place = typeof(Plugin).GetProperty(nameof(Plugin.PluginInterface), all)!;
        var was = place.GetValue(null);
        place.SetValue(null, Stand.Make<Dalamud.Plugin.IDalamudPluginInterface>((method, args) => method.Name == "GetIpcSubscriber" && args is [string name]
            ? Stand.Make(method.ReturnType, (call, given) => call.Name == "InvokeFunc" ? Ask(name, call.ReturnType, given) : null) : null));
        try
        {
            var wardrobe = new Wardrobe();
            var read = wardrobe.Read(0, out var top, out var bottom, out var small);
            Check($"clothes, through Dalamud: what is worn is read ({wardrobe.Present}, {read.Outcome} {read.Problem}, {top.Item}, {bottom.Item})", wardrobe.Present && read.Outcome == LookOutcome.Done && !small && top is { Item: 5001, Stain: 7, Stain2: 9, Dyes.Length: > 0 } && bottom.Item == 6001);
            var off = wardrobe.Put(0, Piece.Top, Garments.Nothing(Piece.Top), 0, 0);
            wardrobe.Read(0, out var bare, out _, out _);
            Check($"clothes, through Dalamud: taking a piece off arrives ({off.Outcome} {off.Problem}, {bare.Item})", off.Outcome == LookOutcome.Done && bare is { Item: 4294967163, Dyes: "" });
            var (on, dyed) = (wardrobe.Put(0, Piece.Top, top.Item, top.Stain, top.Stain2), wardrobe.Dye(0, Piece.Top, top));
            wardrobe.Read(0, out var again, out var legs, out _);
            Check($"clothes, through Dalamud: it goes back on just as it was, advanced dyes too ({on.Outcome}, {dyed.Outcome} {dyed.Problem}, {again.Item}, {string.Join(' ', flags)})", on.Outcome == LookOutcome.Done && dyed.Outcome == LookOutcome.Done && again == top && legs == bottom && flags.SequenceEqual([1UL, 1UL, 3UL]));

            // One that has the call in another form is there all the same, and one that is gone is not.
            Offer("Glamourer.SetItem.V3", new Func<int, byte, int>(static (_, _) => 0));
            var other = wardrobe.Put(0, Piece.Top, 1, 0, 0);
            gates.Clear();
            var gone = wardrobe.Put(0, Piece.Top, 1, 0, 0);
            Check($"clothes, through Dalamud: a call that does not fit says so, and only a Glamourer that is gone is called gone ({other.Outcome} \"{other.Problem}\", {gone.Outcome})", other is { Outcome: LookOutcome.Failed, Problem.Length: > 0 } && gone == LookResult.NoPlugin);
        }
        finally
        {
            place.SetValue(null, was);
        }
    }

    /// <summary> The user's own clothes and a companion's, with a made-up Glamourer and a clock the check moves. </summary>
    private static void ClothesRules()
    {
        var game = new FakeGame();
        game.LogIn("Aria Vale");
        using var body = FakeCharacter.WithEverything(Vector3.Zero, 0f);
        using var other = FakeCharacter.WithEverything(new Vector3(0f, 0f, 1f), 180f);
        var own = game.Add("Aria Vale", body, SetupSource.Mine);
        var lina = game.Add("Lina Faye", other, SetupSource.Debug);
        lina.Member.FromCompanion = true;
        game.Config.Companions = [new CompanionConfig { Name = "Lina Faye" }];
        game.Companions.Pretend = new Dictionary<string, CompanionView> { ["Lina Faye"] = new(true, false, true, CompanionMode.Following, false, string.Empty) };
        game.Seat(own, 0, 1);
        game.Seat(lina, 210, 1210);
        game.Assign();
        game.Play(5);
        var (service, wears, setup, now) = (game.Plugin.Clothes, game.Wardrobe, game.Config.SetupFor("Aria Vale"), 100_000L);
        (game.ClothesClock, game.Territory) = (now, 1);
        Pulled Pull(Piece piece, bool off = true, string who = "Aria Vale")
        {
            game.ClothesClock = now += 1_000;
            var came = service.Do(who, piece, off, "a check");
            service.Tick();
            return came;
        }

        ulong On(Piece piece, int index = 0) => wears[index, piece].Item;
        var (none, noneBelow) = (Garments.Nothing(Piece.Top), Garments.Nothing(Piece.Bottom));

        var first = Pull(Piece.Top);
        Check($"clothes: as it comes nothing comes off ({first.Done}, {setup.Clothes.On}, {service.Offered(own.Member, own.Member)})", !first.Done && !setup.Clothes.On && On(Piece.Top) == FakeWardrobe.Shirt && service.Offered(own.Member, own.Member) == Loose.None && wears.Log.Count == 0);

        setup.Clothes.On = true;
        wears[0, Piece.Top] = new WornNow(FakeWardrobe.Shirt, 7, 9, "{\"0000000001010000\":{\"Enabled\":true}}");
        first = Pull(Piece.Top);
        Check($"clothes: switched on the top comes off, and only the top ({first}, {On(Piece.Top)}, {On(Piece.Bottom)})", first is { Done: true, Off: true, Piece: Piece.Top } && On(Piece.Top) == none && On(Piece.Bottom) == FakeWardrobe.Trousers);
        Check($"clothes: what was worn is kept, dyes and all ({setup.Clothes.Top.Before?.Item}, {setup.Clothes.Top.Before?.Stain}, {setup.Clothes.Top.Before?.Stain2})", setup.Clothes.Top.Before is { Item: FakeWardrobe.Shirt, Stain: 7, Stain2: 9, Dyes.Length: > 0, Layer: 1 });
        var again = Pull(Piece.Top);
        Check($"clothes: with no second pull picked that was all (\"{again.Why}\")", !again.Done && again.Why == ClothesService.NothingLeft && On(Piece.Top) == none);
        var back = Pull(Piece.Top, off: false);
        Check($"clothes: pulled the other way it is on again just as it was, advanced dyes too ({wears[0, Piece.Top]}, {wears.Dyed})", back is { Done: true, Off: false } && wears[0, Piece.Top] is { Item: FakeWardrobe.Shirt, Stain: 7, Stain2: 9, Dyes.Length: > 0 } && wears.Dyed == 1 && setup.Clothes.Top.Before == null);

        // Two layers: something of the user's own first, then nothing.
        (setup.Clothes.Bottom.First, setup.Clothes.Bottom.Then) = (new Garment { Item = FakeWardrobe.LaceBottom, Stain = 3 }, new Garment());
        Pull(Piece.Bottom);
        var lace = (On(Piece.Bottom), wears[0, Piece.Bottom].Stain);
        Pull(Piece.Bottom);
        Check($"clothes: with a second pull it goes down in two steps ({lace}, then {On(Piece.Bottom)})", lace == (FakeWardrobe.LaceBottom, 3) && On(Piece.Bottom) == noneBelow && setup.Clothes.Bottom.Before is { Layer: 2, Item: FakeWardrobe.Trousers });
        Pull(Piece.Top);
        var said = service.DressAgain();
        Check($"clothes: Get dressed puts everything back on (\"{said}\", {On(Piece.Top)}, {On(Piece.Bottom)}); once more there is nothing to do (\"{service.DressAgain()}\")",
            said == ClothesService.Dressed && On(Piece.Top) == FakeWardrobe.Shirt && On(Piece.Bottom) == FakeWardrobe.Trousers && service.DressAgain() == ClothesService.NothingOff);

        // Worn already what the first pull would leave: straight to the second.
        wears[0, Piece.Bottom] = new WornNow(FakeWardrobe.LaceBottom, 3, 0, string.Empty);
        Pull(Piece.Bottom);
        Check($"clothes: in what the first pull would leave the second one counts at once ({On(Piece.Bottom)})", On(Piece.Bottom) == noneBelow);
        Pull(Piece.Bottom, off: false);

        // A robe is one piece; a top that stays keeps it on.
        wears[0, Piece.Top] = new WornNow(FakeWardrobe.Robe, 0, 0, string.Empty);
        var robe = Pull(Piece.Bottom);
        Check($"clothes: under a robe there is no bottom to take hold of, so the robe comes off ({robe.Piece}, {On(Piece.Top)}, {On(Piece.Bottom)})", robe is { Done: true, Piece: Piece.Top } && On(Piece.Top) == none && On(Piece.Bottom) == FakeWardrobe.LaceBottom);
        service.DressAgain();
        setup.Clothes.Top.Stays = true;
        var stays = Pull(Piece.Top);
        Check($"clothes: a top that is set to stay on does ({stays.Done}, {setup.Clothes.Offers})", !stays.Done && On(Piece.Top) == FakeWardrobe.Robe && !setup.Clothes.Offers.HasFlag(Loose.TopOff));
        setup.Clothes.Top.Stays = false;
        wears[0, Piece.Top] = new WornNow(FakeWardrobe.Shirt, 0, 0, string.Empty);

        // Changed by the user or another plugin meanwhile: that stays.
        Pull(Piece.Top);
        wears[0, Piece.Top] = new WornNow(5004, 0, 0, string.Empty);
        game.ClothesClock = now += 5_000;
        service.Tick();
        Check($"clothes: something else put on meanwhile stays, and nothing of before is kept ({On(Piece.Top)}, {setup.Clothes.Undressed})", On(Piece.Top) == 5004 && !setup.Clothes.Undressed && service.DressAgain() == ClothesService.NothingOff);

        // Glamourer says no, or is not there: nothing is half done.
        wears.Refuses = new LookResult(LookOutcome.Locked, "Glamourer holds its look locked.");
        var locked = Pull(Piece.Top);
        wears.Refuses = null;
        Check($"clothes: where Glamourer refuses, nothing counts as off (\"{locked.Why}\")", !locked.Done && locked.Why.Contains("locked", StringComparison.Ordinal) && !setup.Clothes.Undressed);
        wears.Present = false;
        Check($"clothes: without Glamourer nothing is offered ({service.Offered(own.Member, own.Member)})", service.Offered(own.Member, own.Member) == Loose.None && !Pull(Piece.Top).Done);
        wears.Present = true;

        // By themselves: after a journey, when switched off, when adult content goes.
        void Later(long by)
        {
            game.ClothesClock = now += by;
            service.Tick();
        }

        void Travel()
        {
            game.Territory++;
            Later(100);
        }

        Pull(Piece.Top);
        setup.Clothes.Dress = DressWhen.ByHand;
        Travel();
        Later(2_000);
        var kept = On(Piece.Top);
        setup.Clothes.Dress = DressWhen.WhenTravel;
        Later(20_000);
        var still = On(Piece.Top);
        Travel();
        Later(2_000);
        Check($"clothes: after travelling they go back on by themselves, unless that is switched off, and not for a journey from before ({kept}, {still}, then {On(Piece.Top)})", kept == none && still == none && On(Piece.Top) == 5004);
        Pull(Piece.Top);
        Later(2_000);
        Later(2_000);
        Check($"clothes: pulled off right after arriving they stay off ({On(Piece.Top)})", On(Piece.Top) == none);
        Travel();
        Later(2_000);

        // The user is in no scene while Entwine waits, as in a duty: what is off can go back on all the same.
        Pull(Piece.Top);
        game.Leave(own);
        var waiting = service.DressAgain();
        game.Return(own);
        Check($"clothes: with Entwine waiting, as in a duty, Get dressed works as ever (\"{waiting}\", {On(Piece.Top)})", waiting == ClothesService.Dressed && On(Piece.Top) == 5004);

        Pull(Piece.Top);
        setup.Clothes.On = false;
        service.SettingChanged("Aria Vale");
        var off = On(Piece.Top);
        setup.Clothes.On = true;
        Pull(Piece.Top);
        game.Config.AdultContent = false;
        Later(60_000);
        Check($"clothes: switched off, and with adult content off, they go back on ({off}, {On(Piece.Top)})", off == 5004 && On(Piece.Top) == 5004);
        game.Config.AdultContent = true;

        // A companion has pieces of its own, and its look put on anew is no way round it.
        var hers = game.Config.SetupFor("Lina Faye");
        hers.Clothes.On = true;
        Pull(Piece.Top, who: "Lina Faye");
        var bare = On(Piece.Top, 210);
        wears[210, Piece.Top] = new WornNow(FakeWardrobe.Lace, 0, 0, string.Empty);
        service.LookPutOn("Lina Faye", 210);
        Check($"clothes: a companion's come off as well ({bare}), and drawn anew it is still undressed ({On(Piece.Top, 210)}), with the new look under it ({hers.Clothes.Top.Before?.Item}); the user keeps theirs ({On(Piece.Top)})",
            bare == none && On(Piece.Top, 210) == none && hers.Clothes.Top.Before?.Item == FakeWardrobe.Lace && On(Piece.Top) == 5004);

        // Taken away for a moment, as in group pose, it is still undressed when it is back; gone home it is not.
        game.Companions.Pretend["Lina Faye"] = new(false, true, true, CompanionMode.Following, false, string.Empty);
        game.Leave(lina);
        Later(2_000);
        var comes = hers.Clothes.Undressed;
        game.Return(lina);
        game.Companions.Pretend["Lina Faye"] = new(true, false, true, CompanionMode.Following, false, string.Empty);
        Check($"clothes: a companion that is only away for a moment is not dressed by that ({comes})", comes);

        // A new look of a body that takes no part comes dressed and stays dressed, also before that body is drawn.
        wears[210, Piece.Top] = new WornNow(FakeWardrobe.Lace, 0, 0, string.Empty);
        wears.Small.Add(210);
        wears.Log.Clear();
        service.LookPutOn("Lina Faye", 210);
        var (smallPut, smallPulled) = (wears.Log.Count, Pull(Piece.Top, who: "Lina Faye").Done);
        wears.Small.Clear();
        Check($"clothes: given the look of a small body it stays dressed, not for a moment without ({smallPut} changes, {On(Piece.Top, 210)}), and nothing comes off it ({smallPulled})", smallPut == 0 && !smallPulled && On(Piece.Top, 210) == FakeWardrobe.Lace && !hers.Clothes.Undressed);

        // A copy of the user made while something is off them is a copy of them dressed.
        Pull(Piece.Top);
        wears[210, Piece.Top] = wears[0, Piece.Top];
        service.LookPutOn("Lina Faye", 210);
        Check($"clothes: a companion that looks like the user has on what the user wore, while that is off ({On(Piece.Top, 210)}, the user {On(Piece.Top)})", On(Piece.Top, 210) == 5004 && On(Piece.Top) == none);
        service.DressAgain();
        wears[210, Piece.Top] = new WornNow(FakeWardrobe.Lace, 0, 0, string.Empty);
        Pull(Piece.Top, who: "Lina Faye");
        service.DressAgain(null);
        Check($"clothes: Get dressed for everybody dresses the companion too ({On(Piece.Top, 210)})", On(Piece.Top, 210) == FakeWardrobe.Lace);

        // Bodies that take no part: never, on every road.
        (own.Member.Runtime.NoAdult, now) = (true, now + 5_000);
        var (offeredOwn, offeredHers, small, smallHers) = (service.Offered(own.Member, own.Member), service.Offered(own.Member, lina.Member), Pull(Piece.Top), Pull(Piece.Top, who: "Lina Faye"));
        own.Member.Runtime.NoAdult = false;
        lina.Member.Runtime.NoAdult = true;
        var (offeredSmall, pulledSmall) = (service.Offered(own.Member, lina.Member), Pull(Piece.Top, who: "Lina Faye"));
        lina.Member.Runtime.NoAdult = false;
        Check($"clothes: with a body that takes no part, the user's or a companion's, nothing is offered and nothing comes off ({offeredOwn}, {offeredHers}, {offeredSmall}; {small.Done}, {smallHers.Done}, {pulledSmall.Done})",
            (offeredOwn, offeredHers, offeredSmall) == (Loose.None, Loose.None, Loose.None) && !small.Done && !smallHers.Done && !pulledSmall.Done && On(Piece.Top) == 5004 && On(Piece.Top, 210) == FakeWardrobe.Lace);

        // Given the look of a small body while something is off, also with Entwine off: dressed at the next look.
        Pull(Piece.Top);
        game.Leave(own);
        wears.Small.Add(0);
        Later(2_000);
        var smallOwn = On(Piece.Top);
        wears.Small.Clear();
        game.Return(own);
        Check($"clothes: the user's own look became one of a small body, with Entwine waiting: dressed again ({smallOwn})", smallOwn == 5004);

        // A copy of the undressed user that is in no scene yet, and was never set up itself, is dressed as well.
        Pull(Piece.Top);
        game.Config.Companions = [.. game.Config.Companions!, new CompanionConfig { Name = "Tali Moon" }];
        wears[212, Piece.Top] = wears[0, Piece.Top];
        service.LookPutOn("Tali Moon", 212);
        Check($"clothes: a copy of the user that was only just made has their clothes on ({On(Piece.Top, 212)})", On(Piece.Top, 212) == 5004 && On(Piece.Top) == none);
        service.DressAgain();

        // Somebody who is neither: not for the user to change.
        var stranger = game.Add("Brio Two", null, SetupSource.Debug);
        game.Config.SetupFor("Brio Two").Clothes.On = true;
        Check("clothes: of somebody set up by hand nothing is changed", !service.Do("Brio Two", Piece.Top, true, "a check").Done && service.Offered(own.Member, stranger.Member) == Loose.None);

        // What is kept to a file, and what goes out.
        Pull(Piece.Top);
        var saved = Newtonsoft.Json.JsonConvert.DeserializeObject<CharacterSetup>(Newtonsoft.Json.JsonConvert.SerializeObject(setup))!;
        saved.Sanitize();
        Check($"clothes: after a restart it is still known what was worn ({saved.Clothes.Top.Before?.Item})", saved.Clothes is { On: true, Top.Before.Item: 5004, Bottom.Then.Item: 0 });
        ShareCode.TryDecode(ShareCode.Encode(setup), out var shared, out _);
        ShareCode.TryDecode(ShareCode.EncodeFor(setup, PairClose.All, PairCum.Anywhere, loose: Loose.TopOff | Loose.BottomOn), out var forPair, out _);
        ShareCode.TryDecode(ShareCode.EncodeFor(setup, PairClose.Everyday, PairCum.Anywhere, loose: Loose.TopOff), out var forFriend, out _);
        Check($"clothes: a code says nothing of them, a pair hears only what they may do ({shared.Clothes.On}, {forPair.Clothes.On}, {forPair.Loose}), and one who may not come that close nothing ({forFriend.Loose})",
            !shared.Clothes.On && shared.Loose == 0 && !forPair.Clothes.On && forPair.Loose == (int)(Loose.TopOff | Loose.BottomOn) && forFriend.Loose == 0);
        service.DressAgain();

        // What a pull means, by where it began and which way it goes.
        var all = Loose.TopOff | Loose.BottomOff;
        Check("clothes: at the chest any way takes the top off, at the hips the bottom; at the waist up is the top and down the bottom",
            Grip.Means(Grip.At(PartTemplates.Chest), 0.9f, all) == (Piece.Top, true) && Grip.Means(Grip.At(PartTemplates.Chest), -0.9f, all) == (Piece.Top, true) && Grip.Means(Grip.At(PartTemplates.Hips), 0f, all) == (Piece.Bottom, true)
            && Grip.Means(Grip.At(PartTemplates.Waist), 0.9f, all) == (Piece.Top, true) && Grip.Means(Grip.At(PartTemplates.Waist), -0.9f, all) == (Piece.Bottom, true) && Grip.Means(Grip.At(PartTemplates.Waist), 0f, Loose.BottomOff) == (Piece.Bottom, true));
        Check("clothes: once off, the other way puts it back on: a top down, a bottom up; and nothing where there is nothing",
            Grip.Means(Grip.At(PartTemplates.Chest), -0.9f, Loose.TopOn | Loose.TopOff) == (Piece.Top, false) && Grip.Means(Grip.At(PartTemplates.Hips), 0.9f, Loose.BottomOn) == (Piece.Bottom, false)
            && Grip.Means(Grip.At(PartTemplates.Hips), -0.9f, Loose.BottomOn) == null && Grip.Means(Grip.At(PartTemplates.Crotch), 0f, all) == null && Grip.Means(Grip.At(PartTemplates.Head), 0f, all) == null && Grip.Means(Grip.At("Tail thing"), 0f, all) == null);

        // Dyes are put back with a whole look that says only that one slot.
        var state = Newtonsoft.Json.Linq.JObject.Parse("""
            {"FileVersion":1,"Equipment":{"Head":{"ItemId":1,"Stain":0,"Stain2":0,"Apply":true,"ApplyStain":true},"Body":{"ItemId":4294967163,"Stain":0,"Stain2":0,"Crest":false,"Apply":true,"ApplyStain":true,"ApplyCrest":true},
            "Legs":{"ItemId":6001,"Stain":4,"Stain2":5,"Apply":true,"ApplyStain":true},"Hat":{"Show":true,"Apply":true}},"Customize":{"Race":{"Value":1,"Apply":true}},
            "Materials":{"0000000001000000":{"Enabled":true},"0000000001010000":{"Enabled":true},"0000000001030001":{"Enabled":true},"0000000002010000":{"Enabled":true}}}
            """);
        var read = Wardrobe.Read(state, out var top, out var bottom);
        Wardrobe.Only(state, Piece.Top, new WornNow(5001, 7, 9, top.Dyes));
        var applies = state.Descendants().OfType<Newtonsoft.Json.Linq.JProperty>().Where(p => p.Name.StartsWith("Apply", StringComparison.Ordinal) && (bool)p.Value).Select(p => p.Path).ToList();
        Check($"clothes: a look of Glamourer's is read ({top.Item}, {bottom}), and only one slot of it is put back ({string.Join(", ", applies)})",
            read && top.Item == Garments.Nothing(Piece.Top) && top.Dyes.Contains("0000000001010000", StringComparison.Ordinal) && !top.Dyes.Contains("0000000001000000", StringComparison.Ordinal) && !top.Dyes.Contains("0000000002010000", StringComparison.Ordinal)
            && bottom is { Item: 6001, Stain: 4, Stain2: 5 } && applies.SequenceEqual(["Equipment.Body.Apply", "Equipment.Body.ApplyStain"]) && (ulong)state["Equipment"]!["Body"]!["ItemId"]! == 5001 && state["Materials"]!.Count() == 1);
    }

    private static void ClothesWire()
    {
        Span<byte> record = stackalloc byte[PullWire.Bytes];
        var same = true;
        foreach (var said in new[] { new PullSaid(1, Piece.Top, true, 0, 0, PullAnswer.None), new PullSaid(255, Piece.Bottom, false, 1500, 7, PullAnswer.Done), new PullSaid(0, default, false, 0, 9, PullAnswer.Heard) })
        {
            PullWire.Write(record, said);
            same &= PullWire.TryRead(record, out var read) && read == said && record[0] + record[1] + record[2] + record[3] == 0;
        }

        PullWire.Write(record, new PullSaid(1, Piece.Top, true, 0, 0, PullAnswer.None));
        var refused = 0;
        foreach (var (at, value) in new[] { (4, (byte)27), (5, (byte)2), (7, (byte)0), (7, (byte)3), (7, (byte)9), (11, (byte)4), (11, (byte)2), (0, (byte)1) })
        {
            var was = record[at];
            record[at] = value;
            refused += PullWire.TryRead(record, out _) ? 0 : 1;
            record[at] = was;
        }

        Check($"clothes: a pull and an answer are read as they were written ({same}), and what no Entwine writes is not ({refused} of 8)", same && refused == 8);
    }

    /// <summary> The mouse: take hold, pull off the body, and the ring fills. The one touched is a companion here. </summary>
    private static void ClothesMouse(string output, string fonts)
    {
        using var scene = new MouseScene(fonts);
        var (game, screen, service) = (scene.Game, scene.Screen, scene.Game.Plugin.Clothes);
        game.Config.Companions = [new CompanionConfig { Name = scene.Mira.Name }];
        game.Companions.Pretend = new Dictionary<string, CompanionView> { [scene.Mira.Name] = new(true, false, true, CompanionMode.Following, false, string.Empty) };
        scene.Mira.Member.FromCompanion = true;
        game.Seat(scene.Aria, 0, 1);
        game.Seat(scene.Mira, 210, 1210);
        var clothes = game.Config.SetupFor(scene.Mira.Name).Clothes;
        var waist = scene.Place("Right side of the waist");
        ulong Top() => game.Wardrobe[210, Piece.Top].Item;
        ulong Bottom() => game.Wardrobe[210, Piece.Bottom].Item;
        var tight = 0f;

        // Down at a place, then to a point beside the body, and wait there; true while the hold went on until the button came up.
        bool Drag(SpotState place, Vector2 way, int frames = 40, bool release = true, int moving = 20)
        {
            var from = scene.At(place.WorldPos);
            tight = 0f;
            screen.MoveMouse(from);
            scene.Run(3);
            screen.Press(from);
            scene.Run(45);
            void See() => tight = MathF.Max(tight, game.Plugin.Acts.TugSeen.Tight);
            scene.Glide(from, from + way, moving, See);
            scene.Run(frames, See);
            var held = scene.Pressing;
            if (release)
            {
                screen.Release();
                scene.Run(20);
                service.Tick();
            }

            return held;
        }

        var side = new Vector2(scene.At(waist.WorldPos).X > scene.Size.X * 0.5f ? 1f : -1f, 0f);
        var held = Drag(waist, side * 330f);
        Check($"clothes, the mouse: while it is switched off a pull only stretches ({held}, tight {tight:F2}, {Top()})", held && tight == 0f && Top() == FakeWardrobe.Shirt);

        clothes.On = true;
        held = Drag(waist, side * 60f);
        Check($"clothes, the mouse: a little way off the body nothing comes off ({held}, tight {tight:F2})", held && tight < 0.9f && Top() == FakeWardrobe.Shirt);
        game.Config.HandsStay = true;
        held = Drag(waist, new Vector2(side.X * 330f, -60f));
        Check($"clothes, the mouse: pulled off the body the top comes off ({Top()}), and let go then the hand comes away, though Holds stay is on ({game.Plugin.Acts.Kept.Count} stay)",
            Top() == Garments.Nothing(Piece.Top) && Bottom() == FakeWardrobe.Trousers && game.Plugin.Acts.Kept.Count == 0 && !scene.Pressing);

        void Again()
        {
            game.Plugin.Acts.LiftAll();
            (clothes.Top.Before, clothes.Bottom.Before) = (null, null);
            (game.Wardrobe[210, Piece.Top], game.Wardrobe[210, Piece.Bottom]) = (new WornNow(FakeWardrobe.Shirt, 7, 0, string.Empty), new WornNow(FakeWardrobe.Trousers, 7, 0, string.Empty));
            game.ClothesClock = (game.ClothesClock ?? Environment.TickCount64) + 5_000;
            scene.Run(40);
        }

        // Quickly over the body, up for the top and down for the bottom: no way off it is needed, and the hand stays while the button is down.
        foreach (var (way, piece) in new[] { (-1f, Piece.Top), (1f, Piece.Bottom) })
        {
            Again();
            held = Drag(waist, new Vector2(0f, way * 185f), frames: 10);
            Check($"clothes, the mouse: quickly {(way < 0f ? "up" : "down")} over the body the {Garments.Word(piece)} comes off, and only that ({Top()}, {Bottom()}); the hand stays till it is let go ({held}), and comes away then ({game.Plugin.Acts.Kept.Count} stay)",
                held && game.Plugin.Acts.Kept.Count == 0 && (piece == Piece.Top ? Top() == Garments.Nothing(piece) && Bottom() == FakeWardrobe.Trousers : Bottom() == Garments.Nothing(piece) && Top() == FakeWardrobe.Shirt));
        }

        // The hand is held on after the pull: it is a hold like any other again, and stays.
        Again();
        held = Drag(waist, new Vector2(0f, -185f), frames: 90);
        Check($"clothes, the mouse: held on for a while after a pull, the hand stays there as Holds stay on has it ({held}, {game.Plugin.Acts.Kept.Count} stays, {Top()})", held && game.Plugin.Acts.Kept.Count == 1 && Top() == Garments.Nothing(Piece.Top));

        // A hand that stays from before is taken by its mark, and pulls all the same.
        foreach (var way in new[] { new Vector2(0f, -185f), new Vector2(side.X * 330f, 0f) })
        {
            Again();
            Drag(waist, Vector2.Zero, frames: 4);
            var stays = game.Plugin.Acts.Kept.Count;
            Drag(waist, way, frames: 10);
            Check($"clothes, the mouse: a hand that stayed there pulls too, {(way.X == 0f ? "up" : "to the side")} ({stays} stayed, {Top()}, {game.Plugin.Acts.Kept.Count} after)", stays == 1 && Top() == Garments.Nothing(Piece.Top) && game.Plugin.Acts.Kept.Count == 0);
        }

        // So quick that no hand was there yet: a pull, not a pet.
        Again();
        var flick = scene.At(waist.WorldPos);
        screen.MoveMouse(flick);
        scene.Run(3);
        screen.Press(flick);
        scene.Run(2);
        scene.Glide(flick, flick + new Vector2(0f, -185f), 6);
        screen.Release();
        scene.Run(2);
        var petted = scene.Aria.Member.Runtime.Hands.Exists(static hand => hand.Act != null || hand.Asked != null);
        scene.Run(20);
        service.Tick();
        Check($"clothes, the mouse: a flick up of a tenth of a second takes the top off too ({Top()}), and is no pet ({petted})", Top() == Garments.Nothing(Piece.Top) && !petted);

        // Slowly up over the body: a short way is stroking, a long one a pull. The screen is so small here that they are 167 and 304 pixels.
        foreach (var (far, off) in new[] { (200f, false), (312f, true) })
        {
            Again();
            var at = scene.At(waist.WorldPos);
            screen.MoveMouse(at);
            scene.Run(3);
            screen.Press(at);
            scene.Run(45);
            scene.Glide(at, at + new Vector2(0f, -far), 130);
            screen.Release();
            scene.Run(20);
            service.Tick();
            Check($"clothes, the mouse: slowly up over the body for {far:0} px it {(off ? "comes off" : "stays on")} ({Top()})", Top() == (off ? Garments.Nothing(Piece.Top) : FakeWardrobe.Shirt));
        }

        // The words that say how: the first few times, and never again.
        List<string> Words(int done)
        {
            Again();
            game.Config.PullsDone = done;
            Drag(waist, Vector2.Zero, frames: 1, release: false);
            var words = DrawnWords.Read(screen).Select(static word => word.Text).ToList();
            if (done == 0)
            {
                scene.Caption = "The first few times it says how";
                scene.Run(1);
                scene.Save(output, "clothes-pull-how");
            }

            screen.Release();
            scene.Run(20);
            return words;
        }

        const string how = "Pull up: top off. Down: bottom off";
        var (first, later) = (Words(0), Words(ActInput.Lessons));
        Check($"clothes, the mouse: how to pull is said at the hand at first ({first.Contains(how)}), and no more to who knows ({later.Contains(how)})", first.Contains(how) && !later.Contains(how));
        game.Config.HandsStay = false;

        // A picture on the way, and then let go: it stays as it is.
        Again();
        Drag(waist, Vector2.Zero, frames: 1, release: false);
        scene.Caption = "Pulling: the ring fills, and at the end it comes off";
        for (var k = 1; k < 60 && game.Plugin.Acts.TugSeen.Tight < 0.5f && scene.Pressing; k++)
        {
            screen.MoveMouse(scene.At(waist.WorldPos) + new Vector2(0f, k * -8f));
            scene.Run(1);
        }

        scene.Save(output, "clothes-pull");
        var seen = game.Plugin.Acts.TugSeen;
        scene.Run(60);
        screen.Release();
        scene.Run(20);
        service.Tick();
        Check($"clothes, the mouse: at the waist a pull up is for the top ({seen.Means}), and with the mouse stopped before the end it stays on ({Top()}, tight {seen.Tight:F2})", seen is { Means: (Piece.Top, true), Tight: > 0.3f and < 1f } && Top() == FakeWardrobe.Shirt);

        // Over the body to its other side in under a second, seen from closer by than the game lets anybody, and rubbing up and down: stroking, and never a pull.
        var hips = scene.Place("Left side of the waist");
        held = Drag(waist, scene.At(hips.WorldPos) - scene.At(waist.WorldPos), frames: 30, moving: 45);
        Check($"clothes, the mouse: over the body to the other side nothing comes off ({held}, {Top()}, {Bottom()})", held && Top() == FakeWardrobe.Shirt && Bottom() == FakeWardrobe.Trousers);
        Drag(waist, Vector2.Zero, frames: 1, release: false);
        var rubs = scene.At(waist.WorldPos);
        for (var k = 0; k < 150; k++)
        {
            screen.MoveMouse(rubs + new Vector2(0f, MathF.Sin(k / 60f * MathF.Tau * 2f) * 40f));
            scene.Run(1);
        }

        screen.Release();
        scene.Run(20);
        service.Tick();
        Check($"clothes, the mouse: rubbing up and down, twice a second, takes nothing off ({Top()}, {Bottom()})", Top() == FakeWardrobe.Shirt && Bottom() == FakeWardrobe.Trousers);

        // The mouse stands still beside the body and the body goes: nothing pulls.
        held = Drag(waist, side * 40f, frames: 2, release: false);
        scene.Mira.Character.Place(new Vector3(-side.X * 0.5f, 0f, 0.45f), 180f, 1f);
        tight = 0f;
        scene.Run(40, () => tight = MathF.Max(tight, game.Plugin.Acts.TugSeen.Tight));
        scene.Mira.Character.Place(new Vector3(0f, 0f, 0.45f), 180f, 1f);
        screen.Release();
        scene.Run(30);
        Check($"clothes, the mouse: a body that goes away from under a still mouse is no pull (tight {tight:F2}, {Bottom()})", tight < 0.05f && Bottom() == FakeWardrobe.Trousers);

        // Down her arm to the hand, fast: a stroke.
        var arm = scene.Mira.Member.Runtime.Hands.First(h => h.Standard && !h.IsRight);
        var (from, elbow, hand) = (scene.At(scene.Place("Left shoulder").WorldPos), scene.At(arm.LowerWorld), scene.At(arm.ShownGripWorld));
        screen.MoveMouse(from);
        scene.Run(3);
        screen.Press(from);
        scene.Run(45);
        tight = 0f;
        void Most() => tight = MathF.Max(tight, game.Plugin.Acts.TugSeen.Tight);
        scene.Glide(from, elbow, 14, Most);
        scene.Glide(elbow, hand, 14, Most);
        scene.Run(20, Most);
        screen.Release();
        scene.Run(20);
        Check($"clothes, the mouse: sliding down an arm to the hand pulls at nothing (tight {tight:F2})", tight < 0.05f);

        // The other way puts the top back on; and a body that takes no part has nothing to take hold of.
        Again();
        Drag(waist, new Vector2(0f, -185f), frames: 10);
        var gone = Top();
        game.ClothesClock += 6_000;
        var shoulder = scene.Place("Left shoulder");
        var out2 = scene.At(shoulder.WorldPos).X > scene.Size.X * 0.5f ? 1f : -1f;
        Drag(shoulder, new Vector2(out2 * 330f, 190f));
        Check($"clothes, the mouse: from the shoulder down and out the top goes back on ({gone}, {Top()})", gone == Garments.Nothing(Piece.Top) && Top() == FakeWardrobe.Shirt);
        scene.Mira.Member.Runtime.NoAdult = true;
        game.ClothesClock += 12_000;
        held = Drag(shoulder, new Vector2(out2 * 330f, -60f));
        scene.Mira.Member.Runtime.NoAdult = false;
        Check($"clothes, the mouse: on a body that takes no part no ring and no pull ({tight:F2}, {Top()})", tight == 0f && Top() == FakeWardrobe.Shirt);
    }

    /// <summary> A body made to lie: every bone turned a quarter round the hips, the head to the left as it is seen from in front of it. </summary>
    private static void Lay(FakeCharacter body)
    {
        var (turn, hips) = (Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -MathF.PI * 0.5f), body.Rest("j_kosi").Pos);
        foreach (var bone in body.Partials.SelectMany(static partial => partial.Bones))
        {
            if (bone.Name != "n_root")
                (bone.Pos, bone.Rot) = (hips + Vector3.Transform(bone.Pos - hips, turn), Quaternion.Normalize(turn * bone.Rot));
        }

        body.ResetPose();
    }

    /// <summary> The rest of the mouse: a body that lies, the keys let go first, a hand that is only put elsewhere, strokes, slaps, a body with nothing on, one that takes no part, and a pair. </summary>
    private static void ClothesMouseMore(string fonts)
    {
        ClothesMouseMore(new MouseScene(fonts), lies: false);
        ClothesMouseMore(new MouseScene(fonts, look: new Vector3(0f, 1f, 0.45f)), lies: true);
    }

    private static void ClothesMouseMore(MouseScene scene, bool lies)
    {
        using var over = scene;
        var (game, screen, service, acts) = (scene.Game, scene.Screen, scene.Game.Plugin.Clothes, scene.Game.Plugin.Acts);
        game.Config.Companions = [new CompanionConfig { Name = scene.Mira.Name }];
        game.Companions.Pretend = new Dictionary<string, CompanionView> { [scene.Mira.Name] = new(true, false, true, CompanionMode.Following, false, string.Empty) };
        scene.Mira.Member.FromCompanion = true;
        game.Seat(scene.Aria, 0, 1);
        game.Seat(scene.Mira, 210, 1210);
        var clothes = game.Config.SetupFor(scene.Mira.Name).Clothes;
        (clothes.On, game.Config.HandsStay, game.Config.TouchWith) = (true, true, Configuration.TouchHands);
        var tight = 0f;
        string Wears() => $"{(game.Wardrobe[210, Piece.Top].Item == FakeWardrobe.Shirt ? "top on" : "top off")}, {(game.Wardrobe[210, Piece.Bottom].Item == FakeWardrobe.Trousers ? "bottom on" : "bottom off")}";

        void Again(ulong top = FakeWardrobe.Shirt)
        {
            acts.LiftAll();
            (clothes.Top.Before, clothes.Bottom.Before) = (null, null);
            (game.Wardrobe[210, Piece.Top], game.Wardrobe[210, Piece.Bottom]) = (new WornNow(top, 7, 0, string.Empty), new WornNow(FakeWardrobe.Trousers, 7, 0, string.Empty));
            game.ClothesClock = (game.ClothesClock ?? Environment.TickCount64) + 5_000;
            scene.Run(150);
            tight = 0f;
        }

        void Frames(int count)
        {
            for (var k = 0; k < count; k++)
            {
                scene.Run(1);
                service.Tick();
                tight = MathF.Max(tight, acts.TugSeen.Tight);
            }
        }

        // Down at a place, held for so long, off that way in so many frames, there for so long, and let go.
        void Drag(SpotState place, Vector2 way, int hold = 45, int moving = 14, int then = 4, Action? before = null)
        {
            var from = scene.At(place.WorldPos);
            screen.MoveMouse(from);
            Frames(3);
            screen.Press(from);
            Frames(hold);
            for (var k = 1; k <= moving; k++)
            {
                screen.MoveMouse(from + way * k / moving);
                Frames(1);
            }

            Frames(then);
            before?.Invoke();
            screen.Release();
            Frames(8);
        }

        // It lies: up and down go by the body, not by the screen.
        if (lies)
        {
            Lay(scene.Mira.Character);
            Again();
            var (hips, head) = (scene.At(scene.Mira.Character.WorldNow("j_kosi")), scene.At(scene.Mira.Character.WorldNow("j_kao")));
            var (toHead, belly, said) = (Vector2.Normalize(head - hips), scene.Place("Belly"), new List<string>());
            foreach (var way in new[] { 1f, -1f })
            {
                Again();
                Drag(belly, toHead * way * 190f);
                said.Add(Wears());
            }

            Check($"clothes, the mouse: on a body that lies ({toHead.X:F1}, {toHead.Y:F1} is up) a pull toward the head is for the top ({said[0]}), toward the feet for the bottom ({said[1]})",
                MathF.Abs(toHead.X) > 0.9f && said[0] == "top off, bottom on" && said[1] == "top on, bottom off");
            return;
        }

        var (waist, chest) = (scene.Place("Right side of the waist"), scene.Place("Right side of the chest"));
        var side = new Vector2(scene.At(waist.WorldPos).X > scene.Size.X * 0.5f ? 1f : -1f, 0f);

        // Against its own way: the hand goes from the chest on down, and nothing comes off.
        Again();
        Drag(chest, new Vector2(0f, 330f), moving: 30);
        var went = Wears();
        Again();
        Drag(chest, new Vector2(0f, 425f), moving: 16);
        Check($"clothes, the mouse: from the chest down over the body, to go on there, takes nothing off ({went}); a real tug that way does ({Wears()})", went == "top on, bottom on" && Wears() == "top off, bottom on");

        // One that stayed, moved off to the side with nobody there, and let go as it arrives: a pull as well.
        Again();
        Drag(waist, Vector2.Zero, moving: 1);
        var was = acts.Kept.Count;
        Drag(waist, side * 330f, hold: 10, moving: 60, then: 0);
        Check($"clothes, the mouse: a hand that stayed ({was}), moved off the body in a second and let go as it arrives, pulls ({Wears()}, {acts.Kept.Count} stay)", was == 1 && Wears() == "top off, bottom on" && acts.Kept.Count == 0);

        // And only clicked, beside the body or not: taken off, as ever.
        Again();
        Drag(waist, Vector2.Zero, moving: 1);
        was = acts.Kept.Count;
        Drag(waist, Vector2.Zero, hold: 2, moving: 1, then: 0);
        Check($"clothes, the mouse: a click on the mark of a hand that stayed ({was}) takes it off ({acts.Kept.Count}), and no clothes ({Wears()})", was == 1 && acts.Kept.Count == 0 && Wears() == "top on, bottom on");

        // The keys come up a moment before the button.
        scene.KeepOn = false;
        foreach (var hold in new[] { 45, 3 })
        {
            Again();
            Alt(true);
            Drag(waist, new Vector2(0f, -190f), hold: hold, moving: hold > 9 ? 14 : 6, then: hold > 9 ? 4 : 0, before: () =>
            {
                Alt(false);
                Frames(1);
            });
            Check($"clothes, the mouse: with the key up a frame before the button {(hold > 9 ? "a pull" : "a flick")} counts all the same ({Wears()}), and the hand comes away ({acts.Kept.Count} stay)", Wears() == "top off, bottom on" && acts.Kept.Count == 0);
        }

        scene.KeepOn = true;

        // A click that swings across: a slap, or a pet; nothing comes off.
        Again();
        Drag(chest, side * 185f, hold: 3, moving: 5, then: 0);
        var acted = scene.Aria.Member.Runtime.Hands.Exists(static hand => hand.Act != null || hand.Asked != null);
        Check($"clothes, the mouse: a click that swings across is a slap still ({acted}, {Wears()})", acted && Wears() == "top on, bottom on");

        // A body with nothing on already: no ring, and the hand stays as it does on any other.
        Again(Garments.Nothing(Piece.Top));
        Drag(chest, new Vector2(0f, -200f));
        Check($"clothes, the mouse: where nothing is on nothing pulls (tight {tight:F2}), and the hand stays ({acts.Kept.Count})", tight == 0f && acts.Kept.Count == 1);

        // With a garment for the first pull: a bare body is not dressed by a pull, nor one that wears what the second leaves.
        (clothes.Top.First, clothes.Top.Then) = (new Garment { Item = FakeWardrobe.Lace, Name = "Lace Top" }, new Garment { Item = FakeWardrobe.Robe, Name = "Evening Robe" });
        var dressed = new List<ulong>();
        foreach (var worn in new[] { Garments.Nothing(Piece.Top), FakeWardrobe.Robe, FakeWardrobe.Shirt })
        {
            Again(worn);
            Drag(chest, new Vector2(0f, -200f));
            dressed.Add(game.Wardrobe[210, Piece.Top].Item);
        }

        (clothes.Top.First, clothes.Top.Then) = (new Garment(), null);
        Check($"clothes, the mouse: a pull puts nothing on a bare body ({dressed[0]}), nor the first garment over the second ({dressed[1]}); a shirt gives way to it ({dressed[2]})",
            dressed[0] == Garments.Nothing(Piece.Top) && dressed[1] == FakeWardrobe.Robe && dressed[2] == FakeWardrobe.Lace);

        // The body goes away from under the mouse, and the mouse goes back to it.
        Again();
        var home = new Vector3(0f, 0f, 0.45f);
        var at = scene.At(waist.WorldPos);
        screen.MoveMouse(at);
        Frames(3);
        screen.Press(at);
        Frames(45);
        scene.Mira.Character.Place(home + new Vector3(-side.X * 0.35f, 0f, 0f), 180f, 1f);
        Frames(20);
        var back = scene.At(waist.WorldPos);
        for (var k = 1; k <= 90; k++)
        {
            screen.MoveMouse(Vector2.Lerp(at, back, k / 90f));
            Frames(1);
        }

        screen.Release();
        Frames(4);
        scene.Mira.Character.Place(home, 180f, 1f);
        Check($"clothes, the mouse: a body that moved off, and the mouse goes back to it: nothing comes off ({Wears()})", Wears() == "top on, bottom on");

        // A pair is asked for every pull: a slow stroke along their body is none, a quick one is.
        Again();
        (scene.Mira.Member.FromCompanion, scene.Mira.Member.Source, scene.Mira.Member.Runtime.Setup.Loose) = (false, SetupSource.Pair, (int)Loose.All);
        var most = new List<float>();
        foreach (var frames in new[] { 130, 14 })
        {
            tight = 0f;
            Drag(waist, new Vector2(0f, -312f), moving: frames);
            most.Add(tight);
            acts.LiftAll();
            Frames(120);
        }

        (scene.Mira.Member.FromCompanion, scene.Mira.Member.Source, scene.Mira.Member.Runtime.Setup.Loose) = (true, SetupSource.Debug, 0);
        Check($"clothes, the mouse: a slow stroke along a pair's body asks them nothing, a quick pull does (tight {most[0]:F2} and {most[1]:F2})", most[0] < 0.75f && most[1] > most[0]);

        // One that takes no part, whoever of the two it is and whenever it comes to that: on every road nothing.
        var log = game.Wardrobe.Log.Count;
        var worst = 0f;
        foreach (var small in new[] { scene.Mira, scene.Aria })
        foreach (var late in new[] { false, true })
        foreach (var road in new[] { "quickly", "a flick", "off the body", "a hand that stayed" })
        {
            Again();
            var runtime = small.Member.Runtime;
            if (road == "a hand that stayed")
                Drag(waist, Vector2.Zero, moving: 1);
            runtime.NoAdult = !late;
            tight = 0f;
            var place = scene.At(waist.WorldPos);
            screen.MoveMouse(place);
            Frames(3);
            screen.Press(place);
            Frames(road == "a flick" ? 3 : 45);
            runtime.NoAdult = true;
            for (var k = 1; k <= 12; k++)
            {
                screen.MoveMouse(place + (road == "off the body" ? side * 330f : new Vector2(0f, -200f)) * k / 12f);
                Frames(1);
            }

            screen.Release();
            Frames(8);
            runtime.NoAdult = false;
            worst = MathF.Max(worst, tight);
        }

        Check($"clothes, the mouse: a body that takes no part, hers or the user's own, from the start or only once it is held: on none of the four roads anything comes off ({game.Wardrobe.Log.Count - log}), nor does a ring show ({worst:F2})", game.Wardrobe.Log.Count == log && worst == 0f);

    }

    /// <summary> A hand that stays on somebody with clothes that come off, and is moved on: to somebody beside them, and to the wall behind. Slowly, as people do it, and fast. </summary>
    private static void ClothesMovedOn(string fonts)
    {
        foreach (var toWall in new[] { false, true })
        {
            using var scene = new MouseScene(fonts, look: new Vector3(0.1f, 1.2f, 0.45f)) { KeepOn = false, WallZ = toWall ? 0.62f : null };
            using var third = FakeCharacter.Soft(new Vector3(scene.At(scene.Place("Left shoulder").WorldPos).X > scene.At(scene.Place("Right shoulder").WorldPos).X ? 0.52f : -0.52f, 0f, 0.45f), 180f);
            var (game, screen, service, acts) = (scene.Game, scene.Screen, scene.Game.Plugin.Clothes, scene.Game.Plugin.Acts);
            var lina = game.Add("Lina Faye", toWall ? null : third, SetupSource.Debug, CharacterSetup.CreateOpen("Lina Faye"));
            game.Config.Companions = [new CompanionConfig { Name = scene.Mira.Name }];
            game.Companions.Pretend = new Dictionary<string, CompanionView> { [scene.Mira.Name] = new(true, false, true, CompanionMode.Following, false, string.Empty) };
            scene.Mira.Member.FromCompanion = true;
            game.Seat(scene.Aria, 0, 1);
            game.Seat(scene.Mira, 210, 1210);
            game.Config.SetupFor(scene.Mira.Name).Clothes.On = true;
            (game.Config.HandsStay, game.Config.TouchWith) = (true, Configuration.TouchHands);
            Alt(true);
            scene.Run(5);
            var mira = scene.Mira.Member.Runtime;
            var hands = scene.Aria.Member.Runtime.Hands;

            // A shoulder of hers, and the point beside her nearest to it that a hand gets to.
            (SpotState From, Vector2 To)? way = null;
            foreach (var from in new[] { scene.Place("Left shoulder"), scene.Place("Right shoulder"), scene.Place("Left upper arm"), scene.Place("Right upper arm") })
            {
                foreach (var step in new[] { 14f, -14f })
                {
                    for (var k = 4; k < 26 && way == null; k++)
                    {
                        var to = scene.At(from.WorldPos) + new Vector2(step * k, 0f);
                        screen.MoveMouse(to);
                        scene.Run(2);
                        if (toWall ? ThingOver(acts) is { Found: true, InReach: true } : MouseHit(acts, "overHold") is { InReach: true } hit && ReferenceEquals(hit.Spot.Owner, lina.Member.Runtime))
                            way = (from, to + new Vector2(step * 2f, 0f));
                    }
                }
            }

            Check($"clothes, moved on: {(toWall ? "the wall" : "somebody")} beside her is in reach ({way?.From.Setup.Name}, {way?.To})", way != null);
            if (way is not var (place, goal))
                continue;

            // At rest there first; then let go in the frame it arrives, by the button and by the key a frame before.
            foreach (var (frames, ends) in new[] { (120, "after a rest"), (35, "after a rest"), (9, "after a rest"), (12, "as it arrives"), (12, "the key first") })
            {
                acts.LiftAll();
                scene.Run(150);
                game.ClothesClock = (game.ClothesClock ?? Environment.TickCount64) + 5_000;
                var from = scene.At(place.WorldPos);
                screen.MoveMouse(from);
                scene.Run(3);
                screen.Press(from);
                scene.Run(60);
                screen.Release();
                scene.Run(60);
                var stayed = acts.Kept is [{ Running: true, World: null }];
                var hand = hands.FirstOrDefault(h => h.Act is { Kind: ActKind.Hold } act && ReferenceEquals(act.Target, mira));
                from = hand?.Act is { } held ? scene.At(held.Point) : from;
                screen.MoveMouse(from);
                scene.Run(3);
                screen.Press(from);
                scene.Run(8);
                scene.Glide(from, goal, frames, service.Tick);
                if (ends == "after a rest")
                    scene.Run(40, service.Tick);
                if (ends == "the key first")
                {
                    Alt(false);
                    scene.Run(1, service.Tick);
                }

                screen.Release();
                scene.Run(120, service.Tick);
                Alt(true);
                var there = hand?.Act is { Kind: ActKind.Hold, Phase: ActPhase.Held } now && (toWall ? now.World != null : ReferenceEquals(now.Target, lina.Member.Runtime));
                Check($"clothes, moved on: a hand that stayed ({stayed}) goes from her on to {(toWall ? "the wall" : "somebody else")} in {frames / 60f:F1} s, let go {ends} ({there}, {(acts.Kept.Count > 0 ? ActInput.KeptWords(acts.Kept[0]) : "nothing stays")}), and nothing of hers comes off ({game.Wardrobe.Log.Count})",
                    stayed && there && game.Wardrobe.Log.Count == 0);
            }

            Alt(false);
        }
    }

    /// <summary> Aria pulls at Mira's clothes: what Mira picked decides, on Mira's own computer. </summary>
    private static void ClothesPairs()
    {
        using var two = new Lovers();
        var (aria, mira) = (two.Aria, two.Mira);
        two.BeforeFrame = static game => game.Plugin.Clothes.Tick();
        two.Live(300);
        var paired = aria.Pairing.StartPairing() & mira.Pairing.StartPairing();
        var ready = paired && two.Until(() => two.AriaMira.Member.Source == SetupSource.Pair && two.MiraAria.Member.Source == SetupSource.Pair, 8000);
        if (!ready)
        {
            Check($"clothes, two: the two are paired (asked {paired}; {aria.Pairing.Session?.Stage}, {mira.Pairing.Session?.Stage}; {two.AriaMira.Member.Source}, {two.MiraAria.Member.Source}; {aria.Config.Links?.Count}, {mira.Config.Links?.Count})", false);
            return;
        }

        two.Together();
        // The limit on pulls has a check of its own at the end; in the others it would only hide why a pull does nothing.
        var limit = PairService.PullsIn;
        PairService.PullsIn = 0;
        var (link, setup, wears) = (mira.Config.Links!.First(), mira.Config.SetupFor("Mira Sol"), mira.Wardrobe);
        var them = aria.Config.Links!.First().Identity;
        var toasts = new List<string>();
        void Hear(string line)
        {
            if (line.Contains("answered your pull", StringComparison.Ordinal))
            {
                lock (toasts)
                    toasts.Add(line[(line.LastIndexOf(':') + 2)..]);
            }
        }

        string Heard()
        {
            lock (toasts)
            {
                var all = string.Join(", ", toasts);
                toasts.Clear();
                return all;
            }
        }

        FileLog.Heard += Hear;
        try
        {
            Loose May()
            {
                lock (aria.Deformer.Gate)
                    return aria.Plugin.Clothes.Offered(two.AriaHers.Member, two.AriaMira.Member);
            }

            ulong Top() => wears[0, Piece.Top].Item;
            void Pull(Piece piece = Piece.Top, bool off = true) => aria.Plugin.Clothes.Pull(two.AriaMira.Member, piece, off);
            var bare = Garments.Nothing(Piece.Top);

            two.Live(400);
            Pull();
            two.Live(1500);
            Check($"clothes, two: Mira has it off, so Aria is offered nothing ({ready}, {May()}), and a pull sent all the same does nothing ({Heard()}, {Top()})", ready && May() == Loose.None && Top() == FakeWardrobe.Shirt && !mira.Plugin.Clothes.Asking);

            setup.Clothes.On = true;
            mira.Plugin.Clothes.SettingChanged("Mira Sol");
            var offered = two.Until(() => May() == (Loose.TopOff | Loose.BottomOff), 6000);
            Pull();
            var asked = two.Until(() => mira.Plugin.Clothes.Asking, 4000);
            two.Live(600);
            Check($"clothes, two: switched on, Aria may pull ({offered}), and Mira is asked first ({asked}): nothing is off yet ({Top()}), and Aria hears that ({Heard()})", offered && asked && Top() == FakeWardrobe.Shirt);
            mira.Plugin.Clothes.Reply(false);
            two.Live(1200);
            Check($"clothes, two: Mira says no, and it stays on ({Top()}, {Heard()})", Top() == FakeWardrobe.Shirt && !mira.Plugin.Clothes.Asking);
            Pull();
            two.Live(1500);
            Check($"clothes, two: pulled again right after a no Mira is not asked again ({mira.Plugin.Clothes.Asking}, {Heard()})", !mira.Plugin.Clothes.Asking && Top() == FakeWardrobe.Shirt);

            mira.ClothesClock = Environment.TickCount64 + 200_000;
            Pull();
            asked = two.Until(() => mira.Plugin.Clothes.Asking, 4000);
            mira.Plugin.Clothes.Reply(true);
            two.Live(1200);
            var answer = Heard();
            Check($"clothes, two: Mira says yes, it comes off on Mira's computer and nowhere else ({asked}, {Top()}; {aria.Wardrobe.Log.Count} changes on Aria's), and Aria hears it ({answer})", asked && Top() == bare && aria.Wardrobe.Log.Count == 0 && answer.Contains("Done", StringComparison.Ordinal));
            var told = two.Until(() => May().HasFlag(Loose.TopOn) && !May().HasFlag(Loose.TopOff), 6000);
            mira.ClothesClock = Environment.TickCount64 + 210_000;
            Pull(Piece.Bottom);
            two.Live(1500);
            Check($"clothes, two: that yes counts for the bottom too, until Mira is dressed again ({wears[0, Piece.Bottom].Item}); Aria's side knows what is off ({told}, {May()})", told && wears[0, Piece.Bottom].Item == Garments.Nothing(Piece.Bottom) && !mira.Plugin.Clothes.Asking);
            mira.ClothesClock = Environment.TickCount64 + 220_000;
            Pull(Piece.Top, off: false);
            two.Live(1500);
            Check($"clothes, two: Aria can put the top back on ({Top()})", Top() == FakeWardrobe.Shirt);

            // The bottom goes back on by a hand too: Mira is dressed, so the yes is over, without Get dressed.
            mira.ClothesClock = Environment.TickCount64 + 230_000;
            Pull(Piece.Bottom, off: false);
            two.Live(1500);
            mira.ClothesClock = Environment.TickCount64 + 240_000;
            Heard();
            Pull();
            var anew = two.Until(() => mira.Plugin.Clothes.Asking, 4000);
            Check($"clothes, two: dressed again by hand alone, Mira is asked anew ({anew}, {wears[0, Piece.Bottom].Item}, {Top()})", anew && Top() == FakeWardrobe.Shirt && wears[0, Piece.Bottom].Item == FakeWardrobe.Trousers);

            // Nothing on by Mira's own Glamourer: nobody is asked, and Aria is offered no top any more, until there is one again.
            mira.Plugin.Clothes.Reply(false);
            two.Live(300);
            mira.ClothesClock = Environment.TickCount64 + 500_000;
            wears[0, Piece.Top] = new WornNow(bare, 0, 0, string.Empty);
            Pull();
            two.Live(1200);
            var asksBare = mira.Plugin.Clothes.Asking;
            var none = two.Until(() => !May().HasFlag(Loose.TopOff), 4000);
            wears[0, Piece.Top] = new WornNow(FakeWardrobe.Shirt, 7, 0, string.Empty);
            mira.ClothesClock = Environment.TickCount64 + 505_000;
            var some = two.Until(() => May().HasFlag(Loose.TopOff), 4000);
            Check($"clothes, two: with nothing on Mira is not asked ({asksBare}), and Aria is offered no top ({none}) until Mira wears one again ({some}, {May()})", !asksBare && none && some);
            Heard();
            mira.ClothesClock = Environment.TickCount64 + 700_000;
            Pull();
            two.Until(() => mira.Plugin.Clothes.Asking, 4000);

            // A yes, and then other clothes: a pull right after that asks anew, before anybody looked.
            mira.Plugin.Clothes.Reply(true);
            two.Until(() => Top() == bare, 3000);
            wears[0, Piece.Top] = new WornNow(FakeWardrobe.Lace, 0, 0, string.Empty);
            mira.ClothesClock = (mira.ClothesClock ?? 0) + 500;
            Pull();
            var changed = two.Until(() => mira.Plugin.Clothes.Asking, 1200);
            Check($"clothes, two: after a yes Mira puts on something else, and is asked anew ({changed}, {Top()})", changed && Top() == FakeWardrobe.Lace);
            wears[0, Piece.Top] = new WornNow(FakeWardrobe.Shirt, 7, 0, string.Empty);

            // Pushed out by other toasts, the question is over as when it ran out, and nobody else is kept waiting by it.
            for (var k = 0; k < 7; k++)
                mira.Plugin.Toasts.Say("Another", $"number {k}", ToastKind.Info, TimeSpan.FromSeconds(30));
            typeof(ToastWindow).GetMethod("Update", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(mira.Plugin.Toasts, [0.016f]);
            two.Live(300);
            Check($"clothes, two: a question pushed out by other toasts is over ({mira.Plugin.Clothes.Asking})", !mira.Plugin.Clothes.Asking);
            Heard();

            // A yes, and then Ask me picked anew: asked again.
            mira.ClothesClock = Environment.TickCount64 + 980_000;
            Pull();
            two.Until(() => mira.Plugin.Clothes.Asking, 4000);
            mira.Plugin.Clothes.Reply(true);
            two.Live(800);
            mira.Pairing.PickClothes(link, PairClothes.Always);
            mira.Pairing.PickClothes(link, PairClothes.Ask);
            mira.ClothesClock = Environment.TickCount64 + 990_000;
            Pull(Piece.Bottom);
            anew = two.Until(() => mira.Plugin.Clothes.Asking, 4000);
            Check($"clothes, two: with Ask me picked anew a yes from before is over ({anew}, {wears[0, Piece.Bottom].Item})", anew && Top() == bare && wears[0, Piece.Bottom].Item == FakeWardrobe.Trousers);
            mira.Plugin.Clothes.Reply(true);
            two.Live(800);
            mira.Plugin.Clothes.DressAgain();
            Heard();

            mira.ClothesClock = Environment.TickCount64 + 1_400_000;
            Pull();
            asked = two.Until(() => mira.Plugin.Clothes.Asking, 4000);
            mira.Plugin.Clothes.Reply(null);
            mira.Pairing.PickClothes(link, PairClothes.Never);
            var gone = two.Until(() => May() == Loose.None, 6000);
            mira.ClothesClock = Environment.TickCount64 + 1_700_000;
            aria.Pairing.PullAt(them, Piece.Top, true);
            two.Live(1500);
            Check($"clothes, two: dressed again the yes is over ({asked}); with Never, Aria is offered nothing ({gone}) and a changed Entwine that pulls all the same gets no further ({Top()}, {Heard()})", asked && gone && Top() == FakeWardrobe.Shirt && !mira.Plugin.Clothes.Asking);

            mira.Pairing.PickClothes(link, PairClothes.Always);
            two.Until(() => May().HasFlag(Loose.TopOff), 6000);
            Pull();
            var off = two.Until(() => Top() == bare, 4000);
            Check($"clothes, two: with Always it comes off at once ({off}, {mira.Plugin.Clothes.Asking})", off && !mira.Plugin.Clothes.Asking);
            var count = wears.Log.Count;
            mira.ClothesClock = Environment.TickCount64 + 1_800_000;
            two.Live(5000);
            Check($"clothes, two: one pull is one pull, however long it is said ({wears.Log.Count - count} more changes)", wears.Log.Count == count);
            mira.Plugin.Clothes.DressAgain();

            // Every reason of the wearer's holds against a pull that comes all the same.
            var not = new List<string>();
            void Refused(string why, Action set, Action unset)
            {
                set();
                two.Live(400);
                mira.ClothesClock = (mira.ClothesClock ?? 0) + 60_000;
                aria.Pairing.PullAt(them, Piece.Top, true);
                two.Live(1300);
                if (Top() != FakeWardrobe.Shirt)
                {
                    not.Add(why);
                    mira.Plugin.Clothes.DressAgain();
                }

                unset();
                two.Live(300);
            }

            Refused("adult content off", () => mira.Config.AdultContent = false, () => mira.Config.AdultContent = true);
            Refused("made by auto-pairing", () => link.Auto = true, () => link.Auto = false);
            Refused("a body that takes no part, the wearer's", () => two.MiraHers.Member.Runtime.NoAdult = true, () => two.MiraHers.Member.Runtime.NoAdult = false);
            Refused("whoever pulls is in no scene, so nobody knows their body", () => mira.Leave(two.MiraAria), () => mira.Return(two.MiraAria));
            Refused("a body that takes no part, the other's", () => two.MiraAria.Member.Runtime.NoAdult = true, () => two.MiraAria.Member.Runtime.NoAdult = false);
            Refused("let less close", () => mira.Pairing.Pick(link.Mine, link.Identity, rule => rule.Close = PairClose.Everyday), () => mira.Pairing.Pick(link.Mine, link.Identity, rule => rule.Close = PairClose.All));
            Refused("in group pose", () => mira.GPosing = true, () => mira.GPosing = false);
            Refused("paused", () => mira.Pairing.Pause(link.Mine, link.Identity, null), () => mira.Pairing.Resume(link.Mine, link.Identity));
            mira.ClothesClock = (mira.ClothesClock ?? 0) + 60_000;
            aria.Pairing.PullAt(them, Piece.Top, true);
            var works = two.Until(() => Top() == bare, 4000);
            mira.Plugin.Clothes.DressAgain();
            Check($"clothes, two: ...and with all of that undone the same pull works again ({works})", works);

            // Somebody who keeps on pulling: only so many are looked at.
            PairService.PullsIn = limit;
            var answers = Heard();
            wears.Log.Clear();
            for (var k = 0; k < 9; k++)
            {
                mira.ClothesClock = (mira.ClothesClock ?? 0) + 60_000;
                aria.Pairing.PullAt(them, Piece.Top, k % 2 == 0);
                two.Live(500);
            }

            Check($"clothes, two: nine pulls in a few seconds, and six are looked at, the one just before with them, and the others get no answer ({wears.Log.Count} changes; {answers = Heard()})", wears.Log.Count == 5 && !answers.Contains("No", StringComparison.Ordinal));
            Check($"clothes, two: even with Always none of these gets through: adult content off, auto-paired, a body that takes no part on either side, less close, group pose, paused ({(not.Count == 0 ? "none did" : string.Join(", ", not))})", not.Count == 0);
        }
        finally
        {
            FileLog.Heard -= Hear;
        }
    }
}
