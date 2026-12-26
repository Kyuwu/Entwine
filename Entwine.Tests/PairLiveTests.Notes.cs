using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Security.Cryptography;
using Entwine.Cum;
using Entwine.Deform;
using Entwine.Pairing;

namespace Entwine.Tests;

/// <summary> What is remembered of each pair's boxes for "What pairs get" (Settings, Help and fixes, Developer tools): it says what was in them, and changes nothing about them. </summary>
internal static partial class PairLiveTests
{
    private static void Notes(T t)
    {
        NotesSayWhatIsIn(t);
        NotesOfWhatIsLeft(t);
        NotesOfTheClock(t);
        NotesOfTheSetupBox(t);
    }

    /// <summary> What an opened box has in it, read off its bytes. </summary>
    private static BoxNote InBox(byte[] plain, byte[] secret)
    {
        BoxParts had = 0, held = 0;
        for (var i = 0; i < plain[16]; i++)
        {
            var record = plain.AsSpan(17 + i * 30, 30);
            switch (record[4])
            {
                case IntimateWire.Kind when IntimateWire.TryRead(record, out var says, out var flow, out _):
                    had |= (says & IntimateWire.Says.On) != 0 ? BoxParts.Intimate : 0;
                    had |= flow is { SyncNumber: not 0, SyncAgo: <= ToolsWire.PressFresh } ? BoxParts.Sync : 0;
                    break;
                case LineUpWire.Kind when LineUpWire.TryRead(record, out var line):
                    had |= line.On ? BoxParts.Adjust : 0;
                    break;
                case ToolsWire.PressKind:
                    had |= BoxParts.Sync;
                    break;
                case CumWire.Kind:
                    had |= BoxParts.Cum;
                    break;
                case ThingWire.Kind:
                    had |= BoxParts.OnThings;
                    break;
                case AnimWire.Kind when AnimWire.TryRead(record, 0, out var anim):
                    had |= anim is { Plays: not 0 } or { Asks: not 0 } ? BoxParts.Anim : 0;
                    break;
                default:
                    var tag = BinaryPrimitives.ReadUInt32LittleEndian(record[6..]);
                    var part = tag == 0 ? BoxParts.OnReader : tag == PairCrypto.TargetTag(secret, Aria) ? BoxParts.OnSelf : BoxParts.OnOthers;
                    had |= part;
                    held |= (record[4] & ~PairLive.FootKind) == (byte)ActKind.Hold ? part : 0;
                    break;
            }
        }

        return new BoxNote(had, held);
    }

    /// <summary> An evening with everything there is, box by box as the two pairs could open them: Aria tells Mira and Brio. The same numbers each time, so two evenings can be laid side by side.
    /// <paramref name="each"/>: around every write; <paramref name="after"/>: with each new box, its pair and that pair's secret. </summary>
    private static List<byte[]> Evening(Action<PairLive>? each = null, Action<Scene, string, byte[], byte[]>? after = null)
    {
        var scene = new Scene();
        void Set(string field, object value) => typeof(PairLive).GetField(field, BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(scene.A, value);
        Set("session", 77ul);
        Set("nextThingSerial", 500u);

        // Who a box means is a hash with the pair's secret: the same two each time.
        for (byte i = 0; i < 32; i++)
            (scene.AriaMira[i], scene.AriaBrio[i], scene.MiraBrio[i]) = (i, (byte)(i + 40), (byte)(i + 80));
        scene.A.Update(Aria, scene.DeviceA, [], [], Everyone);
        scene.Meet();

        var boxes = new List<byte[]>();
        void Lives(double milliseconds, Action? meanwhile = null)
        {
            for (var passed = 0.0; passed < milliseconds; passed += 50)
            {
                scene.Clock.Pass(50);
                meanwhile?.Invoke();
                each?.Invoke(scene.A);
                scene.Round();
                each?.Invoke(scene.A);
                foreach (var (pair, secret) in new[] { (Mira, scene.AriaMira), (Brio, scene.AriaBrio) })
                {
                    var address = PairCrypto.LiveAddress(secret, Aria);
                    if (scene.Box.Peek(MailKind.Live, address) is not { } blob || !PairCrypto.TryOpenLive(secret, Aria, address, blob, out var plain) || boxes.Any(plain.SequenceEqual))
                        continue;

                    boxes.Add(plain);
                    after?.Invoke(scene, pair, secret, plain);
                }
            }
        }

        var foot = new ThingSaid(ThingWire.LimbOf(true, true), 0, new Vector3(0.1f, 0f, 0.2f), Vector3.UnitY, Vector3.UnitX);
        scene.A.Did(Pet(1, Mira));
        Lives(300);
        scene.A.Did(Hold(2, Mira));
        scene.A.Did(Hold(3, Aria) with { Right = true });
        scene.A.HoldOnThing(4, foot);
        Lives(700, () => scene.A.HoldOnThing(4, foot));
        scene.A.SayPress(Brio, 4, 0);
        scene.A.SayIntimate(Mira, IntimateWire.Says.On, new IntimateShared(3, 4, false, 0), news: true);
        scene.A.SayPress(Mira, 9, 20);
        Lives(1200, () => scene.A.HoldOn(2, false, new Vector2(0.01f, 0.02f), new Vector3(0.001f, 0f, 0f)));
        scene.A.SayIntimate(Mira, IntimateWire.Says.On, new IntimateShared(4, 5, true, 4000, true), news: true);
        scene.A.SayCum(new CumNews(5, 0, 33, CumWhat.ClimaxSeed, 1));
        scene.A.SayLineUp(Mira, new LineUpShared(7, true, new LineUpOffset(3f, 0.2f, 0f, 20f), true), news: true);
        for (var i = 0; i < 9; i++)
            scene.A.Did(Pet(10 + i, i % 2 == 0 ? Mira : Brio));
        Lives(900);
        scene.A.SayAnim(Mira, new AnimShared(12, 0, 0, 0, 12, AnimReply.None, 1, true, false, new AnimBeat(scene.Clock.Now, 1.5, 1.2f)), news: true);
        scene.A.LetGo(2, false);
        Lives(1500);
        scene.A.SayAnim(Mira, null, news: true);
        scene.A.SayIntimate(Mira, IntimateWire.Says.None, new IntimateShared(5, 3, false, 0), news: true);
        scene.A.SayLineUp(Mira, new LineUpShared(8, false, default, true), news: true);
        scene.A.LetGo(3, true);
        Lives(2500);
        return boxes;
    }

    private static void NotesSayWhatIsIn(T t)
    {
        var (written, read, wrong) = (0, 0, new List<string>());
        BoxParts everything = 0;
        var watched = Evening(null, (scene, pair, secret, plain) =>
        {
            // What was just written, as whoever wrote it and whoever read it has it noted.
            var inside = InBox(plain, secret);
            everything |= inside.In;
            scene.A.Look(pair, out var mine);
            (pair == Mira ? scene.M : scene.B).Look(Aria, out var theirs);
            var note = mine.To.Newest;
            written += note.In == inside.In && note.Held == inside.Held ? 1 : 0;

            // A pet and a press of Sync stay in the boxes for a while: whoever reads them has them noted from the first one, and not again.
            var (once, got) = (inside.In & (BoxParts.Hands | BoxParts.Sync) & ~inside.Held, theirs.From.Newest);
            var same = (got.In & ~once) == (inside.In & ~once) && got.Held == inside.Held
                       && Enum.GetValues<BoxParts>().Where(part => part is not (0 or BoxParts.Hands) && (once & part) != 0).All(part => scene.Clock.Now - theirs.From.When(part) <= ToolsWire.PressFresh);
            read += same ? 1 : 0;
            if (note.In != inside.In || !same)
                wrong.Add($"{pair}: {inside} against {note} and {got}");
        });
        t.Check($"notes: of every box of an evening ({watched.Count}) it is noted what is in it, by whoever wrote it and whoever read it ({written}, {read}{(wrong.Count > 0 ? $"; {wrong[0]}" : string.Empty)}), and there was one with each thing there is ({everything})",
            watched.Count > 15 && written == watched.Count && read == watched.Count && everything == (BoxParts)511);

        var looks = 0;
        var looked = Evening(live =>
        {
            looks += live.Look(Mira, out _) && live.Look(Brio, out _) && !live.Look("Nobody@1", out _) ? 1 : 0;
        });
        t.Check($"notes: looked at before and after every write ({looks} times), the boxes are byte for byte the ones nobody looked at", looks > 100 && looked.Count == watched.Count && looked.Zip(watched).All(two => two.First.SequenceEqual(two.Second)));
    }

    private static void NotesOfWhatIsLeft(T t)
    {
        var scene = new Scene();
        scene.A.SayIntimate(Mira, IntimateWire.Says.On, new IntimateShared(3, 4, false, 0), news: true);
        scene.A.SayLineUp(Mira, new LineUpShared(7, true, new LineUpOffset(3f, 0f, 0f, 0f), true), news: true);
        scene.A.SayCum(new CumNews(5, 0, 33, CumWhat.Shot, 1));
        foreach (var right in new[] { true, false })
        {
            scene.A.Did(Hold(right ? 1 : 2, Mira) with { Right = right });
            scene.A.HoldOnThing(right ? 3 : 4, new ThingSaid(ThingWire.LimbOf(right, true), 0, new Vector3(0.1f, 0f, 0.2f), Vector3.UnitY, Vector3.UnitX));
        }

        scene.A.Did(Pet(5, Brio));
        for (var i = 0; i < 4; i++)
            scene.A.Did(Pet(6 + i, Mira));
        scene.Clock.Pass(30);
        scene.Round();
        scene.A.Look(Mira, out var full);
        scene.A.Look(Brio, out var other);
        t.Check($"notes: with more than fits, the pet that gave way is noted as left out, for the pair whose box was full only ({full.To.Newest}; {other.To.Newest})",
            full.To.Newest.Left == BoxParts.OnOthers && (full.To.Newest.In & BoxParts.OnReader) != 0 && other.To.Newest.Left == 0);

        var late = new Scene();
        late.A.Did(Pet(1, Mira));
        late.A.WriteAsync(default).Wait();
        late.Clock.Pass(1000);
        late.Hear(late.M);
        late.M.Look(Aria, out var tooOld);
        t.Check("notes: a pet that took too long is noted as not taken up, and why", tooOld.From.Newest is { In: 0, Left: BoxParts.OnReader, Why: BoxWhy.TooOld } && tooOld.From.When(BoxParts.OnReader) == BoxNotes.Never);
        late.Clock.Pass(3000);
        late.A.Did(Hold(2, Aria));
        late.Run(500);
        late.M.Look(Aria, out var after);
        t.Check($"notes: that is still known when the next box has something else in it ({after.From.Newest})",
            after.From.Newest is { In: BoxParts.OnSelf, Left: 0 } && after.From.Late == BoxParts.OnReader && after.From.LateAt == tooOld.From.LateAt && tooOld.From.LateAt == tooOld.From.At);

        var away = new Scene();
        away.M.Update(Mira, away.DeviceM, [Link(Aria, away.AriaMira)], [Link(Aria, away.AriaMira)], [Aria, Mira]);
        away.A.Did(Hold(1, Brio));
        away.Clock.Pass(30);
        away.Round();
        away.M.Look(Aria, out var unseen);
        away.B.Look(Aria, out var seen);
        t.Check("notes: a hold on somebody who is not in sight there is noted as such, and as a hold on them by the one who is held",
            unseen.From.Newest is { In: 0, Left: BoxParts.OnOthers, Why: BoxWhy.NotInSight } && seen.From.Newest is { In: BoxParts.OnReader, Held: BoxParts.OnReader, Left: 0 });

        var stuck = new Scene();
        stuck.A.Did(Hold(1, Mira) with { Adult = true });
        stuck.Clock.Pass(30);
        stuck.Round();
        stuck.A.Look(Mira, out var before);
        stuck.Box.Reachable = false;
        stuck.A.LetGo(1, false);
        stuck.Run(1000);
        stuck.A.Look(Mira, out var during);
        stuck.Box.Reachable = true;
        stuck.Run(7000);
        stuck.A.Look(Mira, out var since);
        t.Check("notes: a box the mailbox did not take changes nothing of what they have, and says it failed, until one gets there",
            !before.Failed && before.To.Has(BoxParts.OnReader) && before.On == BoxParts.OnReader && before.To.Adult == BoxParts.OnReader && during.Failed && during.On == 0 && during.To.Has(BoxParts.OnReader) && during.To.At == before.To.At
            && !since.Failed && !since.To.Has(BoxParts.OnReader) && since.To.At > before.To.At && since.To.When(BoxParts.OnReader) == before.To.When(BoxParts.OnReader));
    }

    private static void NotesOfTheClock(T t)
    {
        var scene = new Scene();
        scene.A = new PairLive(scene.Box, scene.Clock.Read, () => scene.Clock.Now + 70_000);
        scene.Meet();
        scene.A.Did(Hold(1, Mira));
        scene.Clock.Pass(30);
        var (mira, _) = scene.Round();
        scene.M.Look(Aria, out var apart);
        scene.A = new PairLive(scene.Box, scene.Clock.Read, scene.Clock.Read);
        scene.Meet();
        scene.A.Did(Hold(1, Mira));
        scene.Run(3000);
        scene.M.Look(Aria, out var together);
        t.Check("notes: a pair whose clock is over a minute off is heard of nothing, and that is noted; with it put right it is gone",
            mira.Count == 0 && apart.ClocksApart && apart.From.At == BoxNotes.Never && !together.ClocksApart && together.From.Has(BoxParts.OnReader));
    }

    /// <summary> The setup's box, which lies there for weeks: how long ago its pair wrote it, not how long ago it was read. </summary>
    private static void NotesOfTheSetupBox(T t)
    {
        var (clock, box, secret) = (new Clock(), new MemoryMailbox(), RandomNumberGenerator.GetBytes(32));
        var (aria, mira) = (new PairSync(box, clock.Read, clock.Read), new PairSync(box, clock.Read, clock.Read));
        var (deviceA, deviceM) = (RandomNumberGenerator.GetBytes(32), RandomNumberGenerator.GetBytes(32));
        void Round(string code, bool heard)
        {
            aria.Update(Aria, code, [Link(Mira, secret)], deviceA, [Mira]);
            aria.StepAsync(default).Wait();
            mira.Update(Mira, "hers", [Link(Aria, secret)], deviceM, heard ? [Aria] : []);
            mira.StepAsync(default).Wait();
        }

        var never = aria.StandingOf(Mira);
        Round("one", heard: false);
        clock.Pass(2000);
        Round("one", heard: false);
        var sent = aria.StandingOf(Mira);
        clock.Pass(600_000);
        Round("one", heard: true);
        clock.Pass(3000);
        Round("one", heard: true);
        var (read, still) = (mira.StandingOf(Aria), aria.StandingOf(Mira));
        aria.Update(Aria, "two", [Link(Mira, secret)], deviceA, [Mira]);
        var changed = aria.StandingOf(Mira);
        t.Check($"notes: a setup that went is said to have, until it is another one ({sent.Went}, {still.Went}, {changed.Went}); whoever reads it 10 minutes later is told how old it is ({read.SaidAgo} ms)",
            never == BoxStanding.Nothing && sent.Went && still.Went && still.SentAt == sent.SentAt && !changed.Went && read.Said == "one" && read.SaidAgo is > 600_000 and < 606_000);
    }
}
