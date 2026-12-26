using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Threading;
using Dalamud.Game.ClientState.Conditions;
using Entwine.Anims;
using Entwine.Deform;
using Entwine.Intimate;
using Entwine.Pairing;
using Entwine.Tests;
using Entwine.Windows;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Object;

namespace Entwine.Preview;

/// <summary> The same with a pair who plays animations with the user, everybody's own size kept through animations of the game that change it, and sounds muted: all of it at once. Run: preview mix pair. </summary>
internal static unsafe partial class MixChecks
{
    // ---- what must hold in every frame ----

    /// <summary> What a pair, sizes and sounds add to <see cref="Watch"/>. </summary>
    private sealed class PairWatch(MixGame g, Watch watch)
    {
        private readonly Dictionary<string, Vector3> stood = new();
        private readonly Dictionary<string, (bool Plays, bool There)> animated = new();
        private readonly Dictionary<string, float> steady = new();
        private float sinceDuet = 10f;
        private bool begun;

        private void Say(string what)
        {
            if (watch.Wrong.Count < 40)
                watch.Wrong.Add($"{what}, after {watch.Last}");
        }

        private void Count(string what, bool so)
        {
            if (so)
                watch.Seen[what] = watch.Seen.GetValueOrDefault(what) + 1;
        }

        private static float SizeOff(FakeCharacter fake, float wanted)
            => SurfaceRules.ShaftChain.Max(bone => Vector3.Distance(fake.Now(bone, 0).Scale, new Vector3(wanted)));

        private static float LengthOff(FakeCharacter fake)
        {
            var chain = SurfaceRules.ShaftChain;
            var (now, own) = (0f, 0f);
            for (var i = 0; i + 1 < chain.Length; i++)
                (now, own) = (now + Vector3.Distance(fake.Now(chain[i], 0).Pos, fake.Now(chain[i + 1], 0).Pos), own + Vector3.Distance(fake.Rest(chain[i]).Pos, fake.Rest(chain[i + 1]).Pos));
            return MathF.Abs(now / own - 1f);
        }

        public void After(float dt)
        {
            var (config, layer, pair, conditions) = (g.Game.Config, g.Game.Deformer.Anims, g.Pair!, g.Game.Conditions);
            var mira = g.Game.Deformer.Find(MixGame.Mira)?.Runtime;

            // ---- the pair ----
            sinceDuet = pair.Duet != null ? 0f : sinceDuet + dt;
            if (mira is { Laid: true } && sinceDuet > 2.2f)
                Say($"the pair is laid {sinceDuet:F1} s after it was over");
            if (pair.Duet is { Parcel.Adult: true } && !config.AdultContent && layer.Shows && mira is { Laid: true })
                Say("one for adults is laid on a pair with adult content off");
            if (pair.Duet != null && !config.Enabled && dt < 0.2f && sinceDuet > 0f)
                Say("it goes on for the pair with Entwine off");
            Count("asked", pair.Asking);
            Count("asks", pair.Question != null);
            Count("toast", Toast(g) != null);
            Count("with a pair", pair.Duet != null && mira is { Animated: true });
            Count("with a pair, for adults", pair.Duet is { Parcel.Adult: true } && mira is { Animated: true });
            Count("drawn with the pair", layer.Guest.Shows && layer.Guest.Away > 0.5f);
            Count("with a pair in group pose", pair.Duet != null && g.GPose && mira is { Animated: true });
            Count("with a pair on a chair", pair.Duet != null && mira is { Animated: true } && g.People.Values.Any(p => p.Seat != Vector3.Zero));
            Count("in it with a pair", mira is { Animated: true } && g.Me is { Animated: true } own && (own.Plugs.Any(p => p.Weight > 0.5f && p.Target?.Owner == mira) || mira.Plugs.Any(p => p.Weight > 0.5f && p.Target?.Owner == own)));
            Count("goes on after the pair", pair.Duet == null && layer.Shows);

            // ---- sizes ----
            foreach (var one in g.People.Values)
            {
                if (g.Shown(one.Name) != one || one.Undrawn || g.Game.Deformer.Find(one.Name)?.Runtime is not { } member)
                    continue;

                if (one.Small)
                {
                    steady.Remove(one.Name);
                    if (SurfaceRules.ShaftChain.Any(bone => one.Fake.Now(bone, 0).Scale != one.Fake.Rest(bone).Scale))
                        Say($"{one.Name} takes no part and has another size than the game gives it");
                    continue;
                }

                // Whatever plays, only one's own size is ever taken for one's own.
                if (member.Size is { Known: true } size && Enumerable.Range(0, size.Count).Any(i => Vector3.Distance(size.Scale[i], new Vector3(one.Own)) > 0.02f))
                    Say($"{one.Name}'s own size is taken to be {size.Scale[size.Count - 1].X:F2} and not {one.Own:F2}");
                var keeps = config is { Enabled: true, AdultContent: true, KeepOwnSize: true } && one.Loops && !one.Posed && !member.Climax.Shows && !member.Plugs.Any(p => p.Weight > 0f) && member.Size is { Known: true, ByHand: false };
                steady[one.Name] = keeps ? steady.GetValueOrDefault(one.Name) + dt : 0f;
                Count("size kept", keeps && steady[one.Name] > 1f);
                Count("size kept in an animation of the tab", keeps && steady[one.Name] > 1f && member.Laid);
                Count("length kept in an animation of the tab", keeps && steady[one.Name] > 1f && member is { Laid: true, Everyday: false });
                if (keeps && steady[one.Name] > 1f && LengthOff(one.Fake) > 0.09f)
                    Say($"{one.Name} is not shown in the own length ({LengthOff(one.Fake) * 100f:F0} % off)");
                if (keeps && steady[one.Name] > 1f && SizeOff(one.Fake, one.Own) > 0.02f)
                    Say($"{one.Name} is not shown in the own size ({SizeOff(one.Fake, one.Own):F2} off)");
            }

            // ---- sounds ----
            var may = config is { Works: true, AnimSounds: false } && !(conditions.Contains(ConditionFlag.OccupiedInCutSceneEvent) && !g.GPose);
            foreach (var (key, one) in g.People)
            {
                var who = (Character*)one.Actor;
                var quiet = CharaMuteChecks.Quiet(who);
                Count("silent", quiet);
                Count("silent in an animation with a pair", quiet && pair.Duet != null && mira is { Animated: true });
                begun |= quiet;
                var over = stood.TryGetValue(key, out var was) ? Vector3.Distance(was, one.Place) - 0.5f * MathF.Max(MathF.Min(dt, 0.1f), 1e-3f) : -1f;
                var walks = over > 1e-4f;
                stood[key] = one.Place;

                // By what was laid on them the frame before: nobody else is silent, and they are.
                var last = animated.GetValueOrDefault(key);
                animated[key] = (g.Game.Deformer.Find(one.Name)?.Runtime is { Animated: true }, g.Shown(one.Name) == one && !one.Undrawn);
                if (quiet && !last.Plays)
                    Say($"{key} is silent with no animation of the tab");
                var due = may && last is { Plays: true, There: true } && animated[key].There && over < -1e-4f && !who->InCombat;
                Due |= due;
                if (!quiet && due)
                    Say($"{key} is heard in an animation of the tab");
                if (quiet && (!may || walks || one.Undrawn || who->InCombat))
                    Say($"{key} is silent ({(may ? walks ? "walks" : one.Undrawn ? "not drawn" : "in a fight" : "nobody is to be")})");
                if (!quiet && !CharaMuteChecks.AsItWas(who))
                    Say($"{key} is not silent, and not as the game had it");
            }

            foreach (var (at, was) in g.Left)
            {
                if (!new ReadOnlySpan<byte>((void*)at, was.Length).SequenceEqual(was))
                    Say("a character that is gone was written");
            }
        }

        public bool Begun => begun;

        /// <summary> Somebody was to be silent at some time: an animation of the tab played on them. </summary>
        public bool Due { get; private set; }
    }

    // ---- everything by lot ----

    private static Toast? Toast(MixGame g) => g.Game.Plugin.Toasts.All.LastOrDefault(t => t is { Leaving: false, Kind: ToastKind.Request });

    private static string Press(MixGame g, string label)
    {
        if (Toast(g) is not { } toast)
            return "no toast";
        (toast.Answered, toast.Leaving) = (true, true);
        toast.Actions.First(a => a.Label == label).OnClick();
        return $"{label}";
    }

    /// <summary> Every animation there is as a pair sends it, for the user having the one part or the other. </summary>
    private static readonly List<AnimParcel> Parcels = new();

    private static void PackAll(MixGame g)
    {
        if (Parcels.Count > 0)
            return;
        var library = (AnimLibrary)typeof(AnimService).GetField("library", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(g.Anims)!;
        foreach (var tile in g.Anims.Tiles.Where(t => !t.Solo))
        {
            for (var part = 0; part < 2; part++)
                Parcels.Add(AnimCast.Pack(library, tile, [101, 101], part, Person, out var why) ?? throw new InvalidOperationException($"{tile.Name}: {why}"));
        }
    }

    /// <summary> What the user, the pair, or the game does, one of it now. </summary>
    private static string NextWithPair(MixGame g, Random random)
    {
        var (config, tools, pair, conditions) = (g.Game.Config, g.Game.Plugin.Tools, g.Pair!, g.Game.Conditions);
        string Who() => new[] { MixGame.Aria, MixGame.Lina, MixGame.Mira }[random.Next(3)];
        switch (random.Next(34))
        {
            case 0 or 1 or 2 or 3 or 4:
                var tiles = g.Anims.Tiles;
                if (tiles.Count == 0 || g.Anims.People.FirstOrDefault(p => p.Joins == AnimJoins.SaysYes) is not { Name.Length: > 0 } person)
                    return "nobody to ask";
                var tile = tiles[random.Next(tiles.Count)];
                if (random.Next(4) == 0)
                    tools.ToggleAdjust(tools.Who(null, MixGame.Mira));
                g.Anims.Pick(person);
                g.Anims.Play(tile);
                return $"ask the pair for {tile.Name}";
            case 5 or 6 or 7 or 8 or 9:
                if (pair.Asking && pair.Sent.Count > 0)
                {
                    var where = random.Next(3) switch { 0 => -1.0, 1 => -0.2, _ => 0.6 };
                    pair.SaysYes(where, 0.6f + random.NextSingle());
                    return $"they say yes, {where} s in";
                }

                return Press(g, "Accept");
            case 10:
                if (Toast(g) != null)
                    return Press(g, "Decline");
                if (!pair.Asking)
                    return "nothing to say no to";
                pair.Ends(random.Next(2) == 0 ? AnimEnding.SaidNo : AnimEnding.Cannot, MixGame.MiraIs);
                return "they say no";
            case 11 or 12 or 13:
                pair.Asks(MixGame.MiraIs, Parcels[random.Next(Parcels.Count)]);
                return $"they ask for {pair.Question!.Parcel.Title}{(pair.Question.Parcel.Adult ? " (18+)" : string.Empty)}";
            case 14:
                if (pair.Duet == null)
                    return "nothing to lead";
                pair.Leads(pair.Clock + random.NextSingle() - 0.5f, 0.5f + 1.5f * random.NextSingle());
                return "they lead";
            case 15:
                if (pair.Duet == null)
                    return "nothing to swap";
                pair.Swaps();
                return "they swap";
            case 16:
                if (pair.Duet == null && !pair.Asking)
                    return "nothing to end";
                pair.Ends(random.Next(2) == 0 ? AnimEnding.Over : AnimEnding.Gone, MixGame.MiraIs);
                return "it is over for them";
            case 17:
                pair.Forgets();
                return "their question is gone";
            case 18:
                if (g.Shown(Who()) is not { } sits)
                    return "nobody to sit";
                sits.Seat = sits.Seat == Vector3.Zero ? new Vector3(0.35f, 0.42f, -0.3f) : Vector3.Zero;
                return $"! {sits.Name} on a chair {sits.Seat != Vector3.Zero}";
            case 19:
                var wears = Who();
                foreach (var one in g.People.Values.Where(p => p.Name == wears))
                    one.Up = one.Up > 0f ? 0f : 0.09f;
                return $"! {wears} in heels";
            case 20 or 21 or 22:
                var plays = Who();
                var (loops, shrinks) = (random.Next(3) != 0, 0.3f + 0.9f * random.NextSingle());
                foreach (var one in g.People.Values.Where(p => p.Name == plays))
                    (one.Loops, one.Shrinks) = (loops, shrinks);
                return $"{plays} plays an emote {loops}, {shrinks:F1}";
            case 23:
                config.KeepOwnSize = !config.KeepOwnSize;
                return $"sizes kept {config.KeepOwnSize}";
            case 24:
                config.AnimSounds = !config.AnimSounds;
                return $"sounds {config.AnimSounds}";
            case 25:
                var flag = random.Next(2) == 0 ? ConditionFlag.OccupiedInCutSceneEvent : ConditionFlag.InCombat;
                if (!conditions.Remove(flag))
                    conditions.Add(flag);
                ((Character*)g.People[MixGame.Aria].Actor)->InCombat = conditions.Contains(ConditionFlag.InCombat);
                return $"{flag} {conditions.Contains(flag)}";
            case 26:
                g.People[MixGame.Mira].Place += new Vector3(0.2f * random.Next(-3, 4), 0f, 0.2f * random.Next(-3, 4));
                return "! the pair is moved";
            case 27:
                if (!pair.Not.Remove(MixGame.MiraIs))
                    pair.Not[MixGame.MiraIs] = AnimSession.Older;
                return $"their Entwine is older {pair.Not.Count}";
            case 28:
                config.AdultContent = !config.AdultContent;
                return $"! adult {config.AdultContent}";
            case 29 or 30:
                if (pair.Duet == null)
                    return "nothing to set apart";
                pair.Moves(AnimApart.Rounded(AnimApart.Within(new LineUpOffset(random.NextSingle() - 0.5f, random.NextSingle() - 0.5f, 0.4f * random.NextSingle() - 0.2f, 360f * random.NextSingle()))));
                return $"they set the two apart, {pair.Apart}";
            case 31:
                pair.ApartShared = !pair.ApartShared;
                return $"their Entwine shows Adjust in it {pair.ApartShared}";
            case 32:
                var alone = g.Anims.Tiles.Where(t => t.Solo).ToArray();
                if (alone.Length == 0)
                    return "no dances";
                g.Anims.Pick(g.Anims.People[random.Next(g.Anims.People.Count)]);
                var dance = alone[random.Next(alone.Length)];
                g.Anims.Play(dance);
                return $"dance {dance.Name} with {g.Anims.With.Name} on top";
            default:
                foreach (var one in g.People.Values.Where(p => p.Name == MixGame.Mira))
                    one.Small = !one.Small;
                return "! the pair is another body";
        }
    }

    private static string BackWithPair(MixGame g, Random random)
    {
        if (random.Next(80) != 0)
            return string.Empty;
        var conditions = g.Game.Conditions;
        if (conditions.Count > 0)
        {
            conditions.Clear();
            ((Character*)g.People[MixGame.Aria].Actor)->InCombat = false;
            return "the fight is over";
        }

        if (g.Pair!.Not.Count > 0)
            g.Pair.Not.Clear();
        else if (g.Game.Config.AnimSounds)
            g.Game.Config.AnimSounds = false;
        else if (!g.Game.Config.KeepOwnSize)
            g.Game.Config.KeepOwnSize = true;
        else if (Vector3.Distance(g.People[MixGame.Aria].Place, g.People[MixGame.Mira].Place) > 4f)
        {
            g.People[MixGame.Mira].Place = g.People[MixGame.Aria].Place + new Vector3(1.6f, 0f, 0.8f);
            return "! the pair comes back";
        }

        return string.Empty;
    }

    /// <summary> Entwine is unloaded, in the order the plugin has it, in the middle of whatever goes on: every body is the game's own in that very frame and everybody is heard. </summary>
    private static string Unload(MixGame g)
    {
        g.Anims.Dispose();
        g.Game.Deformer.DropFaces();
        g.Game.Deformer.ReleaseAll();
        var left = new List<string>();
        foreach (var (key, one) in g.People)
        {
            if (!one.Posed && !one.Undrawn && !one.Fake.PoseIsUntouched(out var first))
                left.Add($"{key} {first}");
            if (!CharaMuteChecks.AsItWas((Character*)one.Actor))
                left.Add($"{key} is not heard as before");
        }

        foreach (var (at, was) in g.Left)
        {
            if (!new ReadOnlySpan<byte>((void*)at, was.Length).SequenceEqual(was))
                left.Add("a character that is gone was written");
        }

        if (g.Pair!.Duet != null || g.Pair.Asking)
            left.Add("the pair still has it");
        if (Toast(g) != null)
            left.Add("the toast");
        return string.Join("; ", left);
    }

    private static (int Wrong, List<(float, string)> Leaps, Dictionary<string, int> Seen) PairLots(int from, int runs, int frames, bool fine, Func<MixGame> make, string obj, int unload)
    {
        var (wrong, leaps, seen) = (0, new List<(float, string)>(), new Dictionary<string, int>());
        for (var seed = from; seed < from + runs; seed++)
        {
            var random = new Random(seed);
            using var g = make();
            g.WithAPair();
            g.Game.Config.ActsOnSelf = seed % 2 == 0;
            var watch = new Watch(g);
            var pairs = new PairWatch(g, watch);
            var trail = new List<string>();

            // Where a character's sounds are is looked for the first time somebody is to be silent: that is over before it begins.
            g.Between = () =>
            {
                if (g.Me is { } own)
                    own.Animated = true;
            };
            for (var k = 0; k < 600 && !(g.Anims.Ready && g.Anims.Tiles.Any(t => t.Solo) && CharaMuteChecks.Quiet((Character*)g.People[MixGame.Aria].Actor)); k++)
            {
                g.Frame(1f / 60f);
                Thread.Sleep(2);
            }

            g.Between = null;
            g.Frame(1f / 60f);
            g.Frame(1f / 60f);

            PackAll(g);
            void Say(string what)
            {
                trail.Add($"{g.Time:F2} {what}");
                watch.Last = string.Join(", ", trail.TakeLast(5));
                if (what.StartsWith('!'))
                    watch.Snaps();
            }

            try
            {
                for (var f = 0; f < frames; f++)
                {
                    var dt = fine ? 0.005f : random.Next(8) switch { 0 => 0.005f, 1 => 0.4f * random.NextSingle(), 2 => 0.1f, 3 => 0.033f, _ => 1f / 60f };
                    g.Between = null;
                    if (random.Next(fine ? 90 : 24) == 0)
                    {
                        // Most of it about the pair; the rest is everything else there is.
                        if (random.Next(4) != 0)
                            Say(NextWithPair(g, random));
                        else if (random.Next(3) == 0)
                            g.Between = () => Say(Next(g, random, obj, between: true));
                        else
                            Say(Next(g, random, obj));
                    }
                    else if (Back(g, random) is { Length: > 0 } back)
                    {
                        Say(back);
                    }
                    else if (BackWithPair(g, random) is { Length: > 0 } other)
                    {
                        Say(other);
                    }

                    g.Frame(dt);
                    watch.After(dt);
                    pairs.After(dt);
                }

                if (unload > 0 && seed % unload == 0)
                {
                    if (Unload(g) is { Length: > 0 } stays)
                        watch.Wrong.Add($"left after unloading: {stays}; the last were {watch.Last}");
                }
                else
                {
                    g.Pair!.Forgets();
                    if (Toast(g) != null)
                        Press(g, "Decline");
                    g.Game.Conditions.Clear();
                    ((Character*)g.People[MixGame.Aria].Actor)->InCombat = false;
                    g.Anims.Stop();
                    g.Anims.Stop();
                    var ended = string.Join(", ", trail.TakeLast(6));
                    if (LetGo(g, watch, random, fine) is { Length: > 0 } left)
                        watch.Wrong.Add($"left at the end: {left}; the last were {ended}");
                    foreach (var (key, one) in g.People)
                    {
                        if (!CharaMuteChecks.AsItWas((Character*)one.Actor))
                            watch.Wrong.Add($"left at the end: {key} is not heard as before; the last were {ended}");
                    }

                    if (g.Pair.Duet != null || g.Pair.Asking || g.Game.Deformer.Anims.Guest.Shows || g.Game.Deformer.Anims.Guest.Name.Length > 0)
                        watch.Wrong.Add($"left at the end: the pair (playing {g.Pair.Duet != null}, asked {g.Pair.Asking}, drawn elsewhere {g.Game.Deformer.Anims.Guest.Name}); the last were {ended}");
                }

                // In a run in which an animation of the tab came to play; in the others nobody is to be.
                if (pairs.Due && !pairs.Begun)
                    watch.Wrong.Add("nobody was ever silent");
            }
            catch (Exception e)
            {
                watch.Wrong.Add($"threw {e.InnerException ?? e}");
            }

            foreach (var what in watch.Wrong.Distinct().Take(6))
                Console.WriteLine($"   seed {seed}: {what[..Math.Min(what.Length, 900)]}");
            wrong += watch.Wrong.Count;
            leaps.AddRange(watch.Leaps.Select(l => (l.Far, $"seed {seed} {l.What}")));
            foreach (var (what, count) in watch.Seen)
                seen[what] = seen.GetValueOrDefault(what) + count;
        }

        return (wrong, leaps, seen);
    }

    private static void RunPairs(string[] args)
    {
        if (args.Contains("alone"))
            return;
        var root = Path.Combine(Path.GetTempPath(), $"entwine-mixpair-{Environment.ProcessId}");
        int Number(string word, int usual) => args.FirstOrDefault(a => a.StartsWith(word + "=", StringComparison.Ordinal)) is { } said ? int.Parse(said[(word.Length + 1)..]) : usual;
        try
        {
            Mods(Path.Combine(root, "mods"), stretch: 1.6f);
            var obj = Path.Combine(root, "own.obj");
            File.WriteAllText(obj, FriendChecks.Cylinder(0.02f, 0.18f));
            File.WriteAllText(Path.ChangeExtension(obj, ".json"), """{ "cums": true }""");
            MixGame Make() => new(MadeUp(101, 1.03f), MadeUp(801, 0.97f), MadeUp(1401, 1f), () => Path.Combine(root, "mods"), Path.Combine(root, "kept"), Person);
            foreach (var fine in new[] { false, true })
            {
                if (args.Contains(fine ? "rough" : "fine"))
                    continue;
                var (wrong, leaps, seen) = PairLots(Number("seed", 1), Number("runs", 6), Number("frames", 2000), fine, Make, obj, Number("unload", 3));
                Console.WriteLine($"  with a pair, {(fine ? "5 ms" : "5 to 400 ms")}: {string.Join(", ", seen.OrderByDescending(s => s.Value).Select(s => $"{s.Key} {s.Value}"))}");
                foreach (var (far, what) in leaps.OrderByDescending(l => l.Item1).Take(Number("leaps", 0)))
                    Console.WriteLine($"  leap {far * 100f:F0} cm: {what}");
                Check($"everything at once with a pair, frames of {(fine ? "5 ms" : "5 to 400 ms")}: nothing is wrong and nothing is left ({wrong})", wrong == 0);
                if (fine)
                    Check($"everything at once with a pair: no bone leaps ({leaps.Select(l => l.Item1).DefaultIfEmpty().Max() * 100f:F0} cm in 5 ms; {leaps.OrderByDescending(l => l.Item1).Select(l => l.Item2).FirstOrDefault()})", leaps.All(l => l.Item1 < Leap));
            }
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, true);
        }
    }
}
