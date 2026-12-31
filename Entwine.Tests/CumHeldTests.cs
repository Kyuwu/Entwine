using System;
using System.Linq;
using Entwine.Cum;
using Entwine.Deform;
using Entwine.Pairing;

namespace Entwine.Tests;

/// <summary> What an opening holds: by who is in, by the plug, how it runs out, Push out, and what pairs are told of it. </summary>
internal static class CumHeldTests
{
    private const ulong Me = 11, Him = 22, Friend = 33, Her = 44;
    private const float Frame = 1f / 60f;

    /// <summary> One body on a made-up clock: who is in it, and what is near. </summary>
    private sealed class Body(ulong key = Me)
    {
        public readonly CumHeld Held = new();
        public readonly bool[] In = new bool[2];
        public bool Pulled, Waits;
        public int Speed = CumHeld.UsualSpeed;

        public HeldNow Vagina => Held.Of(key, 0);
        public HeldNow Anus => Held.Of(key, 1);

        public void Pass(float seconds)
        {
            for (var f = 0; f < (int)MathF.Round(seconds / Frame); f++)
            {
                Held.Tick(Frame);
                for (var o = 0; o < 2; o++)
                    Held.See(key, o, In[o], Pulled, Waits, Speed, Frame);
            }
        }

        /// <summary> A whole climax inside, with somebody in. </summary>
        public void Climax(int opening = 0, ulong giver = Him, float much = 1f, bool friend = false)
        {
            In[opening] = true;
            for (var p = 0; p < Deform.Climax.Pulses; p++)
            {
                Held.Add(key, opening, Deform.Climax.PulseStrengths[p], much, p + 1, giver, friend);
                Pass(0.8f);
            }
        }

        public void Out(int opening = 0, float seconds = 1.5f)
        {
            In[opening] = false;
            Pass(seconds);
        }
    }

    /// <summary> One giver's share is taken back, as the user does not let theirs be inside any more or paused them: exactly theirs, and all else goes on. </summary>
    private static void TakenBack(T t)
    {
        bool Near(float a, float b) => MathF.Abs(a - b) < 0.02f;
        var body = new Body();
        body.Climax();
        body.Climax(giver: Her);
        body.Climax(giver: Her);
        var had = body.Vagina.Loads;
        var took = body.Held.TakeBack(Me, Him);
        t.Check($"held, taken back: of three loads by two, his one goes and her two stay ({had:F2}, {body.Vagina.Loads:F2})", took && Near(had, 3f) && Near(body.Vagina.Loads, 2f));
        t.Check("held, taken back: asked again there is none of his", !body.Held.TakeBack(Me, Him) && Near(body.Vagina.Loads, 2f));

        // As it ran out for a while, the shares stay what they were.
        var runs = new Body();
        runs.Climax();
        runs.Climax(giver: Her);
        runs.Out(seconds: 40f);
        var left = runs.Vagina.Loads;
        runs.Held.TakeBack(Me, Him);
        t.Check($"held, taken back: half of what is left after a while is his ({left:F2}, {runs.Vagina.Loads:F2})", left is > 0.3f and < 1.9f && Near(runs.Vagina.Loads, left * 0.5f));

        var alone = new Body();
        alone.Climax();
        alone.Climax(1);
        var before = alone.Held.VersionOf(Me);
        alone.Held.TakeBack(Me, Him);
        alone.Pass(0.1f);
        t.Check("held, taken back: with nobody else's it is empty, in both openings, and pairs hear of it", alone.Vagina is { Is: HeldIs.Empty, Loads: 0f } && alone.Anus is { Is: HeldIs.Empty, Loads: 0f } && alone.Held.VersionOf(Me) != before && alone.Held.Say(Me).Nothing);

        var friend = new Body();
        friend.Climax(giver: Friend, friend: true);
        friend.Climax();
        friend.Held.TakeBack(Me, Him);
        t.Check($"held, taken back: a floating friend's stays ({friend.Vagina.Loads:F2})", Near(friend.Vagina.Loads, 1f) && friend.Held.Say(Me).Nothing);

        var many = new Body();
        for (var giver = 100UL; giver < 107UL; giver++)
            many.Climax(giver: giver, much: 0.3f);
        many.Climax();
        var all = many.Vagina.Loads;
        many.Held.TakeBack(Me, Him);
        t.Check($"held, taken back: with more givers than are told apart the last one still is ({all:F2}, {many.Vagina.Loads:F2})", Near(all - many.Vagina.Loads, 1f));

        // A pair says of their own body what it holds: that is not for this screen to change.
        var told = new CumHeld();
        told.Hear(Her, new HeldSaid(new HeldPart(HeldIs.Held, 2f, false, 0f, 0f), default, 1), 0f);
        t.Check("held, taken back: what a pair says of their own body stays", !told.TakeBack(Her, Me) && Near(told.Of(Her, 0).Loads, 2f));
    }

    public static void Run(T t)
    {
        TakenBack(t);
        Counts(t);
        Strokes(t);
        Plugs(t);
        RunsOut(t);
        Pushes(t);
        Waits(t);
        Ends(t);
        Words(t);
        Record(t);
        Told(t);
        Cheap(t);
        PairLiveTests.RunHeld(t);
    }

    private static void Counts(T t)
    {
        var one = new Body();
        one.Climax();
        t.Check($"held: a climax at the usual amount is one load, held while they are in ({one.Vagina})", MathF.Abs(one.Vagina.Loads - 1f) < 1e-3f && one.Vagina.Is == HeldIs.Held);
        one.Pass(600f);
        t.Check("held: with somebody in it stays, however long", MathF.Abs(one.Vagina.Loads - 1f) < 1e-3f && one.Anus is { Is: HeldIs.Empty, Loads: 0f });
        one.Climax();
        one.Climax(1);
        t.Check($"held: three climaxes add up, each in its own opening ({one.Vagina.Loads:F2} and {one.Anus.Loads:F2})", MathF.Abs(one.Vagina.Loads - 2f) < 1e-3f && MathF.Abs(one.Anus.Loads - 1f) < 1e-3f);

        var full = new Body();
        for (var k = 0; k < 4; k++)
            full.Climax(much: 2.26f);
        t.Check($"held: no more than {CumHeld.Room} loads go in ({full.Vagina.Loads:F2})", full.Vagina.Loads == CumHeld.Room);
        full.Held.Add(Me, 0, float.NaN, 1f, 1, Him);
        full.Held.Add(Me, CumSim.Mouth, 1f, 1f, 1, Him);
        full.Held.Add(0, 0, 1f, 1f, 1, Him);
        t.Check("held: a broken number, a mouth and nobody's body count for nothing", full.Vagina.Loads == CumHeld.Room && full.Held.Of(Me, CumSim.Mouth) == default && full.Held.Of(0, 0) == default);
    }

    private static void Strokes(T t)
    {
        var body = new Body();
        body.Climax();
        for (var k = 0; k < 40; k++)
        {
            body.In[0] = false;
            body.Pass(0.4f);
            body.In[0] = true;
            body.Pass(0.4f);
        }

        t.Check($"held: strokes that go all the way out cost nothing ({body.Vagina.Loads:F3})", MathF.Abs(body.Vagina.Loads - 1f) < 1e-3f);

        // Picked to pull out: that is out at once, not after a second.
        body.Pulled = true;
        body.In[0] = false;
        body.Pass(0.1f);
        t.Check($"held: a pull-out that was picked counts at once ({body.Vagina})", body.Vagina.Is == HeldIs.Drips && body.Vagina.Loads < 0.61f);
    }

    private static void Plugs(T t)
    {
        var body = new Body();
        body.Climax();
        body.Held.Plug(Me, 0, true);
        for (var k = 0; k < 5; k++)
        {
            body.Out(seconds: 0.5f);
            body.In[0] = true;
            body.Pass(1.5f);
        }

        t.Check("plug: put in while somebody is in, it waits through their strokes", body.Vagina is { Plug: true, Is: HeldIs.Held });
        body.Out(seconds: 1800f);
        t.Check($"plug: once they are out it keeps all of it in, also after half an hour ({body.Vagina.Loads:F3})", body.Vagina is { Plug: true, Is: HeldIs.Held } && MathF.Abs(body.Vagina.Loads - 1f) < 1e-3f);

        body.In[0] = true;
        body.Pass(0.5f);
        body.In[0] = false;
        body.Pass(2f);
        t.Check("plug: a touch of half a second does not take it out", body.Vagina is { Plug: true, Is: HeldIs.Held });
        body.In[0] = true;
        body.Pass(1.2f);
        t.Check("plug: whoever goes in for a second takes it out, and holds it in meanwhile", body.Vagina is { Plug: false, Is: HeldIs.Held });
        body.Out();
        t.Check("plug: when they are out it drips", body.Vagina is { Plug: false, Is: HeldIs.Drips });

        var again = new Body();
        again.Climax();
        again.Held.Plug(Me, 0, true);
        again.Out();
        for (var k = 0; k < 4; k++)
        {
            again.Held.Plug(Me, 0, false);
            again.Pass(1f);
            again.Held.Plug(Me, 0, true);
            again.Pass(1f);
        }

        t.Check($"plug: in and out four times lets the first bit go only once ({again.Vagina.Loads:F3})", MathF.Abs(again.Vagina.Loads - (1f - CumHeld.AtOnce - 4f / 90f)) < 0.01f);

        var empty = new Body();
        empty.Held.Plug(Me, 1, true);
        empty.Pass(5f);
        t.Check("plug: it goes in with nothing there as well", empty.Anus is { Plug: true, Is: HeldIs.Empty });
    }

    private static void RunsOut(T t)
    {
        for (var speed = 0; speed < CumHeld.DripFor.Length; speed++)
        {
            var body = new Body { Speed = speed };
            body.Climax();
            body.Climax();
            body.In[0] = false;
            body.Pass(1.1f);
            var began = body.Vagina;
            var took = 1.1f;
            for (; took < 2000f && body.Vagina.Loads > 0f; took += 1f)
                body.Pass(1f);
            var expected = 1f + (2f - CumHeld.AtOnce) * CumHeld.DripFor[speed];
            t.Check($"drips: {CumHeld.DripLabels[speed]}, two loads are gone after {took:F0} s ({expected:F0} expected), {CumHeld.AtOnce} of it at once ({began.Loads:F2} left, {began.Left:F0} s)",
                MathF.Abs(took - expected) < 3f && MathF.Abs(began.Loads - 1.6f) < 0.01f && MathF.Abs(began.Left - (expected - 1.1f)) < 2f && body.Vagina.Is == HeldIs.Empty);
        }

        var more = new Body();
        more.Climax();
        more.Out(seconds: 10f);
        var before = more.Vagina.Loads;
        more.Climax();
        t.Check($"drips: another climax meanwhile adds up ({before:F2} and {more.Vagina.Loads:F2})", more.Vagina.Is == HeldIs.Held && MathF.Abs(more.Vagina.Loads - before - 1f) < 0.01f);
        more.Out();
        t.Check("drips: and a bit goes at once again after it", MathF.Abs(more.Vagina.Loads - before - 1f + CumHeld.AtOnce) < 0.02f);
    }

    private static void Pushes(T t)
    {
        t.Check($"push: 4.5 s for one load, 7.5 s for three, 10 s at the most ({CumHeld.PushFor(1f)}, {CumHeld.PushFor(3f)}, {CumHeld.PushFor(5f)})",
            CumHeld.PushFor(1f) == 4.5f && CumHeld.PushFor(3f) == 7.5f && CumHeld.PushFor(CumHeld.Room) == CumHeld.PushMost);

        var body = new Body();
        t.Check("push: with nothing there nothing happens", !body.Held.Push(Me) && !body.Held.MayPush(Me));
        body.Climax();
        body.Climax(1);
        t.Check("push: not while somebody is in", !body.Held.Push(Me) && body.Held.SomebodyIn(Me, 0) && body.Held.SomebodyIn(Me, 1));
        body.In[1] = false;
        body.Held.Plug(Me, 1, true);
        body.Pass(1.5f);
        t.Check("push: the one with nobody in it goes, and its plug comes out", body.Held.Push(Me) && body.Anus.Plug == false && !body.Held.Push(Me));
        body.Pass(0.5f);
        var slow = body.Anus.Loads;
        body.Pass(1.75f);
        var half = body.Anus.Loads;
        body.Pass(1.75f);
        var last = body.Anus.Loads;
        body.Pass(1f);
        t.Check($"push: slowly at first, most in the middle, then the last bit ({slow:F2}, {half:F2}, {last:F2}, then {body.Anus.Loads:F2})",
            slow > 0.94f && MathF.Abs(half - 0.5f) < 0.05f && last < 0.06f && body.Anus is { Loads: 0f, Is: HeldIs.Empty } && MathF.Abs(body.Vagina.Loads - 1f) < 1e-3f);

        var halfway = new Body();
        halfway.Climax();
        halfway.Climax();
        halfway.Out();
        halfway.Held.Push(Me);
        halfway.Pass(3f);
        var left = halfway.Vagina.Loads;
        halfway.Held.Plug(Me, 0, true);
        halfway.Pass(60f);
        t.Check($"push: the plug put in halfway keeps the rest ({left:F2} and {halfway.Vagina.Loads:F2})", left is > 0.1f and < 1.6f && MathF.Abs(halfway.Vagina.Loads - left) < 0.02f && halfway.Vagina.Is == HeldIs.Held);
        halfway.Held.Push(Me);
        halfway.Pass(1f);
        halfway.In[0] = true;
        halfway.Pass(5f);
        t.Check("push: somebody going in ends it as well", halfway.Vagina is { Is: HeldIs.Held, Loads: > 0f });
    }

    private static void Waits(T t)
    {
        var body = new Body();
        body.Climax();
        body.Climax();
        body.Out();
        body.Held.Push(Me);
        body.Pass(2f);
        body.Waits = true;
        body.Pass(0.1f);
        var left = body.Vagina.Loads;
        body.Pass(300f);
        t.Check($"waits: with a body near that takes no part all stands still, a push as well ({left:F2} and {body.Vagina.Loads:F2})",
            body.Vagina.Is == HeldIs.Waits && body.Vagina.Loads == left && left > 0f && !body.Held.MayPush(Me) && !body.Held.Push(Me));
        body.Waits = false;
        body.Pass(1f);
        t.Check("waits: after it, it drips on and the push is not taken up again", body.Vagina.Is == HeldIs.Drips && MathF.Abs(body.Vagina.Loads - left) < 0.05f);
    }

    private static void Ends(T t)
    {
        var body = new Body();
        body.Climax();
        body.Held.Plug(Me, 0, true);
        body.Out();
        body.Held.Clean(Me);
        body.Pass(1f);
        t.Check("ends: a clean empties it, and the plug stays", body.Vagina is { Loads: 0f, Plug: true, Is: HeldIs.Empty });

        body.Climax();
        body.Out(seconds: 0.5f);
        body.Held.Tick(500f);
        body.Held.ForgetTold();
        t.Check("ends: not drawn for a while and in another zone, its clock stands still", MathF.Abs(body.Vagina.Loads - 1f) < 1e-3f);
        body.Held.Forget(Me);
        t.Check("ends: a body that takes no part any more holds nothing, and has no plug", body.Vagina == default);

        // Switched off as it is pushed, and on again later.
        var off = new Body();
        off.Climax();
        off.Out();
        off.Held.Push(Me);
        off.Pass(1f);
        var had = off.Vagina.Loads;
        off.Held.SwitchedOff(Me, 0);
        off.Held.Tick(100f);
        t.Check("ends: an opening that is switched off holds nothing for anybody, and cannot be pushed", off.Vagina == default && !off.Held.MayPush(Me) && !off.Held.Push(Me) && off.Held.Say(Me).Nothing && had > 0f);
        off.Pass(1f);
        t.Check($"ends: switched on again it has what it had, and only drips ({had:F2} and {off.Vagina.Loads:F2})", off.Vagina.Is == HeldIs.Drips && MathF.Abs(off.Vagina.Loads - had) < 0.02f);

        var full = new Body();
        full.Climax();
        for (var other = 100ul; other < 200; other++)
        {
            full.Held.Tick(Frame);
            full.Held.See(Me, 0, true, false, false, 1, Frame);
            full.Held.Add(other, 0, 1f, 1f, 1, Him);
        }

        t.Check("ends: with more bodies than there is room for, whoever is here keeps theirs", MathF.Abs(full.Vagina.Loads - 1f) < 1e-3f && full.Held.Of(199, 0).Loads > 0f);
        full.Held.ForgetAll();
        t.Check("ends: switched off, all of it is gone", full.Vagina == default && full.Held.Of(199, 0) == default);
    }

    private static void Words(T t)
    {
        var said = string.Join(", ", new[] { 0f, 0.3f, 0.6f, 1.4f, 1.6f, 5f, 10f }.Select(HeldWords.Of));
        t.Check($"words: rounded to whole loads ({said})", said == "empty, a little, 1 load, 1 load, 2 loads, 5 loads, 10 loads");
        var does = string.Join(", ", new[]
        {
            HeldWords.Does(new HeldNow(HeldIs.Held, 1f, true, 0f)), HeldWords.Does(new HeldNow(HeldIs.Drips, 1f, false, 30f)), HeldWords.Does(new HeldNow(HeldIs.Drips, 1f, false, 130f)),
            HeldWords.Does(new HeldNow(HeldIs.Drips, 5f, false, 900f)), HeldWords.Does(new HeldNow(HeldIs.Pushed, 1f, false, 2f)), HeldWords.Does(default),
        });
        t.Check($"words: what it does ({does})", does == "held, under a minute left, about 2 min left, about 15 min left, pushing out, ");
    }

    private static void Record(T t)
    {
        Span<byte> record = stackalloc byte[HeldWire.Bytes];
        record.Fill(0xAB);
        var sent = new HeldSaid(new HeldPart(HeldIs.Held, 2.5f, true, 0f, 0f), new HeldPart(HeldIs.Pushed, 1.5f, false, 3f, 3.75f), 2);
        HeldWire.Write(record, sent);
        t.Check("held record: written and read back, it says the same", HeldWire.TryRead(record, out var back) && back == sent);
        t.Check("held record: kind 27, bytes 0 to 3 and all after 14 are zero, so older ones skip it", record[4] == 27 && record[..4].IndexOfAnyExcept((byte)0) < 0 && record[15..].IndexOfAnyExcept((byte)0) < 0);
        t.Check("held record: the cum record is another one, either way round", !CumWire.TryRead(record, out _));

        var broken = 0;
        foreach (var (at, value) in new (int, byte)[] { (0, 1), (4, 26), (5, 2), (6, 3), (7, 5), (7, 16), (8, 251), (13, 251), (14, 201) })
        {
            HeldWire.Write(record, sent);
            record[at] = value;
            broken += HeldWire.TryRead(record, out _) ? 1 : 0;
        }

        t.Check($"held record: one with a number no Entwine writes, or of a later one, is not read ({broken} were)", broken == 0);
        HeldWire.Write(record, new HeldSaid(new HeldPart(HeldIs.Held, float.NaN, false, 99f, -4f), default, 77));
        t.Check("held record: broken numbers are never written", HeldWire.TryRead(record, out back) && back is { Vagina: { Loads: 0f, Began: CumHeld.Room, For: 0f }, Speed: 2 });
    }

    private static void Told(T t)
    {
        var (hers, mine) = (new Body(Her), new Body());
        hers.Climax();
        hers.Climax();
        hers.Held.Plug(Her, 0, true);
        hers.Out();
        mine.Held.Hear(Her, hers.Held.Say(Her), 0.4f);
        t.Check($"told: a pair's screen has the same amount and plug ({mine.Held.Of(Her, 0)})", mine.Held.Of(Her, 0) is { Is: HeldIs.Held, Plug: true } of && MathF.Abs(of.Loads - 2f) < 0.02f);

        // Here it goes by their word alone: a pulse or a press of this screen changes nothing.
        mine.Held.Add(Her, 0, 1f, 1f, 1, Me);
        mine.Held.Plug(Her, 0, false);
        t.Check("told: nothing of this screen changes it", !mine.Held.Push(Her) && !mine.Held.MayPush(Her) && mine.Held.Of(Her, 0) is { Plug: true, Loads: < 2.02f });
        mine.Held.CleanHere();
        t.Check("told: nor does Clean everyone here", mine.Held.Of(Her, 0).Loads > 1.9f);

        hers.Held.Plug(Her, 0, false);
        hers.Pass(5f);
        var said = hers.Held.Say(Her);
        mine.Held.Hear(Her, said, 0f);
        hers.Pass(40f);
        mine.Pass(40f);
        t.Check($"told: between two words it drips on in step ({hers.Vagina.Loads:F2} and {mine.Held.Of(Her, 0).Loads:F2})", MathF.Abs(hers.Vagina.Loads - mine.Held.Of(Her, 0).Loads) < 0.03f && hers.Vagina.Loads < 1.3f);

        hers.Held.Push(Her);
        hers.Pass(2f);
        mine.Held.Hear(Her, hers.Held.Say(Her), 0f);
        hers.Pass(1f);
        mine.Pass(1f);
        t.Check($"told: a push heard halfway goes on in step ({hers.Vagina.Loads:F2} and {mine.Held.Of(Her, 0).Loads:F2})", MathF.Abs(hers.Vagina.Loads - mine.Held.Of(Her, 0).Loads) < 0.04f && hers.Vagina.Loads > 0f);
        hers.Pass(6f);
        mine.Pass(6f);
        t.Check("told: and both are empty at the end", hers.Vagina.Loads == 0f && mine.Held.Of(Her, 0).Loads == 0f && hers.Held.Say(Her).Nothing);

        mine.Held.Hear(Her, said, 0f);
        mine.Held.Hear(Her, default, 0f);
        t.Check("told: their word that it is empty ends it", mine.Held.Of(Her, 0) == default);
        mine.Held.Hear(Her, new HeldSaid(new HeldPart(HeldIs.Held, 1f, true, 0f, 0f), default, 1), 0f);
        for (var s = 0; s < 119; s++)
            mine.Held.Tick(1f);
        var kept = mine.Held.Of(Her, 0).Loads;
        mine.Held.Tick(1f);
        mine.Held.Tick(1f);
        t.Check($"told: with nothing heard for {CumHeld.ForgetAfter} s it is forgotten", kept == 1f && mine.Held.Of(Her, 0) == default);
        mine.Held.Hear(Her, said, 0f);
        mine.Held.ForgetTold();
        t.Check("told: after a zone change too", mine.Held.Of(Her, 0) == default);

        // What a floating friend gave is on nobody else's screen.
        var alone = new Body();
        alone.Climax(giver: Friend, friend: true);
        t.Check("told: nothing of what a floating friend gave", alone.Held.Say(Me).Nothing && alone.Vagina.Loads > 0.9f);
        alone.Climax();
        alone.Out(seconds: 20f);
        var (all, theirs) = (alone.Vagina.Loads, alone.Held.Say(Me).Vagina.Loads);
        t.Check($"told: with both in there, their half of it ({theirs:F2} of {all:F2})", MathF.Abs(theirs - all / 2f) < 0.01f);

        var news = new Body();
        var was = news.Held.VersionOf(Me);
        news.Climax();
        var began = news.Held.VersionOf(Me);
        news.Pass(60f);
        var stays = news.Held.VersionOf(Me);
        news.Out(seconds: 30f);
        var drips = news.Held.VersionOf(Me);
        t.Check($"told: it is news when it begins to hold, with the last pulse and when it drips, not in between ({was}, {began}, {stays}, {drips})", began == was + 2 && stays == began && drips == stays + 1);

        // In a fight the count does not run here: what would run on by itself over there is said to wait.
        news.Held.Push(Me);
        news.Pass(1f);
        var (runs, rests) = (news.Held.Say(Me).Vagina, news.Held.Say(Me, still: true).Vagina);
        t.Check($"told: while the count rests a push is said to wait, with as much ({runs} and {rests})", runs is { Is: HeldIs.Pushed, Began: > 0f } && rests is { Is: HeldIs.Waits, Began: 0f, For: 0f } && rests.Loads == runs.Loads);
    }

    private static void Cheap(T t)
    {
        var body = new Body();
        body.Climax();
        var before = GC.GetAllocatedBytesForCurrentThread();
        body.Pass(20f);
        for (var k = 0; k < 200; k++)
            _ = body.Held.Say(Me);
        var made = GC.GetAllocatedBytesForCurrentThread() - before;
        t.Check($"held: 20 s of it allocate nothing ({made} bytes)", made == 0);
    }
}
