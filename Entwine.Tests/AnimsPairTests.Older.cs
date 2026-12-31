using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Entwine.Anims;
using Entwine.Deform;
using Entwine.Pairing;

namespace Entwine.Tests;

/// <summary> A pair whose Entwine is from before this, both ways; and how the record goes along in a live box with everything else that is in it. </summary>
internal static partial class AnimsPairTests
{
    private static void Older(T t)
    {
        OlderSetup(t);
        WithTheRest(t);
        ComesInSight(t);
        Sizes(t);
    }

    /// <summary> What a setup box holds for Entwine 1.8: its SealedContent as it stood, copied line for line. </summary>
    private sealed class Sealed18
    {
        public int V { get; set; }
        public long T { get; set; }
        public string? From { get; set; }
        public string? Setup { get; set; }
        public int K { get; set; }
    }

    /// <summary> What is behind the lock of a setup box. </summary>
    private static byte[] Plain(byte[] secret, string sender, string address, byte[] blob)
    {
        var plain = new byte[blob.Length - 29];
        using var aes = new AesGcm(HKDF.DeriveKey(HashAlgorithmName.SHA256, secret, 32, Encoding.UTF8.GetBytes("entwine/boxkey/v1"), Encoding.UTF8.GetBytes(sender)), 16);
        aes.Decrypt(blob.AsSpan(1, 12), blob.AsSpan(13, plain.Length), blob.AsSpan(blob.Length - 16), plain, Encoding.UTF8.GetBytes(address));
        return plain;
    }

    private static void OlderSetup(T t)
    {
        var (box, secret, now) = (new MemoryMailbox(), RandomNumberGenerator.GetBytes(32), 1_800_000_000_000L);
        PairSync Side(ToolsWire.Knows knows) => new(box, () => now, () => now) { Knows = knows };
        // As the plugin's own setup box: all this build knows but that it stands still outside, which only the live box says (PairService).
        const ToolsWire.Knows Said = ToolsWire.ThisBuild & ~ToolsWire.Knows.Pauses;
        var (newer, older) = (Side(Said), Side(ToolsWire.Knows.None));
        void Round()
        {
            newer.Update(Aria, "ENT1:hers", [Pair(Mira, secret)], DeviceA, [Mira]);
            older.Update(Mira, "ENT1:his", [Pair(Aria, secret)], DeviceM, [Aria]);
            now += 3000;
            newer.StepAsync(CancellationToken.None).Wait();
            older.StepAsync(CancellationToken.None).Wait();
        }

        t.Check("older: nothing is known of a pair before a box of theirs was read", newer.KnowsOf(Mira) == null);
        Round();
        Round();
        t.Check($"older: a setup box says what its Entwine knows ({older.KnowsOf(Aria)}), and one from before says nothing of it ({newer.KnowsOf(Mira)})",
            older.KnowsOf(Aria) == Said && newer.KnowsOf(Mira) == ToolsWire.Knows.None && newer.ReceivedOf(Mira) == "ENT1:his" && older.ReceivedOf(Aria) == "ENT1:hers");

        var address = PairCrypto.BoxAddress(secret, Aria);
        var text = Encoding.UTF8.GetString(Plain(secret, Aria, address, box.Peek(MailKind.Box, address)!));
        var read = JsonSerializer.Deserialize<Sealed18>(text)!;
        t.Check($"older: 1.8 reads the setup out of it as ever ({text.Length} letters, 8 of them for this)", read is { V: 1, From: Aria, Setup: "ENT1:hers", K: 0 } && text.Contains("\"N\":959"));
        var his = PairCrypto.BoxAddress(secret, Mira);
        t.Check("older: and a box that has nothing to say of it has not a letter more than before", !Encoding.UTF8.GetString(Plain(secret, Mira, his, box.Peek(MailKind.Box, his)!)).Contains("\"N\""));

        var tail = new byte[PairCrypto.LiveBytes];
        ToolsWire.WriteTail(tail, ToolsWire.ThisBuild);
        t.Check("older: the live box says it as well, in a bit that those from before leave unread", (tail[ToolsWire.TailAt] & 4) != 0 && ((ToolsWire.Knows)tail[ToolsWire.TailAt] & (ToolsWire.Knows.Sync | ToolsWire.Knows.LineUp)) == (ToolsWire.Knows.Sync | ToolsWire.Knows.LineUp));
    }

    /// <summary> A mailbox that answers when it is told to: how much is there is known box by box, and a long one is read in several goes. </summary>
    private sealed class Slow(MemoryMailbox box) : IMailbox
    {
        public readonly Queue<TaskCompletionSource> Waits = new();

        private async Task Turn()
        {
            var turn = new TaskCompletionSource();
            Waits.Enqueue(turn);
            await turn.Task;
        }

        public async Task<PutResult> PutAsync(MailKind kind, string address, byte[] data, string token, CancellationToken cancel)
        {
            await Turn();
            return await box.PutAsync(kind, address, data, token, cancel);
        }

        public async Task<MailRead?> ReadAsync(MailKind kind, IReadOnlyList<string> addresses, IReadOnlyDictionary<string, string>? have, CancellationToken cancel, TimeSpan hold = default)
        {
            await Turn();
            return await box.ReadAsync(kind, addresses, have, cancel, hold);
        }
    }

    private static void CountedOnTheWay(T t, AnimParcel parcel)
    {
        var (secret, slow, now) = (RandomNumberGenerator.GetBytes(32), new Slow(new MemoryMailbox()), 100_000L);
        var (from, to) = (new AnimBoxes(slow, () => now), new AnimBoxes(slow, () => now));
        from.Lay(Pair(Mira, secret), Aria, DeviceA, parcel);
        var putting = from.PutAsync(default);
        var sent = Steps(() => from.Sent);
        putting.Wait(2000);
        to.Fetch(Pair(Aria, secret), new AnimShared(0, 5, (byte)parcel.Boxes, parcel.Mark));
        var fetching = to.FetchAsync(default);
        var got = Steps(() => to.Got);
        fetching.Wait(2000);
        t.Check($"long: on its way it is counted box by box ({string.Join(" ", sent)}), and as it comes in {got.Count} goes ({string.Join(" ", got)})", from.Laid && sent.Count == parcel.Boxes && sent.Order().SequenceEqual(sent) && sent[^1] == parcel.Bytes.Length
            && got.Count == parcel.Boxes / AnimParcel.UsualBoxes && got.Order().SequenceEqual(got) && to.TryTake(out var whole) && whole!.Bytes.SequenceEqual(parcel.Bytes));

        List<int> Steps(Func<int> how)
        {
            var steps = new List<int>();
            while (slow.Waits.TryDequeue(out var next))
            {
                var before = how();
                next.SetResult();
                SpinWait.SpinUntil(() => how() != before, 1000);
                steps.Add(how());
            }

            return steps;
        }
    }

    /// <summary> One in more than the usual boxes: played by two with this Entwine, and never sent to 1.10.0, which would not even hear the question. </summary>
    private static void Longs(T t)
    {
        var parcel = Long(AnimParcel.MostBoxes);
        var slots = Enumerable.Range(0, AnimParcel.MostBoxes).Select(AnimParcel.Slot).Concat(Enumerable.Range(0, CoupleParcel.MostBoxes).Select(LoneParcel.Slot)).ToArray();
        t.Check("long: the usual boxes lie where they always did, those of a solo too, and no two at one address", slots.Distinct().Count() == slots.Length
            && slots.Take(3).SequenceEqual([0, 1, 2]) && slots.Skip(AnimParcel.MostBoxes).Take(LoneParcel.MostBoxes).SequenceEqual([3, 4, 5, 6, 7, 8]));

        var stage = new Stage();
        var (came, sent) = (new SortedSet<int>(), 0);
        stage.M.Says = true;
        stage.A.Ask(Mira, parcel);
        var together = stage.Run(6000, () =>
        {
            sent = Math.Max(sent, stage.A.Boxes.Sent);
            came.Add(stage.M.Boxes.Got);
            return stage.A.Plays != 0 && stage.A.Plays == stage.M.Plays && stage.A.Both(stage.M);
        });
        stage.M.Says = null;
        t.Check($"long: it is counted what is sent ({sent}), and what came ({came.Max})", sent == parcel.Bytes.Length && came.Max == parcel.Bytes.Length);
        CountedOnTheWay(t, parcel);
        t.Check($"long: {parcel.Bytes.Length} bytes in {parcel.Boxes} boxes get there, and both play it", together && stage.M.Anims.Duet!.Parcel.Bytes.SequenceEqual(parcel.Bytes));
        stage.A.Anims.Stop();
        stage.Run(8000);
        t.Check("long: and once it is over every one of its boxes is empty", stage.Lies(Aria, stage.AriaMira).All(static size => size <= 0));

        var before = new Stage();
        before.M.BeforeLong = true;
        before.Run(200);
        t.Check("long: 1.10.0 is not asked for it, and still is for any other", !before.A.Anims.TakesLong(Mira) && before.A.Anims.TakesLong(Brio) && !before.A.Ask(Mira, parcel) && before.Together(Long(3)));

        var record = Written(new AnimShared(0, 5, AnimParcel.MostBoxes, 1), 0);
        var most = AnimWire.TryRead(record, 0, out var said) && said.Boxes == AnimParcel.MostBoxes;
        record[14]++;
        t.Check("long: a question for as many boxes as there may be is heard, and for one more it is not", most && !AnimWire.TryRead(record, 0, out _));
    }

    private static readonly byte[] DeviceA = RandomNumberGenerator.GetBytes(32), DeviceM = RandomNumberGenerator.GetBytes(32);

    private static List<byte[]> Records(MemoryMailbox box, byte[] secret, string sender)
    {
        var address = PairCrypto.LiveAddress(secret, sender);
        return box.Peek(MailKind.Live, address) is { } blob && PairCrypto.TryOpenLive(secret, sender, address, blob, out var plain)
            ? Enumerable.Range(0, plain[16]).Select(i => plain.AsSpan(17 + i * 30, 30).ToArray()).ToList() : [];
    }

    private static void WithTheRest(T t)
    {
        var (secret, now) = (RandomNumberGenerator.GetBytes(32), 1_800_000_000_000L);
        var box = new MemoryMailbox { Live = true, Clock = () => now };
        var (a, m) = (new PairLive(box, () => now, () => now), new PairLive(box, () => now, () => now));
        void Meet(bool sees = true)
        {
            a.Update(Aria, DeviceA, sees ? [Pair(Mira, secret)] : [], sees ? [Pair(Mira, secret)] : [], [Aria, Mira]);
            m.Update(Mira, DeviceM, [Pair(Aria, secret)], [Pair(Aria, secret)], [Aria, Mira]);
        }

        void Pass(int milliseconds, Action? each = null)
        {
            for (var passed = 0; passed < milliseconds; passed += 50)
            {
                now += 50;
                each?.Invoke();
                a.WriteAsync(default).Wait();
            }
        }

        Meet();
        var (heard, said) = (new List<AnimIn>(), new AnimShared(500, Turn: 1, Leads: true, Beat: new AnimBeat(now, 0.0, 1f)));
        a.SayAnim(Mira, said, true);

        // Both hands and feet on a body and on things, a line-up, intimate mode and cum, with pets on top: ten records at the most.
        for (var limb = 0; limb < 4; limb++)
        {
            a.Did(new LiveOut(10 + limb, limb % 2 == 0, ActKind.Hold, Mira, "Left side of the waist", default, 0f, default, default, true, Foot: limb > 1));
            a.Did(new LiveOut(20 + limb, true, ActKind.Tap, Mira, "Head", default, 0.3f, default, default, true));
        }

        a.SayIntimate(Mira, IntimateWire.Says.On, new IntimateShared(3, 1, false, 0), true);
        a.SayCum(new Cum.CumNews(1, 0, 7, default, 0));
        a.SayLineUp(Mira, new LineUpShared(1, true, default, false), true);
        Pass(200, () =>
        {
            for (var limb = 0; limb < 4; limb++)
                a.HoldOnThing(30 + limb, new ThingSaid((byte)limb, 0, new(0.3f, 1f, 0.3f), System.Numerics.Vector3.UnitY, System.Numerics.Vector3.UnitZ));
        });
        var full = Records(box, secret, Aria);
        t.Check($"with the rest: a box full of everything else has it too, once ({string.Join(" ", full.Select(r => r[4]))})", full.Count is > 6 and <= 10 && full.Count(r => r[4] == AnimWire.Kind) == 1
            && full.Count(r => r[4] == ThingWire.Kind) == 4 && full.Any(r => r[4] == IntimateWire.Kind) && full.Any(r => r[4] == LineUpWire.Kind) && full.Any(r => r[4] == Cum.CumWire.Kind));
        m.ReadAsync(default).Wait();
        m.TakeAnims(heard);
        t.Check("with the rest: and it is heard, with who wrote it and when", heard is [{ From: Aria, Said.Plays: 500, Said.Leads: true, TheirsWinsTies: true, Run: > 0 }] && now - heard[0].Written is >= 0 and <= 200);

        // One screen no longer sees the other for a blink while a limb is on a thing: the last word to them says that this is over, and not that the animation is.
        Meet(sees: false);
        a.WriteAsync(default).Wait();
        var last = Records(box, secret, Aria);
        Meet();
        t.Check($"with the rest: the last word to one out of sight has it still, and nothing else ({string.Join(" ", last.Select(r => r[4]))})", last is [[_, _, _, _, AnimWire.Kind, ..]]);

        var (puts, quiet) = (box.LivePuts, new PairLive(box, () => now, () => now));
        a = quiet;
        Meet();
        a.SayAnim(Mira, said, true);
        Pass(5000);
        var each = box.LivePuts - puts;
        a.SayAnim(Mira, null, false);
        puts = box.LivePuts;
        Pass(100);
        var (over, none) = (box.LivePuts - puts, Records(box, secret, Aria));
        Pass(5000);
        t.Check($"with the rest: alone it is written once a second ({each} in 5 s), and once more without it when it is over ({over}, then {box.LivePuts - puts - over})", each is >= 5 and <= 6 && over == 1 && none.Count == 0 && box.LivePuts - puts == 1);

        // Every hand and foot holds, with quick pets on top: those give way, by one more than without an animation.
        a.SayAnim(Mira, said, true);
        for (var limb = 0; limb < 4; limb++)
            a.Did(new LiveOut(40 + limb, limb % 2 == 0, ActKind.Hold, Mira, "Left side of the waist", default, 0f, default, default, true, Foot: limb > 1));
        for (var pet = 0; pet < 8; pet++)
            a.Did(new LiveOut(50 + pet, true, ActKind.Tap, Mira, "Head", default, 0.3f, default, default, true));
        Pass(200);
        var held = Records(box, secret, Aria);
        t.Check($"with the rest: pets give way to it, holds never ({string.Join(" ", held.Select(r => r[4] & 7))})", held.Count == 10 && held[0][4] == AnimWire.Kind && held.Count(r => (r[4] & 7) == (byte)ActKind.Hold && r[4] != AnimWire.Kind) == 4);
        for (var limb = 0; limb < 4; limb++)
            a.LetGo(40 + limb, limb % 2 == 0);
        Pass(3000);

        // One that lay there for a while is nothing to go by.
        now += 4000;
        var late = new PairLive(box, () => now, () => now);
        late.Update(Mira, DeviceM, [Pair(Aria, secret)], [Pair(Aria, secret)], [Aria, Mira]);
        late.ReadAsync(default).Wait();
        heard.Clear();
        late.TakeAnims(heard);
        t.Check("with the rest: a box from more than 3 s ago is not heard at all", heard.Count == 0 && late.KnowsOf(Aria) == ToolsWire.ThisBuild);

        // The mailbox does not answer for a moment.
        a.SayAnim(Mira, said, true);
        Pass(100);
        box.PutAnswer = (_, _) => PutResult.Unreachable;
        Pass(1500);
        box.PutAnswer = null;
        puts = box.LivePuts;
        var began = now;
        while (box.LivePuts == puts && now - began < 5000)
            Pass(50);
        t.Check($"with the rest: a write that failed is tried again {(now - began) / 1000.0:F2} s later at the most, not after 5 s", now - began <= 550);

        var asked = 0;
        box.Reachable = false;
        a = m;
        a.SayAnim(Aria, said, true);
        for (var k = 0; k < 60; k++)
        {
            now += 50;
            var before = box.Asked;
            m.ReadAsync(default).Wait();
            asked += box.Asked - before;
        }

        t.Check($"with the rest: and so is a read ({asked} in 3 s)", asked is >= 5 and <= 7);
    }

    /// <summary> Somebody comes into sight while the question about the others is being held: they are heard at once, and not when it ends. </summary>
    private static void ComesInSight(T t)
    {
        var (aria, brio, now) = (RandomNumberGenerator.GetBytes(32), RandomNumberGenerator.GetBytes(32), 1_800_000_000_000L);
        var box = new MemoryMailbox { Live = true, Holds = true, Clock = () => now };
        var (a, m) = (new PairLive(box, () => now, () => now), new PairLive(box, () => now, () => now));
        var toMira = Pair(Mira, aria);
        a.Update(Aria, DeviceA, [toMira], [toMira], [Aria, Mira]);
        a.SayAnim(Mira, new AnimShared(5), true);
        a.WriteAsync(default).Wait();

        // Brio is in sight and does nothing.
        m.Update(Mira, DeviceM, [Pair(Brio, brio)], [Pair(Brio, brio)], [Mira, Brio]);
        var held = m.ReadAsync(default);
        var waits = SpinWait.SpinUntil(() => box.Holding == 1, 2000) && !held.IsCompleted;
        var clock = Stopwatch.StartNew();
        m.Update(Mira, DeviceM, [Pair(Brio, brio), Pair(Aria, aria)], [Pair(Brio, brio), Pair(Aria, aria)], [Mira, Brio, Aria]);
        var ended = held.Wait(2000);
        m.ReadAsync(default).Wait(2000);
        var heard = new List<AnimIn>();
        m.TakeAnims(heard);
        t.Check($"coming into sight: a question held for the others ends then, and the one who came is heard ({clock.ElapsedMilliseconds} ms)", waits && ended && heard is [{ From: Aria, Said.Plays: 5 }]);
    }

    /// <summary> With ENTWINE_ANIM_SIZES set to how many: how large the animations for two in the mods on this computer are on their way, packed as fine as fits. Reads the mods and writes nothing. </summary>
    private static void Sizes(T t)
    {
        var one = Long(1);
        var three = Long(3);
        t.Check($"sizes: {one.First.Duration:F0} s of two made-up dances take {one.Bytes.Length} bytes in one box, {three.First.Duration:F0} s take {three.Bytes.Length} in three", one.Boxes == 1 && three.Boxes == 3 && three.Bytes.Length <= AnimParcel.MostBytes);
        if (!int.TryParse(Environment.GetEnvironmentVariable("ENTWINE_ANIM_SIZES"), out var many) || !Directory.Exists(AnimsFind.Mods))
            return;

        var clock = Stopwatch.StartNew();
        var random = new Random(11);
        var found = Finder.Find(ModFiles.ReadAll(AnimsFind.Mods)).Where(f => f.People == 2 && f.Sure >= FoundAnim.SureEnough).OrderBy(_ => random.Next()).ToList();
        var nears = new[] { 0.0007f, 0.001f, 0.0015f, 0.002f, 0.003f, 0.0045f, 0.0065f, 0.008f };
        var (sizes, boxes, reads, hips, rest, taken) = (new List<double>(), new int[4], new List<double>(), new List<double>(), new List<double>(), new int[nears.Length + 1]);
        var (looked, odd, titles) = (0, 0, 0);
        foreach (var find in found)
        {
            if (looked >= many || clock.Elapsed.TotalSeconds > 50)
                break;

            var clips = find.Parts.Select(part => Clip(Path.Combine(AnimsFind.Mods, part.Mod, part.Files.TryGetValue(part.Side == PartSide.Gives ? 101 : 801, out var file) ? file : part.Files.First().Value))).ToArray();
            if (clips.Any(c => c == null))
                continue;

            looked++;
            titles += AnimParcel.Clean(find.Title) == find.Title ? 0 : 1;
            AnimParcel? parcel = null;
            var level = 0;
            for (; level < nears.Length && parcel == null; level++)
            {
                var made = clips.Select(c => BoneMotion.Make(c!.Value.Clip, c.Value.Tracks, c.Value.Body, nears[level], hanging: false)).ToArray();
                if (made.Any(m => m == null))
                    break;
                try
                {
                    parcel = AnimParcel.Make(find.Title, find.Adult, string.Empty, true, null, 0, made[0]!, made[1]!);
                }
                catch (InvalidDataException)
                {
                    odd++;
                    break;
                }
            }

            taken[parcel == null ? nears.Length : level - 1]++;
            if (parcel == null)
                continue;

            sizes.Add(parcel.Bytes.Length);
            boxes[parcel.Boxes]++;
            var began = Stopwatch.GetTimestamp();
            var back = AnimParcel.Read(parcel.Bytes);
            reads.Add(Stopwatch.GetElapsedTime(began).TotalMilliseconds);
            odd += Sound(back.First) && Sound(back.Second) ? 0 : 1;
            foreach (var motion in new[] { back.First, back.Second })
            {
                var into = new BoneTurn[motion.Count];
                var (far, other) = (0f, 0f);
                for (var k = 0; k <= 60; k++)
                {
                    motion.Sample(motion.Duration * k / 60f, into);
                    for (var b = 0; b < into.Length; b++)
                    {
                        if (motion.Bone(b) is "n_hara" or "j_kosi")
                            far = MathF.Max(far, into[b].Move.Length());
                        else
                            other = MathF.Max(other, into[b].Move.Length());
                    }
                }

                hips.Add(far);
                rest.Add(other);
            }
        }

        string Of(List<double> of, string form) => $"{AnimsClipWord.Mid(of).ToString(form)} in the middle, {AnimsClipWord.High(of).ToString(form)} at 95 in 100, {of.Max().ToString(form)} most";
        Console.WriteLine($"  {looked} animations for two in {clock.Elapsed.TotalSeconds:F0} s: bytes for both {Of(sizes, "F0")}; in 1, 2 and 3 boxes {boxes[1]}, {boxes[2]}, {boxes[3]}, too long {taken[^1]}");
        Console.WriteLine($"  how fine, in mm: {string.Join(", ", nears.Select((n, i) => $"{n * 1000:F1}: {taken[i]}"))}; read in ms {Of(reads, "F1")}; {titles} titles are changed for sending, {odd} do not come back sound");
        Console.WriteLine($"  how far a bone shifts, in m: hips {Of(hips, "F2")}; any other {Of(rest, "F3")}");
        t.Check($"sizes: of {looked} in the mods {sizes.Count} go into three boxes, and all of them come back sound", sizes.Count > 0.9 * looked && odd == 0);
    }

    private static (Clip Clip, IClipTracks Tracks, ClipBody Body)? Clip(string path)
    {
        try
        {
            if (!File.Exists(path) || new FileInfo(path).Length > 16 << 20)
                return null;
            var file = ClipFile.Read(File.ReadAllBytes(path));
            if (!file.Pap.IsHuman || Bodies.TakesNoPart(file.Pap.ModelId) || AnimsClipWord.Dressed(file.Pap.ModelId) is not { } body)
                return null;
            var clip = file.Of(file.Pap.Entries[0]);
            return file.Pap.Entries[0].Face != 0 || clip.Additive || clip.Duration > BoneMotion.LongestSeconds || ClipTracks.Open(clip, body) is not { } tracks ? null : (clip, tracks, body);
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }
}
