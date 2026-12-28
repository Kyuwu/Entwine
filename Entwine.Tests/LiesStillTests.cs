using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> A hand or a foot that lies somewhere, on a body that stands still, lies still: what an arm is solved by (the side of its elbow, how its forearm is rolled, which way its fingers lie) may
/// each answer the others, and then the hand swings to and fro for ever. On walls, on things at every height, and on somebody else. </summary>
internal static class LiesStillTests
{
    private const float Dt = 1f / 60f;

    /// <summary> How long a limb has to be there and settled, and how long it is watched then, in seconds; and how far apart any two places of a bone of it may be meanwhile, in metres: less than that nobody
    /// sees. </summary>
    private const float Settles = 4f, Watched = 2f, Stirs = 0.003f;

    private static int serial = 910_000;

    /// <summary> How far a bone of one limb strayed while it should have lain still, and which one; below 0 where it never came to lie there. </summary>
    internal static (float Path, string Bone) Path(Action<World, List<FakeCharacter>, Func<World, WorldPlace, ActAsk>, Action<HandState, ActAsk>> make, bool right, bool foot)
    {
        var world = new World { Turned = _ => null, HandsEnabled = true };
        world.Engine.AllowActs = world.Engine.AllowAdult = true;
        var (bodies, asks) = (new List<FakeCharacter>(), new List<(HandState Limb, ActAsk Ask)>());
        make(world, bodies, (w, place) => new ActAsk { Serial = System.Threading.Interlocked.Increment(ref serial), Kind = ActKind.Hold, Target = w.Engine.Things, Spot = w.Engine.Thing, World = place, Strength = 1f }, (limb, ask) => asks.Add((limb, ask)));
        var side = right ? "r" : "l";
        string[] names = foot ? [$"j_asi_b_{side}", $"j_asi_d_{side}", $"j_asi_e_{side}"] : [$"j_ude_b_{side}", $"j_te_{side}", $"j_naka_b_{side}", $"j_oya_b_{side}"];
        var (low, high, lay) = (Enumerable.Repeat(new Vector3(float.MaxValue), names.Length).ToArray(), Enumerable.Repeat(new Vector3(float.MinValue), names.Length).ToArray(), true);
        for (var k = 0; k < (Settles + Watched) / Dt; k++)
        {
            foreach (var (limb, ask) in asks)
            {
                if (k == 3)
                    limb.Asked = ask;
                ask.Quiet = 0f;
            }

            world.Frame(Dt);
            for (var i = 0; i < names.Length; i++)
            {
                var now = bodies[0].WorldNow(names[i], 0);
                if (k * Dt > Settles)
                    (low[i], high[i]) = (Vector3.Min(low[i], now), Vector3.Max(high[i], now));
            }

            if (k * Dt > Settles)
                lay &= asks.All(a => a.Limb.Act is { Phase: ActPhase.Held });
        }

        foreach (var body in bodies)
            body.Dispose();
        var went = low.Zip(high, Vector3.Distance).ToArray();
        var most = Array.IndexOf(went, went.Max());
        return (lay ? went[most] : -1f, names[most]);
    }

    private static Member Alone(World world, FakeCharacter body, string name)
    {
        var member = world.Add(body, name);
        var setup = member.Setup;
        (setup.Hugs, setup.HugBehind, setup.HugSide, setup.Kiss, setup.Holding, setup.Plugs, setup.Sockets) = (false, false, false, false, false, [], []);
        foreach (var hand in setup.Hands!)
            hand.Touch = false;
        return member;
    }

    /// <summary> A place on a thing, for one hand of a body that stands still. </summary>
    private static (float Path, string Bone) OnThing(WorldPlace place, bool right, float size) => Path((world, bodies, on, ask) =>
    {
        bodies.Add(FakeCharacter.Soft(Vector3.Zero, 0f, size));
        var me = Alone(world, bodies[0], "One");
        me.IsLocal = true;
        world.Run(2, Dt);
        ask(me.Hands.First(h => h.IsRight == right), on(world, place));
    }, right, foot: false);

    /// <summary> A place on somebody who stands before the one whose hand it is, turned so many degrees. </summary>
    private static (float Path, string Bone) OnBody(string spot, bool right, float off, float turned) => Path((world, bodies, _, ask) =>
    {
        bodies.Add(FakeCharacter.Soft(Vector3.Zero, 0f));
        bodies.Add(FakeCharacter.Soft(new Vector3(0.03f, 0f, off), 180f + turned));
        var (me, them) = (Alone(world, bodies[0], "One"), Alone(world, bodies[1], "Two"));
        (me.IsLocal, them.Kin) = (true, Kin.Pair);
        foreach (var part in PartTemplates.Spots)
        {
            PartTemplates.Set(them.Setup, part.Id, true);
            PartTemplates.SetAllow(them.Setup, part.Id, Allow.Grab, true);
        }

        world.Run(2, Dt);
        if (them.Spots.FirstOrDefault(s => s.Setup.Name == spot) is { } there)
            ask(me.Hands.First(h => h.IsRight == right), new ActAsk { Serial = System.Threading.Interlocked.Increment(ref serial), Kind = ActKind.Hold, Target = them, Spot = there, Strength = 1f });
    }, right, foot: false);

    /// <summary> Runs all of them side by side and says which did not lie still. </summary>
    private static (int Lay, string Wrong, float Most) All<TCase>(IEnumerable<TCase> cases, Func<TCase, (float Path, string Bone)> run) where TCase : notnull
    {
        var all = cases.ToArray();
        var found = new (float Path, string Bone)[all.Length];
        Parallel.For(0, all.Length, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i => found[i] = run(all[i]));
        var wrong = Enumerable.Range(0, all.Length).Where(i => found[i].Path > Stirs).OrderByDescending(i => found[i].Path).ToArray();
        return (found.Count(f => f.Path >= 0f), wrong.Length == 0 ? "none" : $"{wrong.Length}: {string.Join("; ", wrong.Take(6).Select(i => FormattableString.Invariant($"{all[i]} {found[i].Bone} {found[i].Path * 100f:F1} cm")))}", found.Max(f => f.Path));
    }

    /// <summary> Lays a body down: its head to the left of the one before it, on its back, its side or its front, so high up. </summary>
    private static FakeCharacter Lying(Vector3 at, float rolled)
    {
        var body = FakeCharacter.Soft(at, 0f);
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2f) * Quaternion.CreateFromAxisAngle(Vector3.UnitY, rolled * MathF.PI / 180f);
        var middle = new Vector3(0f, 0.95f, 0f);
        foreach (var bone in body.Partials.SelectMany(p => p.Bones).Where(b => b.Name != "n_root"))
            (bone.Pos, bone.Rot) = (Vector3.Transform(bone.Pos - middle, turn), Quaternion.Normalize(turn * bone.Rot));
        body.ResetPose();
        return body;
    }

    /// <summary> A hand on somebody who lies before the one whose hand it is, as on a bed: the side of them toward that one is upright, as a wall is. </summary>
    private static void OnWhoLies(T t)
    {
        string[] spots = ["Left side of the waist", "Right side of the waist", "Left hip", "Right hip", "Left thigh", "Right thigh", "Left upper arm", "Right upper arm", "Left lower leg", "Right lower leg", "Back, left", "Back, right"];
        var cases = (from spot in spots
                     from high in new[] { 0.75f, 0.95f, 1.15f }
                     from off in new[] { 0.36f, 0.48f }
                     from rolled in new[] { 0f, 90f, 180f, -90f }
                     from right in new[] { true, false }
                     select (Spot: spot, High: high, Off: off, Rolled: rolled, Right: right)).ToArray();
        var found = All(cases, c => Path((world, bodies, _, ask) =>
        {
            bodies.Add(FakeCharacter.Soft(Vector3.Zero, 0f));
            bodies.Add(Lying(new Vector3(0f, c.High, c.Off), c.Rolled));
            var (me, them) = (Alone(world, bodies[0], "One"), Alone(world, bodies[1], "Two"));
            (me.IsLocal, them.Kin) = (true, Kin.Pair);
            foreach (var part in PartTemplates.Spots)
            {
                PartTemplates.Set(them.Setup, part.Id, true);
                PartTemplates.SetAllow(them.Setup, part.Id, Allow.Grab, true);
            }

            world.Run(2, Dt);
            if (them.Spots.FirstOrDefault(s => s.Setup.Name == c.Spot) is { } there)
                ask(me.Hands.First(h => h.IsRight == c.Right), new ActAsk { Serial = System.Threading.Interlocked.Increment(ref serial), Kind = ActKind.Hold, Target = them, Spot = there, Strength = 1f });
        }, c.Right, foot: false));
        t.Check($"lies still, a hand on somebody who lies down ({found.Lay} of {cases.Length} places it gets to): which goes on moving, {found.Wrong} ({found.Most * 1000f:F1} mm at the most)", found.Lay > 20 && found.Wrong == "none");
    }

    /// <summary> A body on its own with one hand asked for on a wall, watched frame by frame. </summary>
    private static void OnWall(Vector3 at, bool right, int frames, Action<int, World, ActAsk>? each, Action<int, FakeCharacter, HandState> watch, float bobs = 0f, float hertz = 1.5f)
    {
        var world = new World { Turned = _ => null, HandsEnabled = true };
        world.Engine.AllowActs = world.Engine.AllowAdult = true;
        using var body = FakeCharacter.Soft(Vector3.Zero, 0f);
        var me = Alone(world, body, "One");
        me.IsLocal = true;
        var clock = 0f;
        world.BeforeStep = () =>
        {
            // The hips and all on them, as an animation has them go up and down.
            if (bobs > 0f && me.Editor is { } editor && editor.Find("n_hara") is { Valid: true } hips && editor.TryGet(hips, out var now))
                editor.MoveSubtree(hips, now.Pos, now.Pos + Vector3.UnitY * (bobs * MathF.Sin(2f * MathF.PI * hertz * clock)), Quaternion.Identity, includeSelf: true, exclude: BoneRef.None);
        };
        world.Run(2, Dt);
        var hand = me.Hands.First(h => h.IsRight == right);
        var ask = new ActAsk { Serial = System.Threading.Interlocked.Increment(ref serial), Kind = ActKind.Hold, Target = world.Engine.Things, Spot = world.Engine.Thing, World = new WorldPlace(at, -Vector3.UnitZ, Vector3.UnitY), Strength = 1f };
        for (var k = 0; k < frames; k++)
        {
            if (k == 3)
                hand.Asked = ask;
            each?.Invoke(k, world, ask);
            ask.Quiet = 0f;
            clock += Dt;
            world.Frame(Dt);
            watch(k, body, hand);
        }
    }

    /// <summary> On a body that goes up and down with its animation a hand on a wall keeps its way: it does not turn half round and back with every beat. </summary>
    private static void Bobbing(T t)
    {
        var (turned, lay, most, where) = (0, 0, 0, string.Empty);
        foreach (var high in new[] { 0.85f, 0.95f, 1.0f, 1.05f, 1.1f, 1.15f, 1.2f, 1.3f })
        foreach (var off in new[] { 0.4f, 0.5f, 0.6f })
        foreach (var bobs in new[] { 0.03f, 0.05f })
        {
            var (turns, was, held) = (0, Vector3.Zero, false);
            OnWall(new Vector3(-0.2f, high, off), true, 420, null, (k, _, hand) =>
            {
                held = hand.Act is { Phase: ActPhase.Held, FromShare: <= 0f };
                if (held && k > 150)
                {
                    turns += was != Vector3.Zero && Vector3.Dot(was, hand.LieAlong) < 0f ? 1 : 0;
                    was = hand.LieAlong;
                }
            }, bobs);
            lay += held ? 1 : 0;
            turned += turns > 1 ? 1 : 0;
            if (turns > most)
                (most, where) = (turns, FormattableString.Invariant($", {high} m up and {off} m off, going {bobs * 100f:F0} cm up and down"));
        }

        t.Check($"lies still, a hand on a wall on a body that goes up and down ({lay} of 48 places): it turns over and back in {turned} of them ({most} times in four seconds at the most{where})", lay > 30 && turned == 0);
    }

    /// <summary> Dragged down a wall and up again a hand goes over to the other way once, and lies flat on it after, its fingers up or down it. </summary>
    private static void DownTheWall(T t)
    {
        var (worst, aside, lay, where) = (0f, 0f, 0, string.Empty);
        foreach (var right in new[] { true, false })
        foreach (var x in new[] { -0.3f, -0.2f, -0.1f, 0f })
        foreach (var off in new[] { 0.38f, 0.48f })
        foreach (var (from, to) in new[] { (1.35f, 0.85f), (0.85f, 1.35f) })
        {
            var at = new Vector3(right ? x : -x, from, off);
            OnWall(at, right, 420, (k, world, ask) =>
            {
                if (k is >= 150 and < 240)
                    ask.World = new WorldPlace(at with { Y = from + (to - from) * (k - 149) / 90f }, -Vector3.UnitZ, Vector3.UnitY);
            }, (k, body, hand) =>
            {
                if (k != 419 || hand.Act is not { Phase: ActPhase.Held })
                    return;

                lay++;
                var side = right ? "r" : "l";
                var turn = Quaternion.Normalize(body.Now($"j_te_{side}").Rot * Quaternion.Conjugate(hand.RestEnd.Rot));
                var (palm, fingers) = (Vector3.Transform(hand.PalmModel, turn), Vector3.Transform(hand.FingersModel, turn));
                var (tilted, sideways) = (MathF.Acos(Math.Clamp(palm.Z / palm.Length(), -1f, 1f)) * 180f / MathF.PI, MathF.Acos(Math.Clamp(MathF.Abs(fingers.Y) / fingers.Length(), 0f, 1f)) * 180f / MathF.PI);
                aside = MathF.Max(aside, sideways);
                if (tilted > worst)
                    (worst, where) = (tilted, FormattableString.Invariant($", the {(right ? "right" : "left")} hand {at.X:F1} aside, {off} m off, from {from} to {to} m"));
            });
        }

        t.Check($"lies still, a hand dragged half a metre down a wall or up it ({lay} of 32): it lies flat there after, {worst:F0} degrees off at the most{where}, its fingers {aside:F0} degrees off up or down at the most", lay > 24 && worst < 28f && aside < 75f);
    }

    /// <summary> A foot that is held on something touches it: where its leg does not quite get to the place the sole slides along to where it does, and does not hang before it. </summary>
    private static void SolesLieOn(T t)
    {
        var (lay, hangs, worst, where) = (0, 0, 0f, string.Empty);
        var cases = (from wall in new[] { true, false }
                     from high in new[] { 0.1f, 0.25f, 0.4f, 0.55f, 0.7f, 0.85f, 1.0f }
                     from aside in new[] { 0f, 0.12f, 0.3f }
                     from off in new[] { 0.3f, 0.45f, 0.6f, 0.72f }
                     select (Wall: wall, High: high, Aside: aside, Off: off)).ToArray();
        foreach (var (wall, high, aside, off) in cases)
        {
            using var body = FeetTests.Body(Vector3.Zero, 0f);
            var world = new World { Turned = _ => null, HandsEnabled = true };
            world.Engine.AllowActs = world.Engine.AllowAdult = true;
            var me = Alone(world, body, "One");
            me.IsLocal = true;
            world.Run(2, Dt);
            var foot = me.Feet.First(f => f.IsRight);
            var place = wall ? new WorldPlace(new Vector3(-aside, high, off), -Vector3.UnitZ, Vector3.UnitY) : new WorldPlace(new Vector3(-aside, high, off), Vector3.UnitY, Vector3.Zero);
            if (LinkEngine.ThingShort(foot, place.Point, place.Normal) > 0.02f)
                continue;

            var ask = foot.Asked = new ActAsk { Serial = System.Threading.Interlocked.Increment(ref serial), Kind = ActKind.Hold, Target = world.Engine.Things, Spot = world.Engine.Thing, World = place, Strength = 1f };
            for (var k = 0; k < 200; k++)
            {
                ask.Quiet = 0f;
                world.Frame(Dt);
            }

            if (foot.Act is not { Phase: ActPhase.Held })
                continue;

            lay++;
            var before = Vector3.Dot(foot.ShownGripWorld - place.Point, place.Normal);
            hangs += before > 0.025f ? 1 : 0;
            if (before > worst)
                (worst, where) = (before, FormattableString.Invariant($", {(wall ? "a wall" : "a step")} {high} m up, {aside} aside, {off} off"));
        }

        t.Check($"lies still, a sole on every place its leg gets to ({lay}): it lies on it and hangs before it in {hangs} ({worst * 1000f:F0} mm at the most{where})", lay > 40 && hangs == 0);
    }

    public static void Check(T t)
    {
        // Walls at every height of an arm, near and at the end of its reach, before the body and to its side.
        var walls = (from high in new[] { 0.75f, 0.95f, 1.1f, 1.25f, 1.4f, 1.6f }
                     from aside in new[] { -0.45f, -0.25f, -0.05f, 0.2f }
                     from off in new[] { 0.36f, 0.5f, 0.62f }
                     from right in new[] { true, false }
                     select (High: high, Aside: right ? aside : -aside, Off: off, Right: right)).ToArray();
        var wall = All(walls, c => OnThing(new WorldPlace(new Vector3(c.Aside, c.High, c.Off), -Vector3.UnitZ, Vector3.UnitY), c.Right, 1f));
        t.Check($"lies still, a hand on a wall ({wall.Lay} of {walls.Length} places it gets to), on a body that stands still: which goes on moving, {wall.Wrong} ({wall.Most * 1000f:F1} mm apart in two seconds at the most)", wall.Lay > walls.Length / 3 && wall.Wrong == "none");

        // Tables, counters and shelves, for a small body and a tall one.
        var flats = (from high in new[] { 0.55f, 0.75f, 0.95f, 1.15f, 1.35f }
                     from aside in new[] { -0.4f, -0.2f, 0.05f }
                     from off in new[] { 0.25f, 0.4f, 0.52f }
                     from size in new[] { 0.9f, 1.08f }
                     from right in new[] { true, false }
                     select (High: high, Aside: right ? aside : -aside, Off: off, Size: size, Right: right)).ToArray();
        var flat = All(flats, c => OnThing(new WorldPlace(new Vector3(c.Aside, c.High, c.Off), Vector3.UnitY, Vector3.Zero), c.Right, c.Size));
        t.Check($"lies still, a hand on something flat ({flat.Lay} of {flats.Length} places it gets to): which goes on moving, {flat.Wrong} ({flat.Most * 1000f:F1} mm at the most)", flat.Lay > flats.Length / 3 && flat.Wrong == "none");

        // Somebody else, face to face, half turned and from behind.
        string[] spots = ["Left shoulder", "Right shoulder", "Left upper arm", "Right upper arm", "Left side of the waist", "Right side of the waist", "Left hip", "Right hip", "Left cheek", "Head", "Back, left", "Back, right", "Left thigh", "Right thigh"];
        var others = (from spot in spots
                      from off in new[] { 0.32f, 0.45f }
                      from turned in new[] { 0f, 60f, 180f }
                      from right in new[] { true, false }
                      select (Spot: spot, Off: off, Turned: turned, Right: right)).ToArray();
        var other = All(others, c => OnBody(c.Spot, c.Right, c.Off, c.Turned));
        OnWhoLies(t);
        Bobbing(t);
        DownTheWall(t);
        SolesLieOn(t);
        t.Check($"lies still, a hand on somebody else ({other.Lay} of {others.Length} places it gets to): which goes on moving, {other.Wrong} ({other.Most * 1000f:F1} mm at the most)", other.Lay > others.Length / 5 && other.Wrong == "none");
    }
}
