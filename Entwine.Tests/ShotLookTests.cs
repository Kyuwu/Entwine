using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Deform;
using Entwine.Intimate;

namespace Entwine.Tests;

/// <summary> The good shot of the two: from where it is, what the mouse does to it, and when it is over. </summary>
internal static class ShotLookTests
{
    private static Vector3 Way(in Matrix4x4 view) => new(-view.M13, -view.M23, -view.M33);

    /// <summary> The game's own view from behind, turned this far to the left and up, in degrees. </summary>
    private static Matrix4x4 Game(float yaw, float pitch)
    {
        var (sin, cos) = MathF.SinCos(yaw * MathF.PI / 180f);
        var (rise, flat) = MathF.SinCos(pitch * MathF.PI / 180f);
        return Matrix4x4.CreateLookAt(new Vector3(3f, 2f, 1f), new Vector3(3f, 2f, 1f) + new Vector3(sin * flat, rise, cos * flat), Vector3.UnitY);
    }

    public static void Run(T t)
    {
        Shot(t);
        Until(t);
        Windows(t);
        Anew(t);
        Whole(t);
        Drifts(t);
        Filmed(t);
        Posing(t);
        Held(t);
        Sticks(t);
        Costs(t);
    }

    /// <summary> Which of the game's windows are hidden: in each frame all that are loaded are asked for, those that show marked with a plus. </summary>
    private static void Windows(T t)
    {
        var windows = new ShotWindows();
        string Hidden(bool first, bool chat, params string[] all)
        {
            windows.Next(first);
            return string.Join(' ', all.Where(a => windows.Hides((ushort)(a.TrimStart('+').GetHashCode(StringComparison.Ordinal) & 0xFFFF | 1), System.Text.Encoding.UTF8.GetBytes(a.TrimStart('+')), a[0] == '+', chat)).Select(a => a.TrimStart('+')));
        }

        string[] screen = ["+_ActionBar", "+_NaviMap", "+_PartyList", "_CastBar", "+JobHudSMN0", "+NamePlate"];
        const string Screen = "_ActionBar _NaviMap _PartyList _CastBar JobHudSMN0 NamePlate";
        string[] chats = ["+ChatLog", "+ChatLogPanel_0"];
        void Is(string what, string got, string wants) => t.Check($"shot, windows: {what} ({got})", got == wants);

        Is("what is always on the screen and what is open go, the chat stays", Hidden(true, true, [.. screen, .. chats, "+Inventory", "Character"]), Screen + " Inventory");
        Is("and they stay away", Hidden(false, true, [.. screen, .. chats, "+Inventory", "Character"]), Screen + " Inventory");
        Is("one that is opened during it shows", Hidden(false, true, [.. screen, .. chats, "+Inventory", "+Character"]), Screen + " Inventory");
        Is("the chat goes too where that is set", Hidden(false, false, [.. screen, .. chats, "+Inventory", "+Character"]), Screen + " ChatLog ChatLogPanel_0 Inventory");
        Is("one that was open is closed", Hidden(false, true, [.. screen, "Inventory", "+Character"]), Screen);
        Is("and opened again, so it shows", Hidden(false, true, [.. screen, "+Inventory", "+Character"]), Screen);
        Is("in the next shot both are hidden", Hidden(true, true, [.. screen, "+Inventory", "+Character"]), Screen + " Inventory Character");
        Is("one the game throws away is forgotten", Hidden(false, true, "+Inventory") + "/" + Hidden(false, true, "+Inventory", "+Character"), "Inventory/Inventory");
        Is("questions, a loading screen and the menu of a gamepad always show", Hidden(true, false, "+SelectYesno", "+SelectString", "+ContentsFinderConfirm", "+Trade", "+Talk", "+_MainCross", "+FadeMiddle", "+NowLoading"), "");
        // Filmed, one that was opened since goes too, and it is there again after.
        windows.Next(true);
        windows.Hides(1, "Inventory"u8, true, true);
        windows.Next(false);
        var filmed = windows.Hides(1, "Inventory"u8, true, false, all: true) && windows.Hides(2, "Character"u8, true, false, all: true) && !windows.Hides(3, "SelectYesno"u8, true, false, all: true) && !windows.Hides(4, "Map"u8, false, false, all: true);
        windows.Next(false);
        t.Check("shot, windows: what was opened during it is not filmed, and shows again after that", filmed && windows.Hides(1, "Inventory"u8, true, true) && !windows.Hides(2, "Character"u8, true, true));
        var cost = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1000; i++)
        {
            windows.Next(i == 0);
            for (ushort id = 1; id < 60; id++)
                windows.Hides(id, "Inventory"u8, true, true);
        }

        cost = GC.GetAllocatedBytesForCurrentThread() - cost;
        t.Check($"shot, windows: a thousand frames of sixty windows leave little behind ({cost} bytes)", cost < 20_000);
    }

    /// <summary> One who stands at a place, the arms down, facing this way. </summary>
    private static ShotBody Stands(Vector3 at, float side = 1f)
    {
        var body = new ShotBody { Here = true };
        Vector3[] all =
        [
            new(0f, 1f, 0f), new(0f, 1.15f, 0f), new(0f, 1.3f, 0f), new(0f, 1.5f, 0f), new(0.17f, 1.35f, 0f), new(0.2f, 1.1f, 0f), new(0.2f, 0.85f, 0f), new(-0.17f, 1.35f, 0f), new(-0.2f, 1.1f, 0f), new(-0.2f, 0.85f, 0f),
            new(0.09f, 0.92f, 0f), new(0.09f, 0.5f, 0f), new(0.09f, 0.08f, 0f), new(-0.09f, 0.92f, 0f), new(-0.09f, 0.5f, 0f), new(-0.09f, 0.08f, 0f),
        ];
        for (var k = 0; k < all.Length; k++)
            body.At[k] = at + all[k] * new Vector3(side, 1f, 1f);
        return body;
    }

    private static void Shot(T t)
    {
        // One right behind the other, both along Z: the backs and fronts are in the way, the sides are free.
        var (one, two) = (Stands(Vector3.Zero), Stands(new Vector3(0f, 0f, 0.3f)));
        var meet = ShotLook.Meets(one, two);
        t.NearV("shot: two stand together, and meet between their hips", meet, new Vector3(0f, 1f, 0.15f), 1e-4f);
        var shot = new ShotLook();
        void Runs(float seconds, Vector3 into = default)
        {
            for (var s = 0f; s < seconds; s += 1f / 60f)
                shot.Follow(new ShotSight(one, two, meet, into), 1f / 60f);
        }

        Runs(0.02f);
        var way = Way(shot.View());
        t.Check($"shot: it is from the side at once ({way})", MathF.Abs(way.X) > 0.8f);
        t.Check($"shot: near, and above the floor ({Vector3.Distance(shot.From, shot.Centre):F2} m, {shot.From.Y:F2} m up)", Vector3.Distance(shot.From, shot.Centre) is > 1f and < 2.6f && shot.From.Y > 0.1f);
        var there = Vector3.Transform(meet, shot.View());
        t.Check("shot: with where they meet in the middle", there.Z < -1f && MathF.Abs(there.X / there.Z) < 0.1f && MathF.Abs(there.Y / there.Z) < 0.15f);
        Runs(8f);
        t.NearV("shot: and it stays there while nothing changes", Way(shot.View()), way, 1e-3f);

        // An arm of the one comes right before it and stays: after a while it goes elsewhere, without a leap.
        var side = MathF.Sign(way.X);
        foreach (var k in new[] { 4, 5, 6 })
            one.At[k + (side < 0 ? 0 : 3)] = meet - way * 0.35f + Vector3.UnitY * (0.25f * (5 - k));
        foreach (var k in new[] { 4, 5, 6 })
            two.At[k + (side < 0 ? 0 : 3)] = meet - way * 0.35f + Vector3.UnitY * (0.25f * (5 - k)) + Vector3.UnitZ * 0.08f;
        var (last, most) = (way, 0f);
        for (var s = 0f; s < 8f; s += 1f / 60f)
        {
            Runs(0.001f);
            var now = Way(shot.View());
            most = MathF.Max(most, MathF.Acos(Math.Clamp(Vector3.Dot(now, last), -1f, 1f)) * 57.3f);
            last = now;
        }

        t.Check($"shot: with an arm before it it goes elsewhere ({Vector3.Dot(last, way):F2}), at most {most:F1} degrees in a frame", Vector3.Dot(last, way) < 0.97f && most < 8f);

        // Turned by hand it stays where the user has it.
        shot.Turned(Game(0f, 0f), 6f);
        shot.Turned(Game(40f, 0f), 6f);
        var turned = Way(shot.View());
        t.Near("shot: 40 degrees on the mouse turn it 40 round them", MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(turned with { Y = 0f }), Vector3.Normalize(last with { Y = 0f })), -1f, 1f)) * 57.3f, 40f, 0.5f);
        (one, two) = (Stands(Vector3.Zero), Stands(new Vector3(0.3f, 0f, 0f)));
        meet = ShotLook.Meets(one, two);
        Runs(8f);
        t.NearV("shot: and then it goes nowhere by itself", Way(shot.View()), turned, 2e-3f);

        var far = Vector3.Distance(shot.From, shot.Centre);
        shot.Turned(Game(40f, 0f), 3f);
        Runs(3f);
        shot.View();
        t.Near("shot: zoomed in to half it is half as far", Vector3.Distance(shot.From, shot.Centre), far * 0.5f, 0.01f);

        // The keys do what they do in group pose: they turn the camera where it stands.
        var keyed = new ShotLook();
        (one, two) = (Stands(Vector3.Zero), Stands(new Vector3(0f, 0f, 0.3f)));
        meet = ShotLook.Meets(one, two);
        void Keys(in ShotKeys keys, float seconds, float speed = 0.5f)
        {
            for (var k = 0; k < (int)MathF.Round(seconds * 60f); k++)
            {
                keyed.Steer(keys, speed, 1f / 60f);
                keyed.Follow(new ShotSight(one, two, meet, Vector3.Zero), 1f / 60f);
                keyed.View();
            }
        }

        static float Apart(Vector3 a, Vector3 b) => MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(a), Vector3.Normalize(b)), -1f, 1f)) * 57.29578f;
        static Vector3 Upright(in Matrix4x4 view) => new(view.M12, view.M22, view.M32);
        Keys(default, 0.1f);
        var (stood, looks, upright) = (keyed.From, Way(keyed.View()), Upright(keyed.View()));
        var aside = Vector3.Cross(looks, upright);
        Keys(new ShotKeys(1f, 0f, 0f, false), 0.5f);
        var now2 = Way(keyed.View());
        t.Check($"shot, keys: right looks to the right, 24 degrees in half a second ({Apart(now2, looks):F1})", Vector3.Dot(now2, aside) > 0.3f && Apart(now2 with { Y = 0f }, looks with { Y = 0f }) is > 23.5f and < 24.5f);
        t.NearV("shot, keys: from where it was", keyed.From, stood, 1e-3f);
        Keys(default, 8f);
        t.NearV("shot, keys: and it stays so", Way(keyed.View()), now2, 1e-3f);
        Keys(new ShotKeys(1f, 0f, 0f, false), 5f);
        t.Near("shot, keys: 50 degrees and no further", Apart(Way(keyed.View()) with { Y = 0f }, looks with { Y = 0f }), 50f, 0.2f);
        Keys(new ShotKeys(0f, 0f, 0f, true), 0.02f);
        t.NearV("shot, keys: put back it looks as before", Way(keyed.View()), looks, 1e-3f);
        Keys(new ShotKeys(0f, 1f, 0f, false), 0.5f);
        t.Check("shot, keys: forward looks up", Apart(Way(keyed.View()), looks) is > 23.5f and < 24.5f && Way(keyed.View()).Y > looks.Y + 0.3f);
        Keys(new ShotKeys(0f, 0f, 0f, true), 0.02f);
        Keys(new ShotKeys(0f, 0f, 1f, false), 0.5f);
        t.Check("shot, keys: strafe to the right leans it to the right, and it looks the same way", Apart(Upright(keyed.View()), upright) is > 23.5f and < 24.5f && Vector3.Dot(Upright(keyed.View()), aside) > 0.3f && Apart(Way(keyed.View()), looks) < 0.1f);
        Keys(new ShotKeys(0f, 0f, 1f, false), 20f);
        t.Near("shot, keys: as far as upside down", Upright(keyed.View()).Y, -upright.Y, 1e-3f);
        Keys(new ShotKeys(0f, 0f, 0f, true), 0.02f);
        t.NearV("shot, keys: and put back it is upright", Upright(keyed.View()), upright, 1e-3f);
        Keys(new ShotKeys(-1f, 0f, 0f, false), 0.5f, speed: 1f);
        t.Near("shot, keys: at the speed set in the game", Apart(Way(keyed.View()) with { Y = 0f }, looks with { Y = 0f }), (MathF.PI + MathF.PI / 6f) * 0.4f * 0.5f * 57.29578f, 0.5f);
        keyed.Reset();
        Keys(default, 0.1f);
        t.NearV("shot, keys: the next shot begins straight", Way(keyed.View()), looks, 1e-3f);

        // A wall 0.8 m off on one side: it picks the other, and where it is turned to the wall it stays before it.
        var walled = new ShotLook { Room = (from, to, wants) => to.X > 0.05f ? MathF.Min(wants, (from.X + 0.8f - from.X) / to.X) : wants };
        (one, two) = (Stands(Vector3.Zero), Stands(new Vector3(0f, 0f, 0.3f)));
        walled.Follow(new ShotSight(one, two, ShotLook.Meets(one, two), Vector3.Zero), 1f / 60f);
        walled.View();
        t.Check($"shot: with a wall on one side it is from the other ({walled.From})", walled.From.X < -0.8f);
        walled.Turned(Game(0f, 0f), 6f);
        walled.Turned(Game(180f, 0f), 6f);
        walled.View();
        t.Check($"shot: and never behind the wall ({walled.From})", walled.From.X < walled.Centre.X + 0.81f);

        var alone = new ShotLook();
        alone.Follow(new ShotSight(one, null, one.At[ShotBody.Hips], Vector3.Zero), 1f / 60f);
        t.Check("shot: of somebody alone it is near their hips", Vector3.Distance(alone.Centre, one.At[ShotBody.Hips]) < 0.2f && float.IsFinite(alone.View().M41));
    }

    /// <summary> What the user does while the shot is about something else. </summary>
    private static void Moments(T t)
    {
        var (first, second) = ((One: Stands(Vector3.Zero), Two: Stands(new Vector3(0f, 0f, 0.3f))), (One: Stands(Vector3.Zero), Two: Stands(new Vector3(0.3f, 0f, 0f))));
        static float Goes(ShotLook shot, (ShotBody One, ShotBody Two) of, int turn, bool going, float seconds)
        {
            var most = 0f;
            var was = Way(shot.View());
            for (var k = 0; k < (int)(seconds * 60f); k++)
            {
                shot.Follow(new ShotSight(of.One, of.Two, ShotLook.Meets(of.One, of.Two), Vector3.Zero, false, turn, going), 1f / 60f);
                var way = Way(shot.View());
                (most, was) = (MathF.Max(most, Apart(way, was)), way);
            }

            return most;
        }

        // Turned well round, another animation begins, and while the two go into it the mouse is moved a little: it gets its own angle all the same.
        var shot = new ShotLook();
        Goes(shot, first, 1, false, 1f);
        shot.Turned(Game(0f, 0f), 6f);
        shot.Turned(Game(85f, 0f), 6f);
        Goes(shot, second, 2, true, 1f);
        shot.Turned(Game(89f, 0f), 6f);
        Goes(shot, second, 2, true, 1f);
        Goes(shot, second, 2, false, 5f);
        t.Check($"shot, anew: a nudge meanwhile does not keep it from its own angle ({shot.Shows:F2} of {shot.Best:F2})", shot.Shows > shot.Best - 0.05f && MathF.Abs(Way(shot.View()).Z) > 0.8f);

        // Turned in earnest meanwhile it stays where the user has it.
        shot = new ShotLook();
        Goes(shot, first, 1, false, 1f);
        Goes(shot, second, 2, true, 0.5f);
        shot.Turned(Game(0f, 0f), 6f);
        shot.Turned(Game(60f, 0f), 6f);
        var turned = Way(shot.View());
        Goes(shot, second, 2, false, 8f);
        t.NearV("shot, anew: turned in earnest meanwhile it stays there", Way(shot.View()), turned, 0.02f);

        // Switched on while the two are still on their way: it is on at once, and has the angle for what they end up in, also with the mouse touched.
        foreach (var touch in new[] { 0f, 4f })
        {
            shot = new ShotLook();
            Goes(shot, first, 1, true, 0.5f);
            shot.Turned(Game(0f, 0f), 6f);
            shot.Turned(Game(touch, 0f), 6f);
            Goes(shot, second, 1, true, 0.5f);
            Goes(shot, second, 1, false, 3f);
            t.Check($"shot: switched on while they are on their way it ends in a good one for what they are in then ({shot.Shows:F2} of {shot.Best:F2}, the mouse moved by {touch:F0} degrees)", shot.Shows > shot.Best - 0.05f);
        }

        // A glide when another animation begins comes to rest, whichever way it goes.
        var sides = 0f;
        foreach (var from in new[] { -60f, 170f })
        {
            shot = new ShotLook();
            Goes(shot, first, 1, false, 1f);
            shot.Turned(Game(0f, 0f), 6f);
            shot.Turned(Game(from * 0.5f, 0f), 6f);
            shot.Turned(Game(from, 0f), 6f);
            Goes(shot, second, 2, false, 1.9f);
            var was = Way(shot.View());
            Goes(shot, second, 2, false, 1f / 60f);
            var (last, jerk) = (Apart(was, Way(shot.View())), 0f);
            sides += MathF.Sign(Vector3.Cross(was, Way(shot.View())).Y);
            var glides = last;
            was = Way(shot.View());
            for (var k = 0; k < 40; k++)
            {
                Goes(shot, second, 3, true, 1f / 60f);
                var by = Apart(was, Way(shot.View()));
                (jerk, last, was) = (MathF.Max(jerk, MathF.Abs(by - last)), by, Way(shot.View()));
            }

            t.Check($"shot, anew: a glide comes to rest softly (from {glides:F1} degrees a frame, {jerk:F2} less from one to the next at the most)", glides > 0.7f && jerk < 0.45f && last < 0.1f);
        }

        t.Check("shot, anew: one glide to either side", sides == 0f);

        // Something thin at the edge of the way, such as a bedpost, while it drifts by: nearer at once, and off again softly.
        shot = new ShotLook { Drifts = true };
        Goes(shot, first, 1, false, 0.1f);
        var post = shot.Centre - Vector3.Transform(Way(shot.View()), Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.2f)) * 0.9f;
        shot.Room = (at, to, wants) =>
        {
            var along = Vector3.Dot(post - at, to with { Y = 0f } / MathF.Max((to with { Y = 0f }).Length(), 1e-3f));
            var off = (post - at - to * Vector3.Dot(post - at, to)) with { Y = 0f };
            return along > 0f && off.Length() < 0.05f ? MathF.Min(wants, 0.8f) : wants;
        };
        var (stands, outMost, nearest) = (Vector3.Distance(shot.From, shot.Centre), 0f, float.MaxValue);
        for (var k = 0; k < 45 * 60; k++)
        {
            Goes(shot, first, 1, false, 1f / 60f);
            var now = Vector3.Distance(shot.From, shot.Centre);
            (outMost, nearest, stands) = (MathF.Max(outMost, now - stands), MathF.Min(nearest, now), now);
        }

        t.Check($"shot: past a bedpost it is before it ({nearest:F2} m) and goes off again softly ({outMost * 100f:F1} cm a frame at the most)", nearest < 0.81f && outMost < 0.03f);

        // Nothing to be seen from anywhere, as in a cupboard: it is somewhere all the same.
        shot = new ShotLook { Room = static (_, _, _) => 0.2f };
        Goes(shot, first, 1, false, 2f);
        t.Check("shot: with no room at all it is right before them", float.IsFinite(shot.View().M41) && Vector3.Distance(shot.From, shot.Centre) < 0.41f);

        // Long frames and none at all.
        shot = new ShotLook();
        foreach (var step in new[] { 0f, 3f, 0f, 0.5f, 10f, float.NaN, 0.016f })
        {
            shot.Follow(new ShotSight(first.One, first.Two, ShotLook.Meets(first.One, first.Two), Vector3.Zero, false, step > 1f ? 5 : 4), step);
            shot.View();
        }

        t.Check("shot: frames as long as they come leave it whole", float.IsFinite(shot.View().M41 + shot.View().M11));
    }

    /// <summary> How far a view leans to the right, in degrees. </summary>
    private static float Leans(in Matrix4x4 view) => MathF.Asin(Math.Clamp(Vector3.Dot(new Vector3(view.M12, view.M22, view.M32), Vector3.Normalize(Vector3.Cross(Way(view), Vector3.UnitY))), -1f, 1f)) * 57.29578f;

    private static float Apart(Vector3 a, Vector3 b) => MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(a), Vector3.Normalize(b)), -1f, 1f)) * 57.29578f;

    /// <summary> Runs a shot of two for a while; the most it turned in one frame, in degrees. </summary>
    private static float Runs(ShotLook shot, ShotBody one, ShotBody? two, float seconds, bool whole = false)
    {
        var most = 0f;
        Vector3? was = null;
        for (var k = 0; k < (int)MathF.Round(seconds * 60f); k++)
        {
            shot.Follow(new ShotSight(one, two, two == null ? one.At[ShotBody.Hips] : ShotLook.Meets(one, two), Vector3.Zero, whole), 1f / 60f);
            var way = Way(shot.View());
            if (was is { } before)
                most = MathF.Max(most, Apart(before, way));
            was = way;
        }

        return most;
    }

    private static void Anew(T t)
    {
        // Along Z first, then the next animation has them along X, and what was the side is behind one of them.
        var (one, two) = (Stands(Vector3.Zero), Stands(new Vector3(0f, 0f, 0.3f)));
        var shot = new ShotLook();
        shot.Fresh();
        Runs(shot, one, two, 2f);
        shot.Turned(Game(0f, 0f), 6f);
        shot.Turned(Game(25f, 5f), 4f);
        Runs(shot, one, two, 8f);
        var (way, far) = (Way(shot.View()), Vector3.Distance(shot.From, shot.Centre));
        (one, two) = (Turned(Stands(Vector3.Zero)), Turned(Stands(new Vector3(0f, 0f, 0.3f))));
        shot.Fresh();
        var most = Runs(shot, one, two, 0.9f);
        t.Check($"shot, anew: while the two go into the next one it waits ({Apart(Way(shot.View()), way):F1} degrees)", Apart(Way(shot.View()), way) < 0.5f);
        most = MathF.Max(most, Runs(shot, one, two, 3f));
        var side = Way(shot.View());
        t.Check($"shot, anew: then it is from where that shows best, whatever was turned before ({side})", MathF.Abs(side.Z) > 0.8f && most < 6f);
        t.Near("shot, anew: as near as the user had it", Vector3.Distance(shot.From, shot.Centre), far, 0.12f);
        (one, two) = (Turned(one, 30f), Turned(two, 30f));
        shot.Fresh();
        Runs(shot, one, two, 3f);
        t.Check($"shot, anew: also where the angle of before is not a bad one ({shot.Shows:F2} of {shot.Best:F2})", shot.Shows > shot.Best - 0.05f);

        // One animation after the other before the first has settled.
        for (var k = 0; k < 6; k++)
        {
            if (k == 5)
                (one, two) = (Turned(one), Turned(two));
            shot.Fresh();
            Runs(shot, one, two, 0.3f);
        }

        Runs(shot, one, two, 2.7f);
        t.Check($"shot, anew: many at once end in a good one ({shot.Shows:F2} of {shot.Best:F2})", shot.Shows > shot.Best - 0.05f);

        static ShotBody Turned(ShotBody body, float by = 90f)
        {
            for (var k = 0; k < body.At.Length; k++)
                body.At[k] = Vector3.Transform(body.At[k], Quaternion.CreateFromAxisAngle(Vector3.UnitY, by * MathF.PI / 180f));
            return body;
        }
    }

    private static void Whole(T t)
    {
        // Both face +Z, half a metre beside each other: a dance is seen from the front, head to feet.
        var (one, two) = (Stands(new Vector3(-0.5f, 0f, 0f)), Stands(new Vector3(0.5f, 0f, 0f)));
        t.NearV("shot, whole: which way they face", one.Front, Vector3.UnitZ, 1e-3f);
        var shot = new ShotLook();
        Runs(shot, one, two, 1f, whole: true);
        var view = shot.View();
        t.Check($"shot, whole: from the front ({Way(view)})", Way(view).Z < -0.75f);
        var tall = MathF.Tan(22.5f * MathF.PI / 180f);
        var all = one.At.Concat(two.At).Select(at => Vector3.Transform(at, view)).ToArray();
        t.Check($"shot, whole: all of them is in the picture ({all.Max(p => MathF.Abs(p.Y / p.Z)) / tall:F2} of its half)", all.All(p => p.Z < 0f && MathF.Abs(p.Y / p.Z) < tall && MathF.Abs(p.X / p.Z) < tall * 16f / 9f));

        var alone = new ShotLook();
        Runs(alone, one, null, 1f, whole: true);
        t.Check($"shot, whole: somebody alone too ({Way(alone.View())})", Way(alone.View()).Z < -0.75f && Vector3.Distance(alone.From, alone.Centre) is > 1.5f and < 3.5f);

        // From a dance to something close: the same shot goes over to the other way of looking.
        var (a, b) = (Stands(Vector3.Zero), Stands(new Vector3(0f, 0f, 0.3f)));
        shot.Fresh();
        Runs(shot, a, b, 5f);
        t.Check($"shot, whole: and what comes after it is seen from the side ({Way(shot.View())})", MathF.Abs(Way(shot.View()).X) > 0.8f && Vector3.Distance(shot.From, shot.Centre) < 2.6f);
    }

    private static void Drifts(T t)
    {
        var (one, two) = (Stands(Vector3.Zero), Stands(new Vector3(0f, 0f, 0.3f)));
        var shot = new ShotLook();
        Runs(shot, one, two, 1f);
        var straight = Way(shot.View());
        shot.Drifts = true;
        var (widest, most) = (0f, 0f);
        for (var k = 0; k < 90; k++)
        {
            most = MathF.Max(most, Runs(shot, one, two, 1f));
            widest = MathF.Max(widest, Apart(Way(shot.View()), straight));
        }

        t.Check($"shot, drift: it swings {widest:F0} degrees to a side, at most {most * 60f:F1} degrees a second", widest is > 15f and < 24f && most * 60f < 6f);
        var there = Vector3.Transform(shot.Centre, shot.View());
        t.Check("shot, drift: round the two, who stay in the middle", MathF.Abs(there.X / there.Z) < 0.01f && MathF.Abs(there.Y / there.Z) < 0.01f);
        shot.Drifts = false;
        most = Runs(shot, one, two, 4f);
        t.Check($"shot, drift: off it goes back to where it was, softly ({Apart(Way(shot.View()), straight):F1} degrees off, {most * 60f:F0} a second)", Apart(Way(shot.View()), straight) < 0.5f && most * 60f < 25f);
    }

    /// <summary> As a recording has it: it stays at its place though another shows more, and glides from one view to another. </summary>
    private static void Filmed(T t)
    {
        var (shot, one, two) = (new ShotLook(), Stands(Vector3.Zero), Stands(new Vector3(0.4f, 0f, 0f), -1f));
        Runs(shot, one, two, 3f);
        var from = shot.Pose;
        shot.Aside(0.3f, 0.1f, 0.2f);
        shot.Zooms(1.6f);
        Runs(shot, one, two, 3f);
        var (to, last) = (shot.Pose, shot.View());
        var at = shot.From;
        shot.Glides = (from, to, 1f);
        var end = shot.View();
        t.Check("shot, filmed: a glide ends just where the user has the view", Apart(Way(last), Way(end)) < 0.05f && Vector3.Distance(at, shot.From) < 0.01f);
        var (leap, before) = (0f, Vector3.Zero);
        for (var i = 0; i <= 200; i++)
        {
            shot.Glides = (from, to, i / 200f);
            shot.View();
            leap = i == 0 ? 0f : MathF.Max(leap, Vector3.Distance(before, shot.From));
            before = shot.From;
        }

        t.Check($"shot, filmed: and goes there without a leap ({leap * 100f:F1} cm at the most in a 200th of it)", leap < 0.05f);
        shot.Glides = null;
        t.Check("shot, filmed: after it the view is the user's as it was", Apart(Way(last), Way(shot.View())) < 0.05f && shot.Pose == to);
        shot.Reset();
        t.Check("shot, filmed: a new shot knows nothing of it", shot is { Glides: null, Stays: false });
    }

    /// <summary> In group pose the game's own camera goes by the keys, and the shot takes what that turned bit by bit; and everything the user does to a shot at a bad moment. </summary>
    private static void Posing(T t)
    {
        const float dt = 1f / 60f;
        var (one, two) = (Stands(Vector3.Zero), Stands(new Vector3(0f, 0f, 0.3f)));
        static float Level(Vector3 a, Vector3 b) => Apart(a with { Y = 0f }, b with { Y = 0f });
        const float degrees = MathF.PI / 180f;

        var shot = new ShotLook();
        Runs(shot, one, two, 0.5f);
        var (straight, from) = (Way(shot.View()), shot.From);
        shot.Aside(20f * degrees, 0f, 0f);
        var way = Way(shot.View());
        t.Check($"shot, posing: what the game turned to the right it turns to the right, from where it is ({Level(way, straight):F1} degrees)", MathF.Abs(Level(way, straight) - 20f) < 0.1f && Vector3.Dot(way, Vector3.Cross(straight, Vector3.UnitY)) > 0.3f && Vector3.Distance(shot.From, from) < 1e-3f);
        shot.Aside(0f, 10f * degrees, 25f * degrees);
        t.Check($"shot, posing: up is up, and leaning to the right as well ({Leans(shot.View()):F1} degrees)", Way(shot.View()).Y > straight.Y + 0.15f && MathF.Abs(Leans(shot.View()) - 25f) < 0.5f);
        shot.PutBack();
        t.Check("shot, posing: put back it is straight again", Apart(Way(shot.View()), straight) < 0.1f && MathF.Abs(Leans(shot.View())) < 0.1f);

        // Turned as far as it goes one way, then another animation: from there it turns that way again.
        for (var k = 0; k < 90; k++)
            shot.Aside(degrees, degrees, 0f);
        t.Near("shot, posing: 50 degrees and no further", Level(Way(shot.View()), straight), 50f, 0.1f);
        shot.Fresh();
        Runs(shot, one, two, 5f);
        var (another, there) = (Way(shot.View()), Vector3.Transform(shot.Centre, shot.View()));
        t.Check($"shot, posing: in the next animation it is straight at them ({there})", MathF.Abs(there.X / there.Z) < 0.01f && MathF.Abs(there.Y / there.Z) < 0.01f);
        shot.Aside(15f * degrees, 0f, 0f);
        t.Near("shot, posing: and turns on the way it was turned to the end before", Level(Way(shot.View()), another), 15f, 0.1f);

        // Down past what is to be seen, and up again: nothing to undo first.
        shot = new ShotLook();
        Runs(shot, one, two, 0.5f);
        shot.Turned(Game(0f, 0f), 6f);
        shot.Turned(Game(0f, -50f), 6f);
        Runs(shot, one, two, 0.1f);
        for (var k = 0; k < 80; k++)
            shot.Aside(0f, -degrees, 0f);
        way = Way(shot.View());
        shot.Aside(0f, 2f * degrees, 0f);
        t.Check($"shot, keys: looking down as far as it goes, up is up at once ({Apart(Way(shot.View()), way):F1} degrees)", Apart(Way(shot.View()), way) > 1.8f);

        // The other way round, first the key and then the mouse: up is up at once as well, and nothing jumps.
        foreach (var drifts in new[] { false, true })
        {
            shot = new ShotLook { Drifts = drifts };
            Runs(shot, one, two, 7f);
            for (var k = 0; k < 80; k++)
                shot.Aside(0f, -degrees, 0f);
            shot.Turned(Game(0f, 0f), 6f);
            shot.Turned(Game(0f, -50f), 6f);
            way = Way(shot.View());
            shot.Aside(0f, 2f * degrees, 0f);
            var by = Apart(Way(shot.View()), way);
            t.Check($"shot, keys: and also where the mouse went further down after them ({by:F1} degrees{(drifts ? ", with the drift" : string.Empty)})", by is > 1.8f and < 2.2f);
        }

        // The game puts its camera elsewhere as group pose begins and ends: the shot stays as it was.
        shot = new ShotLook();
        Runs(shot, one, two, 0.5f);
        shot.Turned(Game(10f, 0f), 6f);
        shot.Turned(Game(35f, 0f), 6f);
        shot.Aside(50f * degrees, 0f, 20f * degrees);
        Runs(shot, one, two, 1f);
        var (was, near) = (Way(shot.View()), Vector3.Distance(shot.From, shot.Centre));
        for (var k = 0; k < 60; k++)
        {
            shot.Rebase();
            shot.Turned(-2f, 0.4f);
            shot.Steer(default, 0.5f, dt);
            Runs(shot, one, two, dt);
        }

        t.Check($"shot, posing: as it ends nothing moves ({Apart(Way(shot.View()), was):F2} degrees, {Vector3.Distance(shot.From, shot.Centre) - near:F3} m)", Apart(Way(shot.View()), was) < 0.1f && MathF.Abs(Vector3.Distance(shot.From, shot.Centre) - near) < 0.01f);

        // Zooming past the end and back: the way back counts at once.
        for (var k = 0; k < 40; k++)
            shot.Zooms(1.2f);
        Runs(shot, one, two, 3f);
        var furthest = Vector3.Distance(shot.From, shot.Centre);
        shot.Zooms(0.8f);
        Runs(shot, one, two, 3f);
        t.Near("shot: zoomed out as far as it goes, zooming in counts at once", Vector3.Distance(shot.From, shot.Centre), furthest * 0.8f, 0.02f);
        shot.Aside(float.NaN, 0f, 0f);
        shot.Zooms(float.NaN);
        shot.Turned(float.NaN, 0f);
        t.Check("shot: a number that is none is left out", float.IsFinite(shot.View().M41));

        Moments(t);

        // Another animation says so by its number; while the two are still on their way into it, it waits, but not for ever.
        var next = new ShotLook();
        void Plays(int turn, bool going, float seconds)
        {
            for (var k = 0; k < (int)(seconds * 60f); k++)
            {
                next.Follow(new ShotSight(one, two, ShotLook.Meets(one, two), Vector3.Zero, false, turn, going), dt);
                next.View();
            }
        }

        Plays(7, false, 1f);
        var side = Way(next.View());
        (one, two) = (Stands(Vector3.Zero), Stands(new Vector3(0.3f, 0f, 0f)));
        Plays(8, true, 5f);
        t.Check("shot, anew: it waits while they are on their way", Apart(Way(next.View()), side) < 0.5f);
        Plays(8, false, 4f);
        t.Check($"shot, anew: and goes once they are in it ({Way(next.View())})", MathF.Abs(Way(next.View()).Z) > 0.8f);
        (one, two) = (Stands(Vector3.Zero), Stands(new Vector3(0f, 0f, 0.3f)));
        Plays(9, true, 14f);
        t.Check($"shot, anew: held still in group pose they never are, and it goes after a while ({Way(next.View())})", MathF.Abs(Way(next.View()).X) > 0.8f);
    }

    /// <summary> The game's own camera as far as the user has it: how far off, up and down, and what group pose turns, each with its ends; and the wall behind it, by which its zooming goes. </summary>
    private sealed class PretendCamera
    {
        public CameraHas Has;
        public float Least = 1.5f, Most = 20f, Wall = 1000f, Round, Keeps = float.NaN;
        private float seenWall = 1000f;

        /// <summary> A frame of the game: so many clicks of the wheel, so much with the mouse, and so much with the keys of group pose, in degrees. </summary>
        public void Step(int wheel = 0, float round = 0f, float up = 0f, float right = 0f, float tilt = 0f, float roll = 0f)
        {
            const float degrees = MathF.PI / 180f;
            // Zooming out does nothing with the camera already at the wall, and never goes past it.
            var far = Has.Distance;
            if (wheel != 0 && !(wheel > 0 && far > seenWall))
                far = Math.Clamp(MathF.Min(far + wheel * 0.75f, seenWall), Least, Most);
            Round += round * degrees;
            Has = Has with
            {
                Distance = far, Tilt = Math.Clamp(Has.Tilt + up * degrees, -85f * degrees, 45f * degrees), Right = Math.Clamp(Has.Right + right * degrees, -50f * degrees, 50f * degrees),
                Up = Math.Clamp(Has.Up + tilt * degrees, -25f * degrees, 15f * degrees), Twist = Has.Twist + roll * degrees,
            };
            seenWall = Wall;
        }

        /// <summary> What Interop.ShotCamera does with it: the turn right after the game's step, and the rest once the bodies are there. </summary>
        public void Shot(ShotLook shot, HeldCamera held, bool restored = false)
        {
            if (!held.Settled)
                shot.Rebase();
            shot.Turned(Round + MathF.PI, Has.Tilt);
            if (!held.Settled)
                return;
            Has = held.Take(Has, Least, Most, restored);
            seenWall = 1000f;
            shot.Rebase();
            shot.Turned(Round + MathF.PI, Has.Tilt);
        }
    }

    /// <summary> The game's camera while the shot is on: wherever it is, everything the user does goes on, and it is theirs again after; through group pose as well. </summary>
    private static void Held(T t)
    {
        const float dt = 1f / 60f, degrees = MathF.PI / 180f;
        var (one, two) = (Stands(Vector3.Zero), Stands(new Vector3(0f, 0f, 0.3f)));
        var theirs = new CameraHas(18f, 0.2f, 0f, 0f, 0f, 9f);

        (ShotLook Shot, HeldCamera Held, PretendCamera Game) Begins(CameraHas has, bool posing = false)
        {
            var shot = new ShotLook();
            Runs(shot, one, two, 0.5f);
            var held = new HeldCamera(shot);
            held.Begin(posing);
            var game = new PretendCamera { Has = has };
            game.Step();
            game.Shot(shot, held);
            return (shot, held, game);
        }

        float Off(ShotLook shot)
        {
            Runs(shot, one, two, 3f);
            shot.View();
            return Vector3.Distance(shot.From, shot.Centre);
        }

        // The wheel, with a wall right behind the game's camera and without one, and whether it was near or far before: the same every time.
        var steps = new List<float>();
        foreach (var (far, wall) in new[] { (18f, 1000f), (5f, 1000f), (1.5f, 1000f), (5f, 2.5f), (8f, 2.5f), (20f, 0.3f) })
        {
            var (shot, held, game) = Begins(theirs with { Distance = far });
            game.Wall = wall;
            var at = Off(shot);
            for (var k = 0; k < 3; k++)
            {
                game.Step(wheel: -1);
                game.Shot(shot, held);
            }

            var near = Off(shot);
            for (var k = 0; k < 6; k++)
            {
                game.Step(wheel: 1);
                game.Shot(shot, held);
            }

            steps.Add(near / at);
            steps.Add(Off(shot) / at);
            var back = held.GiveBack(game.Has, false);
            t.Check($"shot, held: the user's camera is {far:F1} m off again after it, as steep as it was ({back?.Distance:F1} m)", back is { } has && has.Distance == far && has.Tilt == theirs.Tilt && has.AfterInside == theirs.AfterInside && held.GiveBack(game.Has, false) == null);
        }

        t.Check($"shot, held: three clicks nearer and six further do the same wherever a wall is behind the game's camera ({string.Join(", ", steps.Select(static v => v.ToString("F2")))})",
            steps.Where(static (_, k) => k % 2 == 0).All(v => MathF.Abs(v - steps[0]) < 0.02f && v < 0.75f) && steps.Where(static (_, k) => k % 2 == 1).All(v => MathF.Abs(v - steps[1]) < 0.02f && v > 1.2f));

        // Down by the mouse to the game's end, another animation, and down again.
        {
            var (shot, held, game) = Begins(theirs with { Tilt = -80f * degrees });
            var was = Way(shot.View());
            for (var k = 0; k < 40; k++)
            {
                game.Step(up: -1f);
                game.Shot(shot, held);
            }

            t.Near("shot, held: looking down goes on where the game's camera was already steep", Apart(was, Way(shot.View())), 40f, 0.5f);
            shot.Fresh();
            Runs(shot, one, two, 5f);
            was = Way(shot.View());
            for (var k = 0; k < 20; k++)
            {
                game.Step(up: -1f);
                game.Shot(shot, held);
            }

            t.Near("shot, held: and in the next animation as well", Apart(was, Way(shot.View())), 20f, 0.5f);
        }

        // Through group pose: its keys to the end and past it, and on from another angle; out of it, where the game puts everything back before it says so, nothing moves.
        foreach (var keeps in new[] { false, true })
        {
            var (shot, held, game) = Begins(theirs);
            var began = held.Watch(true, dt);
            var outside = game.Has.Distance;
            game.Has = keeps ? game.Has with { Distance = 11f, Tilt = 0.1f } : game.Has with { Tilt = 0.1f };
            var straight = Way(shot.View());
            for (var k = 0; k < 90; k++)
            {
                held.Watch(true, dt);
                game.Step();
                game.Shot(shot, held);
                Runs(shot, one, two, dt);
            }

            t.Check($"shot, held: into group pose nothing moves ({Apart(straight, Way(shot.View())):F2} degrees)", began && held is { Posing: true, Settled: true } && Apart(straight, Way(shot.View())) < 0.1f);
            for (var k = 0; k < 80; k++)
            {
                game.Step(right: 1f, tilt: 1f, roll: 0.5f);
                game.Shot(shot, held);
            }

            t.Check($"shot, held: its keys turn the shot as far as that goes, and lean it ({Leans(shot.View()):F0} degrees)", Apart(straight, Way(shot.View())) > 50f && Leans(shot.View()) > 35f);
            shot.Fresh();
            Runs(shot, one, two, 5f);
            var next = Way(shot.View());
            for (var k = 0; k < 10; k++)
            {
                game.Step(right: 1f);
                game.Shot(shot, held);
            }

            t.Near("shot, held: in the next animation they go on the same way", Apart(next with { Y = 0f }, Way(shot.View()) with { Y = 0f }), 10f, 0.2f);

            var (was, far) = (Way(shot.View()), Off(shot));
            if (keeps)
                game.Has = game.Has with { Distance = outside };
            for (var k = 0; k < 90; k++)
            {
                if (k == 5)
                    t.Check("shot, held: group pose is over", held.Watch(false, dt));
                else
                    held.Watch(k < 5, dt);
                game.Step();
                game.Shot(shot, held, keeps && k == 0);
                Runs(shot, one, two, dt);
            }

            t.Check($"shot, held: out of group pose nothing moves either ({Apart(was, Way(shot.View())):F2} degrees, {Off(shot) - far:F3} m)", Apart(was, Way(shot.View())) < 0.1f && MathF.Abs(Off(shot) - far) < 0.01f);
            var back = held.GiveBack(game.Has, false);
            t.Check($"shot, held: and the user's camera is as it was before all that ({back})", back is { } has && has.Distance == theirs.Distance && has.Tilt == theirs.Tilt && has.Right == 0f && !held.Waits);
        }

        // Off in group pose: what they had there is theirs at once, and what they had outside once that is over.
        {
            var (shot, held, game) = Begins(theirs);
            held.Watch(true, dt);
            for (var k = 0; k < 70; k++)
                held.Watch(true, dt);
            var there = new CameraHas(3f, 0.1f, 0.3f, -0.1f, 0.2f, 9f);
            game.Has = there;
            game.Step();
            game.Shot(shot, held);
            game.Step(right: 5f);
            game.Shot(shot, held);
            var back = held.GiveBack(game.Has, false);
            t.Check($"shot, held: off in group pose the user has what they turned there before ({back})", back is { } has && has.Distance == 3f && MathF.Abs(has.Right - 0.3f) < 1e-4f && has.Up == -0.1f && has.Twist == 0.2f && held.Waits);
            t.Check("shot, held: until that is over nothing more", held.GiveLater(there) == null && held.Waits);
            held.Watch(false, dt);
            var later = held.GiveLater(new CameraHas(HeldCamera.Home, HeldCamera.HomeTilt, 0f, 0f, 0f, 9f));
            t.Check($"shot, held: and then what they had outside ({later})", later is { } after && after.Distance == theirs.Distance && after.Tilt == theirs.Tilt && !held.Waits);

            // The key for that put it straight.
            (shot, held, game) = Begins(there, posing: true);
            held.Straight();
            t.Check("shot, held: put straight there, it is straight after as well", held.GiveBack(game.Has, false) is { Right: 0f, Up: 0f, Twist: 0f, Distance: 3f });

            // Moved since by the game or the user: then that stays.
            (shot, held, game) = Begins(theirs);
            held.Watch(true, dt);
            held.GiveBack(game.Has, false);
            held.Watch(false, dt);
            t.Check("shot, held: nothing is put back over what is somewhere else by then", held.GiveLater(new CameraHas(4f, 0.3f, 0f, 0f, 0f, 9f)) == null && !held.Waits);
        }

        // Off again in group pose with the camera as it was held: it is where it was before the shot, there too.
        foreach (var frames in new[] { 90, 20 })
        {
            var (shot, held, game) = Begins(theirs);
            for (var k = 0; k < frames; k++)
            {
                held.Watch(true, dt);
                game.Step();
                game.Shot(shot, held);
            }

            var back = held.GiveBack(game.Has, false);
            t.Check($"shot, held: into group pose with it and off after {frames} frames, the camera is where it was ({back?.Distance:F1} m)", back is { } has && has.Distance == theirs.Distance && has.Tilt == theirs.Tilt && held.Waits);
        }

        // On in group pose and out of that with it: the game puts back how far off the user had it before, which is no zooming, and is theirs again after.
        foreach (var (kept, after) in new[] { (5f, 90), (5f, 20), (12f, 90), (float.NaN, 90), (float.NaN, 20) })
        {
            var (shot, held, game) = Begins(theirs with { Distance = 4f, Right = 0.3f }, posing: true);
            var far = Off(shot);
            for (var k = 0; k < after + 5; k++)
            {
                held.Watch(k < 5, dt);
                if (k == 0 && kept > 0f)
                    game.Has = game.Has with { Distance = kept };
                game.Step();
                game.Shot(shot, held, k == 0 && kept > 0f);
            }

            var back = held.GiveBack(game.Has, false);
            t.Check($"shot, held: on in group pose and out of that with it, the user has their own again, {after} frames after ({back?.Distance:F1} m)", back is { Right: 0f } has && has.Distance == (kept > 0f ? kept : 4f) && has.Tilt == theirs.Tilt);
            t.Near("shot, held: and the shot did not move for that", Off(shot), far, 0.01f);
        }

        Orders(t);

        // The game's first person by its key: it goes back to how far off the user had it.
        {
            var (_, held, game) = Begins(theirs);
            var back = held.GiveBack(game.Has with { Distance = 0f, Tilt = 0.7f, AfterInside = game.Has.Distance }, true);
            t.Check($"shot, held: from inside the head the user comes back to where they were, and looks on where they look ({back})", back is { AfterInside: 18f, Tilt: 0.7f, Distance: 0f });
        }

        // No room to zoom at all, and no sense in what the game says.
        foreach (var (least, most) in new[] { (5f, 5f), (1.5f, 2.5f), (float.NaN, 20f), (20f, 1.5f) })
        {
            var (shot, held, game) = Begins(theirs);
            (game.Least, game.Most) = (1.5f, 20f);
            var has = held.Take(game.Has, least, most, false);
            has = held.Take(has, least, most, false);
            t.Check($"shot, held: also between {least} and {most} m ({has.Distance:F1} m)", float.IsFinite(has.Distance) && has.Distance > 0.1f && float.IsFinite(shot.View().M41));
        }
    }

    /// <summary> On and off, into group pose and out of it, in any order and at any time, with a game that puts its camera elsewhere for group pose and with one that does not: in the end the user's camera is as it was. </summary>
    private static void Orders(T t)
    {
        const float dt = 0.24f;
        var random = new Random(27);
        var (wrong, first, offs) = (0, string.Empty, 0);
        for (var run = 0; run < 20_000; run++)
        {
            var theirs = new CameraHas(1.5f + 18.5f * random.NextSingle(), -1f + 1.5f * random.NextSingle(), 0f, 0f, 0f, 9f);
            var (shot, has, keeps) = (new ShotLook(), theirs, random.Next(2) == 0);
            var held = new HeldCamera(shot);
            var (on, posing, keptNow, keptSeen, kept, told) = (false, false, false, false, 0f, string.Empty);

            // As Interop.ShotCamera goes about it.
            void Frame()
            {
                if (!on && !held.Waits)
                    return;
                held.Watch(posing, dt);
                if (on && held.Settled)
                {
                    var before = keptSeen;
                    keptSeen = keptNow;
                    has = held.Take(has, 1.5f, 20f, before && !keptSeen);
                }
                else if (!on && !held.Posing && held.GiveLater(has) is { } later)
                {
                    has = later;
                }
            }

            void Turn()
            {
                on = !on;
                if (on)
                {
                    keptSeen = false;
                    held.Begin(posing);
                }
                else
                {
                    offs++;
                    held.Watch(posing, 0f);
                    if (held.GiveBack(has, false) is { } back)
                        has = back;
                }
            }

            void Poses(int lag)
            {
                if (!posing)
                {
                    if (keeps)
                        (kept, keptNow, has) = (has.Distance, true, has with { Distance = 11f });
                    posing = true;
                    return;
                }

                if (keeps)
                    (has, keptNow) = (has with { Distance = kept }, false);
                has = has with { Right = 0f, Up = 0f, Twist = 0f };
                for (var k = 0; k < lag; k++)
                    Frame();
                posing = false;
            }

            for (var step = random.Next(2, 9); step > 0; step--)
            {
                if (random.Next(2) == 0)
                {
                    Turn();
                    told += on ? " on" : " off";
                }
                else
                {
                    // The game says so a frame or more after it put its camera back.
                    var lag = random.Next(1, 4);
                    Poses(lag);
                    told += posing ? " in" : $" out({lag})";
                }

                for (var k = random.Next(0, 9); k > 0; k--)
                    Frame();
                Frame();
            }

            if (posing)
                Poses(2);
            Frame();
            if (on)
                Turn();
            Frame();
            if (MathF.Abs(has.Distance - theirs.Distance) < 0.001f && MathF.Abs(has.Tilt - theirs.Tilt) < 0.001f && has is { Right: 0f, Up: 0f, Twist: 0f } && !held.Waits)
                continue;
            wrong++;
            if (first.Length == 0)
                first = $"{(keeps ? "keeps" : "leaves")}:{told}: {theirs.Distance:F2} m became {has.Distance:F2}, {theirs.Tilt:F2} became {has.Tilt:F2}, waits {held.Waits}";
        }

        t.Check($"shot, held: in 20000 orders of on, off, into group pose and out of it, with {offs} times off, the user's camera is as it was after all but {wrong}{(first.Length > 0 ? $" ({first})" : string.Empty)}", wrong == 0 && offs > 20_000);
    }

    /// <summary> A gamepad's stick goes by what the user set for that, and not by what they set for the mouse and the keys. </summary>
    private static void Sticks(T t)
    {
        var (one, two) = (Stands(Vector3.Zero), Stands(new Vector3(0f, 0f, 0.3f)));
        Vector3 Looks(ShotSpeeds speeds, ShotKeys keys)
        {
            var shot = new ShotLook();
            Runs(shot, one, two, 0.5f);
            var before = Way(shot.View());
            for (var k = 0; k < 30; k++)
                shot.Steer(speeds.Turn(keys), speeds.Keys, 1f / 60f, speeds.Pad);
            var after = Way(shot.View());
            return new Vector3(Apart(before with { Y = 0f }, after with { Y = 0f }) * MathF.Sign(Vector3.Dot(after, Vector3.Cross(before, Vector3.UnitY))), (MathF.Asin(after.Y) - MathF.Asin(before.Y)) * 57.29578f, 0f);
        }

        var (stick, key) = (new ShotKeys(0f, 0f, 0f, false, 1f, 1f), new ShotKeys(1f, 1f, 0f, false));
        var plain = ShotSpeeds.Usual;
        var (byStick, byKey) = (Looks(plain, stick), Looks(plain, key));
        t.Check($"shot, stick: as fast round as the keys, and half as fast up ({byStick.X:F1} and {byStick.Y:F1} degrees, the keys {byKey.X:F1} and {byKey.Y:F1})", MathF.Abs(byStick.X - byKey.X) < 0.5f && MathF.Abs(byStick.Y * 2f - byKey.Y) < 0.5f && byStick.Y > 5f);
        var mouse = plain with { Sideways = true, Upright = true };
        t.Check("shot, stick: the other way round for the mouse is not so for the stick", Looks(mouse, stick) is { X: > 5f, Y: > 5f } && Looks(mouse, key) is { X: < -5f, Y: < -5f });
        var pad = plain with { PadSideways = true, PadUpright = true, Pad = 1f };
        var faster = Looks(pad, stick);
        t.Check($"shot, stick: and the other way round for the stick is so for that alone, as fast as it is set ({faster.X:F1} and {faster.Y:F1} degrees)", faster.X < byStick.X * -1.5f && faster.Y < byStick.Y * -1.5f && Looks(pad, key) is { X: > 5f, Y: > 5f });
    }

    private static void Costs(T t)
    {
        var (one, two) = (Stands(Vector3.Zero), Stands(new Vector3(0f, 0f, 0.3f)));
        var shot = new ShotLook { Drifts = true };
        Runs(shot, one, two, 5f);
        var (bytes, began) = (GC.GetAllocatedBytesForCurrentThread(), System.Diagnostics.Stopwatch.GetTimestamp());
        for (var k = 0; k < 2000; k++)
        {
            shot.Turned(0f, 0f);
            shot.Steer(default, 0.5f, 1f / 60f);
            shot.Follow(new ShotSight(one, two, ShotLook.Meets(one, two), Vector3.Zero), 1f / 60f);
            shot.View();
            shot.View();
        }

        var (each, left) = (System.Diagnostics.Stopwatch.GetElapsedTime(began).TotalMicroseconds / 2000, (GC.GetAllocatedBytesForCurrentThread() - bytes) / 2000);
        t.Check($"shot: a frame costs {each:F0} us and leaves {left} bytes", left == 0 && each < 400);
    }

    private static void Until(T t)
    {
        var until = new ShotUntil();
        until.Begin();
        t.Check("shot, until: where nothing plays it is not for this to say", !until.Over(false, false, 1_000) && !until.Over(false, false, 90_000) && !until.Animated);
        until.Begin();
        t.Check("shot, until: while an animation plays it stays", !until.Over(true, false, 1_000) && !until.Over(true, false, 60_000));
        t.Check("shot, until: from one animation to the next too", !until.Over(false, false, 60_900) && !until.Over(true, false, 61_000));
        t.Check("shot, until: however long the next one takes to open", !until.Over(false, true, 61_100) && !until.Over(false, true, 75_000) && !until.Over(false, false, 75_900) && !until.Over(true, false, 76_000));
        t.Check("shot, until: a moment after the last one it is over", !until.Over(false, false, 77_000) && until.Over(false, false, 77_300));
        until.Begin();
        t.Check("shot, until: one that was clicked and never began was none", !until.Over(false, true, 1_000) && !until.Over(false, false, 9_000) && !until.Animated);
    }
}
