using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using Entwine.Cum;

namespace Entwine.Tests;

/// <summary> A made-up game for the cum stand-ins: a client object table in memory, bodies that load as told, and a clock moved by hand. </summary>
internal sealed class FakeStandInWorld : IStandInWorld
{
    public sealed class Thing
    {
        public uint Slot;
        public nint Address;
        public ushort Index;
        public bool Drawn, Hidden;
        public int ReadyIn, ModelIn;
        public int ModelChara;
        public string? ModelFile;
        public int Bones;
        public int Draws, Hides;
        public CumStandInPose? LastPose;
        public int Poses;
        public bool Visible;
        public string Name = string.Empty;
        public bool Targetable = true;
    }

    public long Clock = 100_000;
    public bool GPose;
    public uint Zone = 1;
    public bool InWorld = true;
    public bool HasPlayer = true;
    public Vector3 PlayerAt = new(10f, 0f, 20f);
    public float PlayerFacing;

    /// <summary> How many slots the game has for client objects. </summary>
    public int Slots = 8;

    /// <summary> The object table place of slot 0: 200, the first of Penumbra's cutscene places, as in the game. </summary>
    public int FirstIndex = 200;

    /// <summary> Frames from asking to draw until the body is there. </summary>
    public int LoadFrames = 2;

    /// <summary> Frames the body is there with no model on it yet, after every draw and redraw. </summary>
    public int ModelFrames;

    /// <summary> How many draws in a row show the game's own model, not ours, before ours comes. </summary>
    public int WrongDraws;

    /// <summary> How many draws in a row end up with another model row than the one set before drawing. </summary>
    public int WrongRows;

    /// <summary> When set, our model loads only for an object whose collection Penumbra still has. </summary>
    public FakePenumbra? Penumbra;

    /// <summary> Bones the drawn skeleton has. </summary>
    public int BonesDrawn = CumSkeleton.Count;

    /// <summary> What our model's file is called, once it is drawn. </summary>
    public Func<string> OurModel = () => CumFiles.ModelName;

    /// <summary> Held by the deletes, to check they happen inside it. </summary>
    public object? Gate;

    public readonly Dictionary<uint, Thing> Things = new();
    public readonly List<string> Events = new();
    public int Made, Deleted, DeletedOutsideGate;
    private nint nextAddress = 0x10000;

    /// <summary> Where the bones read back are off by, to check the test reports it. </summary>
    public Vector3 ReadBackError;

    public long Now => Clock;
    public bool InGPose => GPose;
    public uint Territory => Zone;
    public bool Steady => InWorld && HasPlayer;

    public bool Player(out Vector3 at, out float facing)
    {
        (at, facing) = (PlayerAt, PlayerFacing);
        return HasPlayer;
    }

    public MadeStandIn Make(Vector3 at, bool gpose)
    {
        for (uint slot = 0; slot < Slots; slot++)
        {
            if (Things.ContainsKey(slot) || (gpose && slot == 0))
                continue;

            var thing = new Thing { Slot = slot, Address = nextAddress += 0x1000, Index = (ushort)(FirstIndex + slot), ModelChara = (int)CumAsset.HostRow, Targetable = false };
            Things[slot] = thing;
            Made++;
            Events.Add($"make #{thing.Index}");
            return new MadeStandIn(slot, thing.Address, thing.Index);
        }

        return new MadeStandIn(MadeStandIn.NoSlot, 0, 0);
    }

    public Thing? Of(StandIn standIn) => Things.TryGetValue(standIn.Slot, out var thing) && thing.Address == standIn.Address ? thing : null;

    public bool Still(StandIn standIn) => Of(standIn) != null;

    public void Keep(StandIn standIn)
    {
        if (Of(standIn) is { } thing)
        {
            thing.Name = string.Empty;
            thing.Targetable = false;
        }
    }

    public bool ReadyToDraw(StandIn standIn) => Of(standIn) is { Drawn: false };

    public void Draw(StandIn standIn)
    {
        if (Of(standIn) is not { } thing)
            return;

        thing.Draws++;
        thing.ModelChara = (int)CumAsset.HostRow;
        thing.Drawn = true;
        thing.Hidden = false;
        thing.ReadyIn = LoadFrames;
        Events.Add($"draw #{thing.Index}");
        Load(thing);
    }

    private void Load(Thing thing)
    {
        thing.ModelIn = ModelFrames;
        if (WrongRows > 0)
        {
            WrongRows--;
            thing.ModelChara = (int)CumAsset.HostRow + 1;
        }

        var wrong = WrongDraws > 0;
        if (wrong)
            WrongDraws--;
        if (Penumbra != null && !(Penumbra.Assigned.TryGetValue(thing.Index, out var collection) && Penumbra.Collections.ContainsKey(collection)))
            wrong = true;
        thing.ModelFile = wrong ? $"chara/monster/{CumAsset.M}/obj/body/{CumAsset.B}/model/{CumAsset.M}{CumAsset.B}.mdl"
            : $"|entwine_cum|C:\\Temp\\Entwine\\cum\\v{CumFiles.AssetVersion}\\{OurModel()}";
        thing.Bones = wrong ? 0 : BonesDrawn;
    }

    /// <summary> What Penumbra's redraw does: a new body, with the files its collection has now. </summary>
    public void Redrawn(int objectIndex)
    {
        foreach (var thing in Things.Values)
        {
            if (thing.Index != objectIndex || !thing.Drawn)
                continue;

            thing.ReadyIn = LoadFrames;
            Load(thing);
            Events.Add($"redrawn #{thing.Index}");
        }
    }

    public void Hide(StandIn standIn)
    {
        if (Of(standIn) is not { } thing)
            return;

        thing.Hides++;
        thing.Drawn = false;
        thing.Visible = false;
        Events.Add($"hide #{thing.Index}");
    }

    public void Delete(StandIn standIn)
    {
        if (Of(standIn) is not { } thing)
            return;

        if (Gate == null || !Monitor.IsEntered(Gate))
            DeletedOutsideGate++;
        Things.Remove(thing.Slot);
        Deleted++;
        Events.Add($"delete #{thing.Index}");
    }

    public StandInSeen Look(StandIn standIn)
    {
        if (Of(standIn) is not { } thing || !thing.Drawn)
            return default;

        if (thing.ReadyIn > 0)
        {
            thing.ReadyIn--;
            return new StandInSeen { Body = false, ModelChara = thing.ModelChara };
        }

        if (thing.ModelIn > 0)
        {
            thing.ModelIn--;
            return new StandInSeen { Body = true, Hidden = thing.Hidden, ModelChara = thing.ModelChara };
        }

        return new StandInSeen { Body = true, Hidden = thing.Hidden, ModelChara = thing.ModelChara, ModelFile = thing.ModelFile, Bones = thing.Bones };
    }

    public bool Pose(StandIn standIn, CumStandInPose? pose)
    {
        if (Of(standIn) is not { Drawn: true } thing)
            return false;

        thing.Poses++;
        thing.LastPose = pose;
        thing.Visible = pose != null && StandInBones.Placement(pose).Shown > 0;
        return thing.Visible;
    }

    public bool ReadBack(StandIn standIn, int bone, out Vector3 world)
    {
        world = default;
        if (Of(standIn)?.LastPose is not { } pose)
            return false;

        world = pose.Bones[bone].At + ReadBackError;
        return true;
    }
}

/// <summary> A made-up Penumbra: collections, their files and who has which, in memory. </summary>
internal sealed class FakePenumbra : IPenumbraTemp
{
    public bool There = true;
    public int CreateAnswer, AddAnswer, AssignAnswer, UnparentAnswer;

    /// <summary> Only the unlink call throws, as when that one call is not there; only the assign call throws. </summary>
    public bool UnparentThrows, AssignThrows;

    public int Unparents;
    public readonly Dictionary<Guid, Dictionary<string, string>> Collections = new();
    public readonly Dictionary<int, Guid> Assigned = new();
    public readonly HashSet<int> Unparented = new();
    public readonly List<int> Redraws = new();
    public readonly List<Guid> Deleted = new();
    public FakeStandInWorld? World;

    private void Ask()
    {
        if (!There)
            throw new InvalidOperationException("Penumbra is not there");
    }

    public bool Answers()
    {
        Ask();
        return true;
    }

    public int CreateCollection(string name, out Guid collection)
    {
        Ask();
        collection = CreateAnswer == 0 ? Guid.NewGuid() : Guid.Empty;
        if (CreateAnswer == 0)
            Collections[collection] = new Dictionary<string, string>();
        return CreateAnswer;
    }

    public int AddMod(string tag, Guid collection, Dictionary<string, string> files, string meta, int priority)
    {
        Ask();
        if (AddAnswer != 0)
            return AddAnswer;
        if (!Collections.TryGetValue(collection, out var into))
            return 4;
        foreach (var (path, file) in files)
            into[path] = file;
        return 0;
    }

    public int RemoveMod(string tag, Guid collection, int priority)
    {
        Ask();
        return 0;
    }

    public int Assign(Guid collection, int objectIndex, bool force)
    {
        Ask();
        if (AssignThrows)
            throw new InvalidOperationException("Penumbra could not assign");
        if (AssignAnswer != 0)
            return AssignAnswer;
        if (!Collections.ContainsKey(collection))
            return 2;
        Assigned[objectIndex] = collection;
        return 0;
    }

    public int DeleteCollection(Guid collection)
    {
        Ask();
        Deleted.Add(collection);
        return Collections.Remove(collection) ? 0 : 1;
    }

    public int Unparent(int objectIndex)
    {
        Ask();
        Unparents++;
        if (UnparentThrows)
            throw new InvalidOperationException("Penumbra.SetCutsceneParentIndex.V5 is not there");
        if (UnparentAnswer != 0)
            return UnparentAnswer;
        Unparented.Add(objectIndex);
        return 0;
    }

    /// <summary> What a reload of Penumbra does: its temporary collections are gone. </summary>
    public void Reload()
    {
        Collections.Clear();
        Assigned.Clear();
    }

    public void Redraw(int objectIndex)
    {
        Ask();
        Redraws.Add(objectIndex);
        World?.Redrawn(objectIndex);
    }
}
