using System;
using Entwine.Deform;
using Entwine.Intimate;

namespace Entwine.Tests;

/// <summary> Sync for a round of two others: the loop of the one who follows is put where the other's is, on the screen of whoever watches. </summary>
internal static partial class LoopSyncTests
{
    private static void Watched(T t)
    {
        const long Second = 1_000_000;
        var lines = 0;

        // Two loops made for each other, apart: the follower is put at the leader's point at once, the leader is only read.
        {
            var game = new Game();
            var (leads, follows) = (game.Add(0x7100, 1.0f), game.Add(0x7200, 2.6f));
            var sync = new WatchedSync(_ => lines++);
            var wrote = sync.Step(game, Target(leads, 3), Target(follows, 4), "the one", "the other", true, 10 * Second);
            t.Check($"watched Sync: two loops made for each other and apart: the follower is put where the leader is at once ({Apart(leads, follows) * 1000f:F0} ms apart after, {follows.Writes} and {leads.Writes} writes, {lines} line)",
                wrote && sync.InStep && Apart(leads, follows) < 1e-3f && follows.Writes == 1 && leads.Writes == 0 && lines == 1 && sync.Count == 1);

            // In step it leaves both alone.
            var again = false;
            for (var i = 1; i <= 120; i++)
            {
                game.Step(1f / 60f);
                again |= sync.Step(game, Target(leads, 3), Target(follows, 4), "the one", "the other", true, 10 * Second + i * Second / 60);
            }

            t.Check($"watched Sync: in step, nothing is written for two seconds ({follows.Writes} and {leads.Writes} writes)", !again && sync.InStep && follows.Writes == 1 && leads.Writes == 0);

            // Come apart by themselves: put back, and not again within a second and a half of that.
            var now = 13 * Second;
            follows.Main.Time = LoopMath.Wrap(follows.Main.Time + 0.5f, follows.Main.End);
            var back = sync.Step(game, Target(leads, 3), Target(follows, 4), "the one", "the other", true, now);
            follows.Main.Time = LoopMath.Wrap(follows.Main.Time + 0.5f, follows.Main.End);
            var soon = sync.Step(game, Target(leads, 3), Target(follows, 4), "the one", "the other", true, now + Second / 10);
            var later = sync.Step(game, Target(leads, 3), Target(follows, 4), "the one", "the other", true, now + 2 * Second);
            t.Check($"watched Sync: come apart by themselves they are put back ({back}); apart again 0.1 s later they are left ({soon}), and put back once a second and a half have passed ({later}, {Apart(leads, follows) * 1000f:F0} ms apart)",
                back && !soon && later && Apart(leads, follows) < 1e-3f && follows.Writes == 3 && leads.Writes == 0);

            // The leader plays the loop anew: the follower is with it again a quarter of a second after the last time, not sooner.
            now += 2 * Second;
            leads.Controls[0] = NewControl(0f);
            var early = sync.Step(game, Target(leads, 3), Target(follows, 4), "the one", "the other", true, now + Second / 10);
            var anew = sync.Step(game, Target(leads, 3), Target(follows, 4), "the one", "the other", true, now + Second / 2);
            t.Check($"watched Sync: the leader plays it anew 0.1 s after the last time: left ({early}); half a second after, the follower is put there ({anew}, {Apart(leads, follows) * 1000f:F0} ms apart)",
                !early && anew && Apart(leads, follows) < 1e-3f && leads.Writes == 0);
        }

        // During the climax nothing is put anywhere; after it, it is.
        {
            var game = new Game();
            var (leads, follows) = (game.Add(0x7300, 0.4f), game.Add(0x7400, 3.0f));
            var sync = new WatchedSync(_ => { });
            var during = sync.Step(game, Target(leads, 3), Target(follows, 4), "the one", "the other", false, 10 * Second);
            var after = sync.Step(game, Target(leads, 3), Target(follows, 4), "the one", "the other", true, 11 * Second);
            t.Check($"watched Sync: during the climax nothing is written ({during}), after it the follower is put there ({after})", !during && after && follows.Writes == 1 && leads.Writes == 0);
        }

        // Loops of different lengths are not made for each other: left as they are.
        {
            var game = new Game();
            var (leads, follows) = (game.Add(0x7500, 1.0f, 4.0f), game.Add(0x7600, 2.6f, 4.5f));
            var sync = new WatchedSync(_ => { });
            var wrote = false;
            for (var i = 0; i < 240; i++)
            {
                game.Step(1f / 60f);
                wrote |= sync.Step(game, Target(leads, 3), Target(follows, 4), "the one", "the other", true, 10 * Second + i * Second / 60);
            }

            t.Check($"watched Sync: loops of 4.0 and 4.5 s are left as they are for four seconds ({follows.Writes} and {leads.Writes} writes)", !wrote && !sync.InStep && follows.Writes + leads.Writes == 0);
        }

        // A body that is not drawn, the same body twice, a game that cannot be reached: nothing.
        {
            var game = new Game();
            var (leads, follows) = (game.Add(0x7700, 1.0f), game.Add(0x7800, 2.6f));
            var sync = new WatchedSync(_ => { });
            var same = sync.Step(game, Target(leads, 3), Target(leads, 3), "the one", "the one", true, 10 * Second);
            follows.Drawn = false;
            var gone = sync.Step(game, Target(leads, 3), Target(follows, 4), "the one", "the other", true, 11 * Second);
            follows.Drawn = true;
            game.Working = false;
            var off = sync.Step(game, Target(leads, 3), Target(follows, 4), "the one", "the other", true, 12 * Second);
            t.Check($"watched Sync: the same body twice, one that is not drawn and a game that cannot be read: nothing is written ({same}, {gone}, {off})", !same && !gone && !off && follows.Writes + leads.Writes == 0);
        }

        // On the wire: the word for it is one bit of the round record's flags, and a flag nobody writes makes the record no record.
        {
            Span<byte> record = stackalloc byte[IntimateWire.Bytes];
            var flow = new IntimateShared { Step = 2, Rev = 7 };
            RoundWire.Write(record, IntimateWire.Says.On, flow, RoundWire.Has.Gives | RoundWire.Has.InStep | RoundWire.Has.Thrusts, 0x01020304);
            var read = RoundWire.TryRead(record, out var says, out var heard, out var has, out var with);
            record[8] = 64;
            var rests = RoundWire.TryRead(record, out _, out _, out var held, out _) && held == RoundWire.Has.Rests;
            record[9] = 2;
            var refused = !RoundWire.TryRead(record, out _, out _, out _, out _);
            record[9] = RoundWire.Version;
            record[8] = (byte)RoundWire.Has.All;
            var all = RoundWire.TryRead(record, out _, out _, out var every, out _);
            t.Check($"the round record: in step, the final thrust and who gives read back as written ({has}, with {with:X8}, step {heard.Step}), that they rest after the climax is one flag of its own ({rests}), every flag at once is read ({every}), and a record of a later version is refused ({refused})",
                read && says == IntimateWire.Says.On && has == (RoundWire.Has.Gives | RoundWire.Has.InStep | RoundWire.Has.Thrusts) && with == 0x01020304 && heard is { Step: 2, Rev: 7 }
                && all && every == RoundWire.Has.All && rests && refused);

            RoundWire.Write(record, IntimateWire.Says.On, flow, RoundWire.Has.Alone, 0);
            var alone = RoundWire.TryRead(record, out _, out _, out var lone, out var nobody);
            t.Check($"the round record: a round alone names nobody ({lone}, with {nobody})", alone && lone == RoundWire.Has.Alone && nobody == 0);
        }
    }
}
