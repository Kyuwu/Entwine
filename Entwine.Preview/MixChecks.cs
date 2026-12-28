using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Text;
using System.Threading;
using Entwine.Anims;
using Entwine.Companions;
using Entwine.Deform;
using Entwine.Intimate;
using Entwine.Tests;

namespace Entwine.Preview;

/// <summary> Everything of Entwine at once, in orders drawn by lot, in the whole plugin (<see cref="MixGame"/>): nothing throws, nothing for adults is ever on a body that takes no part, the user's
/// place is never written, no bone leaps, and once all of it is let go every body is the game's own to the bit. Run: preview mix. </summary>
internal static unsafe partial class MixChecks
{
    private static int passed, failed;

    private static void Check(string what, bool ok)
    {
        (passed, failed) = ok ? (passed + 1, failed) : (passed, failed + 1);
        if (!ok)
            Console.WriteLine($"FAIL  {what}");
        else if (Told)
            Console.WriteLine($"ok    {what}");
    }

    public static bool Told;

    // ---- made-up people ----

    /// <summary> A person as the game's skeletons are made: the bones along X, the right arm's turned round so that every finger closes about its own -Z; with what a body mod adds. </summary>
    private static ClipBody Person(int model)
    {
        var body = AnimsClipFiles.Person(0, model);
        var (names, parents, rest) = (body.Names.ToList(), body.Parents.ToList(), body.Rest.ToList());
        var arm = names.IndexOf("j_ude_a_r");
        for (var i = 0; i < names.Count; i++)
        {
            var on = parents[i];
            for (; on >= 0 && on != arm; on = parents[on])
            {
            }

            if (on == arm)
                rest[i] = AnimsClipFiles.At(new Vector3(-rest[i].Translation.X, rest[i].Translation.Y, -rest[i].Translation.Z), rest[i].Rotation);
        }

        rest[arm] = AnimsClipFiles.At(new Vector3(rest[arm].Translation.X, rest[arm].Translation.Y, rest[arm].Translation.Z), new Quaternion(0f, 1f, 0f, 0f));
        void Add(string name, string to, float x, float y, float z)
        {
            parents.Add(names.IndexOf(to));
            names.Add(name);
            rest.Add(AnimsClipFiles.At(new Vector3(x, y, z), Quaternion.Identity));
        }

        Add("iv_ochinko_a", "j_kosi", 0f, -0.05f, 0.05f);
        foreach (var (link, on) in new[] { ("b", "a"), ("c", "b"), ("d", "c"), ("e", "d"), ("f", "e") })
            Add($"iv_ochinko_{link}", $"iv_ochinko_{on}", 0f, 0f, 0.025f);
        Add("iv_omanko", "j_kosi", 0f, -0.10f, 0.03f);
        Add("iv_kuritto", "iv_omanko", 0f, 0f, 0.02f);
        Add("iv_koumon", "j_kosi", 0f, -0.08f, -0.05f);
        foreach (var side in new[] { "l", "r" })
        {
            foreach (var finger in new[] { "hito", "naka", "kusu", "ko" })
                Add($"iv_{finger}_c_{side}", $"j_{finger}_b_{side}", 0.025f, 0f, 0f);
        }

        return new ClipBody { Model = model, Names = [.. names], Parents = [.. parents], Rest = [.. rest] };
    }

    /// <summary> The bones of a face, against the head's own. </summary>
    private static readonly (string Name, int On, Vector3 At)[] Face =
    [
        ("j_kao", -1, default), ("j_f_face", 0, new(0f, 0.05f, 0f)), ("j_f_ago", 1, new(0f, 0.03f, 0.02f)), ("j_f_bero_01", 2, new(0f, 0.02f, 0.07f)), ("j_f_bero_02", 3, new(0f, 0.02f, 0.085f)),
        ("j_f_bero_03", 4, new(0f, 0.02f, 0.1f)), ("j_f_hoho_l", 1, new(0.045f, 0.04f, 0.07f)), ("j_f_hoho_r", 1, new(-0.045f, 0.04f, 0.07f)),
    ];

    /// <summary> Each bone in the body's own space, with these turned on top of how they are at rest. </summary>
    private static Xform[] Stood(ClipBody body, Func<string, Quaternion> turns)
    {
        var places = new Xform[body.Names.Length];
        for (var i = 0; i < places.Length; i++)
        {
            var on = body.Parents[i] < 0 ? new Xform(Vector3.Zero, Quaternion.Identity, Vector3.One) : places[body.Parents[i]];
            var rest = body.Rest[i];
            places[i] = new Xform(on.Pos + Vector3.Transform(new Vector3(rest.Translation.X, rest.Translation.Y, rest.Translation.Z), on.Rot), Quaternion.Normalize(on.Rot * (turns(body.Names[i]) * rest.Rotation)), Vector3.One);
        }

        return places;
    }

    private static readonly Quaternion No = Quaternion.Identity;

    /// <summary> Standing with the arms down, the fingers a little closed, breathing: how the game has somebody who does nothing. </summary>
    private static Quaternion Idle(string bone, float time)
    {
        static Quaternion About(Vector3 axis, float degrees) => Quaternion.CreateFromAxisAngle(axis, degrees * MathF.PI / 180f);
        return bone switch
        {
            "j_ude_a_l" => About(Vector3.UnitZ, -75f), "j_ude_a_r" => About(Vector3.UnitZ, 75f), "j_ude_b_l" => About(Vector3.UnitY, -15f), "j_ude_b_r" => About(Vector3.UnitY, -15f),
            "j_sebo_b" => About(Vector3.UnitX, MathF.Sin(time * 1.7f)), "j_sebo_a" => About(Vector3.UnitZ, 0.6f * MathF.Sin(time * 0.9f)), "j_kao" => About(Vector3.UnitY, 3f * MathF.Sin(time * 0.6f)),
            _ when bone.StartsWith("j_hito", StringComparison.Ordinal) || bone.StartsWith("j_naka", StringComparison.Ordinal) || bone.StartsWith("j_kusu", StringComparison.Ordinal)
                   || bone.StartsWith("j_ko_", StringComparison.Ordinal) => About(Vector3.UnitZ, -14f),
            _ => No,
        };
    }

    private static MixLook MadeUp(ushort race, float size)
    {
        var body = Person(race);
        return new MixLook(() =>
        {
            var main = new FakePartial();
            var rest = Stood(body, _ => No);
            for (var i = 0; i < rest.Length; i++)
                main.Bones.Add(new FakeBone { Name = body.Names[i], Parent = body.Parents[i], Pos = rest[i].Pos, Rot = rest[i].Rot });
            var head = body.IndexOf("j_kao");
            var face = new FakePartial { ConnectedParent = (short)head, ConnectedBone = 0 };
            foreach (var (name, on, at) in Face)
                face.Bones.Add(new FakeBone { Name = name, Parent = on, Pos = rest[head].Pos + at });
            return new FakeCharacter(Vector3.Zero, 0f, size, main, face);
        }, (fake, time) =>
        {
            var now = Stood(body, bone => Idle(bone, time));
            for (var i = 0; i < now.Length; i++)
                (fake.Partials[0].Bones[i].Pos, fake.Partials[0].Bones[i].Rot) = (now[i].Pos, now[i].Rot);
            var head = now[body.IndexOf("j_kao")];
            for (var i = 0; i < Face.Length; i++)
                (fake.Partials[1].Bones[i].Pos, fake.Partials[1].Bones[i].Rot) = (head.Pos + Vector3.Transform(Face[i].At, head.Rot), head.Rot);
        }, race, size, () => new CharacterSetup
        {
            Plugs = [PartTemplates.NewPlug(PartTemplates.Plug)], Sockets = [PartTemplates.NewSocket(PartTemplates.Vagina), PartTemplates.NewSocket(PartTemplates.Anus), PartTemplates.NewSocket(PartTemplates.Mouth)],
            Hugs = true, Kiss = true, Holding = true, Hands = [PartTemplates.NewHand(PartTemplates.LeftHand), PartTemplates.NewHand(PartTemplates.RightHand)],
        });
    }

    /// <summary> A movement: the hips at a place against the spot, turned so far, going to and fro; the arms ahead round the other one, and the fingers spread and bent back as some tools leave them; what is for adults so many times as long. </summary>
    private static byte[] Pap(ClipBody body, Vector3 at, float turn, float seconds, float sway, float stretch = 1f)
    {
        var hips = body.IndexOf("n_hara");
        var recipe = AnimsClipFiles.Interleaved(Enumerable.Range(0, body.Names.Length).ToArray(), seconds, (bone, time) =>
        {
            var (name, rest, wave) = (body.Names[bone], body.Rest[bone], MathF.Sin(MathF.Tau * time / seconds));
            if (bone == hips)
                return AnimsClipFiles.At(at + new Vector3(0f, 1f, sway * wave), Quaternion.CreateFromAxisAngle(Vector3.UnitY, turn * MathF.PI / 180f));
            var by = name switch
            {
                "j_ude_a_l" => Quaternion.CreateFromAxisAngle(Vector3.UnitY, -1.1f), "j_ude_a_r" => Quaternion.CreateFromAxisAngle(Vector3.UnitY, 1.1f),
                "j_ude_b_l" => Quaternion.CreateFromAxisAngle(Vector3.UnitY, -0.5f - 0.1f * wave), "j_ude_b_r" => Quaternion.CreateFromAxisAngle(Vector3.UnitY, -0.5f - 0.1f * wave),
                "j_hito_a_l" or "j_hito_a_r" or "j_naka_a_l" or "j_naka_a_r" => Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 0.5f), _ => No,
            };
            var far = name.StartsWith("iv_ochinko", StringComparison.Ordinal) && name[^1] > 'a' ? stretch : 1f;
            return AnimsClipFiles.At(far * new Vector3(rest.Translation.X, rest.Translation.Y, rest.Translation.Z), by * rest.Rotation);
        });
        return AnimsClipFiles.Pap(AnimsClipFiles.Havok(5, recipe).Write(), (short)body.Model, 0, ("cbem_x_2lp", 0, 0));
    }

    private const string Hug = "Long Hug", Bench = "Bench Cuddle", Turned = "Turned Hug", Joined = "Standing Vaginal", JoinedToo = "Slow Doggy";

    /// <summary> And for one person: a dance, one for adults, and a pose. </summary>
    private const string Dance = "Slow Dance", DanceToo = "Naked Dance", Alone = "Sitting Solo";

    /// <summary> Mods as Penumbra has them on the disk: everyday ones, one of them with both turned round inside their characters, and two for adults. </summary>
    private static void Mods(string root, float stretch = 1f)
    {
        var body = Person(101);
        foreach (var (name, emotes, first, one, two) in new (string, string, string, byte[], byte[])[]
                 {
                     (Hug, "Gsit 1 2", "j_pose0", Pap(body, new(0f, 0f, -0.15f), 0f, 2f, 0.03f), Pap(body, new(0f, 0f, 0.15f), 180f, 2f, 0.03f)),
                     (Bench, "Sit 1 2", "s_pose0", Pap(body, new(-0.16f, -0.02f, 0f), 0f, 3f, 0.02f), Pap(body, new(0.16f, -0.02f, 0f), 0f, 3f, 0.02f)),
                     (Turned, "Gsit 1 2", "j_pose0", Pap(body, new(0.05f, 0f, 0.2f), 175f, 2.5f, 0.02f), Pap(body, new(0f, 0f, -0.1f), 5f, 2.5f, 0.02f)),
                     (Joined, "Gsit 1 2", "j_pose0", Pap(body, new(0f, 0f, -0.10f), 0f, 1f, 0.012f, stretch), Pap(body, new(0f, 0.05f, 0.02f), 180f, 1f, 0.001f)),
                     (JoinedToo, "Gsit 1 2", "j_pose0", Pap(body, new(0f, 0f, -0.14f), 0f, 1.3f, 0.02f), Pap(body, new(0f, 0.02f, 0.05f), 0f, 1.3f, 0.002f)),
                 })
        {
            var place = Directory.CreateDirectory(Path.Combine(root, name)).FullName;
            File.WriteAllBytes(Path.Combine(place, $"{first}1.pap"), one);
            File.WriteAllBytes(Path.Combine(place, $"{first}2.pap"), two);
            var list = string.Join(", ", new[] { 1, 2 }.Select(k => $"\"chara/human/c0101/animation/a0001/bt_common/emote/{first}{k}_loop.pap\": \"{first}{k}.pap\""));
            File.WriteAllText(Path.Combine(place, "meta.json"), $$"""{ "FileVersion": 4, "Name": "{{name}} [{{emotes}}]", "Author": "Somebody", "DefaultData": { "Files": { {{list}} } }, "Groups": [] }""", new UTF8Encoding(false));
        }

        foreach (var (name, emote, pap) in new[]
                 {
                     (Dance, "dance01", Pap(body, new(0.05f, 0f, 0f), 0f, 1.6f, 0.15f)), (DanceToo, "dance02", Pap(body, new(-0.05f, 0f, 0.05f), 90f, 1.2f, 0.12f, stretch)),
                     (Alone, "j_pose02", Pap(body, new(0.05f, 0f, 0.2f), 60f, 3f, 0.05f)),
                 })
        {
            var place = Directory.CreateDirectory(Path.Combine(root, name)).FullName;
            File.WriteAllBytes(Path.Combine(place, "alone.pap"), pap);
            File.WriteAllText(Path.Combine(place, "meta.json"), $$"""{ "FileVersion": 4, "Name": "{{name}}", "Author": "Somebody", "DefaultData": { "Files": { "chara/human/c0101/animation/a0001/bt_common/emote/{{emote}}_loop.pap": "alone.pap" } }, "Groups": [] }""", new UTF8Encoding(false));
        }
    }

    // ---- what must hold in every frame ----

    /// <summary> Watches a <see cref="MixGame"/>: called after every frame. </summary>
    private sealed class Watch(MixGame g)
    {
        public readonly List<string> Wrong = new();
        public readonly List<(float Far, string What)> Leaps = new();
        public readonly Dictionary<string, int> Seen = new();
        public string Last = string.Empty;
        public static bool Log;
        private readonly Dictionary<string, (nint Of, Vector3 Place, Vector3[] At)> were = new();
        private float adultOff, lastDt, dances, stoodOff, stoodPicked, saidOnly;
        private readonly Dictionary<string, int> pairs = new();
        private int quiet;

        private static readonly string[] Points = ["j_kosi", "j_kao", "j_te_l", "j_te_r", "j_naka_b_l", "j_naka_b_r", "j_asi_d_l", "j_asi_d_r", "n_sippo_e"];

        private readonly Dictionary<string, string> states = new();

        private static string State(Member? m) => m == null ? "none"
            : FormattableString.Invariant($"{(m.Laid ? "laid " : "")}{(m.Animated ? "animated " : "")}hug {m.HugWeight:F2} kiss {m.KissWeight:F2} hands {string.Join("/", m.Hands.Select(h => $"{h.Weight:F2}{(h.Act != null ? " act" : "")}"))} plug {string.Join("/", m.Plugs.Select(p => $"{p.Weight:F2}"))}");

        /// <summary> Something was done that may put a body somewhere else at once: a redraw, group pose, another body. </summary>
        public void Snaps() => quiet = 2;

        private void Say(string what)
        {
            if (Wrong.Count < 40)
                Wrong.Add(what);
        }

        private void Count(string what, bool so)
        {
            if (so)
                Seen[what] = Seen.GetValueOrDefault(what) + 1;
        }

        /// <summary> How far the first bone of what is for adults is off how the game has it against the hips, in metres, of all such bones the most. </summary>
        private static float AdultOff(FakeCharacter fake)
        {
            var (most, hips, was) = (0f, fake.Now("j_kosi", 0), fake.Rest("j_kosi"));
            foreach (var bone in fake.Partials[0].Bones)
            {
                if (!bone.Name.StartsWith("iv_ochinko", StringComparison.Ordinal) && !bone.Name.StartsWith("iv_omanko", StringComparison.Ordinal) && !bone.Name.StartsWith("iv_koumon", StringComparison.Ordinal)
                    && !bone.Name.StartsWith("iv_kuritto", StringComparison.Ordinal) && !bone.Name.StartsWith("iv_inshin", StringComparison.Ordinal))
                    continue;

                var now = Vector3.Transform(fake.Now(bone.Name, 0).Pos - hips.Pos, Quaternion.Conjugate(hips.Rot));
                var usual = Vector3.Transform(bone.Pos - was.Pos, Quaternion.Conjugate(was.Rot));
                most = MathF.Max(most, Vector3.Distance(now, usual));
            }

            return most;
        }

        private static readonly string[][] Fingers = [.. new[] { "l", "r" }.SelectMany(side => new[] { "hito", "naka", "kusu", "ko" }.Select(f => new[] { $"j_te_{side}", $"j_{f}_a_{side}", $"j_{f}_b_{side}", $"iv_{f}_c_{side}" }))];

        /// <summary> How much further back than in the game's own pose a finger is bent, in degrees, of all fingers the most. They close about their own Z. </summary>
        private static float BentBack(FakeCharacter fake)
        {
            var most = 0f;
            var main = fake.Partials[0];
            foreach (var finger in Fingers)
            {
                for (var k = 1; k < finger.Length; k++)
                {
                    if (main.IndexOf(finger[k]) < 0 || main.IndexOf(finger[k - 1]) < 0)
                        continue;

                    float Back(Quaternion above, Quaternion bone)
                    {
                        var rest = fake.Skel->PartialSkeletons[0].GetHavokPose(0)->Skeleton->ReferencePose.Data[main.IndexOf(finger[k])].Rotation;
                        var turn = Quaternion.Conjugate(new Quaternion(rest.X, rest.Y, rest.Z, rest.W)) * (Quaternion.Conjugate(above) * bone);
                        return 114.6f * MathF.Atan2(turn.W < 0f ? -turn.Z : turn.Z, MathF.Abs(turn.W));
                    }

                    most = MathF.Max(most, Back(fake.Now(finger[k - 1], 0).Rot, fake.Now(finger[k], 0).Rot) - MathF.Max(Back(fake.Rest(finger[k - 1]).Rot, fake.Rest(finger[k]).Rot), 0f));
                }
            }

            return most;
        }

        public void After(float dt)
        {
            if (g.Broken.Length > 0)
                Say($"broken: {g.Broken}");
            var config = g.Game.Config;
            adultOff = config.AdultContent && config.Enabled ? 0f : adultOff + dt;
            var layer = g.Game.Deformer.Anims;

            foreach (var name in new[] { MixGame.Aria, MixGame.Lina, MixGame.Mira })
            {
                if (g.Shown(name) is not { } one)
                {
                    were.Remove(name);
                    continue;
                }

                // The game's own of where everybody is: only ever a companion's is written.
                if (name != MixGame.Lina && ((Vector3)one.Actor->Position != one.Place || one.Actor->Rotation != one.Facing))
                    Say($"{name}'s place in the game was written");
                if (Vector3.Distance(one.Fake.Skel->Transform.Position, one.Place + one.Seat + Vector3.UnitY * one.Up) > 1e-6f)
                    Say($"{name}'s root was written");
                if (one.Undrawn)
                {
                    were.Remove(name);
                    continue;
                }

                // Made anew she is not to be seen in her first frames.
                if (name == MixGame.Lina && g.LinaSince < 6)
                    were.Remove(name);
                var member = g.Game.Deformer.Find(name)?.Runtime;
                var at = Points.Where(p => one.Fake.Partials[0].IndexOf(p) >= 0).Select(p => one.Fake.WorldNow(p, 0)).ToArray();
                if (at.Any(p => !float.IsFinite(p.X + p.Y + p.Z)))
                    Say($"{name} is nowhere");
                if (quiet == 0 && were.TryGetValue(name, out var was) && was.Of == (nint)one.Fake.Skel && was.At.Length == at.Length && !(g.GPose && Vector3.Distance(was.Place, one.Place) > 0.03f))
                {
                    var most = Enumerable.Range(0, at.Length).MaxBy(i => Vector3.Distance(at[i], was.At[i]));
                    if (Vector3.Distance(at[most], was.At[most]) is var far && far > 0.03f + 12f * MathF.Max(dt, MathF.Min(lastDt, 0.1f)))
                        Leaps.Add((far, $"{name.Split(' ')[0]} {Points[most]} at {g.Time:F2} s, {dt * 1000f:F0} ms{(g.GPose ? ", group pose" : string.Empty)}{(Log ? $" [{states.GetValueOrDefault(name)} -> {State(member)}]" : string.Empty)}, after {Last}{(Log ? $" | {string.Join(" | ", g.Log.TakeLast(5))}" : string.Empty)}"));
                }

                states[name] = State(member);
                were[name] = ((nint)one.Fake.Skel, one.Place, at);
                if (member == null)
                    continue;

                if (BentBack(one.Fake) is var back && back > 0.5f)
                    Say($"a finger of {name} is bent {back:F1} degrees back, after {Last}");

                // One that takes no part, from this very frame on; everybody, once adult content is off for a moment.
                var off = one.Small || adultOff > 1.2f;
                if (off && AdultOff(one.Fake) is var away && away > (one.Small ? 1e-4f : 1e-3f))
                    Say($"{name} {(one.Small ? "takes no part" : "with adult content off")}: a bone for adults is {away * 1000f:F1} mm off, after {Last}");
                if (one.Small && (member.Laid || member.Animated))
                    Say($"{name} takes no part and has an animation, after {Last}");
                foreach (var hand in member.Limbs)
                {
                    if (hand.Act is { Spot.Adult: true } act && hand.Weight > (one.Small || adultOff <= 1.2f ? 0f : 0.01f) && (one.Small || adultOff > 1.2f || g.Shown(act.Target.Label) is { Small: true, Undrawn: false }))
                        Say($"{name} has a hand on {act.Spot.Setup.Name} of {act.Target.Label} ({act.Phase}, {hand.Weight:F2}), {(adultOff > 0f ? "adult content off" : "one takes no part")}, after {Last}");
                }

                Count("a hand on a place", member.Limbs.Any(h => h.Act != null && h.Weight > 0.5f));
                Count("a hand on a place for adults", member.Limbs.Any(h => h.Act is { Spot.Adult: true } && h.Weight > 0.5f));
                foreach (var plug in member.Plugs)
                {
                    if (plug.Weight > 0f && plug.Target?.Owner is { } into && (one.Small || adultOff > 1.2f || g.Shown(into.Label) is { Small: true, Undrawn: false }))
                        Say($"{name} is in {into.Label}, {(adultOff > 0f ? "adult content off" : "one takes no part")}, after {Last}");
                }

                Count("joined", member.Plugs.Any(p => p.Weight > 0.5f));
                Count("kisses", member.KissPartner != null);
                Count("hugs", member.HugPartner != null && member.HugWeight > 0.5f);
                Count("holds a hand", member.Hands.Any(h => h.Weight > 0.5f));
            }

            if (g.FriendShows is { Length: > 0 } shows)
            {
                Count($"friend {shows}", true);
                if (shows != "heart" && (g.Shown(MixGame.Aria) is { Small: true, Undrawn: false } || !config.AdultContent))
                    Say($"the {shows} shows for {(config.AdultContent ? "a body that takes no part" : "adult content off")}, after {Last}");
            }

            // In one for the user alone nobody is put anywhere, and nothing of it is on anybody but them and a companion that dances along.
            var alone = layer is { Along: true, Plays: true } && g.Anims.Now is { Solo: true };
            dances = alone ? dances + dt : 0f;
            if (alone && g.Game.Deformer.Find(MixGame.Mira)?.Runtime is { Animated: true })
                Say($"the pair is in a dance, after {Last}");
            if (dances > 1.2f && (g.LinaWith is { Away: true } || g.Game.Companions.WithYouNow.Length > 0))
                Say($"the companion is with the user in a dance, after {Last}");
            if (alone && (layer.With.Length > 0 || layer.Apart.Kept != LineUpOffset.Zero))
                Say($"a dance has two set apart, after {Last}");
            if (config.AnimApart is { } apart && g.Anims.Tiles.Any(t => t.Solo && apart.Exists(one => t.Is(one.Id))))
                Say($"something is kept of who stands where in a dance, after {Last}");
            foreach (var name in new[] { MixGame.Lina, MixGame.Mira })
                pairs[name] = layer.With == name && g.Game.Deformer.Find(name)?.Runtime is { Animated: true } && g.Me is { Animated: true } ? pairs.GetValueOrDefault(name) + 1 : 0;
            foreach (var (name, frames) in pairs)
            {
                if (frames > 2 && g.Game.Plugin.Tools.LineUpWith(name) is { On: true })
                    Say($"{name} is adjusted beside an animation for the two, after {Last}");
            }

            Count("dance", alone && g.Me is { Animated: true });
            Count("danced along", alone && g.Game.Deformer.Find(MixGame.Lina)?.Runtime is { Animated: true });
            Count("adjusted in a dance", alone && g.Game.Plugin.Tools.LineUpShowing);
            Count("set apart", layer.With.Length > 0 && layer.Apart.Kept != LineUpOffset.Zero);
            Count("own hand in a dance", alone && g.Me is { } me && me.Limbs.Any(h => h.Act is { World: null } act && ReferenceEquals(act.Target, me) && h.Weight > 0.5f));
            Count("own hand in one for two", layer.With.Length > 0 && g.Me is { } own && own.Limbs.Any(h => h.Act is { World: null } act && ReferenceEquals(act.Target, own) && h.Weight > 0.5f));

            // One for adults is over in the same frame its being for adults may not be any more.
            if (!config.AdultContent && (g.Pair == null ? layer.Shows && g.Anims.Now is { Adult: true } : g.Game.Deformer.Scene.Any(m => m.Runtime is { Animated: true, Everyday: false })))
                Say($"one for adults is laid with adult content off, after {Last}");
            // Standing still outside: only while all it needs is on, and never with a place picked between the two.
            var round = g.Game.Plugin.Intimate.State;
            var stands = layer is { Shows: true, Paused: true };
            var with = g.Game.Deformer.Find(layer.With)?.Runtime;
            stoodOff = stands && !(config is { Enabled: true, AdultContent: true, IntimateMode: true, AnimPauses: true }) ? stoodOff + dt : 0f;
            stoodPicked = stands && round is { Active: true, Socket.Pick: SocketPick.Vagina or SocketPick.Anus } && with != null && ReferenceEquals(round.Partner, with) ? stoodPicked + dt : 0f;
            if (stoodOff > 2.5f)
                Say($"an animation stands still outside for {stoodOff:F1} s with what it needs switched off, after {Last}");
            if (stoodPicked > 2.5f)
                Say($"an animation stands still outside for {stoodPicked:F1} s with a place picked, after {Last}");
            // The round says so a frame before the animation does, and all through the way into one.
            saidOnly = round.Paused && !layer.Paused ? saidOnly + dt : 0f;
            if (saidOnly > 4f)
                Say($"the round says for {saidOnly:F1} s that the animation stands still outside and it does not, after {Last}");
            Count("stands outside", stands);
            Count("stands outside, in a round", stands && round is { Active: true, Paused: true });
            Count("stands still, nothing picked", stands && g.Game.Plugin.Intimate.View is { ShowSockets: true, SocketPicked: -1 });
            Count("stands outside, Outside lit", stands && g.Game.Plugin.Intimate.View is { ShowSockets: true, SocketIn: 2 });
            Count("goes on from outside", layer is { Shows: true, Paused: false, PausedOrStarts: true });
            Count("friend held", g.Flight.Held);
            Count("friend in", g.Me != null && g.Game.Deformer.FriendIn(g.Me, out _, out _, out _));
            Count("laid", layer.Shows);
            Count("line-up", g.Game.Plugin.Tools.LineUpShowing);
            Count("intimate", g.Game.Plugin.Intimate.State.Active);
            Count("alone", g.Game.Plugin.Intimate.State is { Active: true, Solo: true });
            Count("climax", g.Game.Plugin.Intimate.State.Now.Phase == IntimatePhase.Climax);
            Count("held by another", g.Game.Plugin.Tools.Held.On);
            Count("group pose", g.GPose);
            quiet = Math.Max(0, quiet - 1);
            lastDt = dt;
        }
    }

    // ---- everything by lot ----

    /// <summary> The things a user does, or the game does to them, one of them now. </summary>
    private static string Next(MixGame g, Random random, string obj, bool between = false)
    {
        var (config, tools, deformer) = (g.Game.Config, g.Game.Plugin.Tools, g.Game.Deformer);
        string Who() => random.Next(2) == 0 ? MixGame.Lina : MixGame.Mira;
        var friend = config.Orbiter!;

        // Between its update and its drawing the game may make a body another one, or put it somewhere else. What the user presses comes in the windows, after both.
        switch (between ? random.Next(3) switch { 0 => 26, 1 => 28, _ => 33 } : random.Next(47))
        {
            case 0 or 1 or 2 or 3:
                var tiles = g.Anims.Tiles;
                if (tiles.Count == 0)
                    return "no tiles";
                var tile = tiles[random.Next(tiles.Count)];
                g.Anims.Play(tile);
                return $"play {tile.Name}";
            case 4:
                g.Anims.Stop();
                return "stop";
            case 5:
                g.Anims.Swap();
                return "swap";
            case 6:
                var person = g.Anims.People[random.Next(g.Anims.People.Count)];
                g.Anims.Pick(person);
                return $"pick {person.Name}";
            case 7 or 8:
                return $"adjust: {tools.ToggleAdjust(tools.Who(null, Who())).Words}";
            case 9 or 10:
                return $"line up: {tools.LineUp(tools.Who(null, Who()), random.Next(2) == 0).Words}";
            case 11:
                tools.Nudge(tools.Who(null, Who()), (LineUpAxis)random.Next(4), random.Next(2) * 2 - 1, (LineUpStep)random.Next(3));
                return "nudge";
            case 12:
                return random.Next(2) == 0 ? $"mover {tools.SetMover(tools.Who(null, MixGame.Mira), (LineUpWho)random.Next(3))}" : $"reset {tools.ResetLineUp(tools.Who(null, Who()), random.Next(2) == 0).Words}";
            case 13:
                if (random.Next(2) == 0)
                    g.Theirs.Toggle();
                else
                    g.Theirs.Nudge((LineUpAxis)random.Next(4), 1, LineUpStep.Big);
                return "their press";
            case 14:
                if (g.Friend.View().Out && random.Next(3) == 0)
                    g.Friend.Dismiss();
                else
                    g.Friend.Summon();
                return $"friend out {g.Friend.View().Out}";
            case 15 or 16:
                var spot = (OrbiterPlace)random.Next(5);
                (friend.Goes, friend.Into) = OrbiterGroup.IsOpening(spot) ? (friend.Goes, spot) : (spot, OrbiterPlace.Round);
                return $"friend goes {spot}";
            case 17:
                (friend.Model, friend.OwnModel) = random.Next(4) == 0 ? ("heart", obj) : random.Next(2) == 0 ? ("dildo", obj) : ("own", obj);
                friend.PullOut = random.Next(2) == 0;
                return $"friend is {friend.Model}";
            case 18 or 19:
                g.Game.Command(random.Next(4) == 0 ? "intimate off" : "intimate");
                return "intimate";
            case 20:
                g.Game.Plugin.Intimate.View.Climax?.Invoke();
                return "climax";
            case 21:
                var setup = config.SetupFor(random.Next(2) == 0 ? MixGame.Aria : MixGame.Lina);
                (setup.Hugs, setup.Kiss, setup.Holding, setup.HugBehind) = (random.Next(3) != 0, random.Next(3) != 0, random.Next(3) != 0, random.Next(2) == 0);
                return "touches";
            case 22 or 23:
                // Close enough to hug, kiss or join; or a step off.
                var (me, near) = (g.People[MixGame.Aria], random.Next(5) switch { 0 => 0.24f, 1 => 0.3f, 2 => 0.36f, 3 => 0.5f, _ => 1.1f });
                g.LinaGoes = me.Place + new Vector3(MathF.Sin(me.Facing), 0f, MathF.Cos(me.Facing)) * near;
                if (g.LinaSteer is not { } steer || random.Next(2) == 0 || g.LinaWith is not { Away: false })
                    return $"she comes {near}";
                steer.Place(steer.Position, me.Facing + MathF.PI);
                return $"! she turns to the user and comes {near}";
            case 24:
                g.HeldBy = g.HeldBy.Length > 0 ? [] : [MixGame.Aria, random.Next(2) == 0 ? MixGame.Lina : MixGame.Mira];
                g.HeldFollows = random.Next(2) == 0;
                if (g.HeldBy.Length > 0)
                {
                    tools.HoldAnimation(g.HeldBy.Where(n => g.Shown(n) != null).Select(n => new HeldActor(g.People[n].Index, (nint)g.Shown(n)!.Actor)).ToArray(), g.HeldFollows);
                    if (g.People.TryGetValue(g.HeldBy[1], out var with))
                        tools.LinkAnimation(g.People[MixGame.Aria].Index, with.Index, random.Next(3));
                }

                return $"held by another {g.HeldBy.Length}";
            case 25:
                if (g.LinaOut)
                    g.LinaGoesAway(comesBack: random.Next(2) == 0);
                else
                    g.LinaComes(g.People[MixGame.Aria].Place + new Vector3(-0.7f, 0f, 0.9f), 2.2f);
                return $"! she is out {g.LinaOut}";
            case 26 or 27:
                var who = new[] { MixGame.Aria, MixGame.Lina, MixGame.Mira }[random.Next(3)];
                foreach (var key in new[] { who, $"{who} posed" })
                {
                    if (g.People.TryGetValue(key, out var one))
                        one.Small = !one.Small;
                }

                return $"! {who} small {g.Shown(who)?.Small}";
            case 28:
                var gone = new[] { MixGame.Aria, MixGame.Lina, MixGame.Mira }[random.Next(3)];
                if (g.Shown(gone) is { } drawn)
                    drawn.Undrawn = !drawn.Undrawn;
                return $"! {gone} undrawn {g.Shown(gone)?.Undrawn}";
            case 29:
                config.AdultContent = !config.AdultContent;
                return $"! adult {config.AdultContent}";
            case 30:
                config.Enabled = !config.Enabled;
                return $"on {config.Enabled}";
            case 31:
                if (g.GPose && random.Next(3) != 0)
                {
                    var frozen = g.Shown(new[] { MixGame.Aria, MixGame.Lina, MixGame.Mira }[random.Next(3)]);
                    if (frozen == null)
                        return "nobody to pose";
                    frozen.Posed = !frozen.Posed;
                    return $"! {frozen.Name} posed {frozen.Posed}";
                }

                g.GPose = !g.GPose;
                return $"! group pose {g.GPose}";
            case 32:
                config.IntimateMode = !config.IntimateMode;
                return $"intimate mode {config.IntimateMode}";
            case 34 or 35 or 36 or 37 or 38 or 39:
                // The mouse: a pet, or a hold that goes on for a while, on any place of the other one or of themself.
                var (from, on) = (deformer.Find(random.Next(3) == 0 ? MixGame.Lina : MixGame.Aria), deformer.Find(random.Next(3) switch { 0 => MixGame.Aria, 1 => MixGame.Lina, _ => MixGame.Mira }));
                if (config.ActsOnSelf && random.Next(2) == 0)
                    from = on = deformer.Find(MixGame.Aria);
                if (from == null || on == null || on.Runtime.Spots.Count == 0)
                    return "nobody to touch";
                var spots = on.Runtime.Spots.Where(s => s.Found && s.Adult == (random.Next(2) == 0)).DefaultIfEmpty(on.Runtime.Spots[random.Next(on.Runtime.Spots.Count)]).ToArray();
                var (place, holds, right) = (spots[random.Next(spots.Length)].Setup.Name, random.Next(3) != 0, random.Next(2) == 0);
                var asked = deformer.AskAct(from, right, on, place, holds ? ActKind.Hold : ActKind.Tap, ++g.Serial, default, 0.6f, default, default);
                g.Holds = holds && asked ? (from, right, g.Serial, random.Next(20, 300)) : null;
                return $"{(holds ? "hold" : "pet")} {place} of {on.Name} by {from.Name} {asked}";
            case 40:
                if (!g.Fails)
                    return "nothing";
                deformer.FailOnce((EnginePart)random.Next(1, 5));
                return "! a part of the engine fails";
            case 41 or 42:
                var alone = g.Anims.Tiles.Where(t => t.Solo).ToArray();
                if (alone.Length == 0)
                    return "no dances";
                var dance = alone[random.Next(alone.Length)];
                g.Anims.Play(dance);
                return $"dance {dance.Name} with {g.Anims.With.Name} on top";
            case 43 or 44:
                // The arrows, on whoever the user is with: on top of an animation while one plays.
                var mate = tools.Who();
                if (random.Next(4) == 0)
                    return $"arrows: {tools.ToggleAdjust(mate).Words}";
                if (random.Next(4) == 0)
                    return $"placed {tools.Place(mate, new LineUpOffset(random.NextSingle() - 0.5f, random.NextSingle() - 0.5f, 0.3f * random.NextSingle(), 360f * random.NextSingle()), true)}";
                return $"moved {tools.Nudge(mate, (LineUpAxis)random.Next(4), random.Next(2) * 2 - 1, (LineUpStep)random.Next(3))}";
            case 45:
                config.ActsOnSelf = !config.ActsOnSelf;
                return $"touch myself {config.ActsOnSelf}";
            case 46:
                var (whose, role) = (random.Next(2) == 0 ? MixGame.Aria : MixGame.Lina, (PlayRole)random.Next(1, 4));
                PlayRoles.Choose(config.SetupFor(whose), role);
                return $"{whose} is {role} on Body";
            default:
                g.People[MixGame.Aria].Place += new Vector3(0.06f * random.Next(-3, 4), 0f, 0.06f * random.Next(-3, 4));
                return "! the user is moved";
        }
    }

    /// <summary> What is off or away comes back after a moment, or the run would be about nothing. </summary>
    private static string Back(MixGame g, Random random)
    {
        var config = g.Game.Config;
        if (random.Next(60) != 0)
            return string.Empty;
        foreach (var one in g.People.Values)
        {
            if (one.Undrawn)
            {
                one.Undrawn = false;
                return "! drawn again";
            }

            if (one.Small && random.Next(3) == 0)
            {
                foreach (var same in g.People.Values.Where(p => p.Name == one.Name))
                    same.Small = false;
                return "! grown again";
            }
        }

        if (g.HeldBy.Length > 0 && random.Next(2) == 0)
            g.HeldBy = [];
        else if (g.GPose && random.Next(2) == 0)
        {
            g.GPose = false;
            return "! group pose is over";
        }

        if (!config.AdultContent)
            config.AdultContent = true;
        else if (!config.Enabled)
            config.Enabled = true;
        else if (!config.IntimateMode)
            config.IntimateMode = true;
        return string.Empty;
    }

    /// <summary> Lets go of everything, as a user would who wants to see the game's own, and goes on until it is over. </summary>
    private static string LetGo(MixGame g, Watch watch, Random random, bool fine)
    {
        watch.Last = "all let go";
        g.Between = null;
        g.HeldBy = [];
        g.Holds = null;
        g.Anims.Stop();

        // Now and then it ends in group pose, with a posing tool that goes on holding everybody as they are.
        var posed = g.Time % 4f < 1f;
        g.GPose = posed;
        watch.Snaps();
        foreach (var one in g.People.Values)
            (one.Undrawn, one.Small, one.Posed) = (false, false, posed && one.Index > 200);
        g.Friend.Dismiss();
        var (config, tools) = (g.Game.Config, g.Game.Plugin.Tools);
        (config.Enabled, config.AdultContent, config.IntimateMode) = (true, true, true);
        g.Frame(1f / 60f);
        foreach (var name in new[] { MixGame.Lina, MixGame.Mira })
        {
            if (tools.LineUpWith(name) is { On: true })
                tools.ToggleAdjust(tools.Who(null, name));
        }

        g.Game.Command("intimate off");
        g.Game.Plugin.Cum.Clean(all: true);
        foreach (var name in new[] { MixGame.Aria, MixGame.Lina })
        {
            var setup = config.SetupFor(name);
            (setup.Hugs, setup.Kiss, setup.Holding, setup.HugBehind) = (false, false, false, false);
        }

        for (var k = 0; k < (fine ? 1200 : 400); k++)
        {
            // What the pair pressed a moment before comes only now.
            if (k is 60 or 120 && tools.LineUpWith(MixGame.Mira) is { On: true })
                tools.ToggleAdjust(tools.Who(null, MixGame.Mira));
            var dt = fine ? 0.005f : 0.005f + 0.03f * random.NextSingle();
            g.Frame(dt);
            watch.After(dt);
        }

        var left = new List<string>();
        if (g.Theirs.On || g.Theirs.Showing)
            left.Add("their screen still has the line-up");
        config.Enabled = false;
        for (var k = 0; k < (fine ? 900 : 300); k++)
        {
            var dt = fine ? 0.005f : 0.005f + 0.03f * random.NextSingle();
            g.Frame(dt);
            watch.After(dt);
        }

        var deformer = g.Game.Deformer;
        foreach (var one in g.People.Values)
        {
            if (!one.Fake.PoseIsUntouched(out var first))
                left.Add($"{one.Name} {first}");
            if (Vector3.Distance(one.Fake.Skel->Transform.Position, one.Place + one.Seat + Vector3.UnitY * one.Up) > 0f)
                left.Add($"{one.Name}'s root");
        }

        if (deformer.Anims.Shows || deformer.Anims.Plays || deformer.Anims.Asks || deformer.Anims.Opening.Length > 0)
            left.Add("the animation");
        if (tools.LineUpShowing)
            left.Add("the line-up");
        if (g.FriendShows.Length > 0)
            left.Add($"the friend ({g.FriendShows})");
        if (g.Game.Companions.WithYouNow.Length > 0 || g.LinaWith is { Away: true })
            left.Add("the companion with the user");
        if (g.Game.Plugin.Intimate.State.Active)
            left.Add("intimate mode");
        if (tools.Held.On)
            left.Add("the hold");
        foreach (var member in deformer.Scene)
        {
            var body = member.Runtime;
            if (body.AskIn != null || body.Laid || body.Animated || body.KissPartner != null || body.HugPartner != null || body.HugWeight > 0f || body.Plugs.Any(p => p.Weight > 0f) || body.Sockets.Any(s => s.Weight > 0f)
                || body.Hands.Any(h => h.Weight > 0f || h.CarryFade > 0f && h.CarryFingers) || body.Pick != SocketPick.None || body.KeepOut != null || !body.Climax.Equals(default(ClimaxBody)))
                left.Add($"something on {member.Name}");
        }

        var editors = (System.Collections.IDictionary)typeof(Deformer).GetField("editors", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(deformer)!;
        foreach (PoseEditor editor in editors.Values)
        {
            if (editor.HasLedger)
                left.Add($"bones of #{editor.ObjectIndex} in the book");
        }

        return string.Join("; ", left);
    }

    /// <summary> So many runs of so many frames; every length of frame from 5 to 400 ms, or <paramref name="fine"/> for ones of 5 ms alone, in which a leap is a leap. </summary>
    private static (int Wrong, List<(float, string)> Leaps, Dictionary<string, int> Seen) Lots(int from, int runs, int frames, bool fine, Func<MixGame> make, string obj, bool tells = false)
    {
        var (wrong, leaps, seen) = (0, new List<(float, string)>(), new Dictionary<string, int>());
        for (var seed = from; seed < from + runs; seed++)
        {
            var (random, outside) = (new Random(seed), new Random(7919 * seed + 1));
            using var g = make();
            g.Fails = seed % 5 == 0;
            g.Game.Config.ActsOnSelf = seed % 2 == 0;
            var watch = new Watch(g);
            var trail = new List<string>();
            for (var k = 0; k < 400 && !(g.Anims.Ready && g.Anims.Tiles.Any(t => t.Solo)); k++)
            {
                g.Frame(1f / 60f);
                Thread.Sleep(2);
            }

            void Say(string what)
            {
                trail.Add($"{g.Time:F2} {what}");
                watch.Last = string.Join(", ", trail.TakeLast(4));
                if (what.StartsWith('!'))
                    watch.Snaps();
            }

            try
            {
                for (var f = 0; f < frames; f++)
                {
                    var dt = fine ? 0.005f : random.Next(8) switch { 0 => 0.005f, 1 => 0.4f * random.NextSingle(), 2 => 0.1f, 3 => 0.033f, _ => 1f / 60f };
                    g.Between = null;
                    if (random.Next(fine ? 60 : 18) == 0)
                    {
                        if (random.Next(3) == 0)
                            g.Between = () => Say(Next(g, random, obj, between: true));
                        else
                            Say(Next(g, random, obj));
                    }
                    else if (Back(g, random) is { Length: > 0 } back)
                    {
                        Say(back);
                    }

                    // By a lot of its own, so that all else is drawn as it was before this was looked at: a place in the menu's row, the switch, or one for two that stands still.
                    if (outside.Next(fine ? 500 : 150) == 0)
                        Say(Outside(g, outside));

                    g.Frame(dt);
                    watch.After(dt);
                    if (g.Anims.State == AnimState.Waiting && f % 3 == 0)
                        Thread.Sleep(1);
                }

                if (LetGo(g, watch, random, fine) is { Length: > 0 } left)
                    watch.Wrong.Add($"left at the end: {left}; the last were {string.Join(", ", trail.TakeLast(6))}");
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
            if (tells)
                Console.WriteLine($"   seed {seed}: {watch.Wrong.Count} wrong, {trail.Count} things done");
        }

        return (wrong, leaps, seen);
    }

    /// <summary> What has to do with standing still outside: a press on the menu's row of places, the switch for it, or an animation for two that does. </summary>
    private static string Outside(MixGame g, Random random)
    {
        switch (random.Next(8))
        {
            case 0 or 1 or 2 or 3:
                var place = random.Next(3);
                g.Game.Plugin.Intimate.View.PickSocket?.Invoke(place);
                return $"picks place {place}";
            case 4:
                g.Game.Config.AnimPauses = !g.Game.Config.AnimPauses;
                return $"pause on Outside {g.Game.Config.AnimPauses}";
            default:
                if (g.Anims.Tiles.Where(t => t is { Adult: true, Solo: false }).ToArray() is not { Length: > 0 } two)
                    return "none for two";
                var tile = two[random.Next(two.Length)];
                g.Anims.Play(tile);
                return $"play {tile.Name}";
        }
    }

    /// <summary> A bone goes no further than this in 5 ms, in metres: the quickest way there is, of an arm and of one drawn somewhere else, takes it 14 cm. </summary>
    private const float Leap = 0.25f;

    /// <summary> "mix [seed=4] [runs=9] [frames=1500] [rough | fine] [leaps=0] [log] [all]": other lots, more of them or longer ones; one kind of frames alone; the greatest leaps, with what the log said last. </summary>
    public static int Run(string[] args)
    {
        (passed, failed) = (0, 0);
        Watch.Log = args.Contains("log");
        var root = Path.Combine(Path.GetTempPath(), $"entwine-mix-{Environment.ProcessId}");
        int Number(string word, int usual) => args.FirstOrDefault(a => a.StartsWith(word + "=", StringComparison.Ordinal)) is { } said ? int.Parse(said[(word.Length + 1)..]) : usual;
        try
        {
            Mods(Path.Combine(root, "mods"));
            var obj = Path.Combine(root, "own.obj");
            File.WriteAllText(obj, FriendChecks.Cylinder(0.02f, 0.18f));
            File.WriteAllText(Path.ChangeExtension(obj, ".json"), """{ "cums": true }""");
            MixGame Make() => new(MadeUp(101, 1.03f), MadeUp(801, 0.97f), MadeUp(1401, 1f), () => Path.Combine(root, "mods"), Path.Combine(root, "kept"), Person);
            foreach (var fine in new[] { false, true })
            {
                if (args.Contains(fine ? "rough" : "fine") || args.Contains("pair"))
                    continue;
                var (wrong, leaps, seen) = Lots(Number("seed", 4), Number("runs", 9), Number("frames", 1500), fine, Make, obj, args.Contains("all"));
                Console.WriteLine($"  {(fine ? "5 ms" : "5 to 400 ms")}: {string.Join(", ", seen.OrderByDescending(s => s.Value).Select(s => $"{s.Key} {s.Value}"))}");
                foreach (var (far, what) in leaps.OrderByDescending(l => l.Item1).Take(Number("leaps", 0)))
                    Console.WriteLine($"  leap {far * 100f:F0} cm: {what}");
                Check($"everything at once, frames of {(fine ? "5 ms" : "5 to 400 ms")}: nothing is wrong and nothing is left ({wrong})", wrong == 0);
                if (fine)
                    Check($"everything at once: no bone leaps ({leaps.Select(l => l.Item1).DefaultIfEmpty().Max() * 100f:F0} cm in 5 ms; {leaps.OrderByDescending(l => l.Item1).Select(l => l.Item2).FirstOrDefault()})", leaps.All(l => l.Item1 < Leap));
            }
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, true);
        }

        RunPairs(args);
        Console.WriteLine($"everything at once, whole plugin: {passed} passed, {failed} failed");
        return failed;
    }
}
