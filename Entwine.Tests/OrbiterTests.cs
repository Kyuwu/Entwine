using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using Entwine.Companions;
using Entwine.Cum;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> Checks the thing that circles the user without the game: its round, its models and their files, and its life on a made-up game;
/// and how companions fade in and out. Only the game itself can show how it looks there. </summary>
internal static partial class OrbiterTests
{
    private static readonly byte[] Sklb = CumSkeletonTests.MadeUpSklb(3);
    private static readonly byte[] Template = CumModelTests.MakeTemplate();

    private static byte[]? Game(string path) => path == CumAsset.Skeleton ? Sklb : path == CumMaterial.TemplateMaterial ? Template : null;

    public static void Run(T t)
    {
        var folder = Path.Combine(Path.GetTempPath(), $"entwine-orbiter-{Environment.ProcessId}");
        try
        {
            Saved(t);
            Round(t);
            Flights(t);
            Hands(t);
            Models(t);
            Files(t, Path.Combine(folder, "files"));
            Own(t, Path.Combine(folder, "own"));
            Life(t, Path.Combine(folder, "life"));
            Trouble(t, Path.Combine(folder, "trouble"));
            Beside(t, Path.Combine(folder, "beside"));
            Fades(t);
            OnlyHere(t);
        }
        finally
        {
            try
            {
                Directory.Delete(folder, true);
            }
            catch (IOException)
            {
            }
        }
    }

    // ---- saved ----

    private static void Saved(T t)
    {
        var odd = new OrbiterConfig { Model = null!, Goes = (OrbiterPlace)77, Size = float.NaN, Distance = 99f, Height = float.NegativeInfinity, Speed = -3f };
        odd.Sanitize();
        t.Check("orbiter: odd saved values are put right", odd is { Model: "heart", Goes: OrbiterPlace.Round, Size: OrbiterConfig.SizeUsual, Distance: OrbiterConfig.DistanceMost, Height: OrbiterConfig.HeightUsual, Speed: OrbiterConfig.SpeedLeast });
        var older = new OrbiterConfig { Goes = OrbiterPlace.Anus };
        older.Sanitize();
        var kept = new OrbiterConfig { Goes = OrbiterPlace.Hand, Into = OrbiterPlace.Mouth };
        kept.Sanitize();
        var none = new OrbiterConfig { Into = OrbiterPlace.Hand };
        none.Sanitize();
        t.Check("orbiter: an opening saved as its place is one for the rounds now, and the rest of the time it floats", older is { Goes: OrbiterPlace.Round, Into: OrbiterPlace.Anus }
            && kept is { Goes: OrbiterPlace.Hand, Into: OrbiterPlace.Mouth } && none.Into == OrbiterPlace.Round);
        t.Check("orbiter: a model that is not known shows as the first", OrbiterModels.Of("nothing").Id == "heart" && OrbiterModels.Of(null).Id == "heart" && OrbiterModels.Of("DILDO").Id == "dildo");
    }

    // ---- the round ----

    private static OrbitInput At(Vector3 place, float seconds = 1f / 60f) => new()
    {
        Game = place, Root = place, Chest = place + new Vector3(0f, 1.25f, 0f), Head = place + new Vector3(0f, 1.47f, 0f), Wanted = true, Seconds = seconds,
        Distance = OrbiterConfig.DistanceUsual, Height = OrbiterConfig.HeightUsual, Size = 1f, Speed = 1f,
    };

    private static void Round(T t)
    {
        var orbit = new Orbit();
        var here = new Vector3(100f, 5f, -40f);
        var first = orbit.Step(At(here));
        var start = orbit.Size;
        var comes = new List<float>();
        for (var i = 0; i < 90; i++)
        {
            orbit.Step(At(here));
            comes.Add(orbit.Size);
        }

        t.Check("orbit: it comes in from nothing, a little past its size, and settles", first && start < 0.12f && comes[0] < 0.2f && comes.Max() is > 1.01f and < 1.1f && MathF.Abs(comes[^1] - 1f) < 1e-4f);

        // Two whole rounds, standing still.
        float nearest = 99f, farthest = 0f, lowest = 99f, highest = -99f, step = 0f, turned = 0f, angle = 0f;
        var (last, lastTurn) = (orbit.Place, orbit.Turn);
        for (var i = 0; i < 60 * 14; i++)
        {
            orbit.Step(At(here));
            var from = orbit.Place - here;
            var flat = new Vector2(from.X, from.Z);
            (nearest, farthest) = (MathF.Min(nearest, flat.Length()), MathF.Max(farthest, flat.Length()));
            (lowest, highest) = (MathF.Min(lowest, from.Y), MathF.Max(highest, from.Y));
            step = MathF.Max(step, Vector3.Distance(orbit.Place, last));
            turned = MathF.Max(turned, 2f * MathF.Acos(Math.Clamp(MathF.Abs(Quaternion.Dot(orbit.Turn, lastTurn)), 0f, 1f)));
            var was = last - here;
            angle += MathF.Atan2(was.X * from.Z - was.Z * from.X, was.X * from.X + was.Z * from.Z);
            (last, lastTurn) = (orbit.Place, orbit.Turn);
        }

        t.Check($"orbit: standing still it stays {nearest:F2} to {farthest:F2} m out, {lowest:F2} to {highest:F2} m up", nearest > 0.6f && farthest < 0.95f && lowest > 1.1f && highest < 1.8f);
        // The lean itself wanders round too, once in 53 s.
        t.Check($"orbit: it goes round twice in 14 s, and a little for the wandering ({MathF.Abs(angle) / MathF.Tau:F2} times)", MathF.Abs(MathF.Abs(angle) / MathF.Tau - 2f - 14f / 53f) < 0.05f);
        t.Check($"orbit: and moves and turns evenly ({step * 1000f:F1} mm and {turned * 57.3f:F1} degrees a frame at most)", step < 0.02f && turned < 0.12f);

        // Running, with frames of uneven length.
        var random = new Random(5);
        var place = here;
        float shake = 0f, away = 0f;
        Vector3? before = null, beforeThat = null;
        for (var i = 0; i < 600; i++)
        {
            var seconds = 1f / 60f + (float)(random.NextDouble() - 0.5) * 0.008f;
            place += new Vector3(6f * seconds, 0f, 0f);
            orbit.Step(At(place, seconds));
            var from = orbit.Place - place;
            if (i > 120 && before is { } a && beforeThat is { } b)
                shake = MathF.Max(shake, (from - 2f * a + b).Length());
            (beforeThat, before) = (before, from);
            away = MathF.Max(away, from.Length());
        }

        t.Check($"orbit: beside somebody running it shakes no more than {shake * 1000f:F1} mm and stays within {away:F2} m", shake < 0.008f && away < 2.6f);

        // Everything that must not throw it off.
        var jump = place + new Vector3(500f, 20f, 0f);
        orbit.Step(At(jump));
        t.Check("orbit: a teleport takes it along at once", Vector3.Distance(orbit.Place, jump) < 2.6f);
        var sane = true;
        foreach (var seconds in new[] { 0f, -1f, 5f, 1e9f, float.NaN, float.PositiveInfinity })
        {
            orbit.Step(At(jump, seconds));
            sane &= float.IsFinite(orbit.Place.X + orbit.Place.Y + orbit.Place.Z + orbit.Turn.W) && Vector3.Distance(orbit.Place, jump) < 2.6f;
        }

        t.Check("orbit: no frame time throws it off", sane);
        var was2 = orbit.Place;
        t.Check("orbit: a place that is no number shows nothing and changes nothing", !orbit.Step(At(new Vector3(float.NaN))) && orbit.Place == was2);
        var bare = At(jump) with { Root = null, Chest = null, Head = null };
        orbit.Step(bare);
        t.Check("orbit: with no body to read it stays where it was", Vector3.Distance(orbit.Place, was2) < 0.1f);
        var onto = orbit.Place;
        orbit.Step(At(jump) with { Mounted = true, Root = jump + new Vector3(0f, 1f, 0f) });
        t.Check($"orbit: getting on a mount does not make it jump ({Vector3.Distance(onto, orbit.Place) * 100f:F1} cm)", Vector3.Distance(onto, orbit.Place) < 0.08f);

        // Still, as in GPose.
        for (var i = 0; i < 300; i++)
            orbit.Step(At(jump) with { Still = true });
        var held = orbit.Place;
        for (var i = 0; i < 60; i++)
            orbit.Step(At(jump) with { Still = true });
        t.Check("orbit: told to hang still it does", Vector3.Distance(held, orbit.Place) < 2e-3f);

        // Right before the camera.
        orbit.Step(At(jump) with { Camera = orbit.Place });
        t.Check("orbit: right before the camera it does not show", orbit.Size < 0.01f);

        // Sent away.
        var frames = 0;
        while (orbit.There > 0f && frames < 600)
        {
            orbit.Step(At(jump) with { Wanted = false });
            frames++;
        }

        t.Check($"orbit: sent away it is gone in {frames / 60f:F2} s", frames / 60f is > 0.5f and < 0.8f && orbit.Size == 0f);

        // Small and large bodies, lying down.
        var small = new Orbit();
        for (var i = 0; i < 200; i++)
            small.Step(At(here) with { Chest = here + new Vector3(0f, 0.15f, 0f), Head = here + new Vector3(0.2f, 0.15f, 0f) });
        t.Check($"orbit: round somebody lying down it stays off the floor ({small.Place.Y - here.Y:F2} m)", small.Place.Y - here.Y > 0.3f);
    }

    // ---- to the hand and back ----

    private static void Flights(T t)
    {
        // The user walks and turns, with a hand at their side; the orbit goes round them as in the game.
        var (orbit, flight) = (new Orbit(), new Flight());
        var user = new Vector3(50f, 2f, 9f);
        var facing = 0f;
        Dock HandAt() => new(user + new Vector3(0.38f * MathF.Cos(facing), 0.85f, -0.38f * MathF.Sin(facing)), Vector3.Normalize(new Vector3(MathF.Sin(facing), 0.35f, MathF.Cos(facing))), Vector3.UnitY);
        float jump = 0f, nearest = 99f, turned = 0f;
        Vector3? last = null;
        var lastTurn = Quaternion.Identity;
        (Vector3 Place, Quaternion Turn) now = default;
        void Frame(bool wanted, bool hand = true)
        {
            user += new Vector3(1.2f / 60f, 0f, 0f);
            facing += 0.25f / 60f;
            var input = At(user);
            if (flight.Hurries)
                input.Speed *= Flight.Hurry;
            orbit.Step(input);
            now = flight.Step(hand ? HandAt() : null, user, orbit.Middle, orbit.Place, orbit.Turn, wanted, 1f / 60f);
            if (flight.OffRound)
                orbit.Face(now.Place - orbit.Middle);
            var from = now.Place - user;
            if (last is { } before)
            {
                jump = MathF.Max(jump, Vector3.Distance(from, before));
                turned = MathF.Max(turned, 2f * MathF.Acos(Math.Clamp(MathF.Abs(Quaternion.Dot(now.Turn, lastTurn)), 0f, 1f)));
            }

            nearest = MathF.Min(nearest, new Vector2(from.X, from.Z).Length());
            (last, lastTurn) = (from, now.Turn);
        }

        for (var i = 0; i < 240; i++)
            Frame(false);
        t.Check("flight: not asked for, it is on its round", !flight.Away && now.Place == orbit.Place);
        jump = turned = 0f;
        var frames = 0;
        while (!flight.Held && frames < 60 * 12)
        {
            Frame(true);
            frames++;
        }

        t.Check($"flight: it comes to the hand in {frames / 60f:F1} s, the fingers closed", flight.Held && frames < 60 * 7);
        for (var i = 0; i < 60; i++)
            Frame(true);
        var dock = HandAt();
        t.Check($"flight: it lies in the hand while the user walks and turns ({Vector3.Distance(now.Place, dock.At) * 1000f:F2} mm off)", Vector3.Distance(now.Place, dock.At) < 1e-4f
            && Vector3.Dot(Vector3.Transform(Vector3.UnitY, now.Turn), dock.Out) > 0.9999f);
        for (var i = 0; i < 300; i++)
            Frame(false);
        t.Check("flight: sent back it is on its round again", !flight.Away && flight.Closed == 0f && now.Place == orbit.Place);

        // The hand is wanted elsewhere at every moment of the way, and free again a little later.
        foreach (var after in new[] { 5, 20, 50, 80, 110, 140, 200 })
        {
            for (var i = 0; i < after; i++)
                Frame(true);
            for (var i = 0; i < 25; i++)
                Frame(true, hand: false);
        }

        t.Check($"flight: whatever interrupts it, it never jumps ({jump * 100f:F1} cm and {turned * 57.3f:F0} degrees a frame at most)", jump < 0.075f && turned < 0.35f);
        t.Check($"flight: and it does not go through the user ({nearest:F2} m from the middle at the nearest)", nearest > 0.2f);

        // The hand is gone for a moment while the user turns right round, and back at quite another place.
        while (!flight.Held)
            Frame(true);
        jump = turned = 0f;
        foreach (var gone in new[] { 1, 8, 30, 60 })
        {
            for (var i = 0; i < gone; i++)
                Frame(true, hand: false);
            facing += 1.5f;
            for (var i = 0; i < 200; i++)
                Frame(true);
        }

        t.Check($"flight: a hand that comes back somewhere else is gone to, not jumped to ({jump * 100f:F1} cm and {turned * 57.3f:F0} degrees a frame at most)", jump < 0.07f && turned < 0.2f);
        t.Check("flight: and it lies in it again", flight.Held && Vector3.Distance(now.Place, HandAt().At) < 1e-4f);
        for (var i = 0; i < 300; i++)
            Frame(false);
        flight.Step(new Dock(new Vector3(float.NaN), Vector3.UnitY, Vector3.UnitZ), user, orbit.Middle, orbit.Place, orbit.Turn, true, 0.016f);
        t.Check("flight: a hand that is no number is no hand", !flight.Away);
        flight.Reset();
        t.Check("flight: with no hand it stays on its round", flight.Step(null, user, orbit.Middle, orbit.Place, orbit.Turn, true, 0.016f).Place == orbit.Place && !flight.Away);
        var lies = Flight.Lies(Vector3.Normalize(new Vector3(1f, 2f, 0.5f)), Vector3.UnitZ);
        t.Check("flight: a thing lies with its up along the way and its front to the front", Vector3.Dot(Vector3.Transform(Vector3.UnitY, lies), Vector3.Normalize(new Vector3(1f, 2f, 0.5f))) > 0.9999f && Vector3.Transform(Vector3.UnitZ, lies).Z > 0.8f);
    }

    /// <summary> The engine's part: a free hand closes round the handle, any other use of the hand goes first, and it opens again by itself. </summary>
    private static void Hands(T t)
    {
        using var body = FakeCharacter.Soft(Vector3.Zero, 0f);
        var world = new World();
        var me = world.Add(body, "Me");
        me.IsLocal = true;
        world.Run(5);
        var hand = me.Hands.First(h => h.IsRight);
        t.Check("held: a hand nobody uses is free for a thing", LinkEngine.FreeForThing(hand) && !world.Engine.Carries(hand));
        void Ask(int frames, float closed, float radius = 0.0125f)
        {
            for (var i = 0; i < frames; i++)
            {
                (hand.CarryAsked, hand.CarryRadius, hand.CarryClosed) = (true, radius, closed);
                world.Frame();
            }
        }

        Ask(30, 0f);
        var open = hand.FingerGrip;
        Ask(60, 1f);
        t.Check($"held: the fingers close round the handle ({open:F2}, then {hand.FingerGrip:F2})", world.Engine.Carries(hand) && open < 0.05f && hand.FingerGrip > 0.3f && hand.FingerShare > 0.99f);
        t.Check($"held: the handle lies in the palm, square to the fingers ({Vector3.Distance(hand.CarryAt, hand.ShownGripWorld) * 100f:F1} cm from the middle of the hand)",
            Vector3.Distance(hand.CarryAt, hand.ShownGripWorld) < 0.07f && Vector3.Dot(hand.CarryAt - hand.ShownGripWorld, hand.CarryPalm) > 0.009f
            && MathF.Abs(Vector3.Dot(hand.CarryAlong, hand.CarryPalm)) < 0.05f && MathF.Abs(hand.CarryAlong.Length() - 1f) < 1e-3f);
        var left = me.Hands.First(h => !h.IsRight);
        t.Check("held: the other hand stays as it is", left.FingerShare == 0f && !world.Engine.Carries(left));
        world.Run(60);
        t.Check("held: no longer asked, the hand is as the game has it", hand.FingerShare == 0f && !world.Engine.Carries(hand) && body.PoseIsUntouched(out _));
        Ask(30, 1f, radius: 0f);
        t.Check("held: for a thing with no handle the place is said and the fingers are left alone", world.Engine.Carries(hand) && hand.FingerShare == 0f && body.PoseIsUntouched(out _));

        HandedOver(t);
        me.Emoting = true;
        Ask(3, 1f);
        t.Check("held: an emote has the hand first", !world.Engine.Carries(hand));
        me.Emoting = false;

        // And one of the Animations tab, which has the fingers as it has the rest of the body: they go back to it softly, and round the thing again after.
        Ask(60, 1f);
        var round = world.Engine.Carries(hand);
        me.Laid = true;
        Ask(1, 1f);
        var (first, off) = (hand.FingerShare, !world.Engine.Carries(hand));
        Ask(60, 1f);
        t.Check($"held: an animation laid on the body has the hands first, as an emote has ({first:F2} of the grip in its first frame, {hand.FingerShare:F2} after)",
            round && off && first is > 0.5f and < 1f && hand.FingerShare == 0f && !world.Engine.Carries(hand) && body.PoseIsUntouched(out _));
        me.Laid = false;
        Ask(60, 1f);
        t.Check("held: once that is over it lies in the hand again", world.Engine.Carries(hand) && hand.FingerShare > 0.99f);

        // One for adults, and the body is one that takes no part from this frame on.
        me.NoAdult = true;
        hand.CarryAdult = true;
        Ask(1, 1f);
        t.Check("held: a body that takes no part holds nothing for adults, not for one frame", !world.Engine.Carries(hand) && hand.FingerShare == 0f && body.PoseIsUntouched(out _));
        hand.CarryAdult = false;
        Ask(60, 1f);
        t.Check("held: an everyday thing it does", world.Engine.Carries(hand) && hand.FingerShare > 0.99f);
        me.NoAdult = false;
        me.IsLocal = false;
        Ask(60, 1f);
        t.Check("held: only in the user's own hands", !world.Engine.Carries(hand));
    }

    /// <summary> Something else takes the hand while it holds a thing: the fingers go over to it softly, and end up as they would have without the thing. </summary>
    private static void HandedOver(T t)
    {
        foreach (var kind in new[] { "a hold on a body", "a hand held", "a pat" })
        {
            var ends = new List<Quaternion[]>();
            var (fastest, usual) = (0f, 0f);
            foreach (var thing in new[] { false, true })
            {
                using var one = FakeCharacter.Soft(Vector3.Zero, 0f);
                using var two = FakeCharacter.Soft(kind == "a hand held" ? new Vector3(-0.6f, 0f, 0f) : new Vector3(0f, 0f, 0.45f), kind == "a hand held" ? 0f : 180f);
                var world = new World();
                var (me, them) = (world.Add(one, "Me"), world.Add(two, "Them"));
                (me.IsLocal, them.Kin, world.Engine.AllowActs) = (true, Kin.Pair, true);
                foreach (var theirs in kind == "a hand held" ? [] : them.Setup.Hands!)
                    theirs.Enabled = false;
                foreach (var what in new[] { Entwine.Deform.Allow.Grab, Entwine.Deform.Allow.Pet })
                    PartTemplates.SetAllow(them.Setup, PartTemplates.Shoulders, what, true);
                world.Run(5);
                var hand = me.Hands.First(h => h.IsRight);
                Quaternion[]? last = null;
                var most = 0f;
                world.AfterStep = () =>
                {
                    var lies = new Quaternion[12];
                    for (var i = 0; i < 12; i++)
                    {
                        var bone = i + 3;
                        var before = bone % 3 == 0 ? hand.End : hand.Fingers[bone - 1];
                        lies[i] = hand.Owner.Editor!.TryGet(before, out var a) && hand.Owner.Editor!.TryGet(hand.Fingers[bone], out var b) ? Quaternion.Normalize(Quaternion.Conjugate(a.Rot) * b.Rot) : Quaternion.Identity;
                    }

                    if (last != null)
                        most = MathF.Max(most, lies.Zip(last).Max(pair => 2f * MathF.Acos(Math.Clamp(MathF.Abs(Quaternion.Dot(pair.First, pair.Second)), 0f, 1f))));
                    last = lies;
                };
                for (var i = 0; i < 60; i++)
                {
                    (hand.CarryAsked, hand.CarryRadius, hand.CarryClosed) = (thing, 0.0125f, 1f);
                    world.Frame();
                }

                most = 0f;
                var spot = them.Spots.Find(s => s.Found && s.Setup.Name == "Left shoulder");
                ActAsk? ask = null;
                if (kind == "a hand held")
                    world.HandsEnabled = true;
                else if (spot != null)
                    hand.Asked = ask = new ActAsk { Serial = 77, Kind = kind == "a pat" ? ActKind.Tap : ActKind.Hold, Target = them, Spot = spot, Strength = 1f };
                for (var i = 0; i < (kind == "a pat" ? 12 : 180); i++)
                {
                    if (ask != null)
                        ask.Quiet = 0f;
                    (hand.CarryAsked, hand.CarryRadius, hand.CarryClosed) = (thing, 0.0125f, 1f);
                    world.Frame();
                }

                t.Check($"handed over: {kind} {(thing ? "takes the hand from the thing" : "takes the free hand")}", LinkEngine.Owner(hand) != HandUse.None && !world.Engine.Carries(hand));
                ends.Add(last!);
                if (thing)
                    fastest = most;
                else
                    usual = most;
            }

            var off = ends[0].Zip(ends[1]).Max(pair => 2f * MathF.Acos(Math.Clamp(MathF.Abs(Quaternion.Dot(pair.First, pair.Second)), 0f, 1f)));
            t.Check($"handed over: to {kind} no finger snaps ({fastest * 57.3f:F1} degrees a frame at most, {usual * 57.3f:F1} from a free hand)", fastest < usual + 0.045f);
            if (kind != "a pat")
                t.Check($"handed over: {kind} ends as from a free hand ({off * 57.3f:F1} degrees off)", off < 0.06f);
        }
    }

    // ---- the models ----

    private static void Models(T t)
    {
        t.Check("orbiter models: every one has its own id and name", OrbiterModels.All.Select(m => m.Id).Distinct().Count() == OrbiterModels.All.Count && OrbiterModels.All.Select(m => m.Name).Distinct().Count() == OrbiterModels.All.Count);
        foreach (var model in OrbiterModels.All)
        {
            var mesh = model.Build();
            var what = $"orbiter model {model.Id}";
            var vertices = mesh.Vertices;
            t.Check($"{what}: {vertices.Length} vertices and {mesh.Indices.Length / 3} triangles, all in range",
                vertices.Length is > 50 and < 12_000 && mesh.Indices.Length % 3 == 0 && mesh.FirstBone == 0 && mesh.Indices.All(i => i < vertices.Length));
            t.Check($"{what}: every vertex on a bone of its own parts", vertices.All(v => v.Bone >= 0 && v.Bone < model.Parts) && model.Parts <= OrbiterShapes.MostBones);
            t.Check($"{what}: normals and bitangents one long and square to each other", vertices.All(v => MathF.Abs(v.Normal.Length() - 1f) < 1e-3f && MathF.Abs(v.Bitangent.Length() - 1f) < 1e-3f && MathF.Abs(Vector3.Dot(v.Normal, v.Bitangent)) < 1e-3f));
            t.Check($"{what}: every corner on the patch of one of its paints", vertices.All(v => Enumerable.Range(0, model.Paints.Length).Any(p => OrbiterShapes.Patch(p) == v.Uv)));
            t.Check($"{what}: every paint is used", Enumerable.Range(0, model.Paints.Length).All(p => vertices.Any(v => OrbiterShapes.Patch(p) == v.Uv)));
            t.Check($"{what}: closed, with no hole in it", Closed(mesh));
            t.Check($"{what}: every triangle faces the way its corners do", FacesOut(mesh));
            t.Check($"{what}: more in it than out, so it is not inside out", Volume(mesh) > 0f);

            var grip = model.Grip;
            t.Check($"{what}: lies in a hand: {(grip.Radius > 0f ? $"a handle of {grip.Radius * 2000f:F0} mm" : "over it")}", grip.Radius > 0f
                ? vertices.Where(v => (v.Bone == 0 || model.Sliced) && MathF.Abs(v.At.Y - grip.At.Y) < 0.03f).All(v => new Vector2(v.At.X, v.At.Z).Length() < grip.Radius * 1.15f)
                  && vertices.Any(v => v.At.Y < grip.At.Y - 0.035f) && vertices.Any(v => v.At.Y > grip.At.Y + 0.05f) && grip.Radius * OrbiterConfig.SizeMost <= 0.05f
                : vertices.Where(v => v.Bone == 0).All(v => (v.At.Y - grip.At.Y) * grip.Size > 0.05f));

            // Its clock begins anew every so often: nothing jumps then.
            var (end, begin) = (new CumStandInPose(), new CumStandInPose());
            model.Pose(end, Vector3.Zero, Quaternion.Identity, 1f, OrbiterModels.WholeSeconds);
            model.Pose(begin, Vector3.Zero, Quaternion.Identity, 1f, 0f);
            t.Check($"{what}: nothing jumps when its clock begins anew", Enumerable.Range(0, model.Parts).All(b => Vector3.Distance(end.Bones[b].At, begin.Bones[b].At) < 2e-3f
                && MathF.Abs(Quaternion.Dot(end.Bones[b].Turn, begin.Bones[b].Turn)) > 0.9999f && Vector3.Distance(end.Bones[b].Size, begin.Bones[b].Size) < 5e-3f));

            // Within the box the game culls it by, whatever its parts do and at its largest.
            var pose = new CumStandInPose();
            var far = 0f;
            for (var s = 0f; s < 12f; s += 0.37f)
            {
                model.Pose(pose, Vector3.Zero, Quaternion.Identity, 1f, s);
                foreach (var v in vertices)
                    far = MathF.Max(far, (pose.Bones[v.Bone].At + Vector3.Transform(v.At * pose.Bones[v.Bone].Size, pose.Bones[v.Bone].Turn)).Length());
            }

            t.Check($"{what}: reaches {far * 100f:F0} cm, and at its largest stays in the box it is culled by", far is > 0.08f and < 0.25f && far * OrbiterConfig.SizeMost < 0.8f);
            model.Pose(pose, new Vector3(1f, 2f, 3f), Quaternion.Identity, 2f, 1e6f);
            t.Check($"{what}: after days its parts are still in place", pose.Bones.Take(model.Parts).All(b => StandInBones.Shown(b) && float.IsFinite(b.Turn.W)) && pose.Bones.Skip(model.Parts).All(b => !StandInBones.Shown(b)));
        }
    }

    private static (int, int, int, int) Weld(CumModelWriter.Vertex v) => ((int)MathF.Round(v.At.X * 1e5f), (int)MathF.Round(v.At.Y * 1e5f), (int)MathF.Round(v.At.Z * 1e5f), v.Bone);

    /// <summary> Every edge is gone along as often one way as the other: no hole, also where two solids touch. </summary>
    private static bool Closed(CumModelWriter.Mesh mesh)
    {
        var edges = new Dictionary<((int, int, int, int), (int, int, int, int)), int>();
        for (var k = 0; k < mesh.Indices.Length; k += 3)
        {
            for (var e = 0; e < 3; e++)
            {
                var (a, b) = (Weld(mesh.Vertices[mesh.Indices[k + e]]), Weld(mesh.Vertices[mesh.Indices[k + (e + 1) % 3]]));
                edges[(a, b)] = edges.GetValueOrDefault((a, b)) + 1;
            }
        }

        return edges.All(edge => edges.GetValueOrDefault((edge.Key.Item2, edge.Key.Item1)) == edge.Value);
    }

    private static bool FacesOut(CumModelWriter.Mesh mesh)
    {
        for (var k = 0; k < mesh.Indices.Length; k += 3)
        {
            var (a, b, c) = (mesh.Vertices[mesh.Indices[k]], mesh.Vertices[mesh.Indices[k + 1]], mesh.Vertices[mesh.Indices[k + 2]]);
            var face = Vector3.Cross(b.At - a.At, c.At - a.At);
            if (Vector3.Dot(face, a.Normal) <= 0f || Vector3.Dot(face, b.Normal) <= 0f || Vector3.Dot(face, c.Normal) <= 0f)
                return false;
        }

        return true;
    }

    private static float Volume(CumModelWriter.Mesh mesh)
    {
        var volume = 0f;
        for (var k = 0; k < mesh.Indices.Length; k += 3)
            volume += Vector3.Dot(mesh.Vertices[mesh.Indices[k]].At, Vector3.Cross(mesh.Vertices[mesh.Indices[k + 1]].At, mesh.Vertices[mesh.Indices[k + 2]].At));
        return volume;
    }

    // ---- the files ----

    private static void Files(T t, string folder)
    {
        var files = new OrbiterFiles(folder, Game);
        foreach (var model in OrbiterModels.All)
        {
            var what = $"orbiter files {model.Id}";
            var made = files.Prepare(model);
            t.Check($"{what}: written ({made.Problem})", made is { Ready: true } && made.Files.Count == 6 && made.Files.Values.All(File.Exists));
            if (!made.Ready)
                continue;

            t.Check($"{what}: the model's file ends with the name it is known by", made.Files[CumAsset.Model].EndsWith(OrbiterFiles.ModelName(model), StringComparison.Ordinal));
            t.Check($"{what}: the second time nothing is written", files.Prepare(model).Written == 0);

            // Read back whole, by our reader and by the one Dalamud reads the game's files with: a broken one could crash the game.
            var bytes = File.ReadAllBytes(made.Files[CumAsset.Model]);
            var mesh = model.Build();
            var read = MdlGeometry.Parse(bytes, out var why);
            t.Check($"{what}: Entwine's reader reads the model ({why})", read is { Bones.Length: 256, Meshes.Length: 1 });
            if (read is { Meshes.Length: 1 })
            {
                var got = read.Meshes[0];
                t.Check($"{what}: with every vertex and triangle, each on its own bone", got.Indices.SequenceEqual(mesh.Indices) && got.Positions.Length == mesh.Vertices.Length
                    && Enumerable.Range(0, mesh.Vertices.Length).All(v => Vector3.Distance(got.Positions[v], mesh.Vertices[v].At) < 5e-4f && got.BoneOf[v * 4] == mesh.Vertices[v].Bone && got.Weights[v * 4] == 255));
            }

            try
            {
                var file = CumModelTests.Load<Lumina.Data.Files.MdlFile>(bytes);
                t.Check($"{what}: Lumina reads the model", file.ModelHeader is { MeshCount: 1, BoneCount: 256, MaterialCount: 1, BoneTableCount: 1 } && file.Meshes[0].VertexCount == mesh.Vertices.Length
                    && file.Meshes[0].IndexCount == mesh.Indices.Length && file.Submeshes[0].IndexCount == mesh.Indices.Length
                    && file.Lods[0].IndexDataOffset + file.Lods[0].IndexBufferSize == bytes.Length);
            }
            catch (Exception e)
            {
                t.Check($"{what}: Lumina reads the model ({e.GetType().Name}: {e.Message})", false);
            }

            Material(t, what, model, File.ReadAllBytes(made.Files[CumAsset.Material]));
            foreach (var texture in new[] { CumAsset.NormalTexture, CumAsset.MaskTexture, CumAsset.IdTexture })
            {
                var tex = File.ReadAllBytes(made.Files[texture]);
                var (wide, high) = (BitConverter.ToUInt16(tex, 8), BitConverter.ToUInt16(tex, 10));
                var size = 80;
                for (int w = wide, h = high, m = 0; m < tex[14]; m++, w = Math.Max(1, w / 2), h = Math.Max(1, h / 2))
                    size += w * h * 4;
                t.Check($"{what}: {Path.GetFileName(texture)} is as long as it says", size == tex.Length);
            }
        }

        // Every paint's patch points at its own row, at the full size and as far as four times smaller.
        var id = OrbiterFiles.Id();
        var right = true;
        for (var paint = 0; paint < OrbiterShapes.MostPaints; paint++)
        {
            var uv = OrbiterShapes.Patch(paint);
            var at = 80;
            for (int level = 0, w = 64, h = 64; level < 3; level++, w /= 2, h /= 2)
            {
                var pixel = at + 4 * ((int)(uv.Y * h) * w + (int)(uv.X * w));
                var row = 2 * (int)MathF.Round(id[pixel + 2] / 17f) + (id[pixel + 1] > 127 ? 0 : 1);
                right &= row == paint && id[pixel + 1] is 0 or 255;
                at += w * h * 4;
            }
        }

        t.Check("orbiter files: every paint's patch points at its own row, from further off too", right);

        if (GameInstall.Read(CumMaterial.TemplateMaterial) is { } real && GameInstall.Read(CumAsset.Skeleton) is { } bones)
        {
            var fromGame = new OrbiterFiles(Path.Combine(folder, "game"), path => path == CumAsset.Skeleton ? bones : path == CumMaterial.TemplateMaterial ? real : null);
            foreach (var model in OrbiterModels.All)
            {
                var made = fromGame.Prepare(model);
                t.Check($"orbiter files {model.Id}: made from the game's own files too ({made.Problem})", made.Ready);
                if (made.Ready)
                    Material(t, $"orbiter files {model.Id}, from the game's", model, File.ReadAllBytes(made.Files[CumAsset.Material]));
            }
        }
        else
        {
            Console.WriteLine("note  orbiter files: the game is not on this computer: its own template is not checked");
        }

        var none = new OrbiterFiles(Path.Combine(folder, "none"), _ => null).Prepare(OrbiterModels.All[0]);
        t.Check("orbiter files: with nothing of the game to read it says so, and gives no files", !none.Ready && none.Problem.Contains("could not be read", StringComparison.Ordinal));
    }

    private static void Material(T t, string what, OrbiterModel model, byte[] bytes)
    {
        var read = CumMaterial.Read(bytes, out var why);
        t.Check($"{what}: the material reads back, solid, with our textures ({why})", read != null && read.Textures.Contains(CumAsset.IdTexture)
            && (BitConverter.ToUInt32(read.ShaderPart, 8) & CumMaterial.SeeThroughFlag) == 0);
        if (read == null)
            return;

        var rows = true;
        for (var p = 0; p < model.Paints.Length; p++)
        {
            var paint = model.Paints[p];
            var colour = CumMaterial.Linear(paint.Colour);
            rows &= Vector3.Distance(new Vector3(read.Row(p, 0), read.Row(p, 1), read.Row(p, 2)), colour) < 2e-3f
                    && Vector3.Distance(new Vector3(read.Row(p, 8), read.Row(p, 9), read.Row(p, 10)), colour * paint.Glow) < 4e-3f
                    && Enumerable.Range(4, 3).All(c => MathF.Abs(read.Row(p, c) - paint.Specular) < 1e-3f)
                    && MathF.Abs(read.Row(p, 16) - paint.Roughness) < 1e-3f && MathF.Abs(read.Row(p, 18) - paint.Metal) < 1e-3f;
        }

        t.Check($"{what}: a row for every paint", rows);
    }

    // ---- its life ----

    private sealed class Rig
    {
        public readonly FakeStandInWorld World = new();
        public readonly FakePenumbra Penumbra = new();
        public readonly object Gate = new();
        public readonly List<string> Log = new();
        public readonly StandInTurns Turns = new();
        public readonly OrbiterBody Body;
        public readonly CumStandInPose Pose = new();
        public OrbiterModel? Wanted = OrbiterModels.All[0];
        public bool Renders = true;

        public Rig(string folder, bool filesInline = true)
        {
            World.Gate = Gate;
            World.Penumbra = Penumbra;
            Penumbra.World = World;
            World.OurModel = () => OrbiterFiles.ModelName(Wanted ?? OrbiterModels.All[0]);
            Body = new OrbiterBody(World, Penumbra, new OrbiterFiles(folder, Game), Turns, Gate, Log.Add, filesInline);
        }

        public void Frame()
        {
            World.Clock += 16;
            if (Renders)
            {
                (Wanted ?? OrbiterModels.All[0]).Pose(Pose, World.PlayerAt + new Vector3(0f, 1f, 1f), Quaternion.Identity, 1f, World.Clock / 1000f);
                lock (Gate)
                    Body.Render(Pose);
            }

            Body.Tick(Wanted);
        }

        public void For(int milliseconds)
        {
            for (var i = 0; i < milliseconds; i += 16)
                Frame();
        }

        public FakeStandInWorld.Thing? Thing => World.Things.Values.SingleOrDefault();
    }

    private static void Life(T t, string folder)
    {
        var rig = new Rig(folder) { Wanted = null };
        rig.For(500);
        t.Check("orbiter: nothing is made while it is not wanted", rig.World.Made == 0 && rig.Penumbra.Collections.Count == 0);
        rig.Wanted = OrbiterModels.All[0];
        rig.For(1000);
        t.Check("orbiter: it is made once, drawn and shown", rig.Body.Ready && rig.World.Made == 1 && rig.Thing is { Visible: true, Targetable: false, Name: "" });
        t.Check("orbiter: Penumbra gave its files to it alone, unlinked from the user", rig.Thing is { } thing && rig.Penumbra.Assigned.ContainsKey(thing.Index) && rig.Penumbra.Unparented.Contains(thing.Index) && rig.Penumbra.Collections.Single().Value.Count == 6);
        t.Check("orbiter: Entwine's own loops leave it out", rig.Thing is { } marked && CumStandIns.IsStandIn(marked.Index) && !CumStandIns.IsStandIn(marked.Index + 1));

        rig.Wanted = OrbiterModels.All[1];
        rig.For(1500);
        t.Check("orbiter: another model is another one, with a collection of its own", rig.Body.Ready && rig.World is { Made: 2, Deleted: 1 } && rig.Penumbra.Collections.Count == 1
            && rig.Thing is { } other && other.ModelFile!.EndsWith(OrbiterFiles.ModelName(OrbiterModels.All[1]), StringComparison.Ordinal));

        var index = rig.Thing!.Index;
        rig.Wanted = null;
        rig.For(100);
        t.Check("orbiter: sent away nothing of it is left", rig.World.Things.Count == 0 && rig.Penumbra.Collections.Count == 0 && !rig.Body.Any && !CumStandIns.IsStandIn(index));

        foreach (var (what, change) in new (string, Action<Rig>)[]
                 {
                     ("a zone change", r => r.World.Zone++), ("GPose beginning", r => r.World.GPose = true), ("GPose ending", r => r.World.GPose = false),
                     ("the user being between areas", r => r.World.InWorld = false),
                 })
        {
            rig.World.InWorld = true;
            rig.Wanted = OrbiterModels.All[0];
            rig.For(3000);
            var before = rig.World.Deleted;
            var there = rig.Body.Ready;
            change(rig);
            rig.For(48);
            t.Check($"orbiter: {what} takes it away at once", there && rig.World.Things.Count == 0 && rig.World.Deleted == before + 1);
            rig.World.InWorld = true;
            rig.For(3000);
            t.Check($"orbiter: after {what} it is there again", rig.Body.Ready && rig.World.Things.Count == 1);
        }

        rig.Renders = false;
        rig.For(400);
        t.Check("orbiter: while nothing places it, it is hidden", rig.Thing is { Visible: false });
        rig.Renders = true;
        rig.For(50);
        t.Check("orbiter: after a stutter it shows again, the same one", rig.Thing is { Visible: true } && rig.Body.Ready);
        rig.Renders = false;
        rig.For(3300);
        t.Check("orbiter: when nothing places it any more it goes", rig.World.Things.Count == 0);
        rig.For(5000);
        t.Check("orbiter: and none is made while that lasts", rig.World.Things.Count == 0);
        rig.Renders = true;
        rig.For(1500);
        t.Check("orbiter: it comes back once it is placed again", rig.Body.Ready);

        rig.World.Things.Clear();
        rig.For(1500);
        t.Check("orbiter: taken away by the game, it is made again", rig.Body.Ready && rig.World.Things.Count == 1);

        rig.Body.Dispose();
        t.Check("orbiter: unloading takes all of it away", rig.World.Things.Count == 0 && rig.Penumbra.Collections.Count == 0 && rig.World.DeletedOutsideGate == 0);
        var made = rig.World.Made;
        rig.For(1000);
        t.Check("orbiter: and nothing comes after that", rig.World.Made == made);

        // Told to while a frame runs: no waiting memory is made.
        var steady = new Rig(folder);
        steady.For(1000);
        var least = long.MaxValue;
        for (var round = 0; round < 3; round++)
        {
            var from = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 300; i++)
            {
                OrbiterModels.All[0].Pose(steady.Pose, Vector3.One, Quaternion.Identity, 1f, i * 0.01f);
                steady.Body.Render(steady.Pose);
            }

            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - from);
        }

        t.Check($"orbiter: placing it each frame makes no garbage ({least} bytes in 300 frames)", least == 0);
        steady.Body.Dispose();
    }

    private static void Trouble(T t, string folder)
    {
        var rig = new Rig(folder);
        rig.Penumbra.There = false;
        rig.For(6000);
        t.Check("orbiter: without Penumbra none is made, and it says why", rig.World.Made == 0 && rig.Body.Problem == OrbiterBody.NeedsPenumbra);
        rig.Penumbra.There = true;
        rig.For(6500);
        t.Check("orbiter: once Penumbra is there it comes", rig.Body is { Ready: true, Problem: "" });

        rig.Penumbra.There = false;
        rig.For(6000);
        t.Check("orbiter: when Penumbra goes, it goes", rig.World.Things.Count == 0);
        rig.Penumbra.Reload();
        rig.Penumbra.There = true;
        rig.For(7000);
        t.Check("orbiter: and comes back with it", rig.Body.Ready);
        rig.Body.Dispose();

        rig = new Rig(folder);
        rig.World.WrongDraws = 2;
        rig.For(9000);
        t.Check("orbiter: drawn wrong twice, it is drawn again until it is right", rig.Body.Ready && rig.Penumbra.Redraws.Count == 2);
        rig.Body.Dispose();

        rig = new Rig(folder);
        rig.World.WrongDraws = 100;
        rig.For(20_000);
        t.Check("orbiter: never drawn right, it goes and says so", rig.World.Things.Count == 0 && rig.Body.Problem.Length > 0 && rig.World.Made == 1 && rig.Penumbra.Collections.Count == 0);
        rig.World.WrongDraws = 0;
        rig.For(60_000);
        t.Check("orbiter: and is tried again after a minute", rig.Body.Ready && rig.World.Made == 2);
        rig.Body.Dispose();

        rig = new Rig(folder);
        rig.World.Slots = 0;
        rig.For(3000);
        t.Check("orbiter: with no room in the game it waits and says so", !rig.Body.Any && rig.Body.Problem.Length > 0);
        rig.World.Slots = 8;
        rig.For(6000);
        t.Check("orbiter: and comes once there is room", rig.Body is { Ready: true, Problem: "" });
        rig.Penumbra.Reload();
        rig.Penumbra.Redraw(rig.Thing!.Index);
        rig.For(8000);
        t.Check("orbiter: when Penumbra forgot its collection it gets a new one", rig.Body.Ready && rig.Penumbra.Collections.Count == 1);
        rig.Body.Dispose();

        rig = new Rig(folder);
        rig.Penumbra.UnparentAnswer = 5;
        rig.For(3000);
        t.Check("orbiter: while Penumbra takes it for the user's copy, it never gets the files", rig.Penumbra.Assigned.Count == 0 && rig.World.Things.Count == 0);
        rig.Body.Dispose();
    }

    /// <summary> With cum on the screen as well: they take turns, and neither takes the other for its own. </summary>
    private static void Beside(T t, string folder)
    {
        var rig = new Rig(folder);
        var stepMs = new List<long>();
        var cumWorld = new FakeStandInWorld { FirstIndex = 220 };
        var cumPenumbra = new FakePenumbra { World = cumWorld };
        var cum = new CumStandIns(cumWorld, cumPenumbra, new CumFiles(Path.Combine(folder, "cum"), Game), rig.Gate, _ => { }, filesInline: true, turns: rig.Turns);
        var (pose, drawsBefore) = (new CumStandInPose { Used = 1 }, 0);
        pose.Bones[0] = new CumBonePose { At = Vector3.One, Turn = Quaternion.Identity, Size = Vector3.One };
        for (var i = 0; i < 150; i++)
        {
            cumWorld.Clock = rig.World.Clock + 16;
            pose.Look = cum.Look(Vector3.One, 5);
            lock (rig.Gate)
            {
                cum.Show(pose);
                cum.Render();
            }

            cum.Tick(true, true);
            rig.Frame();
            var draws = rig.World.Events.Concat(cumWorld.Events).Count(e => e.StartsWith("draw ", StringComparison.Ordinal));
            if (draws > drawsBefore)
                stepMs.Add(rig.World.Clock);
            drawsBefore = draws;
        }

        t.Check("orbiter: with cum on the screen both are drawn, a quarter second apart", rig.Body.Ready && cum.All.ToArray().Any(s => s is { Stage: StandInStage.Ready }) && stepMs.Count == 2 && stepMs[1] - stepMs[0] >= CumStandIns.MakeEveryMs);
        var cumIndex = cumWorld.Things.Values.Single().Index;
        rig.Body.Dispose();
        t.Check("orbiter: when it goes, the cum stays marked as cum", CumStandIns.IsStandIn(cumIndex));
        cum.Dispose();
        t.Check("orbiter: and nothing is marked after both", !CumStandIns.IsStandIn(cumIndex));
    }

    // ---- coming and going ----

    private static void Fades(T t)
    {
        var body = new Appearing();
        t.Check("fades: one nobody told anything shows", body is { Shows: 1f, Busy: false });
        body.Comes(1000, quietly: false);
        body.Step(1500, dressed: true);
        t.Check("fades: it does not show before the game's effect has got going", body is { Shows: 0f, Busy: true });
        for (var now = 1500L; now < 1000 + Appearing.FadeAt + Appearing.FadeFor + 40; now += 16)
            body.Step(now, dressed: true);
        t.Check("fades: then it is all there", body is { Shows: 1f, Busy: false });

        body.Comes(10_000, quietly: false);
        for (var now = 10_000L; now < 12_000; now += 16)
            body.Step(now, dressed: false);
        t.Check("fades: it waits for its look", body.Shows == 0f);
        for (var now = 12_000L; now < 13_200; now += 16)
            body.Step(now, dressed: false);
        t.Check("fades: but not for ever", body.Shows == 1f);

        body.Goes(20_000);
        var (falls, last, gone) = (true, 1f, 0L);
        for (var now = 20_000L; now < 22_000 && gone == 0; now += 16)
        {
            if (body.Step(now, dressed: true))
                gone = now - 20_000;
            falls &= body.Shows <= last;
            last = body.Shows;
        }

        t.Check($"fades: going, it shows less and less and is gone after {gone} ms", falls && last == 0f && gone is >= Appearing.GoneAt and < Appearing.GoneAt + 32);

        body.Comes(30_000, quietly: true);
        for (var now = 30_000L; now < 30_340; now += 16)
            body.Step(now, dressed: true);
        t.Check("fades: coming back by itself it is quick", body.Shows == 1f);
        t.Check("fades: effects show in the world, and never in GPose, a cutscene, between areas or logged out", !Appearing.NoEffects(true, false, false, false)
            && Appearing.NoEffects(false, false, false, false) && Appearing.NoEffects(true, true, false, false) && Appearing.NoEffects(true, false, true, false) && Appearing.NoEffects(true, false, false, true));
        foreach (var path in new[] { Appearing.ComesEffect, Appearing.GoesEffect })
        {
            if (GameInstall.Data is { } game)
                t.Check($"fades: the game has {path}", game.FileExists(path));
        }
    }

    /// <summary> What pairs are sent never knows of it. </summary>
    private static void OnlyHere(T t)
    {
        var assembly = typeof(OrbiterTests).Assembly;
        var sent = assembly.GetManifestResourceNames().Where(n => n.StartsWith("source/", StringComparison.Ordinal)
            && (n.Contains("Pairing", StringComparison.Ordinal) || n.Contains("Pairs", StringComparison.Ordinal) || n.EndsWith("CompanionShare.cs", StringComparison.Ordinal))).ToArray();
        var clean = sent.All(name =>
        {
            using var reader = new StreamReader(assembly.GetManifestResourceStream(name)!);
            var text = reader.ReadToEnd();
            return !text.Contains("Orbiter", StringComparison.Ordinal) && !text.Contains("FriendState", StringComparison.Ordinal) && !text.Contains("FriendIn(", StringComparison.Ordinal)
                   && !text.Contains("OwnModels", StringComparison.Ordinal) && !text.Contains("SoloHand.Friend", StringComparison.Ordinal);
        });
        t.Check($"orbiter: none of the {sent.Length} files that talk to pairs knows it, nor the floating friend in an opening", sent.Length > 10 && clean);
    }

    /// <summary> "orbiter-models FOLDER": every model as a file of plain numbers, to draw a picture of. </summary>
    public static int Dump(string folder)
    {
        Directory.CreateDirectory(folder);
        var pose = new CumStandInPose();
        foreach (var model in OrbiterModels.All)
        {
            var mesh = model.Build();
            model.Pose(pose, Vector3.Zero, Quaternion.Identity, 1f, 0.3f);
            var points = mesh.Vertices.Select(v =>
            {
                var b = pose.Bones[v.Bone];
                var at = b.At + Vector3.Transform(v.At * b.Size, b.Turn);
                var normal = Vector3.Transform(v.Normal, b.Turn);
                var paint = Enumerable.Range(0, model.Paints.Length).First(p => OrbiterShapes.Patch(p) == v.Uv);
                return new[] { at.X, at.Y, at.Z, normal.X, normal.Y, normal.Z, paint };
            }).ToArray();
            File.WriteAllText(Path.Combine(folder, $"{model.Id}.json"), JsonSerializer.Serialize(new
            {
                name = model.Name, points, faces = mesh.Indices.Select(i => (int)i).ToArray(),
                paints = model.Paints.Select(p => new[] { p.Colour.X, p.Colour.Y, p.Colour.Z, p.Glow, p.Roughness, p.Metal }).ToArray(),
            }));
        }

        Console.WriteLine($"{OrbiterModels.All.Count} models in {folder}");
        return 0;
    }
}
