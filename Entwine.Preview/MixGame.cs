using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Plugin.Services;
using Entwine.Anims;
using Entwine.Companions;
using Entwine.Cum;
using Entwine.Deform;
using Entwine.Pairing;
using Entwine.Pairs;
using Entwine.Tests;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;
using CharacterModes = FFXIVClientStructs.FFXIV.Client.Game.Character.CharacterModes;
using Character = FFXIVClientStructs.FFXIV.Client.Game.Character.Character;
using ObjectType = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.ObjectType;

namespace Entwine.Preview;

/// <summary> How somebody looks to the made-up game: a character with its bones, and how the game itself has them stand at a moment. </summary>
internal sealed record MixLook(Func<FakeCharacter> Make, Action<FakeCharacter, float> Stand, ushort Race, float Size, Func<CharacterSetup>? Setup = null);

/// <summary> The whole plugin as the game runs it, with everything it has at once: the user, a companion and a pair as characters in made-up memory, the render hook's own code over them from its
/// start to its end, the Animations tab on mods on the disk, the floating friend on a made-up game, the companion service's own steps that put a companion somewhere, group pose with its copies,
/// another plugin that plays an animation, and the pair's own screen for the line-up. </summary>
internal sealed unsafe class MixGame : IDisposable
{
    private const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static;
    public const string Aria = "Aria Vale", Lina = "Lina Faye", Mira = "Mira Sol";

    /// <summary> Somebody as the game has them: the character, its copy in group pose, and what the game says of both. </summary>
    public sealed class One
    {
        public required string Name;
        public required MixLook Look;
        public required FakeCharacter Fake;
        public required int Index;
        public GameObject* Actor;
        public Human* Drawn;
        public Vector3 Place;
        public float Facing, Up;
        public bool Small, Undrawn, Here = true;
        public ulong Id => (ulong)(1000 + Index);

        /// <summary> A posing tool holds the pose: the game builds none, and what was in memory stays. </summary>
        public bool Posed;

        /// <summary> How far from their place they are drawn, as who sits on a chair is; and the size of what is for adults on this body, with what an animation of the game makes of it while one plays. </summary>
        public Vector3 Seat;
        public float Own = 1f, Shrinks = 1f;
        public bool Loops;
    }

    public readonly FakeGame Game = new();
    public readonly OrbiterService Friend;
    public readonly AnimService Anims;
    public readonly FakeStandInWorld Things = new() { FirstIndex = 300 };
    public readonly Dictionary<string, One> People = new();
    public readonly List<string> Log = new();

    /// <summary> The line-up as the pair's own screen has it, and how many frames it was asked in. </summary>
    public readonly LineUpState Theirs = new();
    private int told;

    /// <summary> What the game does between its update and its drawing: a body may change in there. </summary>
    public Action? Between;

    /// <summary> The Animations tab is open: it reads its list in every frame. </summary>
    public bool TabOpen = true;

    /// <summary> Another plugin plays an animation on these, asked for again in every frame. </summary>
    public string[] HeldBy = [];
    public bool HeldFollows;

    /// <summary> A hold with the mouse that goes on for so many frames more, and the number of the last thing asked of a hand. </summary>
    public (SceneMember Who, bool Right, int Serial, int Frames)? Holds;
    public int Serial;

    /// <summary> A part of the engine may fail in this run. </summary>
    public bool Fails;

    /// <summary> Where the companion walks to by itself; null while it stays. </summary>
    public Vector3? LinaGoes;

    /// <summary> The pair can be asked for an animation and asks for one, through a made-up seam (<see cref="WithAPair"/>); null where a run is not about that. </summary>
    public MadeUpPairs? Pair;
    public const string MiraIs = "mira";

    private readonly OrbiterBody body;
    private readonly System.Threading.ManualResetEventSlim over = new();
    private readonly List<nint> blocks = new();
    private readonly MethodInfo hook = typeof(Plugin).GetMethod("OnAfterPoseEdits", Any)!;
    private readonly Type summonedKind = typeof(CompanionService).GetNestedType("Summoned", BindingFlags.NonPublic)!;
    private readonly nint[] calls = new nint[2];
    private object? summoned;
    private long micros = 2_000_000;
    private double ms = 1_000_000;
    private int linaIn = -1, opens;
    private readonly Random lot = new(5);
    private bool gpose;

    public float Time { get; private set; }
    public Steering? LinaSteer => summoned != null ? (Steering)summonedKind.GetField("Steer")!.GetValue(summoned)! : null;
    public WithYou? LinaWith => summoned != null ? (WithYou)summonedKind.GetField("With")!.GetValue(summoned)! : null;

    public MixGame(MixLook aria, MixLook lina, MixLook mira, Func<string?> mods, string kept, Func<int, ClipBody?> bones)
    {
        FileLog.Heard += Hear;
        AnimWorld.NewTable();
        Control.Addresses.Instance.Value = Block(sizeof(Control));
        for (var kind = 0; kind < 2; kind++)
        {
            var table = (nint*)Block(sizeof(nint) * 200);
            for (var k = 0; k < 200; k++)
                table[k] = (nint)(delegate* unmanaged<nint, nint>)&Nothing;
            if (kind == 0)
                table[1] = (nint)(delegate* unmanaged<nint, GameObjectId>)&IdOf;
            else
                (table[2], table[50]) = ((nint)(delegate* unmanaged<nint, ObjectType>)&DrawnAs, (nint)(delegate* unmanaged<nint, CharacterBase.ModelType>)&ModelOf);
            calls[kind] = (nint)table;
        }

        Game.LogIn(Aria);
        var config = Game.Config;
        (config.Enabled, config.AdultContent, config.IntimateMode, config.CumEnabled, config.PairingEnabled) = (true, true, true, true, true);
        config.Companions = [new CompanionConfig { Name = Lina }];
        config.Orbiter = new OrbiterConfig { Model = "heart", Goes = OrbiterPlace.Round };
        Game.Companions.Pretend = new Dictionary<string, CompanionView>();

        // Everything goes by what lies in memory, as in the game.
        (Game.Deformer.SkeletonSource, Game.Deformer.PlaceSource, Game.Deformer.OwnSource) = (null, null, null);
        Give("ObjectTable", Stand.Make<IObjectTable>((method, args) => method.Name switch
        {
            "get_LocalPlayer" => People.TryGetValue(Aria, out var me) && me.Here ? Player() : null,
            _ => null,
        }));

        Comes(Aria, aria, 0, Vector3.Zero, 0.3f);
        Comes(Mira, mira, 7, new Vector3(1.6f, 0f, 0.8f), -1.9f);
        Game.Deformer.Pairs.Set(7, ShareCode.EncodeForPairs(Setup(Mira, mira)), Environment.TickCount64, out _);
        Game.Deformer.Pairs.Settle(index => index == 7 ? (People[Mira].Id, Mira) : null, Environment.TickCount64);
        Setup(Aria, aria);
        Setup(Lina, lina);
        Game.Deformer.Add(ObjectOf(People[Aria]), Origin.Own);
        Game.Deformer.Add(ObjectOf(People[Mira]), Origin.Pairs);

        // The friend's own side of the game, made up: its place in the object table, Penumbra, and files that are there at once.
        Friend = Game.Orbiter;
        body = new OrbiterBody(Things, new FakePenumbra { World = Things }, new OrbiterFiles(Path.GetTempPath(), _ =>
        {
            over.Wait();
            return null;
        }), new StandInTurns(), Game.Deformer.Gate, _ => { });
        FriendGame.Set(Friend, "body", body);
        Things.OurModel = () => OrbiterFiles.ModelName(FriendGame.Get<OrbiterModel>(body, "model"));

        Game.Plugin.Intimate.Clock = () => micros;
        Anims = new AnimService(Game.Plugin, kept) { ModsFolder = mods, PretendBody = bones, Time = () => (long)ms };
        Game.Animations = Anims;
        FriendGame.Set(Game.Plugin, "mainWindow", new Windows.MainWindow(Game.Plugin));
        linaLook = lina;
        LinaComes(new Vector3(-0.7f, 0f, 0.9f), 2.2f);
    }

    private readonly MixLook linaLook;

    /// <summary> From now on the pair plays animations with the user, everybody has a size of their own, and the game asks each character how its sounds count. </summary>
    public void WithAPair()
    {
        Pair = new MadeUpPairs(() => (long)ms);
        Pair.Seen.Add(new AnimPal(MiraIs, Mira, People[Mira].Index, People[Mira].Id));
        Anims.Pairs = Pair;
        CharaMuteChecks.KnownGame();
        (People[Aria].Own, People[Lina].Own, People[Mira].Own) = (1.25f, 1f, 0.9f);
        foreach (var one in People.Values)
            CharaMuteChecks.Born((Character*)one.Actor);
        (Game.Config.AnimSounds, Game.Config.AnimEffects) = (false, true);
    }

    /// <summary> Who is no longer in the game's table, with what lay in memory where they were. </summary>
    public readonly List<(nint At, byte[] Was)> Left = new();

    /// <summary> What is opened, looked at or packed for a pair on a worker is there before the next frame, or some frames later, as drawn by lot. </summary>
    private void WaitForPair()
    {
        foreach (var (field, tasks) in new[] { ("round", new[] { "Pack" }), ("coming", new[] { "Work" }), ("duo", new[] { "Work" }), ("looks", new[] { string.Empty }) })
        {
            var on = typeof(AnimService).GetField(field, Any)!.GetValue(Anims);
            foreach (var name in tasks)
            {
                if ((name.Length == 0 ? on : on?.GetType().GetField(name, Any)!.GetValue(on)) is Task { IsCompleted: false } work && opens-- <= 0)
                {
                    ((IAsyncResult)work).AsyncWaitHandle.WaitOne(5000);
                    opens = lot.Next(12);
                }
            }
        }
    }

    private void Hear(string line)
    {
        lock (Log)
            Log.Add(line);
    }

    private CharacterSetup Setup(string name, MixLook look)
    {
        var setup = Game.Config.SetupFor(name);
        if (look.Setup?.Invoke() is { } own)
        {
            foreach (var part in typeof(CharacterSetup).GetProperties().Where(p => p is { CanRead: true, CanWrite: true } && p.Name != nameof(CharacterSetup.Name)))
                part.SetValue(setup, part.GetValue(own));
        }

        setup.Adult = true;
        return setup;
    }

    private static void Give(string name, object value) => typeof(Plugin).GetProperty(name, BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, value);

    private IPlayerCharacter Player() => Stand.Make<IPlayerCharacter>((method, _) => method.Name switch
    {
        "get_Name" => (SeString)Aria,
        "get_ObjectIndex" => (ushort)0,
        "get_GameObjectId" => People[Aria].Id,
        "get_Address" => (nint)People[Aria].Actor,
        "get_Position" => People[Aria].Place,
        "get_Rotation" => People[Aria].Facing,
        _ => null,
    });

    private IGameObject ObjectOf(One one) => Stand.Make<IGameObject>((method, _) => method.Name switch
    {
        "get_Name" => (SeString)one.Name,
        "get_ObjectIndex" => (ushort)one.Index,
        "get_GameObjectId" => one.Id,
        "get_Address" => (nint)one.Actor,
        _ => null,
    });

    private nint Block(int size)
    {
        var block = (nint)NativeMemory.AllocZeroed((nuint)size);
        blocks.Add(block);
        return block;
    }

    [UnmanagedCallersOnly]
    private static nint Nothing(nint _) => 0;

    [UnmanagedCallersOnly]
    private static ObjectType DrawnAs(nint _) => ObjectType.CharacterBase;

    [UnmanagedCallersOnly]
    private static CharacterBase.ModelType ModelOf(nint _) => CharacterBase.ModelType.Human;

    [UnmanagedCallersOnly]
    private static GameObjectId IdOf(nint actor) => new() { Id = ((GameObject*)actor)->EntityId };

    // ---- who is there ----

    /// <summary> Somebody new in the object table: a character with a name, a place and a drawn body of a person's. </summary>
    private One Comes(string name, MixLook look, int index, Vector3 at, float facing, string? key = null)
    {
        var one = new One { Name = name, Look = look, Fake = look.Make(), Index = index, Place = at, Facing = facing };
        one.Actor = (GameObject*)AnimWorld.NewCharacter((ushort)index, (uint)one.Id);
        *(nint*)one.Actor = calls[0];
        var written = Encoding.UTF8.GetBytes(name);
        for (var i = 0; i < written.Length; i++)
            one.Actor->Name[i] = written[i];
        one.Drawn = (Human*)Block(sizeof(Human));
        *(nint*)one.Drawn = calls[1];
        ((CharacterBase*)one.Drawn)->Skeleton = one.Fake.Skel;
        if (Pair != null)
        {
            // A copy for group pose has the answer the other one has then.
            CharaMuteChecks.Born((Character*)one.Actor);
            if (key != null)
                *((byte*)&((Character*)one.Actor)->SoundVolumeCategoryOverride + 1) = *((byte*)&((Character*)People[name].Actor)->SoundVolumeCategoryOverride + 1);
        }

        People[key ?? name] = one;
        Settle(one);
        return one;
    }

    private void Goes(string key)
    {
        if (!People.Remove(key, out var one))
            return;

        AnimWorld.Table->Objects.IndexSorted[one.Index] = (GameObject*)null;
        gone.Add(one.Fake);
        if (Pair != null)
            Left.Add(((nint)one.Actor, new ReadOnlySpan<byte>(one.Actor, sizeof(Character)).ToArray()));
    }

    private readonly List<FakeCharacter> gone = new();

    /// <summary> What the game says of somebody this frame, in memory. </summary>
    private static void Settle(One one)
    {
        one.Actor->DrawObject = one.Undrawn ? null : (DrawObject*)one.Drawn;
        one.Drawn->RaceSexId = (ushort)(one.Small ? 1201 : one.Look.Race);
        one.Actor->Position = one.Place;
        one.Actor->Rotation = one.Facing;
        one.Actor->DrawOffset = new Vector3(0f, one.Up, 0f);
        ((DrawObject*)one.Drawn)->Object.Position = one.Place + new Vector3(0f, one.Up, 0f);
        ref var mode = ref ((Character*)one.Actor)->Mode;
        if (one.Loops)
            mode = CharacterModes.EmoteLoop;
        else if (mode == CharacterModes.EmoteLoop)
            mode = CharacterModes.Normal;
    }

    public bool LinaOut => summoned != null;

    /// <summary> How many frames ago the companion was made. </summary>
    public int LinaSince { get; private set; }

    /// <summary> The companion is summoned: made in the game, in the scene by the plugin's own way in, and looked after by the companion service's own steps. </summary>
    public void LinaComes(Vector3 at, float facing)
    {
        if (summoned != null)
            return;

        LinaSince = 0;
        var one = Comes(Lina, linaLook, gpose ? 241 : 231, at, facing);
        summoned = RuntimeHelpers.GetUninitializedObject(summonedKind);
        foreach (var field in summonedKind.GetFields())
        {
            if (field.Name is not ("Pair" or "Member") && field.FieldType != typeof(string) && field.GetValue(summoned) == null && field.FieldType.GetConstructor(Type.EmptyTypes) is { } maker)
                field.SetValue(summoned, maker.Invoke(null));
        }

        summonedKind.GetField("Name")!.SetValue(summoned, Lina);
        summonedKind.GetField("Config")!.SetValue(summoned, Game.Config.Companions![0]);
        summonedKind.GetField("Member")!.SetValue(summoned, Game.Deformer.AddCompanion(ObjectOf(one)));
        LinaSteer!.Place(at, facing);
        Game.Companions.Pretend![Lina] = new CompanionView(true, false, true, CompanionMode.Following, false, string.Empty);
    }

    /// <summary> The companion is gone at once: sent away, or made anew in a moment as when group pose begins. </summary>
    public void LinaGoesAway(bool comesBack)
    {
        if (summoned == null)
            return;

        Game.Deformer.RemoveCompanion(Lina);
        Goes(Lina);
        (summoned, LinaGoes) = (null, null);
        Game.Companions.Pretend![Lina] = comesBack ? new CompanionView(false, true, false, CompanionMode.Following, false, string.Empty) : default;
        linaIn = comesBack ? 12 : -1;
    }

    public bool GPose
    {
        get => gpose;
        set
        {
            if (gpose == value)
                return;

            // The companion is made anew, and everybody else has a copy there.
            var was = LinaOut ? People[Lina] : null;
            LinaGoesAway(comesBack: was != null);
            (gpose, Game.GPosing, Things.GPose) = (value, value, value);
            foreach (var (name, index) in new[] { (Aria, 201), (Mira, 202) })
            {
                if (!value)
                {
                    Goes($"{name} posed");
                    continue;
                }

                var one = People[name];
                var copy = Comes(name, one.Look, index, one.Place, one.Facing, $"{name} posed");
                (copy.Small, copy.Up, copy.Seat, copy.Own, copy.Shrinks, copy.Loops) = (one.Small, one.Up, one.Seat, one.Own, one.Shrinks, one.Loops);
                Settle(copy);
            }
        }
    }

    /// <summary> Somebody as they are drawn now: the copy in group pose, if there is one. </summary>
    public One? Shown(string name) => gpose && People.TryGetValue($"{name} posed", out var copy) ? copy : People.GetValueOrDefault(name);

    // ---- a frame ----

    private object? Do(string what, params object[] with) => typeof(CompanionService).GetMethod(what, Any)!.Invoke(Game.Companions, with);

    private void StepLina(float dt)
    {
        if (summoned == null)
        {
            var asked = (Queue<Action>)typeof(CompanionService).GetField("asked", Any)!.GetValue(Game.Companions)!;
            lock (asked)
            {
                if (asked.Count > 0 && linaIn < 0)
                    linaIn = 20;
                asked.Clear();
            }

            if (linaIn >= 0 && --linaIn < 0)
                LinaComes(People[Aria].Place + new Vector3(-0.7f, 0f, 0.9f), 2.2f);
            return;
        }

        var (one, me, steer) = (People[Lina], People[Aria], LinaSteer!);
        var actor = Pointer.Box((Character*)one.Actor, typeof(Character).MakePointerType());
        if (gpose)
        {
            Do("PosedWithYou", summoned, actor, dt);
        }
        else if (!(bool)Do("StandsWithYou", summoned, actor, me.Place, me.Facing, dt)! && !(bool)Do("LinedUp", summoned, actor, dt)!)
        {
            if (LinaGoes is { } goal)
            {
                var left = goal - steer.Position;
                var step = MathF.Min(Steering.WalkSpeed * dt, left.Length());
                if (left.Length() > 1e-3f)
                    steer.Place(steer.Position + left / left.Length() * step, steer.Facing);
                else
                    LinaGoes = null;
            }

            (one.Actor->Position, one.Actor->Rotation) = (steer.Position, steer.Facing);
        }

        (one.Place, one.Facing) = (one.Actor->Position, one.Actor->Rotation);
        Game.Deformer.Find(Lina)?.Steered(LinaGoes != null);
    }

    /// <summary> What the two screens tell each other of the line-up: records, written and read as they go through the box. </summary>
    private void TellEachOther(float dt)
    {
        var (tools, me, mira) = (Game.Plugin.Tools, People[Aria], People[Mira]);
        Span<byte> record = stackalloc byte[LineUpWire.Bytes];
        var says = told++ % 20 == 0;
        if (tools.TryShareLineUp(mira.Index, mira.Id, out var said, out var dirty) && (dirty || says))
        {
            LineUpWire.Write(record, said);
            if (LineUpWire.TryRead(record, out var read))
                Theirs.Hear(read, theirsWinsTies: false);
            tools.LineUpTold(mira.Index, mira.Id);
        }

        Theirs.See(LineUpMath.Between(LineUpMath.AnchorOf(mira.Place, LineUpMath.YawTurn(mira.Facing), mira.Place.Y), LineUpMath.AnchorOf(me.Place, LineUpMath.YawTurn(me.Facing), me.Place.Y)));
        Theirs.Step(new LineUpSeen(true, mira.Place, me.Place), dt);
        if (!Theirs.Touched || !Theirs.Dirty && !says)
            return;

        LineUpWire.Write(record, Theirs.Share());
        if (LineUpWire.TryRead(record, out var heard))
            tools.HearLineUp(mira.Index, mira.Id, heard, theirsWinsTies: true);
        Theirs.Dirty = false;
    }

    /// <summary> One frame of the game: its update on the main thread, its poses, the render hook, and the windows. </summary>
    public void Frame(float dt)
    {
        Time += dt;
        LinaSince++;
        ms += dt * 1000.0;
        micros += (long)(dt * 1_000_000);
        Things.Clock += (long)(dt * 1000f) + 1;
        if (FriendGame.Get<Task?>(Friend, "ownReading") is { IsCompleted: false } reading)
            reading.Wait(1000);
        if (FriendGame.Get<Task<CumFiles.Prepared>?>(body, "writing") is null or { IsCompleted: false })
        {
            var made = new CumFiles.Prepared();
            made.Files["made up"] = "made up";
            FriendGame.Set(body, "writing", Task.FromResult(made));
        }

        FriendGame.Set(Friend, "readyAt", 0L);

        // The game's update, in the order the plugin has it.
        StepLina(dt);
        Friend.Tick();
        Game.Plugin.Intimate.Tick();
        Game.Plugin.Tools.HoldAnimation(HeldBy.Where(n => Shown(n) != null).Select(n => new Intimate.HeldActor(People[n].Index, (nint)Shown(n)!.Actor)).ToArray(), HeldFollows);
        Game.Plugin.Tools.Tick();

        // What is opened on a worker is there as many frames later as was drawn by lot, and not when this computer has time: the same lot is the same run.
        if (typeof(AnimService).GetField("round", Any)!.GetValue(Anims) is { } round && round.GetType().GetField("Work")!.GetValue(round) is Task { IsCompleted: false } work && opens-- <= 0)
        {
            work.Wait(5000);
            opens = lot.Next(12);
        }

        if (Pair != null)
        {
            WaitForPair();
            Pair.Step();
        }

        Anims.Tick();
        Game.Plugin.Shots.Tick();
        if (TabOpen)
            _ = Anims.Tiles;
        TellEachOther(dt);
        if (Holds is { } held)
        {
            Game.Deformer.HoldOn(held.Who, held.Right, held.Serial, new Vector2(0.01f * MathF.Sin(Time * 5f), 0.02f * MathF.Sin(Time * 3f)), default);
            Holds = held.Frames > 0 ? held with { Frames = held.Frames - 1 } : null;
        }

        Between?.Invoke();

        foreach (var one in People.Values)
        {
            Settle(one);
            one.Fake.Place(one.Place + one.Seat + Vector3.UnitY * one.Up, one.Facing * 180f / MathF.PI, one.Look.Size);
            if (one.Posed)
                continue;
            one.Look.Stand(one.Fake, Time + one.Index);
            if (Pair != null)
                Shape(one);
            one.Fake.ResetPose();
        }

        var clock = System.Diagnostics.Stopwatch.Frequency;
        FriendGame.Set(Game.Deformer, "lastTicks", System.Diagnostics.Stopwatch.GetTimestamp() - (long)(clock * (double)dt));
        FriendGame.Set(Friend, "lastFrame", FriendGame.Get<System.Diagnostics.Stopwatch>(Friend, "clock").ElapsedMilliseconds - (long)(dt * 1000f) - 1);
        hook.Invoke(Game.Plugin, null);
        Game.Plugin.Intimate.Draw();
    }

    /// <summary> The size of what is for adults as the body has it; an animation of the game that plays makes its end another size, all along or more and less. Never the same to the bit in two frames, as no bone
    /// is of a body that breathes. </summary>
    private void Shape(One one)
    {
        var own = one.Own * (1f + 1e-4f * MathF.Sin(7f * Time));
        foreach (var bone in one.Fake.Partials[0].Bones)
        {
            if (bone.Name.StartsWith("iv_ochinko", StringComparison.Ordinal))
                bone.Scale = new Vector3(own * (one.Loops && bone.Name[^1] >= 'd' ? one.Shrinks + (one.Shrinks > 0.7f ? 0.1f * MathF.Sin(4f * Time) : 0f) : 1f));
        }
    }

    /// <summary> The friend's model that shows this frame, by its id; empty while none does. </summary>
    public string FriendShows => Things.Things.Values.FirstOrDefault(thing => thing.Visible) is { ModelFile: { } file } ? file[(file.IndexOf("_entwine_", StringComparison.Ordinal) + 9)..^4] : string.Empty;

    public Flight Flight => FriendGame.Get<Flight>(Friend, "flight");
    public Member? Me => Game.Deformer.Find(Aria)?.Runtime;

    /// <summary> What stopped working by itself, in its own words; empty while everything goes. </summary>
    public string Broken
    {
        get
        {
            var deformer = Game.Deformer;
            var words = new[]
            {
                deformer.Fault, Fails ? null : deformer.PartOff, deformer.Anims.Failure, Game.Plugin.Tools.LineUpFailure, FriendGame.Get<string>(Friend, "broken"), Game.Plugin.Cum.Fault,
            };
            return string.Join("; ", words.Where(w => !string.IsNullOrEmpty(w)));
        }
    }

    public void Dispose()
    {
        FileLog.Heard -= Hear;
        Anims.Dispose();
        over.Set();
        foreach (var one in People.Values)
            one.Fake.Dispose();
        foreach (var fake in gone)
            fake.Dispose();
        AnimWorld.FreeAll();
        Control.Addresses.Instance.Value = 0;
        foreach (var block in blocks)
            NativeMemory.Free((void*)block);
    }
}
