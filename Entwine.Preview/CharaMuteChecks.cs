using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using Entwine.Bones;
using Entwine.Deform;
using Entwine.Interop;
using Entwine.Pairs;
using Entwine.Tests;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;

namespace Entwine.Preview;

/// <summary> Interop.CharaMute without the game: the real class, alone and in the whole plugin's frame, on made-up characters. What the game asks a character before it plays a sound of it is
/// written here after the game's own code (ffxiv_dx11.exe of 2026.11.25, +90B3F0 and +90FD50). </summary>
internal static unsafe class CharaMuteChecks
{
    private const byte None = 7, NoPlay = 5, Bypass = 6, Usual = 2, Anew = 0x40, Others = 0x15;
    private const float Dt = 1f / 60f;

    /// <summary> How the game's look at a character's own answer begins, byte for byte; the places in the character are filled in. </summary>
    private static readonly byte[] GamesLook =
    [
        0x40, 0x53, 0x48, 0x83, 0xEC, 0x20, 0x0F, 0xB6, 0x81, 0, 0, 0, 0, 0x48, 0x8B, 0xD9, 0x3C, 0x07, 0x72, 0x5B, 0xF6, 0x81, 0, 0, 0, 0, 0x40, 0x74, 0x4B, 0xE8, 0x5E, 0, 0, 0,
    ];

    private static int passed, failed;
    private static readonly List<string> Log = new();
    private static readonly List<nint> Blocks = new();

    private static void Check(string name, bool ok)
    {
        (passed, failed) = ok ? (passed + 1, failed) : (passed, failed + 1);
        if (!ok)
            Console.WriteLine($"FAIL  animation sounds: {name}");
    }

    private static void Hear(string line)
    {
        lock (Log)
            Log.Add(line);
    }

    private static int Said(string part)
    {
        lock (Log)
            return Log.FindAll(line => line.Contains(part, StringComparison.Ordinal)).Count;
    }

    /// <summary> Returns how many of the checks failed. </summary>
    public static int Run()
    {
        (passed, failed) = (0, 0);
        AnimWorld.Services();
        FileLog.Heard += Hear;
        try
        {
            Installed();
            NotFound();
            Silent();
            NotTheirs();
            ComeAndGo();
            OtherThread();
            WholePlugin();
            Costs();
        }
        finally
        {
            FileLog.Heard -= Hear;
            AnimWorld.FreeAll();
            foreach (var block in Blocks)
                NativeMemory.Free((void*)block);
            Blocks.Clear();
            Log.Clear();
        }

        Console.WriteLine($"animation sounds, the real writer on made-up memory: {passed} passed, {failed} failed");
        return failed;
    }

    // ---- the game's side ----

    /// <summary> Where a character's own answer is: right after the one FFXIVClientStructs calls the override. The usual ones lie before it, the mark after it. </summary>
    private static byte* AnswerOf(Character* who) => (byte*)&who->SoundVolumeCategoryOverride + 1;

    private static byte First(Character* who)
    {
        var at = AnswerOf(who);
        var own = Volatile.Read(ref *at);
        if (own < None)
            return own;

        if ((at[1] & Anew) != 0)
        {
            at[1] &= unchecked((byte)~Anew);
            at[-2] = at[-1] = Usual;
        }

        return at[-2];
    }

    private static byte Second(Character* who)
    {
        First(who);
        return AnswerOf(who)[-1];
    }

    internal static bool Quiet(Character* who) => First(who) == NoPlay && Second(who) == NoPlay;

    /// <summary> As the game would have it without Entwine: no answer of its own, the usual one to both questions, and the other marks beside it as they were. </summary>
    internal static bool AsItWas(Character* who) => First(who) == Usual && Second(who) == Usual && *AnswerOf(who) == None && AnswerOf(who)[1] == Others;

    /// <summary> What the game does as it makes a character, also in a place that was used before. </summary>
    internal static Character* Born(Character* who)
    {
        var at = AnswerOf(who);
        (at[-2], at[-1], at[0], at[1]) = (0, 0, None, Anew | Others);
        return who;
    }

    private static Character* Somebody(ushort index, uint entity, ObjectKind kind = ObjectKind.Pc) => Born(AnimWorld.NewCharacter(index, entity, kind: kind));

    /// <summary> A game in which that look is as said, or in none of its places; the signature is really looked for in it. </summary>
    private static void Game(int answer, int mark, bool there = true, bool throws = false)
    {
        var code = (byte*)NativeMemory.AllocZeroed(256);
        Blocks.Add((nint)code);
        if (there)
        {
            GamesLook.CopyTo(new Span<byte>(code + 40, GamesLook.Length));
            (*(int*)(code + 49), *(int*)(code + 62)) = (answer, mark);
        }

        typeof(Plugin).GetProperty("SigScanner", BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, Stand.Make<ISigScanner>((method, args) =>
        {
            if (method.Name != nameof(ISigScanner.TryScanText))
                return null;
            if (throws)
                throw new NullReferenceException("as in the build of 25 December");

            var hits = Find(new ReadOnlySpan<byte>(code, 256), (string)args![0]!);
            args[1] = hits.Count > 0 ? (nint)code + hits[0] : nint.Zero;
            return hits.Count > 0;
        }));
    }

    internal static void KnownGame()
    {
        var there = Place;
        Game(there, there + 1);
    }

    private static int Place
    {
        get
        {
            var who = (Character*)NativeMemory.AllocZeroed((nuint)sizeof(Character));
            Blocks.Add((nint)who);
            return (int)(AnswerOf(who) - (byte*)who);
        }
    }

    private static List<int> Find(ReadOnlySpan<byte> code, string signature)
    {
        var wanted = Array.ConvertAll(signature.Split(' '), part => part == "??" ? -1 : Convert.ToInt32(part, 16));
        var hits = new List<int>();
        for (var from = 0; from + wanted.Length <= code.Length;)
        {
            var next = code[from..^(wanted.Length - 1)].IndexOf((byte)wanted[0]);
            if (next < 0)
                break;

            from += next;
            var same = true;
            for (var i = 1; same && i < wanted.Length; i++)
                same = wanted[i] < 0 || code[from + i] == wanted[i];
            if (same)
                hits.Add(from);
            from++;
        }

        return hits;
    }

    // ---- Entwine's side ----

    private static void Frame(CharaMute mute, params (nint Who, bool Wanted)[] who)
    {
        mute.Begin();
        foreach (var (one, wanted) in who)
            mute.Step((GameObject*)one, wanted, Dt);
        mute.End();
    }

    /// <summary> The place is looked for on another thread: frames go by until it is there. </summary>
    private static CharaMute Ready(params (nint Who, bool Wanted)[] who)
    {
        var mute = new CharaMute();
        var lines = Said("animation sounds:");
        for (var i = 0; i < 2000 && Said("animation sounds:") == lines; i++)
        {
            Frame(mute, who);
            Thread.Sleep(1);
        }

        Frame(mute, who);
        return mute;
    }

    /// <summary> The game on this computer, read only: the signature is in it once, and what it says is where Dalamud's library has a character's sounds. </summary>
    private static void Installed()
    {
        var exe = GameInstall.SqPack is { } sqpack ? Path.Combine(Path.GetDirectoryName(sqpack)!, "ffxiv_dx11.exe") : null;
        if (exe == null || !File.Exists(exe))
        {
            Console.WriteLine("note  animation sounds: the game is not on this computer, so its own code is not looked at");
            return;
        }

        var code = File.ReadAllBytes(exe);
        var hits = Find(code, (string)typeof(CharaMute).GetField("Look", BindingFlags.NonPublic | BindingFlags.Static)!.GetRawConstantValue()!);
        var (answer, mark) = hits.Count > 0 ? (BitConverter.ToInt32(code, hits[0] + 3), BitConverter.ToInt32(code, hits[0] + 16)) : (0, 0);
        Check($"the installed game has its look at a character's own answer in one place ({hits.Count}), and there the answer is at 0x{answer:X} and the mark at 0x{mark:X}, where Dalamud's library has them (0x{Place:X})",
            hits.Count == 1 && answer == Place && mark == answer + 1);
    }

    private static void NotFound()
    {
        AnimWorld.NewTable();
        void Try(string what)
        {
            var own = Somebody(0, 1);
            var lines = Said("so they are not muted");
            var mute = Ready(((nint)own, true));
            for (var i = 0; i < 5; i++)
                Frame(mute, ((nint)own, true));
            mute.ReleaseAll();
            Check($"{what}: nobody is touched, and the log says so once ({Said("so they are not muted") - lines})", AsItWas(own) && Said("so they are not muted") == lines + 1);
        }

        var there = Place;
        Game(there, there + 1, there: false);
        Try("a patched game without that look");
        Game(there, there + 1, throws: true);
        Try("the search fails");
        Check("the search fails: the log says that, not that the game was patched", Said("the search failed (NullReferenceException") == 1);
        Game(there, there + 5);
        Try("a patched game with the mark somewhere else");
        Game(there + 8, there + 9);
        Try("a patched game, and a library that has the sounds elsewhere");
    }

    private static void Silent()
    {
        AnimWorld.NewTable();
        KnownGame();
        var own = Somebody(0, 1);
        var at = (nint)own;
        var mute = Ready((at, true));
        Check($"standing still it is silent, to both questions of the game ({First(own)}, {Second(own)})", Quiet(own));
        AnswerOf(own)[1] |= Anew;
        Check("the game wants its answer worked out anew meanwhile: still silent", Quiet(own));
        Frame(mute, (at, false));
        Check("not wanted any more: heard as before from that frame on", AsItWas(own));

        Frame(mute, (at, true));
        var again = Quiet(own);
        own->GameObject.Position = own->GameObject.Position with { X = 2.4f * Dt };
        Frame(mute, (at, true));
        var walks = AsItWas(own);
        Frame(mute, (at, true));
        Check($"wanted again it is silent ({again}), as it sets off it is heard in that very frame ({walks}), and once it stands it is silent", again && walks && Quiet(own));
        InFight(own, true);
        Frame(mute, (at, true));
        var fight = AsItWas(own);
        InFight(own, false);
        Frame(mute, (at, true));
        Check($"in a fight it is heard ({fight}), after it it is silent", fight && Quiet(own));
        Frame(mute);
        Check("out of the scene: heard", AsItWas(own));
        Frame(mute, (at, true));
        Frame(mute, (at, true));
        var before = Quiet(own);
        mute.ReleaseAll();
        mute.ReleaseAll();
        Check("everything released: heard, and a second time does nothing", before && AsItWas(own));
    }

    private static void InFight(Character* who, bool fights) => who->InCombat = fights;

    /// <summary> What is not Entwine's to change. </summary>
    private static void NotTheirs()
    {
        AnimWorld.NewTable();
        KnownGame();
        var own = Somebody(0, 1);
        var scene = Somebody(1, 2);
        var other = Somebody(2, 3);
        *AnswerOf(scene) = Bypass;
        var mute = Ready(((nint)own, true), ((nint)scene, true), ((nint)other, false));
        Check("the game's own answer for a character stays, and one that is not asked for is not touched", Quiet(own) && *AnswerOf(scene) == Bypass && AsItWas(other));
        *AnswerOf(own) = Bypass;
        Frame(mute, ((nint)own, true));
        var stays = *AnswerOf(own) == Bypass;
        mute.ReleaseAll();
        Check("the game gives one that is silent an answer of its own: that stays, then and when all are let go", stays && *AnswerOf(own) == Bypass && *AnswerOf(scene) == Bypass);

        var thing = AnimWorld.NewThing(9);
        mute = Ready(((nint)other, true), ((nint)thing, true));
        Frame(mute, ((nint)thing, true));
        Check("something that is no character is left alone", AsItWas(other));
    }

    /// <summary> Characters that go, move in the table, or make room for somebody else in the same place. </summary>
    private static void ComeAndGo()
    {
        AnimWorld.NewTable();
        KnownGame();
        var own = Somebody(0, 0x1000_0001);
        var at = (nint)own;
        var row = AnimWorld.Table->Objects.IndexSorted;
        var mute = Ready((at, true));

        row[0] = (GameObject*)null;
        row[240] = &own->GameObject;
        Frame(mute);
        Check("moved to another row of the game's table: heard again", AsItWas(own));

        Frame(mute, (at, true));
        Frame(mute, (at, true));
        var before = Quiet(own);
        row[240] = (GameObject*)null;
        Frame(mute);
        Check("gone from the game's table: its memory is not written any more", before && *AnswerOf(own) == NoPlay);

        Born(own);
        own->GameObject.EntityId = 0x1000_0002;
        row[0] = &own->GameObject;
        Frame(mute, (at, false));
        var fresh = AsItWas(own);
        Frame(mute, (at, true));
        var silent = Quiet(own);
        Frame(mute, (at, false));
        Check($"somebody new in the same place begins heard ({fresh}), can be silent ({silent}) and is heard again after", fresh && silent && AsItWas(own));

        Frame(mute, (at, true));
        before = Quiet(own);
        Born(own);
        Frame(mute, (at, true));
        silent = Quiet(own);
        mute.ReleaseAll();
        Check($"made anew in the same place between two frames ({before}): silent again ({silent}), and heard after", before && silent && AsItWas(own));

        Frame(mute, (at, true));
        Frame(mute, (at, true));
        before = Quiet(own);
        own->GameObject.EntityId = 0x1000_0003;
        for (var i = 0; i < 3; i++)
            Frame(mute, (at, true));
        mute.ReleaseAll();
        Check("the game gives it another id while it is silent: it is not left silent for good", before && AsItWas(own));

        Born(own);
        Frame(mute, (at, true));
        Frame(mute, (at, true));
        before = Quiet(own);
        own->GameObject.ObjectKind = ObjectKind.EventObj;
        var (was, mark) = (*AnswerOf(own), AnswerOf(own)[1]);
        Frame(mute);
        Check("something that is no character in its place, with the same id: nothing is written where a character would have its sounds", before && *AnswerOf(own) == was && AnswerOf(own)[1] == mark);
    }

    /// <summary> The byte beside the answer holds other marks of the game, which its timelines' own thread may write at any moment: they are not Entwine's to write. </summary>
    private static void OtherThread()
    {
        AnimWorld.NewTable();
        KnownGame();
        var own = Somebody(0, 1);
        var at = (nint)own;
        First(own);
        var before = AnswerOf(own)[1];
        var mute = Ready((at, true));
        Frame(mute, (at, false));
        Check("heard again, the marks beside the answer are as they were: only what Entwine wrote goes back", AnswerOf(own)[1] == before && AsItWas(own));

        var (stop, lost, asked, odd) = (false, 0, 0, 0);
        var thread = new Thread(() =>
        {
            const byte Other = 0x08;
            var marks = AnswerOf((Character*)at) + 1;
            while (!Volatile.Read(ref stop))
            {
                *marks |= Other;
                Thread.SpinWait(1);
                if ((Volatile.Read(ref *marks) & Other) == 0)
                    lost++;
                *marks &= unchecked((byte)~Other);
                asked++;
                if (First((Character*)at) is not (Usual or NoPlay) || Second((Character*)at) is not (Usual or NoPlay))
                    odd++;
            }
        });
        thread.Start();
        var (watch, frames) = (Stopwatch.StartNew(), 0);
        while (watch.ElapsedMilliseconds < 1500)
            Frame(mute, (at, frames++ % 2 == 0));
        Volatile.Write(ref stop, true);
        thread.Join();
        mute.ReleaseAll();
        Check($"the game asks and sets marks of its own on another thread, {asked} times against {frames} frames: none of them lost ({lost}), no answer that is neither ({odd}), and heard in the end", lost == 0 && odd == 0 && AsItWas(own));
    }

    // ---- in the whole plugin ----

    private static void WholePlugin()
    {
        KnownGame();
        FriendGame? g = null;
        Character* me = null;
        var plays = true;
        var config = new Configuration();

        void Begins()
        {
            g?.Dispose();
            g = new FriendGame(FakeCharacter.WithSockets(System.Numerics.Vector3.Zero, 0f));
            KnownGame();
            config = g.Game.Config;
            config.AnimSounds = false;

            // An animation of the tab plays on the user, as long as nobody says otherwise.
            var own = g;
            (plays, own.Between) = (true, () => own.Me.Member.Runtime.Animated = plays);
            me = Born((Character*)AnimWorld.Table->Objects.IndexSorted[0].Value);
            for (var i = 0; i < 500 && !Quiet(me); i++)
            {
                g.Frame();
                Thread.Sleep(1);
            }
        }

        void Ends(string what, Action does, Action? back = null)
        {
            Begins();
            var before = Quiet(me);
            does();
            g!.Frame();
            var heard = AsItWas(me);
            var again = true;
            if (back != null)
            {
                back();
                g.Run(0.1f);
                again = Quiet(me);
            }

            Check($"whole plugin, {what}: silent before ({before}), heard from that frame on ({heard}){(back != null ? $", and silent once it is over ({again})" : string.Empty)}", before && heard && again);
        }

        try
        {
            Begins();
            var fresh = new Configuration();
            config.AnimSounds = true;
            g!.Run(0.1f);
            Check("whole plugin: the sounds of an animation are off as it comes, its effects too, and pairs see what one plays alone; with them on nobody is silent",
                fresh is { AnimSounds: false, AnimEffects: false, PairsSeeSolo: true } && AsItWas(me));

            Ends("the animation of the tab is over, and whatever the game plays is heard", () =>
            {
                plays = false;
                g!.Frame();
            }, () => plays = true);
            Ends("the switch goes off", () => config.AnimSounds = true, () => config.AnimSounds = false);
            Ends("Entwine goes off", () => config.Enabled = false, () => config.Enabled = true);
            config.AdultContent = false;
            g!.Run(0.1f);
            Check("animation sounds: whole plugin, it is no switch for adults only: with adult content off he is as silent", Quiet(me));
            config.AdultContent = true;
            Ends("a cutscene, in which the game gives its copy of a character the answer it has", () => g!.Game.Conditions.Add(ConditionFlag.OccupiedInCutSceneEvent), () => g!.Game.Conditions.Clear());
            Ends("not drawn any more", () => g!.Undrawn = true, () => g!.Undrawn = false);

            Whose(Begins, () => g!);
            GroupPose(Begins, () => g!);

            Begins();
            var before = Quiet(me);
            g!.Game.Deformer.ReleaseAll();
            Check("whole plugin, unloading: everybody is heard", before && AsItWas(me));

            // No editor where one has to be: the frame fails, and so does putting the bones back.
            Begins();
            before = Quiet(me);
            FriendGame.Get<Dictionary<int, PoseEditor>>(g!.Game.Deformer, "editors")[77] = null!;
            g.Frame();
            Check($"whole plugin, an error that also keeps the bones from going back ({g.Game.Deformer.Fault}): everybody is heard", before && g.Game.Deformer.Fault != null && AsItWas(me));

            // The hook gave up: no frame comes any more, only the game's updates.
            Begins();
            before = Quiet(me);
            typeof(RenderHook).GetProperty(nameof(RenderHook.Failure))!.SetValue(g!.Game.Plugin.RenderHook, "made up");
            FriendGame.Set(g.Game.Deformer, "lastMaintain", 0L);
            g.Game.Deformer.Maintain();
            Check("whole plugin, the render hook gave up: everybody is heard from the game's next updates on", before && AsItWas(me));
        }
        finally
        {
            g?.Dispose();
        }
    }

    /// <summary> Somebody else in the scene beside the user: silent only while an animation of the tab plays on them, whoever they are to the user, and heard again as soon as that is over. </summary>
    private static void Whose(Action begins, Func<FriendGame> game)
    {
        begins();
        var g = game();
        var body = g.Game.Add("Somebody Else", FakeCharacter.WithSockets(new System.Numerics.Vector3(0f, 0f, 2f), 0f), SetupSource.None);
        g.Game.Seat(body, 5, 1);
        var own = (GameObject*)AnimWorld.Table->Objects.IndexSorted[0].Value;
        var them = Somebody(5, 0x1000_0005);
        var drawn = (Human*)NativeMemory.AllocZeroed((nuint)sizeof(Human));
        Blocks.Add((nint)drawn);
        (*(nint*)them, *(nint*)drawn) = (*(nint*)own, *(nint*)own->DrawObject);
        ((CharacterBase*)drawn)->Skeleton = body.Character.Skel;
        drawn->RaceSexId = 801;
        them->GameObject.DrawObject = (DrawObject*)drawn;
        var at = (nint)them;
        bool Silent() => Quiet((Character*)at);

        // An animation of the tab is laid anew in every frame.
        var (played, before) = (false, g.Between);
        g.Between = () =>
        {
            before?.Invoke();
            body.Member.Runtime.Animated = played;
        };
        bool Heard()
        {
            g.Run(0.05f);
            return AsItWas((Character*)at);
        }

        bool While(Action does, Action undo)
        {
            does();
            g.Run(0.05f);
            var silent = Silent();
            undo();
            return silent && Heard();
        }

        var member = body.Member;
        var alone = Heard() && member.Present;
        member.InParty = true;
        var party = Heard();
        member.InParty = false;
        Check($"whole plugin, somebody else in the scene is heard ({alone}), in the party too ({party})", alone && party && Quiet((Character*)own));
        Check("whole plugin, somebody an animation of the tab plays on is silent as long as it does", While(() => played = true, () => played = false));
        member.Source = SetupSource.Pair;
        var pair = Heard();
        Check($"whole plugin, a pair in an animation or emote of the game's own is heard ({pair}), and silent in one of the tab", pair && While(() => played = true, () => played = false));
        (member.Source, member.FromCompanion) = (SetupSource.None, true);
        var companion = Heard();
        Check($"whole plugin, and so is a companion ({companion})", companion && While(() => played = true, () => played = false));
        member.FromCompanion = false;

        g.Run(0.05f);
        member.Runtime.Sockets.Add(new SocketState(member.Runtime, PartTemplates.NewSocket(PartTemplates.Mouth)) { Occupant = new PlugState(g.Me.Member.Runtime, new PlugSetup()) });
        g.Frame();
        Check("whole plugin, somebody something is in is heard, with no animation of the tab", !Silent());
        body.Character.Dispose();
    }

    /// <summary> Group pose with somebody who was in the scene before: the game makes a copy of the character, which has the answer that one had then as its own (ffxiv_dx11.exe, +17C1112).
    /// Entwine works on that copy, and the switch has to go for it too. </summary>
    private static void GroupPose(Action begins, Func<FriendGame> game)
    {
        foreach (var silentBefore in new[] { true, false })
        {
            begins();
            var g = game();
            var own = (Character*)AnimWorld.Table->Objects.IndexSorted[0].Value;
            if (!silentBefore)
            {
                g.Game.Config.AnimSounds = true;
                g.Run(0.05f);
            }

            using var body = FakeCharacter.WithSockets(new System.Numerics.Vector3(0f, 0f, 2f), 0f);
            var copy = Somebody(201, 0xE000_0000);
            var drawn = (Human*)NativeMemory.AllocZeroed((nuint)sizeof(Human));
            Blocks.Add((nint)drawn);
            (*(nint*)copy, *(nint*)drawn) = (*(nint*)own, *(nint*)own->GameObject.DrawObject);
            ((CharacterBase*)drawn)->Skeleton = body.Skel;
            drawn->RaceSexId = 801;
            copy->GameObject.DrawObject = (DrawObject*)drawn;
            foreach (var one in new[] { (nint)own, (nint)copy })
                "Aria Vale"u8.CopyTo(((GameObject*)one)->Name);
            var given = First(own);
            *AnswerOf(copy) = given;
            var outside = g.Me.Member.Runtime.Posed;
            g.Game.GPosing = true;
            bool Now(bool on)
            {
                g.Game.Config.AnimSounds = !on;
                g.Run(0.05f);
                return on ? Quiet(copy) : silentBefore ? AsItWas(copy) : *AnswerOf(copy) == given && First(copy) == given && AnswerOf(copy)[1] == (Anew | Others);
            }

            var steps = silentBefore ? new[] { true, false, true, false } : new[] { false, true, false };
            var right = steps.Select(Now).ToArray();
            Check($"whole plugin, group pose, begun {(silentBefore ? "silent" : "heard")}: the copy there is silent with the switch on and heard with it off ({string.Join(", ", steps.Zip(right, (on, ok) => $"{(on ? "on" : "off")} {(ok ? "right" : "WRONG")}"))}), and who it is of is as before",
                right.All(ok => ok) && AsItWas(own));
            Check($"whole plugin, group pose: the user is told as in group pose there ({g.Me.Member.Runtime.Posed}), though the scene keeps the place from outside it ({g.Me.Member.Slot.ObjectIndex}), and not outside it ({outside})", g.Me.Member.Runtime.Posed && !outside);

            Now(true);
            var before = Quiet(copy);
            AnimWorld.Table->Objects.IndexSorted[201] = (GameObject*)null;
            g.Game.GPosing = false;
            g.Run(0.05f);
            Check($"whole plugin, group pose is over ({before}): its copy is not written any more, and the user's own is silent", before && *AnswerOf(copy) == NoPlay && Quiet(own) && !g.Me.Member.Runtime.Posed);
            g.Game.Config.AnimSounds = true;
            g.Run(0.05f);
        }
    }

    /// <summary> What it takes of a frame with as many as a scene holds: told, and only something out of all proportion fails. </summary>
    private static void Costs()
    {
        AnimWorld.NewTable();
        KnownGame();
        var who = new (nint, bool)[16];
        for (var i = 0; i < who.Length; i++)
            who[i] = ((nint)Somebody((ushort)i, (uint)i + 1), true);
        var mute = Ready(who);
        const int Frames = 20000;
        var bytes = GC.GetAllocatedBytesForCurrentThread();
        var began = Stopwatch.GetTimestamp();
        for (var i = 0; i < Frames; i++)
            Frame(mute, who);
        var micros = Stopwatch.GetElapsedTime(began).TotalMicroseconds / Frames;
        bytes = (GC.GetAllocatedBytesForCurrentThread() - bytes) / Frames;
        Console.WriteLine($"note  animation sounds: {who.Length} characters take {micros:F2} us and {bytes} bytes a frame");
        Check($"a frame with {who.Length} characters takes next to nothing ({micros:F1} us, {bytes} bytes)", micros < 100 && bytes == 0);
    }
}
