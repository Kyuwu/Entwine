using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Threading;
using Entwine.Anims;
using Entwine.Pairing;
using Entwine.Sound;

namespace Entwine.Tests;

internal static partial class AnimsPairTests
{
    private static readonly Quaternion Quarter = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2f);

    /// <summary> Somebody who goes from here to there within so many seconds, with what comes with it. </summary>
    private static BoneMotion With(Vector3 from, Vector3 to, float seconds, FaceCue[] faces, SoundCue[] sounds, EffectCue[] effects, int model = 801)
    {
        var body = AnimsClipFiles.Person(0, model);
        var hips = body.IndexOf("n_hara");
        var file = ClipFile.Read(AnimsClipFiles.Pap(AnimsClipFiles.Havok(5, AnimsClipFiles.Interleaved(Enumerable.Range(0, body.Names.Length).ToArray(), seconds,
            (b, time) => b != hips ? body.Rest[b] : AnimsClipFiles.At(Vector3.Lerp(from, to, time / seconds) + Vector3.UnitY, Quaternion.Identity))).Write(), (short)model, 0, ("cbem_x_2lp", 0, 0)));
        var clip = file.Of(file.Pap.Entries[0]);
        (clip.Faces, clip.Sounds, clip.Effects) = (faces, sounds, effects);
        return BoneMotion.Make(clip, ClipTracks.Open(clip, body)!, body)!;
    }

    private static AnimParcel Rich(out BoneMotion first)
    {
        first = With(new Vector3(0f, 0f, -0.2f), new Vector3(0f, 0f, -0.2f), 4f, [new FaceCue(0.5f, 2f, "smile")], [new SoundCue(1.25f, "sound/game/clap.scd", 3, false), new SoundCue(0f, "vfx/somebody/song.scd", 0, true)],
            [new EffectCue(0.1f, "vfx/somebody/glow.avfx", 3f, 30, new Vector3(0f, -0.5f, 0.1f), Quarter, new Vector3(0.4f))]);
        return AnimParcel.Make("Long Hug", false, "", true, null, 0, first, With(new Vector3(0f, 0f, 0.2f), new Vector3(0f, 0f, 0.2f), 4f, [], [], []), out _,
            intoFirst: With(new Vector3(-0.5f, 0f, -0.2f), new Vector3(0f, 0f, -0.2f), 1.5f, [new FaceCue(0f, 1f, "cry")], [], []),
            intoSecond: With(new Vector3(0.5f, 0f, 0.2f), new Vector3(0f, 0f, 0.2f), 2.5f, [], [new SoundCue(0.2f, "", 0, false) { Foot = true }], []), inGame: path => path.StartsWith("sound/game/", StringComparison.Ordinal))!;
    }

    private static void Extras(T t)
    {
        var parcel = Rich(out var first);
        var read = AnimParcel.Read((byte[])parcel.Bytes.Clone());
        t.Check($"animation sent: the faces, sounds and effects of a movement come along, each at its moment ({parcel.Bytes.Length} bytes, {Bare().Bytes.Length} without them and the ways in)",
            read.First.Faces is [{ At: 0.5f, Until: 2f, Name: "smile" }] && read.First.Sent is { Sounds: [{ At: 1.25f, Index: 3, Endless: false } clap, { At: 0f, Endless: true } song], Effects: [{ Seconds: 3f, Point: 30 } glow] }
            && clap.Name.Path == "sound/game/clap.scd" && Vector3.Distance(glow.Off, new Vector3(0f, -0.5f, 0.1f)) < 1e-3f && MathF.Abs(Quaternion.Dot(glow.Turn, Quarter)) > 0.9999f && MathF.Abs(glow.Size.X - 0.4f) < 1e-3f
            && song.Name.Mark == CueName.MarkOf("vfx/somebody/song.scd") && glow.Name.Mark == CueName.MarkOf("vfx/somebody/glow.avfx") && read.Second.Sent is { Sounds.Count: 0, Effects.Count: 0 });
        var text = Encoding.ASCII.GetString(parcel.Bytes);
        t.Check("animation sent: the name of a file out of a mod is not in it, only that of the game's own", !text.Contains("somebody", StringComparison.Ordinal) && !text.Contains("glow", StringComparison.Ordinal) && text.Contains("sound/game/clap.scd", StringComparison.Ordinal));
        t.Check("animation sent: the ways in come along with theirs, and the longer one says how long both take", read is { IntoFirst: { Duration: 1.5f, Faces: [{ Name: "cry" }] }, IntoSecond: { Duration: 2.5f, Sent.Sounds: [{ Foot: true, At: 0.2f }] }, LeadSeconds: 2.5f }
            && Bare() is { IntoFirst: null, LeadSeconds: 0f, Leading: null, First.Sent: null });

        AnimParcel Bare() => AnimParcel.Make("Long Hug", false, "", true, null, 0, parcel.First, parcel.Second)!;

        // What nobody writes.
        BoneMotion Way(float seconds, int model = 801) => With(new Vector3(-0.5f, 0f, -0.2f), new Vector3(0f, 0f, -0.2f), seconds, [], [], [], model);
        bool Refused(BoneMotion way)
        {
            try
            {
                return AnimParcel.Make("Long Hug", false, "", true, null, 0, parcel.First, parcel.Second, out _, intoFirst: way) == null;
            }
            catch (InvalidDataException)
            {
                return true;
            }
        }

        t.Check("animation sent: a way in that takes too long or is another body's is refused", Refused(Way(AnimParcel.LongestLead + 1f)) && Refused(Way(1f, 101)) && !Refused(Way(1f)));
        var (odd, sent, others, random) = (0, 0, new List<string>(), new Random(8));
        for (var i = 0; i < 3000; i++)
        {
            var bytes = (byte[])parcel.Bytes.Clone();
            // Mostly at the end, where what comes along is.
            for (var k = random.Next(1, 5); k > 0; k--)
                bytes[random.Next(i % 3 == 0 ? 0 : bytes.Length - 160, bytes.Length)] = (byte)random.Next(256);
            if (i % 7 == 0)
                bytes = bytes[..random.Next(bytes.Length)];
            try
            {
                var made = AnimParcel.Read(bytes);
                sent++;
                foreach (var one in new[] { made.First, made.Second, made.IntoFirst, made.IntoSecond })
                {
                    if (one?.Sent is { } with && !(with.Effects.All(e => e.Size.X is > 0f and <= AnimExtras.MostSize && e.Off.Length() <= 2f * AnimExtras.MostOff && float.IsFinite(e.Turn.W) && e.Name.Path is "" || e.Name.Path.EndsWith(".avfx", StringComparison.Ordinal))
                        && with.Sounds.All(s => s.Foot || s.Name.Path is "" || s.Name.Path.EndsWith(".scd", StringComparison.Ordinal)) && one.Faces.Count <= AnimExtras.MostFaces))
                        odd++;
                }

                odd += made.LeadSeconds > AnimParcel.LongestLead ? 1 : 0;
            }
            catch (InvalidDataException)
            {
            }
            catch (Exception e)
            {
                others.Add(e.GetType().Name);
            }
        }

        t.Check($"animation sent: 3,000 bent ones do no harm; {sent} are read, each with numbers that could be ({odd} without); nothing else is thrown ({string.Join(", ", others.Distinct())})", odd == 0 && others.Count == 0 && sent > 100);
        Found(t);
        Begins(t);
        _ = first;
    }

    /// <summary> Through the mailbox: both screens have the movement begin once the longer way in is over, at the same moment. </summary>
    private static void Begins(T t)
    {
        var asks = PairLive.AskEvery;
        PairLive.AskEvery = TimeSpan.FromMilliseconds(1);
        try
        {
            var stage = new Stage();
            var (a, m) = (stage.A, stage.M);
            a.Ask(Mira, Rich(out _));
            stage.Run(3000, () => m.Toasts == 1);
            m.Says = true;
            stage.Run(100);
            var from = m.Anims.Beat.Where(m.Now);
            var hears = stage.Run(3000, () => a.Anims.Duet != null);
            var (there, here) = (a.Anims.Beat.Where(a.Now), m.Anims.Beat.Where(m.Now));
            stage.Run(4500);
            var (after, other) = (a.Anims.Beat.Where(a.Now), m.Anims.Beat.Where(m.Now));
            t.Check($"asking: one with ways in begins {-from:F2} s after the yes, that much earlier than its movement; whoever asked hears of it {-there:F2} s before that, and both are at the same moment then ({(there - here) * 1000:F0} ms) and in the movement ({(after - other) * 1000:F0} ms)",
                hears && from is < -3.3 and >= -3.5 && there < -2.0 && Math.Abs(there - here) < 0.05 && after > 0.0 && Math.Abs(after - other) < 0.05 && a.Both(m) && a.Anims.Duet!.Parcel.LeadSeconds == 2.5f);
        }
        finally
        {
            PairLive.AskEvery = asks;
        }
    }

    /// <summary> On the other computer: what is in the game or in a mod there too is heard and seen, and anything else is not. </summary>
    private static void Found(T t)
    {
        var root = Path.Combine(Path.GetTempPath(), $"entwine-animextras-{Environment.ProcessId}");
        try
        {
            void Mod(string computer, string folder, params (string Game, byte[] Bytes)[] files)
            {
                var place = Directory.CreateDirectory(Path.Combine(root, computer, folder)).FullName;
                File.WriteAllText(Path.Combine(place, "meta.json"), "{ \"FileVersion\": 4, \"Name\": \"" + folder + "\", \"DefaultData\": { \"Files\": { " + string.Join(", ", files.Select((f, i) => $"\"{f.Game}\": \"{i}{Path.GetExtension(f.Game)}\"")) + " } }, \"Groups\": [] }");
                foreach (var ((_, bytes), i) in files.Select((f, i) => (f, i)))
                    File.WriteAllBytes(Path.Combine(place, $"{i}{Path.GetExtension(files[i].Game)}"), bytes);
            }

            Mod("same", "Another Folder", ("vfx/somebody/song.scd", AnimSoundFiles.SoundFile(1, 1)), ("vfx/somebody/glow.avfx", AnimEffectFiles.Effect([5], 30, [])));
            Mod("other", "Other", ("vfx/else/song.scd", AnimSoundFiles.SoundFile(1, 1)));
            byte[]? Game(string path) => path switch { "sound/game/clap.scd" or "sound/game/step.scd" => AnimSoundFiles.SoundFile(4, 4), _ => null };
            (int Sounds, int Effects) On(string computer, bool mods)
            {
                using var library = new AnimLibrary(Path.Combine(root, computer), Path.Combine(root, computer + "-kept"), model => AnimsClipFiles.Person(0, model)) { GameFile = Game };
                var motion = Rich(out _).First;
                library.Equip(motion, null, mods, adult: false);
                return motion.Sent != null ? (-1, -1) : (motion.Sounds.Count(s => s.Sound!.Result != null), motion.Effects.Count(e => e.Effect!.Result != null && e.Unseen));
            }

            var (same, other, mild) = (On("same", true), On("other", true), On("same", false));
            t.Check($"animation sent: who has the same files hears and sees all of it, whatever their mod's folder is called ({same}); who does not has only the game's own ({other})", same == (2, 1) && other == (1, 0));
            t.Check($"animation sent: with adult content off nothing out of the user's own mods is brought up by a pair ({mild})", mild == (1, 0));

            // One that names the same song sixty times and then twenty more: nothing is read before it is to be heard, each once, and no more than so much of it.
            var reads = 0;
            byte[]? Counted(string path)
            {
                Interlocked.Increment(ref reads);
                return AnimSoundFiles.SoundFile(1, 1, 480_000);
            }

            using (var library = new AnimLibrary(Path.Combine(root, "other"), Path.Combine(root, "other-kept"), model => AnimsClipFiles.Person(0, model)) { GameFile = Counted })
            {
                var motion = Rich(out _).First;
                motion.Comes([], new SentCues([.. Enumerable.Range(0, 60).Select(i => new SoundSent(i * 0.05f, new CueName("music/long.scd", 0), 0, false))], [], [null, null]));
                library.Equip(motion, null, false, adult: false);
                Thread.Sleep(150);
                var before = Volatile.Read(ref reads);
                var heard = motion.Sounds.Count(s => s.Sound!.Result != null);
                t.Check($"animation sent: its sounds are not read before they are to be heard ({before}), and one that is named {heard} times is read once ({reads})", before == 0 && heard == 60 && reads == 1);
                t.Check("animation sent: looked for without the user's mods it is not one that has to be silent with adult content off", !motion.OfMods);
            }

            var many = new ModSounds(Path.Combine(root, "other"), Counted);
            var named = many.Sent(string.Empty, false);
            var got = Enumerable.Range(0, 130).Select(i => named(new CueName($"music/{i}.scd", 0)).Value.Result).ToList();
            t.Check($"animation sent: of {got.Count} long songs one names no more are read than take {got.Sum(s => s?.Bytes ?? 0) >> 20} MB", got[0] != null && got[^1] == null && got.Sum(s => s?.Bytes ?? 0) < 110L << 20);
            using (var library = new AnimLibrary(Path.Combine(root, "same"), Path.Combine(root, "same-kept2"), model => AnimsClipFiles.Person(0, model)) { GameFile = Game })
            {
                var motion = Rich(out _).First;
                library.Equip(motion, null, true, adult: false);
                library.Equip(motion, null, false, adult: false);
                t.Check("animation sent: once its sounds were looked for in the user's mods it stays one of those, whatever is asked later: with adult content off it is silent", motion.OfMods);
            }
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, true);
        }
    }
}
