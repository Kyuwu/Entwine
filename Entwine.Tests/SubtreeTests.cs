using System;
using System.Numerics;
using Entwine.Deform;
using FFXIVClientStructs.Havok.Common.Base.Math.QsTransform;

namespace Entwine.Tests;

/// <summary>
/// The bone writer moves "all that hangs on a bone" by a walk order worked out once per rig, and keeps what it wrote
/// in a list, where it used to climb up from every bone of the skeleton and look every write up. These checks hold
/// it against the old way, written out here bone by bone, on made-up rigs of every awkward kind: bones in any order,
/// several roots, a ring of bones, a bone hanging on one that is not there, a chain deeper than the climb goes, a
/// pose shorter than its rig, face and hair hanging on the main skeleton, and a rig that changes where it is.
/// Every bone of every pose has to come out the same to the bit.
/// </summary>
internal static unsafe class SubtreeTests
{
    public static void Run(T t)
    {
        var random = new Random(20261207);
        int rigs = 0, moves = 0, wrongMoves = 0, asked = 0, wrongAnswers = 0, kept = 0, wrongKept = 0, pastEnd = 0;
        string? first = null;
        foreach (var kind in Enum.GetValues<Kind>())
        {
            for (var round = 0; round < 8; round++)
            {
                rigs++;
                var partials = Rig(random, kind);
                using var quick = new FakeCharacter(Vector3.Zero, 0f, 1f, partials);
                using var plain = new FakeCharacter(Vector3.Zero, 0f, 1f, partials);
                using var rest = new FakeCharacter(Vector3.Zero, 0f, 1f, partials);
                var lengths = new int[partials.Length];
                for (var p = 0; p < partials.Length; p++)
                    lengths[p] = partials[p].Bones.Count;

                // A pose shorter than its rig, as while a model is changed under a posing tool.
                if (round % 4 == 3)
                {
                    lengths[0] = Math.Max(2, lengths[0] - 1 - random.Next(5));
                    foreach (var body in new[] { quick, plain, rest })
                        body.ShortenPose(0, lengths[0]);
                }

                var editor = new PoseEditor(0, 1);
                var old = new PoseEditor(1, 2);
                for (var frame = 0; frame < 4; frame++)
                {
                    // The rig changes where it is: one bone hangs on another one from now on. Whatever was worked
                    // out for the rig as it was has to go.
                    if (frame == 2 && kind != Kind.Deep)
                    {
                        var bones = partials[0].Bones;
                        var moved = 1 + random.Next(bones.Count - 1);
                        var onto = random.Next(bones.Count);
                        bones[moved].Parent = onto;
                        foreach (var body in new[] { quick, plain, rest })
                            body.Skel->PartialSkeletons[0].GetHavokPose(0)->Skeleton->ParentIndices.Data[moved] = (short)onto;
                    }

                    // Every other frame the pose is kept, as posing tools do: what was written is put back first.
                    if (frame % 2 == 0)
                    {
                        quick.ResetPose();
                        plain.ResetPose();
                    }

                    editor.Begin(quick.Skel);
                    old.Begin(plain.Skel);
                    if (frame % 2 == 1)
                    {
                        kept++;
                        if (!Same(quick, rest, partials) || !Same(plain, rest, partials))
                        {
                            wrongKept++;
                            first ??= $"{kind} rig {round}: a kept pose was not put back as it was";
                        }
                    }

                    for (var m = 0; m < 14; m++)
                    {
                        var p = random.Next(4) == 0 ? random.Next(partials.Length) : 0;
                        var bone = new BoneRef(p, random.Next(lengths[p]));
                        var exclude = random.Next(3) switch
                        {
                            0 => BoneRef.None,
                            1 => new BoneRef(p, random.Next(lengths[p])),
                            _ => new BoneRef(random.Next(partials.Length), random.Next(partials[p].Bones.Count)),
                        };
                        var includeSelf = random.Next(2) == 0;
                        var from = new Vector3(random.NextSingle(), random.NextSingle() + 0.5f, random.NextSingle()) * 0.5f;
                        var to = from + new Vector3(random.NextSingle() - 0.5f, random.NextSingle() - 0.5f, random.NextSingle() - 0.5f) * 0.2f;
                        var turn = m % 5 == 4
                            ? Quaternion.Identity
                            : Quaternion.CreateFromAxisAngle(Vector3.Normalize(new Vector3(random.NextSingle() - 0.5f, random.NextSingle() - 0.5f, random.NextSingle() + 0.1f)), random.NextSingle() * 2f - 1f);

                        editor.MoveSubtree(bone, from, to, turn, includeSelf, exclude);
                        MoveTheOldWay(old, partials, lengths, bone, from, to, turn, includeSelf, exclude);
                        moves++;
                        if (!Same(quick, plain, partials))
                        {
                            wrongMoves++;
                            first ??= $"{kind} rig {round}, frame {frame}: moving all on bone {bone.Index} of partial {bone.Partial} (itself too: {includeSelf}, but not {exclude.Partial}/{exclude.Index})";
                        }

                        // A single bone written and read back, and what it was before anything wrote it.
                        var one = new BoneRef(p, random.Next(lengths[p]));
                        if (editor.TryGet(one, out var now) && old.TryGet(one, out var then))
                        {
                            now.Pos += new Vector3(0.01f, 0f, -0.02f);
                            then.Pos += new Vector3(0.01f, 0f, -0.02f);
                            editor.Set(one, now);
                            old.Set(one, then);
                        }

                        asked++;
                        var wasQuick = editor.TryGetUnwritten(one, out var beforeQuick);
                        var wasRest = Unwritten(rest, one, out var beforeRest);
                        if (wasQuick != wasRest || (wasQuick && !beforeQuick.Equals(beforeRest)))
                        {
                            wrongAnswers++;
                            first ??= $"{kind} rig {round}: bone {one.Index} of partial {one.Partial} before it was written";
                        }
                    }

                    // "Does this bone hang below that one" for a few hundred pairs, against the climb.
                    for (var q = 0; q < 300; q++)
                    {
                        var p = random.Next(partials.Length);
                        var n = partials[p].Bones.Count;
                        var bone = random.Next(n + 2) - 1;
                        var above = random.Next(n + 2) - 1;
                        asked++;
                        if (editor.IsDescendant(p, bone, above) != Hangs(partials[p], bone, above))
                        {
                            wrongAnswers++;
                            first ??= $"{kind} rig {round}: whether bone {bone} hangs below {above} in partial {p}";
                        }
                    }

                    editor.End();
                    old.End();
                }

                if (round % 4 == 3 && (!quick.PastTheEndUntouched(0) || !plain.PastTheEndUntouched(0)))
                    pastEnd++;
            }
        }

        t.Check($"bones: all that hangs on a bone moves exactly as by climbing up from every bone, to the bit ({moves} moves on {rigs} made-up rigs of {Enum.GetValues<Kind>().Length} kinds; {wrongMoves} differ{(first != null ? $", first: {first}" : string.Empty)})", wrongMoves == 0);
        t.Check($"bones: \"hangs below\", and a bone as it was before it was written, are answered as before ({asked} asked, {wrongAnswers} differ)", wrongAnswers == 0);
        t.Check($"bones: a pose that was kept gets every written bone put back exactly ({kept} kept frames, {wrongKept} not as they were)", wrongKept == 0 && kept > 0);
        t.Check($"bones: nothing is written past the end of a pose shorter than its rig ({pastEnd} poses written past)", pastEnd == 0);
        NothingLeftBehind(t);
    }

    /// <summary> The list of written bones starts empty every frame, also after a frame in which the character was gone, and takes thousands of bones. </summary>
    private static void NothingLeftBehind(T t)
    {
        var main = new FakePartial().Add("n_root", -1, 0, 0, 0);
        for (var i = 1; i < 3000; i++)
            main.Add($"b{i}", (i - 1) / 2, 0.01f * (i % 7), 0.001f * i, 0);
        using var body = new FakeCharacter(Vector3.Zero, 0f, 1f, main);
        using var rest = new FakeCharacter(Vector3.Zero, 0f, 1f, main);
        var editor = new PoseEditor(0, 1);
        editor.Begin(body.Skel);
        editor.MoveSubtree(new BoneRef(0, 0), Vector3.Zero, new Vector3(0.1f, 0.2f, 0.3f), Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.5f), includeSelf: true, exclude: BoneRef.None);
        var wrote = editor.HasLedger && !Same(body, rest, [main]);
        editor.End();

        // Gone for a frame: what was written is forgotten, nothing is put back later.
        editor.Begin((FFXIVClientStructs.FFXIV.Client.Graphics.Render.Skeleton*)null);
        var forgot = !editor.HasLedger;
        editor.Begin(body.Skel);
        var untouched = !Same(body, rest, [main]) && !editor.HasLedger && editor.RestoredTotal == 0;
        editor.End();

        // Written again and kept: all 3000 are put back.
        body.ResetPose();
        editor.Begin(body.Skel);
        editor.MoveSubtree(new BoneRef(0, 0), Vector3.Zero, new Vector3(0.1f, 0.2f, 0.3f), Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.5f), includeSelf: true, exclude: BoneRef.None);
        editor.End();
        editor.Begin(body.Skel);
        var back = Same(body, rest, [main]) && editor.RestoredTotal == 3000 && !editor.HasLedger;
        editor.End();
        t.Check($"bones: 3000 bones written in one frame are all put back when the pose is kept ({editor.RestoredTotal} put back), and none after a frame without the character",
            wrote && forgot && untouched && back);
    }

    private enum Kind
    {
        /// <summary> As the game's rigs are: every bone after the one it hangs on. </summary>
        Ordered,

        /// <summary> A proper tree with its bones in any order. </summary>
        Shuffled,

        /// <summary> Several roots. </summary>
        Forest,

        /// <summary> Some bones hang on each other in a ring, one on itself. </summary>
        Ring,

        /// <summary> Bones that hang on a bone that is not there: past the end, or a negative number that is not "none". </summary>
        Stray,

        /// <summary> A chain deeper than the climb goes (512), so the far end of it does not count as hanging on its start. </summary>
        Deep,
    }

    private static FakePartial[] Rig(Random random, Kind kind)
    {
        var count = kind == Kind.Deep ? 700 : 30 + random.Next(170);
        var parents = new int[count];
        parents[0] = -1;
        for (var i = 1; i < count; i++)
        {
            parents[i] = kind switch
            {
                Kind.Deep => i < 600 ? i - 1 : random.Next(i),
                Kind.Forest => random.Next(6) == 0 ? -1 : random.Next(i),
                _ => random.Next(8) == 0 ? i - 1 : random.Next(i),
            };
        }

        // The same tree with its bones renumbered at random.
        if (kind == Kind.Shuffled)
        {
            var place = new int[count];
            for (var i = 0; i < count; i++)
                place[i] = i;
            for (var i = count - 1; i > 0; i--)
            {
                var j = random.Next(i + 1);
                (place[i], place[j]) = (place[j], place[i]);
            }

            var shuffled = new int[count];
            for (var i = 0; i < count; i++)
                shuffled[place[i]] = parents[i] < 0 ? -1 : place[parents[i]];
            parents = shuffled;
        }

        if (kind == Kind.Ring)
        {
            // A ring of three with a few bones hanging on it, and a bone that hangs on itself.
            var a = 1 + random.Next(count - 1);
            var b = 1 + random.Next(count - 1);
            var c = 1 + random.Next(count - 1);
            (parents[a], parents[b], parents[c]) = (b, c, a);
            var self = 1 + random.Next(count - 1);
            parents[self] = self;
        }

        if (kind == Kind.Stray)
        {
            for (var k = 0; k < 4; k++)
                parents[1 + random.Next(count - 1)] = k % 2 == 0 ? count + random.Next(40) : -2 - random.Next(3);
        }

        var main = new FakePartial();
        for (var i = 0; i < count; i++)
        {
            main.Add($"b{i}", parents[i], random.NextSingle() - 0.5f, random.NextSingle() * 1.6f, random.NextSingle() - 0.5f);
            main.Bones[i].Rot = Quaternion.Normalize(new Quaternion(random.NextSingle() - 0.5f, random.NextSingle() - 0.5f, random.NextSingle() - 0.5f, random.NextSingle() + 0.2f));
            main.Bones[i].Scale = new Vector3(0.8f + 0.4f * random.NextSingle());
        }

        // A few bones no pose should have: not a number, far outside any body, and a turn that is none. They stay as they are.
        main.Bones[1 + random.Next(count - 1)].Pos = new Vector3(float.NaN, 0f, 0f);
        main.Bones[1 + random.Next(count - 1)].Pos = new Vector3(0f, 19.99f, 0f);
        main.Bones[1 + random.Next(count - 1)].Rot = new Quaternion(0f, 0f, 0f, 0.5f);

        // A face hanging on one bone, as the game records it; and hair with two roots, each named after a main bone.
        var face = new FakePartial { ConnectedParent = (short)random.Next(count), ConnectedBone = 0 };
        var faceBones = 5 + random.Next(30);
        for (var i = 0; i < faceBones; i++)
            face.Add($"f{i}", i == 0 ? -1 : random.Next(i), random.NextSingle() * 0.1f, 1.5f + random.NextSingle() * 0.1f, random.NextSingle() * 0.1f);

        var hair = new FakePartial();
        var hairBones = 6 + random.Next(20);
        hair.Add($"b{random.Next(count)}", -1, 0f, 1.6f, 0f);
        hair.Add($"b{random.Next(count)}", -1, 0f, 1.6f, -0.05f);
        for (var i = 2; i < hairBones; i++)
            hair.Add($"h{i}", random.Next(i), random.NextSingle() * 0.1f, 1.6f + random.NextSingle() * 0.1f, random.NextSingle() * 0.1f);
        return [main, face, hair];
    }

    // ---- the old way, bone by bone ----

    /// <summary> As the writer asked before: up from the bone, parent after parent, 512 at most. </summary>
    private static bool Hangs(FakePartial partial, int bone, int ancestor)
    {
        var n = partial.Bones.Count;
        if (bone < 0 || bone >= n)
            return false;

        var guard = 0;
        for (int k = (short)partial.Bones[bone].Parent; k >= 0 && k < n && guard++ < 512; k = (short)partial.Bones[k].Parent)
        {
            if (k == ancestor)
                return true;
        }

        return false;
    }

    private static void MoveTheOldWay(PoseEditor editor, FakePartial[] partials, int[] lengths, BoneRef bone, Vector3 oldPivot, Vector3 newPivot, Quaternion turn, bool includeSelf, BoneRef exclude)
    {
        if (!bone.Valid || bone.Partial >= partials.Length || bone.Index >= lengths[bone.Partial])
            return;

        void MoveOne(BoneRef which)
        {
            if (!editor.TryGet(which, out var value))
                return;

            value.Pos = newPivot + Vector3.Transform(value.Pos - oldPivot, turn);
            value.Rot = Quaternion.Normalize(turn * value.Rot);
            editor.Set(which, value);
        }

        var hasExclude = exclude.Valid && exclude.Partial == bone.Partial;
        for (var i = 0; i < lengths[bone.Partial]; i++)
        {
            var isSelf = i == bone.Index;
            if (isSelf ? !includeSelf : !Hangs(partials[bone.Partial], i, bone.Index))
                continue;
            if (hasExclude && (i == exclude.Index || Hangs(partials[bone.Partial], i, exclude.Index)))
                continue;

            MoveOne(new BoneRef(bone.Partial, i));
        }

        if (bone.Partial != 0)
            return;

        // Face, hair and gear: every root of another partial skeleton follows the main bone it hangs on.
        for (var p = 1; p < partials.Length; p++)
        {
            var bones = partials[p].Bones;
            var roots = bones.FindAll(b => b.Parent < 0).Count;
            for (var i = 0; i < bones.Count; i++)
            {
                if (bones[i].Parent >= 0)
                    continue;

                var anchor = -1;
                if (roots == 1 && partials[p].ConnectedParent >= 0)
                    anchor = partials[p].ConnectedParent;
                else
                {
                    for (var k = 0; k < Math.Min(partials[0].Bones.Count, lengths[0]) && anchor < 0; k++)
                    {
                        if (partials[0].Bones[k].Name == bones[i].Name)
                            anchor = k;
                    }
                }

                if (anchor < 0)
                    continue;
                if (anchor != bone.Index && !Hangs(partials[0], anchor, bone.Index))
                    continue;
                if (hasExclude && (anchor == exclude.Index || Hangs(partials[0], anchor, exclude.Index)))
                    continue;

                for (var k = 0; k < lengths[p]; k++)
                {
                    if (k == i || Hangs(partials[p], k, i))
                        MoveOne(new BoneRef(p, k));
                }
            }
        }
    }

    /// <summary> A bone of a body nothing has written, read as the writer reads one. </summary>
    private static bool Unwritten(FakeCharacter rest, BoneRef bone, out Xform value)
    {
        var pose = rest.Skel->PartialSkeletons[bone.Partial].GetHavokPose(0);
        var t = pose->ModelPose.Data + bone.Index;
        value = new Xform(
            new Vector3(t->Translation.X, t->Translation.Y, t->Translation.Z),
            new Quaternion(t->Rotation.X, t->Rotation.Y, t->Rotation.Z, t->Rotation.W),
            new Vector3(t->Scale.X, t->Scale.Y, t->Scale.Z));
        return value.IsFinite;
    }

    /// <summary> Every bone of every pose the same to the bit, over the whole rig, also past the end of a shortened pose. </summary>
    private static bool Same(FakeCharacter a, FakeCharacter b, FakePartial[] partials)
    {
        for (var p = 0; p < partials.Length; p++)
        {
            var bytes = partials[p].Bones.Count * sizeof(hkQsTransformf);
            var one = new ReadOnlySpan<byte>(a.Skel->PartialSkeletons[p].GetHavokPose(0)->ModelPose.Data, bytes);
            var two = new ReadOnlySpan<byte>(b.Skel->PartialSkeletons[p].GetHavokPose(0)->ModelPose.Data, bytes);
            if (!one.SequenceEqual(two))
                return false;
        }

        return true;
    }
}
