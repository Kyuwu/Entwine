using System;
using System.Collections.Generic;
using System.Linq;
using Entwine.Pops;
using Newtonsoft.Json;

namespace Entwine.Tests;

/// <summary> Moodles and effects that come by themselves: when a moment begins and ends, which moodles go on and off, and what is saved. Whole rounds are in the preview's "keys". </summary>
internal static class MomentTests
{
    private const float Dt = 1f / 60f;
    private const string Aria = "Aria Vale";

    public static void Run(T t)
    {
        Saved(t);
        Lasts(t);
        Follows(t);
        Strokes(t);
        EachPlace(t);
        SlowStrokes(t);
        Moodles(t);
        LetsGo(t);
    }

    // ---- what is saved ----

    private static void Saved(T t)
    {
        t.Check($"moments: nine of them, each one bit, with a name and when it is ({string.Join(", ", Moments.All.Select(m => m.Name))})",
            Moments.All.Length == 9 && Moments.All.Select((m, i) => (int)m.Is == 1 << i && m.Key == m.Is.ToString()).All(ok => ok) && Moments.All.Select(m => m.Name).Distinct().Count() == 9 && Moments.All.All(m => m.When.Length > 0));
        t.Check("moments: the id of an effect of one is none a key can have", !Enumerable.Range(0, 200).Any(_ => KeyPop.Of(Guid.NewGuid(), "x").Id.Contains('.')) && Moments.IdPrefix.Contains('.'));

        var moodle = KeyPop.Of(Guid.NewGuid(), "Shy");
        KeyPop Effect(string mod, string path) => new() { Kind = KeyPopKind.Effect, Mod = mod, Path = path, Title = "x" };
        var kept = Moments.Sanitize(new()
        {
            ["Climax"] = moodle, ["Thrusting"] = Effect("One", "vfx/made_up/a.avfx"), ["Kissing"] = moodle, ["climax"] = moodle, ["None"] = moodle, ["Vagina, Anus"] = moodle, ["1"] = moodle,
            ["Full"] = Effect("..", "vfx/made_up/a.avfx"), ["Mouth"] = null!, ["Anus"] = KeyPop.Of(Guid.Empty, "None"),
        });
        t.Check($"kept picks: those of moments there are, and only what can be used ({string.Join(", ", kept.Keys)})", kept.Keys.Order().SequenceEqual(["Climax", "Thrusting"]) && Moments.Sanitize(null).Count == 0);
        var again = Moments.Sanitize(JsonConvert.DeserializeObject<Dictionary<string, KeyPop>>(JsonConvert.SerializeObject(kept)));
        t.Check("kept picks: saved and read again they are the same", again.Count == 2 && again["Climax"].Same(moodle) && again["Climax"].Title == "Shy" && again["Thrusting"] is { Mod: "One", Path: "vfx/made_up/a.avfx" });

        var on = new WornMoodle { Moodle = Guid.NewGuid(), Who = Aria };
        var worn = WornMoodle.SanitizeAll([on, null!, new() { Moodle = on.Moodle, Who = Aria }, new() { Moodle = on.Moodle, Who = "Mira Sol" }, new() { Who = Aria }, new() { Moodle = on.Moodle, Who = null! }, new() { Moodle = on.Moodle }]);
        t.Check($"kept moodles: what is on because of a moment, each once for each character ({worn.Count})", worn.Count == 2 && worn[0] == on && worn[1].Who == "Mira Sol" && WornMoodle.SanitizeAll(null).Count == 0);

        // What goes to pairs and into share codes is a character's setup: nothing of this is in it.
        var setup = typeof(Entwine.Deform.CharacterSetup).GetProperties().Select(p => p.PropertyType).ToArray();
        t.Check("kept picks: none of it is in a setup, which is what share codes and pairs get", setup.Length > 20 && !setup.Any(type => type.ToString().Contains("Entwine.Pops", StringComparison.Ordinal)));
    }

    // ---- when a moment is ----

    /// <summary> A watch, and what it did so far: "+Climax" as one begins and "-Climax" as it is over, with the second it was at. </summary>
    private sealed class Seen
    {
        public readonly MomentWatch Watch = new();
        public readonly List<string> Did = new();
        public float At;

        public void For(float seconds, Moment there, float dt = Dt)
        {
            for (var i = 0; i < (int)MathF.Round(seconds / dt); i++)
            {
                var was = Watch.On;
                At += dt;
                var begun = Watch.Step(there, dt);
                Did.AddRange(Moments.All.Where(one => (begun & one.Is) != 0).Select(one => FormattableString.Invariant($"+{one.Key} {At:F1}")));
                Did.AddRange(Moments.All.Where(one => (was & ~Watch.On & one.Is) != 0).Select(one => FormattableString.Invariant($"-{one.Key} {At:F1}")));
            }
        }

        public string Take()
        {
            var did = string.Join(", ", Did);
            Did.Clear();
            return did;
        }
    }

    private static void Lasts(T t)
    {
        var seen = new Seen();
        seen.For(0.2f, Moment.Mouth);
        seen.For(2f, Moment.None);
        var did = seen.Take();
        t.Check($"moments: one that is there for a fifth of a second does not count ({did})", did.Length == 0 && seen.Watch.On == Moment.None);

        seen.For(1f, Moment.Vagina);
        seen.For(0.9f, Moment.None);
        seen.For(1f, Moment.Vagina);
        did = seen.Take();
        var on = seen.Watch.On;
        t.Check($"moments: it begins after 0.3 s, and out for 0.9 s it goes on ({did})", did == "+Vagina 2.5" && on == Moment.Vagina);
        seen.For(2f, Moment.None);
        t.Check($"moments: gone for a second it is over ({did = seen.Take()})", did == "-Vagina 6.1");

        // All the way out with every stroke, and never in for 0.3 s in one piece.
        for (var stroke = 0; stroke < 12; stroke++)
        {
            seen.For(0.15f, Moment.Anus);
            seen.For(0.35f, Moment.None);
        }

        did = seen.Take();
        t.Check($"moments: strokes that slip out each time are one moment, which begins once ({did})", did.Split(", ") is [{ } only] && only.StartsWith("+Anus", StringComparison.Ordinal) && seen.Watch.On == Moment.Anus);

        // A computer that stood still for three seconds: a frame counts for a tenth of a second at the most.
        seen = new Seen();
        seen.Watch.Step(Moment.Climax, 3f);
        var early = seen.Watch.On;
        seen.For(0.4f, Moment.Climax);
        seen.Watch.Step(Moment.None, 3f);
        t.Check("moments: one long frame neither begins nor ends one", early == Moment.None && seen.Watch.On == Moment.Climax);
        seen.Watch.Step(Moment.None, float.NaN);
        seen.Watch.Clear();
        t.Check("moments: switched off they are over at once", seen.Watch.On == Moment.None);
    }

    private static void Follows(T t)
    {
        var seen = new Seen();
        seen.For(2f, Moment.Vagina | Moment.Thrusting);
        seen.Take();
        seen.For(2f, Moment.Anus | Moment.Thrusting);
        var did = seen.Take();
        t.Check($"moments: from one place to the other the first ends as the second begins, and thrusting goes on ({did})", did == "+Anus 2.3, -Vagina 2.3" && seen.Watch.On == (Moment.Anus | Moment.Thrusting));

        seen.For(1f, Moment.Anus | Moment.Mouth);
        did = seen.Take();
        t.Check($"moments: two places at a time are both there ({did})", did == "+Mouth 4.3" && seen.Watch.On.HasFlag(Moment.Anus | Moment.Mouth));
        seen.For(2f, Moment.None);
        seen.Take();

        foreach (var (stage, seconds) in new[] { (Moment.Close, 6f), (Moment.Climax, 7f), (Moment.Resting, 4f) })
            seen.For(seconds, stage);
        seen.For(2f, Moment.None);
        did = seen.Take();
        t.Check($"moments: the lead-up, the climax and the rest come one after the other, never two of them ({did})", did == "+Close 7.3, +Climax 13.3, -Close 13.3, +Resting 20.3, -Climax 20.3, -Resting 25.0");
        seen.For(3f, Moment.Close);
        seen.For(2f, Moment.None);
        did = seen.Take();
        t.Check($"moments: a climax that is held back is no climax ({did})", did.StartsWith("+Close", StringComparison.Ordinal) && did.Contains("-Close", StringComparison.Ordinal) && !did.Contains("Climax", StringComparison.Ordinal));
    }

    /// <summary> How long thrusting was seen, and when it began and ended, with strokes that land at these seconds. </summary>
    private static (float From, float To) Goes(float lasts, params float[] lands)
    {
        var (strokes, from, to, next) = (new StrokesGoOn(), float.NaN, float.NaN, 0);
        for (var i = 1; i <= (int)(lasts / Dt); i++)
        {
            var land = next < lands.Length && lands[next] <= i * Dt;
            next += land ? 1 : 0;
            if (!strokes.Step(land, Dt))
                continue;
            from = float.IsNaN(from) ? i * Dt : from;
            to = i * Dt;
        }

        return (from, to);
    }

    private static void Strokes(T t)
    {
        var (from, to) = Goes(20f, 1f);
        t.Check("strokes: going in once is no thrusting", float.IsNaN(from));
        (from, to) = Goes(20f, 1f, 9f);
        t.Check("strokes: nor are two that are far apart", float.IsNaN(from));
        (from, to) = Goes(20f, [.. Enumerable.Range(0, 10).Select(i => 1f + i)]);
        t.Check(FormattableString.Invariant($"strokes: one a second is thrusting from the second on ({from:F1} s), until 1.6 s after the last ({to:F1} s)"), MathF.Abs(from - 2f) < 0.05f && MathF.Abs(to - 11.6f) < 0.05f);
        (from, to) = Goes(40f, [.. Enumerable.Range(0, 8).Select(i => 1f + i * 4.5f)]);
        t.Check(FormattableString.Invariant($"strokes: at the slowest pace too, without a gap ({from:F1} to {to:F1} s)"), MathF.Abs(from - 5.5f) < 0.05f && to > 32.5f + 4.9f);

        // Slowed from fast to half as fast, as the menu does it: the wait for the next one is short then.
        var watch = new Seen();
        var (strokes, next, gap, began) = (new StrokesGoOn(), 0.5f, 0.5f, 0);
        for (var i = 1; i < 60 * 30; i++)
        {
            var land = i * Dt >= next;
            if (land)
            {
                gap = i * Dt > 10f ? MathF.Min(gap * 1.45f, 3f) : gap;
                next += gap;
            }

            watch.At += Dt;
            began += (watch.Watch.Step(strokes.Step(land, Dt) ? Moment.Thrusting : Moment.None, Dt) & Moment.Thrusting) != 0 ? 1 : 0;
        }

        t.Check($"strokes: slower and slower strokes stay one moment (began {began} times)", began == 1 && watch.Watch.On == Moment.Thrusting);
    }

    /// <summary> How often thrusting begins and is over, with strokes that land at these seconds at each of the six places; "left": nothing goes there any more from then on. </summary>
    private static (int Begins, int Ends) GoesAt(float lasts, Func<float, int, bool> lands, params (int Place, float At)[] left)
    {
        var (strokes, seen) = (new StrokesByPlace(), new Seen());
        Span<bool> land = stackalloc bool[6], gone = stackalloc bool[6];
        for (var i = 1; i <= (int)(lasts / Dt); i++)
        {
            for (var place = 0; place < 6; place++)
            {
                land[place] = lands(i * Dt, place);
                gone[place] = !left.Any(one => one.Place == place) || left.Any(one => one.Place == place && i * Dt >= one.At);
            }

            seen.For(Dt, strokes.Step(land, gone, Dt) ? Moment.Thrusting : Moment.None);
        }

        return (seen.Did.Count(one => one[0] == '+'), seen.Did.Count(one => one[0] == '-'));
    }

    /// <summary> True in the one frame in which a stroke lands that comes again after so many seconds, the first one at "from". </summary>
    private static bool Lands(float at, float from, float every) => at >= from - Dt / 2f && (int)MathF.Round((at - from) / Dt) % (int)MathF.Round(every / Dt) == 0;

    private static void EachPlace(T t)
    {
        // Two are in at once at a slow pace, and one lands just after the other: in the vagina and in the anus, or each of the two in the other.
        foreach (var (other, every, after) in new[] { (1, 3.2f, 0.3f), (1, 2.9f, 0.2f), (3, 3.2f, 0.3f), (4, 3.1f, 1.4f), (1, 3.2f, 0f) })
        {
            var (begins, ends) = GoesAt(40f, (at, place) => place == 0 ? Lands(at, 1f, every) : place == other && Lands(at, 1f + after, every), (0, 99f), (other, 99f));
            t.Check(FormattableString.Invariant($"strokes: two that are in at once, {every:F1} s apart and {after:F1} s after each other, are one moment (began {begins} times, over {ends})"), (begins, ends) == (1, 0));
        }

        // One stops and the other goes on by its own slow strokes.
        var (from, to) = GoesAt(40f, (at, place) => place == 0 ? at < 15f && Lands(at, 1f, 0.5f) : place == 1 && Lands(at, 2f, 3f), (0, 99f), (1, 99f));
        t.Check($"strokes: a quick one stops while a slow one goes on, and it is still one moment (began {from} times, over {to})", (from, to) == (1, 0));

        // From the vagina to the anus in the middle of it: the first stroke there comes two seconds after the last one where it was.
        (from, to) = GoesAt(20f, (at, place) => place == 0 ? at < 8f && Lands(at, 1f, 1f) : place == 1 && Lands(at, 9.5f, 1f), (0, 8.2f), (1, 99f));
        t.Check($"strokes: from one place to another they go on (began {from} times, over {to})", (from, to) == (1, 0));
        (from, to) = GoesAt(20f, (at, place) => place == 0 ? at < 2f && Lands(at, 1f, 1f) : place == 4 && at is > 3f and < 4f && Lands(at, 3.5f, 1f), (0, 2f), (4, 99f));
        t.Check($"strokes: one push in the user and one push of the user in somebody is no thrusting (began {from} times)", from == 0);
    }

    private static void SlowStrokes(T t)
    {
        // So long in and so long out with each stroke: as made, at the slowest pace, in the rest and while it comes.
        foreach (var slow in new[] { 1f, 0.40f, 0.30f, 0.25f })
        {
            var (place, seen) = (new PlacesLast(), new Seen());
            bool[] inside = [true, false, false, false, false, false], outside = new bool[6], goes = [true, false, false, false, false, false];
            void For(float seconds, bool isIn, bool isThere)
            {
                for (var i = 0; i < (int)MathF.Round(seconds / Dt); i++)
                    seen.For(Dt, place.Step(isIn ? inside : outside, isThere ? goes : outside, seen.Watch.On, Dt));
            }

            For(0.6f, true, true);
            for (var stroke = 0; stroke < 8; stroke++)
            {
                For(0.4f / slow, false, true);
                For(0.15f / slow, true, true);
            }

            var did = seen.Take();
            t.Check(FormattableString.Invariant($"places: strokes that go all the way out at {slow:F2} of the speed are one moment ({did})"), did == "+Vagina 0.3");

            // Away from there it is over in a second; near it and never in again, after the longest a stroke takes.
            var (at, on) = (seen.At, seen.Watch.On);
            For(0.9f, false, false);
            on &= seen.Watch.On;
            For(0.3f, false, false);
            t.Check(FormattableString.Invariant($"places: pulled away from there it is over after a second ({seen.Take()}, left at {at:F1})"), on == Moment.Vagina && seen.Watch.On == Moment.None);
            For(1f, true, true);
            For(StrokesGoOn.Most + 0.8f, false, true);
            on = seen.Watch.On;
            For(0.4f, false, true);
            t.Check("places: one that stays just outside is over too, after the longest wait for a stroke", on == Moment.Vagina && seen.Watch.On == Moment.None);
            seen.Take();
            For(0.1f, true, true);
            For(8f, false, true);
            did = seen.Take();
            t.Check($"places: one that slips in once for a tenth of a second is no moment ({did})", seen.Watch.On == Moment.None && did.Length == 0);
        }
    }

    // ---- moodles ----

    /// <summary> Moodles, made up: what is on, and every time it was asked to change that. </summary>
    private sealed class FakeMoodles : IMoodles
    {
        public readonly HashSet<Guid> On = new();
        public readonly List<string> Asked = new();
        public readonly Dictionary<Guid, string> Names = new();
        public bool There = true, Tells = true, Takes = true;

        public Guid Has(string name)
        {
            var id = Guid.NewGuid();
            Names[id] = name;
            return id;
        }

        public IReadOnlyList<(Guid Id, string Path, string Title)>? Saved() => There ? [.. Names.Select(one => (one.Key, one.Value, one.Value))] : null;
        public bool? IsOn(Guid moodle) => There && Tells ? On.Contains(moodle) : null;

        public bool Set(Guid moodle, bool on)
        {
            if (!There)
                return false;
            Asked.Add($"{(on ? "+" : "-")}{Names[moodle]}");
            _ = on ? Takes && On.Add(moodle) : On.Remove(moodle);
            return true;
        }

        public string Take()
        {
            var asked = string.Join(" ", Asked);
            Asked.Clear();
            return asked;
        }
    }

    private static void Moodles(T t)
    {
        var (game, worn) = (new FakeMoodles(), new List<WornMoodle>());
        var (shy, busy) = (game.Has("Shy"), game.Has("Busy"));
        var refused = 0;
        var keeper = new MomentMoodles(game) { NotTaken = _ => refused++ };
        (bool On, bool Off) Step(params Guid[] wanted) => keeper.Step([.. wanted], worn, Aria, Dt);
        void Steps(int frames, params Guid[] wanted)
        {
            for (var i = 0; i < frames; i++)
                Step(wanted);
        }

        var news = Step(shy);
        var quiet = Step(shy);
        Steps(50, shy);
        t.Check($"moodles: one that is wanted goes on once, and is written down ({game.Asked.Count} asked)", news == (true, false) && quiet == (false, false) && game.Take() == "+Shy" && game.On.SetEquals([shy]) && worn is [{ Who: Aria } one] && one.Moodle == shy);
        news = Step();
        Steps(50);
        t.Check("moodles: and off once, with nothing left written down", news == (false, true) && game.Take() == "-Shy" && game.On.Count == 0 && worn.Count == 0);

        // In the vagina and thrusting have the same one: it stays while either is there.
        var picks = new Dictionary<Moment, Guid> { [Moment.Vagina] = shy, [Moment.Thrusting] = shy, [Moment.Anus] = busy };
        var watch = new MomentWatch();
        void Round(float seconds, Moment there)
        {
            for (var i = 0; i < (int)MathF.Round(seconds / Dt); i++)
            {
                watch.Step(there, Dt);
                keeper.Step([.. picks.Where(pick => watch.On.HasFlag(pick.Key)).Select(pick => pick.Value)], worn, Aria, Dt);
            }
        }

        Round(2f, Moment.Vagina);
        Round(2f, Moment.Vagina | Moment.Thrusting);
        Round(2f, Moment.Vagina);
        Round(2f, Moment.Anus | Moment.Thrusting);
        var did = game.Take();
        t.Check($"moodles: one picked for two moments stays while either is there ({did})", did == "+Shy +Busy" && game.On.SetEquals([shy, busy]));
        Round(2f, Moment.Anus);
        Round(2f, Moment.None);
        did = game.Take();
        t.Check($"moodles: and each goes with the last of its moments ({did})", did == "-Shy -Busy" && worn.Count == 0);

        // On by the user's own hand before: it is theirs.
        game.On.Add(shy);
        Steps(10, shy);
        Steps(10);
        t.Check($"moodles: one that was on already is neither put on again nor taken off ({game.Asked.Count} asked)", game.Take().Length == 0 && game.On.Contains(shy) && worn.Count == 0);
        game.On.Clear();

        // Taken off by hand in the middle, it stays off; and that was it.
        Step(shy);
        game.On.Clear();
        Steps(10, shy);
        Steps(10);
        t.Check("moodles: one the user takes off in the middle stays off", game.Take() == "+Shy" && game.On.Count == 0 && worn.Count == 0);

        // A key put it on again in the middle: from then on it is the user's.
        Step(shy);
        var theirs = MomentMoodles.ByHand(shy, worn, Aria);
        Steps(10, shy);
        Steps(10);
        t.Check("moodles: one the user put on with a key in the middle stays after the moment", theirs && game.Take() == "+Shy" && game.On.Contains(shy) && !MomentMoodles.ByHand(shy, worn, Aria));
        game.On.Clear();

        (game.Takes, refused) = (false, 0);
        Steps(10, shy);
        Steps(10);
        t.Check($"moodles: one that Moodles does not take is told once, and nothing is written down ({refused})", game.Take() == "+Shy" && refused == 1 && worn.Count == 0);
        (game.Takes, game.Tells) = (true, false);
        Steps(10, shy);
        Steps(10);
        t.Check("moodles: where Moodles does not say what is on, it goes on and off all the same", game.Take() == "+Shy -Shy" && worn.Count == 0);
    }

    private static void LetsGo(T t)
    {
        // The game went down in the middle: the settings still know, and the next start takes it off as soon as Moodles is there.
        var (game, worn) = (new FakeMoodles(), new List<WornMoodle>());
        var (shy, busy) = (game.Has("Shy"), game.Has("Busy"));
        new MomentMoodles(game).Step([shy], worn, Aria, Dt);
        worn = WornMoodle.SanitizeAll(JsonConvert.DeserializeObject<List<WornMoodle>>(JsonConvert.SerializeObject(worn)));
        game.Take();
        game.There = false;
        var keeper = new MomentMoodles(game);
        void Steps(float seconds, string who, params Guid[] wanted)
        {
            for (var i = 0; i < (int)MathF.Round(seconds / Dt); i++)
                keeper.Step([.. wanted], worn, who, Dt);
        }

        Steps(8f, Aria);
        var waits = worn.Count == 1;
        game.There = true;
        Steps(6f, Aria);
        t.Check("after a crash: what was on goes at the next start, once Moodles is there", waits && game.Take() == "-Shy" && game.On.Count == 0 && worn.Count == 0);

        // Logged out in the middle, and in with somebody else: theirs is another list of moodles.
        keeper.Step([shy], worn, Aria, Dt);
        game.Take();
        Steps(1f, "Mira Sol", busy);
        var hers = worn.Count == 2;
        Steps(6f, "Mira Sol");
        t.Check("another character: what the first one has on is left for when they are back", hers && game.Take() == "+Busy -Busy" && worn is [{ Who: Aria }]);
        Steps(6f, Aria);
        t.Check("another character: and goes then", game.Take() == "-Shy" && worn.Count == 0);

        // Wanted again before it could go: it is the same one, and goes at the end.
        keeper.Step([shy], worn, Aria, Dt);
        game.There = false;
        Steps(1f, Aria);
        game.There = true;
        Steps(6f, Aria, shy);
        var stays = game.On.Contains(shy) && worn.Count == 1;
        Steps(6f, Aria);
        t.Check("moodles: one that is wanted again before it could go stays, and goes after", stays && game.Take() == "+Shy -Shy" && worn.Count == 0);
    }
}
