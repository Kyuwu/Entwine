using System;
using System.Collections.Generic;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary>
/// The pace of intimate mode on the game's own animation speed (PaceModel), against a made-up game: three characters
/// with one speed each, a game that works its speeds out anew every frame, every tenth frame or never, and other
/// tools that write over them. What a character plays at must always be the game's own value times the pace, however
/// long it runs; the game's own value must go back exactly; and a character that is not one of the two must never be
/// written to.
/// </summary>
internal static class PaceTests
{
    public static void Run(T t)
    {
        foreach (var every in new[] { 1, 10, 0 })
            LongRun(t, every);

        NeverTwice(t);
        OneOff(t);
        SameCurve(t);
        OnlyTheTwo(t);
        OtherTools(t);
        Limits(t);
        ComingAndGoing(t);
        Contest(t);
    }

    // ---- the made-up game ----

    private sealed class Body
    {
        public float Speed = 1f;
        public ulong Mark;
        public bool There = true;
        public int Writes, Reads;
    }

    private sealed class FakeGame : IPaceGame
    {
        public readonly Dictionary<nint, Body> At = new();

        /// <summary> Every write, in order: where and what. </summary>
        public int Writes;

        public Body Add(nint place, ulong mark, float speed = 1f)
        {
            var body = new Body { Mark = mark, Speed = speed };
            At[place] = body;
            return body;
        }

        public float Read(nint place)
        {
            var body = At[place];
            body.Reads++;
            return body.Speed;
        }

        public void Write(nint place, float speed)
        {
            var body = At[place];
            body.Writes++;
            body.Speed = speed;
            Writes++;
        }

        public bool Still(nint place, ulong mark) => At.TryGetValue(place, out var body) && body.There && body.Mark == mark;
    }

    /// <summary>
    /// The user, the partner and a bystander, and a frame as the game has it: first the game works speeds out anew
    /// (when it does) and Entwine's hook runs after it, then the animations play at what stands there, then the
    /// render hook asks for the frame's pace.
    /// </summary>
    private sealed class World
    {
        public const nint OwnAt = 0x1000, PartnerAt = 0x2000, OtherAt = 0x3000;
        public const ulong OwnMark = 0x0000_0000_1000_0001, PartnerMark = 0x0000_0005_1000_0005, OtherMark = 0x0000_0009_1000_0009;

        public readonly FakeGame Game = new();
        public readonly PaceModel Model = new();
        public readonly Body Own, Partner, Other;

        /// <summary> The game's own speeds, as it would work them out. </summary>
        public float OwnGame = 1f, PartnerGame = 0.9f, OtherGame = 1f;

        /// <summary> How often the game works its speeds out anew, in frames; 0 for never. </summary>
        public int Every = 1;

        /// <summary> The game's function runs but leaves a speed alone that it finds no reason to change. </summary>
        public bool GameLeavesAlone;

        /// <summary> Another tool that hooks the same function of the game and runs after Entwine's hook: what it does then. </summary>
        public Action? AfterHook;

        public float Fps = 60f;
        public int FrameNumber;
        public bool OwnPaced = true, PartnerPaced = true;
        public PaceWho? OwnAs, PartnerAs;

        /// <summary> What the two played at in the last frame: read where the animations are played, after the game's work and before the render hook. </summary>
        public float OwnShown, PartnerShown;

        public World()
        {
            Own = Game.Add(OwnAt, OwnMark, OwnGame);
            Partner = Game.Add(PartnerAt, PartnerMark, PartnerGame);
            Other = Game.Add(OtherAt, OtherMark, OtherGame);
        }

        public float Dt => 1f / Fps;

        /// <summary> The game works the three speeds out anew, and Entwine's hook runs after each. </summary>
        public void GameSets()
        {
            Set(OwnAt, Own, OwnGame);
            Set(PartnerAt, Partner, PartnerGame);
            Set(OtherAt, Other, OtherGame);
            AfterHook?.Invoke();
        }

        /// <summary> Entwine's hook alone, for the places the two are at: as if the game's function ran and left the speeds as they are. </summary>
        public void HookOnly()
        {
            Model.Game(OwnAt, Own.Mark, Game);
            Model.Game(PartnerAt, Partner.Mark, Game);
        }

        private void Set(nint place, Body body, float own)
        {
            if (!body.There)
                return;

            if (!GameLeavesAlone)
                body.Speed = own;
            Model.Game(place, body.Mark, Game);
        }

        public void Frame(float speed)
        {
            if (Every > 0 && FrameNumber % Every == 0)
                GameSets();

            OwnShown = Own.Speed;
            PartnerShown = Partner.Speed;
            Model.Frame(OwnAs ?? new PaceWho(OwnAt, 0, 100, OwnMark, OwnPaced), PartnerAs ?? new PaceWho(PartnerAt, 5, 200, PartnerMark, PartnerPaced), speed, Dt, Game);
            FrameNumber++;
        }

        public void Run(float seconds, float speed)
        {
            var frames = (int)MathF.Round(seconds * Fps);
            for (var k = 0; k < frames; k++)
                Frame(speed);
        }
    }

    private static bool Same(float a, float b) => BitConverter.SingleToInt32Bits(a) == BitConverter.SingleToInt32Bits(b);

    private static string Often(int every) => every switch { 1 => "every frame", 0 => "never", _ => $"every {every} frames" };

    // ---- 10,000 frames ----

    /// <summary> A pace that never stops changing, for 10,000 frames; half way the game changes its own speeds. </summary>
    private static void LongRun(T t, int every)
    {
        var name = $"pace, the game sets its speeds {Often(every)}";
        var world = new World { Every = every };
        world.Run(1f, 1f);

        var wrong = 0;
        var worst = 0f;
        var baseWrong = 0;
        var changedAt = -1;
        var late = 0;
        var before = 1f;
        for (var k = 0; k < 10_000; k++)
        {
            if (k == 5_000)
            {
                // The game's own speeds change (as a slowing or hastening effect would). A game that never runs its
                // function has put the new values in by itself.
                (world.OwnGame, world.PartnerGame) = (1.15f, 0.7f);
                changedAt = k;
                if (every == 0)
                    (world.Own.Speed, world.Partner.Speed) = (world.OwnGame, world.PartnerGame);
            }

            var speed = 0.85f + 0.45f * MathF.Sin(k * 0.013f) + 0.1f * MathF.Sin(k * 0.21f);
            world.Frame(speed);

            // What the game itself has for the two right now: its new values count from when it next sets them.
            var ownGame = world.Model.Own.Base;
            var partnerGame = world.Model.Partner.Base;
            var pace = PaceModel.Clamp(before);
            var ok = Same(world.OwnShown, ownGame * pace) && Same(world.PartnerShown, partnerGame * pace);
            if (!ok && every == 0 && k == changedAt)
            {
                // Set by the game past the hook: seen and put right within the frame, shown unpaced for that one.
                late++;
            }
            else if (!ok)
            {
                wrong++;
                worst = MathF.Max(worst, MathF.Max(MathF.Abs(world.OwnShown - ownGame * pace), MathF.Abs(world.PartnerShown - partnerGame * pace)));
            }

            // The remembered value is the game's own, never one of Entwine's.
            var due = every == 0 || changedAt < 0 || (k / Math.Max(every, 1) * Math.Max(every, 1)) >= changedAt;
            var expectOwn = changedAt >= 0 && due ? 1.15f : 1f;
            var expectPartner = changedAt >= 0 && due ? 0.7f : 0.9f;
            if (!Same(ownGame, expectOwn) || !Same(partnerGame, expectPartner))
                baseWrong++;
            before = speed;
        }

        t.Check($"{name}: for 10,000 frames both play at exactly the game's own speed times the pace ({wrong} frames off, worst {worst:G3})", wrong == 0);
        t.Check($"{name}: what is remembered is always the game's own value, also after it changed half way ({baseWrong} frames off)", baseWrong == 0);
        if (every == 0)
            t.Check($"{name}: a speed the game changed past the hook is put right within the frame ({late} frame shown unpaced)", late <= 1);

        var writes = world.Game.Writes;
        world.Model.GiveBack(world.Game);
        t.Check($"{name}: given back, both speeds are the game's own to the last bit (x{world.Own.Speed:G9} and x{world.Partner.Speed:G9})",
            Same(world.Own.Speed, 1.15f) && Same(world.Partner.Speed, 0.7f) && !world.Model.Tracking);

        var after = world.Game.Writes;
        for (var k = 0; k < 200; k++)
            world.GameSets();
        t.Check($"{name}: and nothing is written after that, whatever the game does ({after - writes} writes to give back, {world.Game.Writes - after} after)",
            world.Game.Writes == after && after - writes <= 2);
        t.Check($"{name}: the bystander was never written to ({world.Other.Writes} writes)", world.Other.Writes == 0 && Same(world.Other.Speed, 1f));
    }

    /// <summary> The game's function runs but leaves the speed alone: Entwine's own value is never taken for the game's and multiplied again. </summary>
    private static void NeverTwice(T t)
    {
        var world = new World { GameLeavesAlone = true };
        world.Run(1f, 0.55f);
        var wrong = 0;
        for (var k = 0; k < 10_000; k++)
        {
            world.Frame(0.55f);
            if (!Same(world.Own.Speed, 1f * 0.55f) || !Same(world.Partner.Speed, 0.9f * 0.55f))
                wrong++;
        }

        t.Check($"pace: a game that runs its function and leaves the speed as it finds it: the pace is applied once, not again each time ({wrong} of 10,000 frames off, x{world.Own.Speed:G6})",
            wrong == 0 && Same(world.Model.Own.Base, 1f));

        // And with a pace that moves: still never a value read back and multiplied.
        var moving = new World { GameLeavesAlone = true };
        var worst = 0f;
        for (var k = 0; k < 10_000; k++)
        {
            var speed = 0.85f + 0.45f * MathF.Sin(k * 0.013f);
            moving.Frame(speed);
            if (k > 60)
                worst = MathF.Max(worst, MathF.Abs(moving.Own.Speed - PaceModel.Clamp(speed)));
        }

        t.Check($"pace: the same with a pace that keeps moving: no error builds up (worst {worst:G3} after 10,000 frames)", worst == 0f);
        moving.Model.GiveBack(moving.Game);
        t.Check("pace: and the game's own speed goes back exactly", Same(moving.Own.Speed, 1f) && Same(moving.Partner.Speed, 0.9f));
    }

    // ---- a one-off emote ----

    private static void OneOff(T t)
    {
        foreach (var every in new[] { 1, 10, 0 })
        {
            var world = new World { Every = every };
            world.Run(1f, 0.4f);
            var paced = Same(world.Partner.Speed, 0.9f * 0.4f) && Same(world.Own.Speed, 0.4f);

            // The partner plays an emote that is over by itself.
            world.PartnerPaced = false;
            world.Run(PaceModel.EaseFor * 0.5f, 0.4f);
            var half = world.Partner.Speed;
            world.Run(PaceModel.EaseFor * 0.5f + 2f / 60f, 0.4f);
            var back = Same(world.Partner.Speed, 0.9f) && !world.Model.Partner.Holds;
            var writes = world.Partner.Writes;
            world.Run(1.5f, 0.4f);
            var alone = world.Partner.Writes == writes && Same(world.Partner.Speed, 0.9f);
            var ownKept = Same(world.Own.Speed, 0.4f);

            world.PartnerPaced = true;
            world.Run(PaceModel.EaseFor + 2f / 60f, 0.4f);
            var again = Same(world.Partner.Speed, 0.9f * 0.4f);
            t.Check($"pace, the game sets its speeds {Often(every)}: a one-off emote eases that character back to the game's own speed in {PaceModel.EaseFor} s (x{half:F3} half way), leaves it alone meanwhile, and eases it back to the pace after; the other keeps the pace",
                paced && half > 0.9f * 0.4f + 0.05f && half < 0.9f - 0.05f && back && alone && ownKept && again);
        }

        // Not looping at all, from the start: never written.
        var still = new World { PartnerPaced = false };
        still.Run(3f, 0.4f);
        t.Check("pace: a character that never loops is never written to", still.Partner.Writes == 0 && Same(still.Partner.Speed, 0.9f) && Same(still.Own.Speed, 0.4f));
    }

    // ---- the same at any frame rate ----

    private static void SameCurve(T t)
    {
        // The partner starts a one-off emote at 1 s and is back in the loop at 2 s; the pace is x0.4 throughout.
        // At every frame of each rate, what it plays at is on one curve of the time alone.
        static float Curve(float seconds)
        {
            var u = seconds < 1f ? Math.Clamp(seconds / PaceModel.EaseFor, 0f, 1f)
                : seconds < 2f ? Math.Clamp(1f - (seconds - 1f) / PaceModel.EaseFor, 0f, 1f)
                : Math.Clamp((seconds - 2f) / PaceModel.EaseFor, 0f, 1f);
            return 0.9f * PaceModel.FactorAt(0.4f, u);
        }

        var at = new Dictionary<int, List<float>>();
        foreach (var fps in new[] { 30, 60, 144 })
        {
            foreach (var every in new[] { 1, 10, 0 })
            {
                var world = new World { Fps = fps, Every = every };
                var worst = 0f;
                var marks = new List<float>();
                for (var k = 1; k <= 3 * fps; k++)
                {
                    // The frame that ends at k / fps seconds. The emote shows from the first frame after 1 s.
                    world.PartnerPaced = k <= fps || k > 2 * fps;
                    world.Frame(0.4f);
                    worst = MathF.Max(worst, MathF.Abs(world.Partner.Speed - Curve(k / (float)fps)));
                    if (k % (fps / 6) == 0 && every == 1)
                        marks.Add(world.Partner.Speed);
                }

                t.Check($"pace at {fps} fps, the game sets its speeds {Often(every)}: the speed follows one curve of time (worst {worst:G3} off it)", worst < 2e-4f);
                if (every == 1)
                    at[fps] = marks;
            }
        }

        var apart = 0f;
        for (var k = 0; k < at[30].Count; k++)
            apart = MathF.Max(apart, MathF.Max(MathF.Abs(at[30][k] - at[60][k]), MathF.Abs(at[60][k] - at[144][k])));
        t.Check($"pace: at the same moments, 30, 60 and 144 fps show the same speed (at most {apart:G3} apart over {at[30].Count} moments)", apart < 2e-4f);
    }

    // ---- nobody but the two ----

    private static void OnlyTheTwo(T t)
    {
        // The game's function runs for everybody; only the two are ever written.
        var world = new World();
        for (var k = 0; k < 600; k++)
            world.Frame(0.55f);
        t.Check($"pace: the game's function runs for a third character 600 times: never written, never even read ({world.Other.Writes} writes, {world.Other.Reads} reads)",
            world.Other.Writes == 0 && world.Other.Reads == 0);

        // The same place with somebody else in it now (the mark differs), with a speed of their own: not touched from the game's side.
        var partnerWrites = world.Partner.Writes;
        world.Partner.Speed = 1.2f;
        var stranger = world.Model.Game(World.PartnerAt, World.OtherMark, world.Game);
        t.Check("pace: a call for one of the two places with another character in it changes nothing", !stranger && Same(world.Partner.Speed, 1.2f) && world.Partner.Writes == partnerWrites);

        // The partner is another character now: the one before gets its own speed back at once and is left alone.
        world.PartnerAs = new PaceWho(World.OtherAt, 9, 300, World.OtherMark, true);
        world.Frame(0.55f);
        var writes = world.Partner.Writes;
        var restored = Same(world.Partner.Speed, 0.9f);
        world.Run(2f, 0.55f);
        t.Check("pace: with another partner, the one before has the game's own speed back within the frame and is not written again",
            restored && world.Partner.Writes == writes && Same(world.Partner.Speed, 0.9f) && Same(world.Other.Speed, 0.55f));

        // Nobody at all: both go back.
        world.OwnAs = PaceWho.Nobody;
        world.PartnerAs = PaceWho.Nobody;
        world.Frame(0.55f);
        t.Check("pace: with nobody handed in, everybody has the game's own speed back and nobody is tracked",
            Same(world.Own.Speed, 1f) && Same(world.Other.Speed, 1f) && !world.Model.Tracking);

        // The same character handed in twice: the second sits out.
        var twice = new World();
        twice.PartnerAs = new PaceWho(World.OwnAt, 0, 100, World.OwnMark, true);
        twice.Run(1f, 0.5f);
        t.Check("pace: the same character in both places is paced once, not twice", Same(twice.Own.Speed, 0.5f) && !twice.Model.Partner.Named && twice.Partner.Writes == 0);

        // A change of zone: forgotten, nothing written, whatever stands there.
        var zone = new World();
        zone.Run(1f, 0.4f);
        var before = zone.Game.Writes;
        zone.Model.Forget();
        zone.HookOnly();
        zone.Model.GiveBack(zone.Game);
        t.Check("pace: a change of zone forgets both without a single write, and nothing is given back after it either",
            zone.Game.Writes == before && !zone.Model.Tracking && Same(zone.Own.Speed, 0.4f));

        // The character is gone and somebody else is where it was: giving back writes nothing there.
        var gone = new World { Every = 0 };
        gone.Run(1f, 0.4f);
        gone.Partner.Mark = 0x0000_0007_2000_0000;
        gone.Own.There = false;
        before = gone.Game.Writes;
        gone.Model.GiveBack(gone.Game);
        t.Check("pace: a character that left, or whose place holds somebody else, is not written to when the speeds go back",
            gone.Game.Writes == before && Same(gone.Partner.Speed, 0.9f * 0.4f) && Same(gone.Own.Speed, 0.4f));
    }

    // ---- other tools ----

    private static void OtherTools(T t)
    {
        foreach (var every in new[] { 1, 10, 0 })
        {
            foreach (var toolLast in new[] { true, false })
            {
                // Another tool freezes the user's animation: a speed of 0. It hooks the same function of the game and
                // puts its 0 back after each time the game sets the speed; its hook runs after Entwine's, or before
                // it (then Entwine finds the 0 as if the game had set it). Where the game never runs the function,
                // the tool has written its 0 once, past everything.
                var world = new World { Every = every };
                world.Run(1f, 0.55f);
                world.Own.Speed = 0f;
                if (toolLast)
                    world.AfterHook = () => world.Own.Speed = 0f;
                else
                    world.OwnGame = 0f;

                var kept = true;
                var ownWrites = world.Own.Writes;
                for (var k = 0; k < 600; k++)
                {
                    world.Frame(0.55f);
                    kept &= world.Own.Speed == 0f && world.OwnShown == 0f;
                }

                // Entwine's hook may write its paced value before the tool's hook puts the 0 back; past that, never.
                var wrote = world.Own.Writes - ownWrites;
                var partnerPaced = Same(world.Partner.Speed, 0.9f * 0.55f);
                var calm = !world.Model.Contested && !world.Model.Fault;

                // The tool lets go: the game's own speed is back, and with it the pace.
                world.AfterHook = null;
                world.OwnGame = 1f;
                if (every == 0)
                    world.Own.Speed = 1f;
                world.Run(0.5f, 0.55f);
                var pacedAgain = Same(world.Own.Speed, 0.55f);
                world.Model.GiveBack(world.Game);
                t.Check($"pace, the game sets its speeds {Often(every)}, another tool's hook runs {(toolLast ? "after" : "before")} Entwine's: a speed of 0 it sets stays 0 on every frame for 10 s, the partner keeps the pace, and it is no contest; when the tool lets go the pace is back, and the game's own speed in the end",
                    kept && partnerPaced && calm && pacedAgain && Same(world.Own.Speed, 1f) && Same(world.Partner.Speed, 0.9f) && (toolLast && every > 0 || wrote == 0));
            }
        }

        // Another tool sets its own speed once; the pace goes on top of it, and its value is what stays at the end.
        var tool = new World { Every = 0 };
        tool.Run(1f, 0.5f);
        tool.Own.Speed = 0.8f;
        tool.Frame(0.5f);
        var onTop = Same(tool.Own.Speed, 0.8f * 0.5f);
        tool.Own.Speed = -1f;
        tool.Frame(0.5f);
        var backwards = Same(tool.Own.Speed, -1f * 0.5f);
        tool.Model.GiveBack(tool.Game);
        t.Check("pace: a speed another tool sets is taken as it is and paced from there (also one that plays backwards), and is what stays in the end",
            onTop && backwards && Same(tool.Own.Speed, -1f));

        // Somebody writes between Entwine's last write and the give-back: theirs stays.
        var late = new World { Every = 0 };
        late.Run(1f, 0.5f);
        late.Own.Speed = 0.33f;
        var count = late.Own.Writes;
        late.Model.GiveBack(late.Game);
        t.Check("pace: what somebody else wrote last is not written over when the speeds go back", Same(late.Own.Speed, 0.33f) && late.Own.Writes == count && Same(late.Partner.Speed, 0.9f));
    }

    // ---- limits ----

    private static void Limits(T t)
    {
        var world = new World { Every = 0 };
        world.Run(1f, 5f);
        var most = Same(world.Own.Speed, PaceModel.Most);
        world.Run(1f, 0.01f);
        var least = Same(world.Own.Speed, PaceModel.Least);
        world.Run(1f, float.NaN);
        var none = Same(world.Own.Speed, 1f);
        world.Run(1f, float.PositiveInfinity);
        t.Check($"pace: never below x{PaceModel.Least} or above x{PaceModel.Most} of the game's own speed, and no number at all is the game's own speed",
            most && least && none && Same(world.Own.Speed, 1f));

        // A pace of exactly 1 (as intimate mode begins): not one write.
        var plain = new World();
        plain.Run(5f, 1f);
        plain.Model.GiveBack(plain.Game);
        t.Check($"pace: at the pace intimate mode begins with (x1), nothing is ever written ({plain.Game.Writes} writes in 300 frames)", plain.Game.Writes == 0);

        // A speed that is none: everything stops, for good, and nothing more is written.
        foreach (var bad in new[] { 4.5f, -4.01f, float.NaN, float.PositiveInfinity })
        {
            var broken = new World { Every = 0 };
            broken.Run(1f, 0.5f);
            broken.Partner.Speed = bad;
            var writes = broken.Game.Writes;
            broken.Frame(0.5f);
            var stopped = broken.Model.Fault && broken.Game.Writes == writes;
            broken.Run(1f, 0.5f);
            broken.HookOnly();
            var quiet = broken.Game.Writes == writes;

            // Whoever hosts it gives back what can be given back: the user's own speed, not the one that made no sense.
            broken.Model.GiveBack(broken.Game);
            t.Check($"pace: a speed of {(float.IsInfinity(bad) ? "infinity" : bad.ToString("G4"))} read from the game switches the whole part off without a write, for good; the other character gets its own speed back",
                stopped && quiet && Same(broken.Own.Speed, 1f) && (float.IsNaN(bad) ? float.IsNaN(broken.Partner.Speed) : broken.Partner.Speed == bad) && broken.Model.Fault);
        }

        var edge = new World { Every = 0 };
        edge.Own.Speed = 4f;
        edge.Partner.Speed = -4f;
        edge.Run(1f, 0.5f);
        t.Check("pace: 4 and -4 are still speeds", !edge.Model.Fault && Same(edge.Own.Speed, 2f) && Same(edge.Partner.Speed, -2f));

        // The fastest pace on the fastest speed there can be: what Entwine wrote itself is never taken for a broken game.
        foreach (var (every, leaves) in new[] { (1, false), (1, true), (0, false) })
        {
            var top = new World { Every = every, GameLeavesAlone = leaves, OwnGame = 4f, PartnerGame = -4f };
            (top.Own.Speed, top.Partner.Speed) = (4f, -4f);
            top.Run(5f, 1.7f);
            var held = !top.Model.Fault && !top.Model.Contested && Same(top.Own.Speed, 4f * 1.7f) && Same(top.Partner.Speed, -4f * 1.7f);
            top.Model.GiveBack(top.Game);
            t.Check($"pace, the game sets its speeds {Often(every)}{(leaves ? " and leaves them as it finds them" : string.Empty)}: the fastest pace on a speed of 4 is written and read back for 5 s without it counting as a broken game, and 4 goes back",
                held && Same(top.Own.Speed, 4f) && Same(top.Partner.Speed, -4f));
        }

        // From the game's side as well.
        var hooked = new World { Every = 0 };
        hooked.Run(1f, 0.5f);
        hooked.Own.Speed = 17f;
        var before = hooked.Game.Writes;
        hooked.Model.Game(World.OwnAt, World.OwnMark, hooked.Game);
        t.Check("pace: the same when the game's own function leaves a speed that is none", hooked.Model.Fault && hooked.Game.Writes == before);

        // A frame that takes no time, or no sensible time, changes nothing by itself.
        var odd = new World { Every = 0 };
        odd.Run(1f, 0.5f);
        odd.Model.Frame(new PaceWho(World.OwnAt, 0, 100, World.OwnMark, false), new PaceWho(World.PartnerAt, 5, 200, World.PartnerMark, true), 0.5f, 0f, odd.Game);
        odd.Model.Frame(new PaceWho(World.OwnAt, 0, 100, World.OwnMark, false), new PaceWho(World.PartnerAt, 5, 200, World.PartnerMark, true), 0.5f, float.NaN, odd.Game);
        t.Check("pace: a frame of no length changes nothing", Same(odd.Own.Speed, 0.5f) && !odd.Model.Fault);
    }

    // ---- not drawn, and the copy in GPose ----

    private static void ComingAndGoing(T t)
    {
        // Not drawn for half a second (a redraw): nothing is read or written meanwhile, and the pace is there again after.
        var world = new World { Every = 0 };
        world.Run(1f, 0.5f);
        var (reads, writes) = (world.Partner.Reads, world.Partner.Writes);
        world.PartnerAs = new PaceWho(0, 5, 200, 0, true);
        world.Run(0.5f, 0.5f);
        world.Model.Game(World.PartnerAt, World.PartnerMark, world.Game);
        var untouched = world.Partner.Reads == reads && world.Partner.Writes == writes;

        // The game set its own speed while it was away.
        world.Partner.Speed = 0.9f;
        world.PartnerAs = null;
        world.Frame(0.5f);
        t.Check("pace: a character that is not drawn is neither read nor written, also from the game's side; drawn again, it has the pace back within the frame",
            untouched && Same(world.Partner.Speed, 0.9f * 0.5f));

        // GPose: another piece of memory stands for the user. The one before gets its own speed back; the copy starts from its own.
        const nint copyAt = 0x1100;
        const ulong copyMark = 0x0000_00C9_E000_0000;
        var copy = world.Game.Add(copyAt, copyMark, 0.75f);
        world.OwnAs = new PaceWho(copyAt, 0, 100, copyMark, true);
        world.Frame(0.5f);
        var swapped = Same(world.Own.Speed, 1f) && Same(copy.Speed, 0.75f * 0.5f);
        var ownWrites = world.Own.Writes;
        world.Run(1f, 0.5f);
        world.OwnAs = null;
        world.Frame(0.5f);
        t.Check("pace: in GPose the copy is paced from its own speed and the character itself has its own back; leaving GPose, the other way round, and neither is written while the other stands for the user",
            swapped && world.Own.Writes == ownWrites + 1 && Same(world.Own.Speed, 0.5f) && Same(copy.Speed, 0.75f));

        // Intimate mode fades out: the pace is back at 1 before the speeds are given back, so nothing jumps.
        var fade = new World();
        fade.Run(1f, 0.4f);
        var last = fade.Own.Speed;
        var jump = 0f;
        for (var k = 0; k <= 60; k++)
        {
            fade.Frame(0.4f + 0.6f * DeformMath.SmoothStep(0f, 60f, k));
            jump = MathF.Max(jump, MathF.Abs(fade.Own.Speed - last));
            last = fade.Own.Speed;
        }

        fade.GameSets();
        var beforeBack = fade.Own.Speed;
        fade.Model.GiveBack(fade.Game);
        t.Check($"pace: as intimate mode fades the speed comes back smoothly (largest step x{jump:F3} a frame) and giving back changes nothing more",
            jump < 0.02f && Same(beforeBack, 1f) && Same(fade.Own.Speed, 1f) && Same(fade.Partner.Speed, 0.9f));
    }

    // ---- when it does not hold ----

    private static void Contest(T t)
    {
        foreach (var fps in new[] { 30, 144 })
        {
            // Something sets the user's speed again every frame, past the hook: what Entwine writes is gone by the next frame.
            var world = new World { Every = 0, Fps = fps };
            world.Run(1f, 0.5f);
            var frames = 0;
            while (!world.Model.Contested && frames < 20 * fps)
            {
                world.Own.Speed = 1f;
                world.Frame(0.5f);
                frames++;
            }

            var seconds = frames / (float)fps;
            var writes = world.Game.Writes;
            world.Own.Speed = 1f;
            world.Run(1f, 0.5f);
            world.HookOnly();
            var quiet = world.Game.Writes == writes && Same(world.Partner.Speed, 0.9f * 0.5f);
            world.Model.GiveBack(world.Game);
            var back = Same(world.Own.Speed, 1f) && Same(world.Partner.Speed, 0.9f);
            world.Model.Forget();
            t.Check($"pace at {fps} fps: a speed that something else sets again every frame counts as not holding after {seconds:F2} s ({frames} frames); nothing is written after, the partner gets its own speed back, and after that it may be tried again",
                world.Model.Tracking == false && frames >= PaceModel.ContestFrames && seconds >= PaceModel.ContestFor - 1e-3f && seconds < PaceModel.ContestFor + 0.1f && quiet && back && !world.Model.Contested);
        }

        // Once in a while is no contest: the game's own value changed, and that is followed.
        var now = new World { Every = 0 };
        now.Run(1f, 0.5f);
        for (var k = 0; k < 2000; k++)
        {
            if (k % 3 == 0)
                now.Own.Speed = 1f;
            now.Frame(0.5f);
        }

        t.Check("pace: a speed set by something else every third frame is followed each time and never counts as not holding", !now.Model.Contested && Same(now.Own.Speed, 0.5f));

        // And where the game's function is seen, its setting the speed every frame is no contest at all.
        var seen = new World { Every = 1 };
        seen.Run(60f, 0.5f);
        t.Check($"pace: the game setting its speeds through its function every frame for a minute is no contest ({seen.Model.Unseen} values of unknown origin in {seen.Model.Frames} frames, the function seen {seen.Model.GameCalls} times)",
            !seen.Model.Contested && seen.Model.Unseen == 0 && seen.Model.GameCalls == 2 * (seen.Model.Frames - 1));

        // At the game's own speed there is nothing to hold.
        var even = new World { Every = 0 };
        even.Run(1f, 1f);
        for (var k = 0; k < 600; k++)
        {
            even.Own.Speed = 1f + (k % 2) * 0.1f;
            even.Frame(1f);
        }

        t.Check("pace: at x1 nothing is contested, whoever writes", !even.Model.Contested);
    }
}
