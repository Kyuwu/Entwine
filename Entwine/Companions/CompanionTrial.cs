using System;
using System.Numerics;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Object;

namespace Entwine.Companions;

/// <summary>
/// A trial, to find out one thing in the game: does a character made on this computer alone stay alive and drawn
/// outside GPose? It makes one copy of the user's own character beside them, in one of the game's client-only
/// slots, the way Brio makes its GPose actors; the server is told nothing and nobody else sees it. Everything it
/// notices goes to Entwine's log. It is removed on a zone change, on entering GPose, on logging out and when the
/// plugin unloads, and it never touches the user's own character.
/// </summary>
internal sealed unsafe class CompanionTrial : IDisposable
{
    private const uint NoSlot = 0xFFFFFFFF;

    // The slot in the game's list of client-only objects, and the character in it as it was made: a slot that
    // holds something else by now is not ours any more and is left alone.
    private int slot = -1;
    private nint made;
    private long madeAt;
    private bool drawn;
    private bool inGPose;

    public CompanionTrial()
    {
        Plugin.ClientState.TerritoryChanged += OnTerritoryChanged;
        Plugin.ClientState.Logout += OnLogout;
    }

    /// <summary> What is going on, in words for the window. </summary>
    public string Status { get; private set; } = "Nobody summoned.";

    public bool Summoned => slot >= 0;

    /// <summary> Makes the copy. Call on the game's main thread. </summary>
    public void Summon()
    {
        if (Summoned)
            return;

        try
        {
            var local = Plugin.ObjectTable.LocalPlayer;
            if (local == null)
            {
                Say("Log in with a character first.");
                return;
            }

            if (Plugin.ClientState.IsGPosing)
            {
                Say("Not in GPose: leave it first.");
                return;
            }

            var manager = ClientObjectManager.Instance();
            if (manager == null)
            {
                Say("The game's list of client objects is not there.");
                return;
            }

            var id = manager->CreateBattleCharacter();
            if (id == NoSlot)
            {
                Say("The game made no character: no free slot.");
                return;
            }

            var chara = (Character*)manager->GetObjectByIndex((ushort)id);
            if (chara == null)
            {
                Say($"The game gave slot {id} but nothing is in it.");
                return;
            }

            slot = (int)id;
            made = (nint)chara;
            madeAt = Environment.TickCount64;
            drawn = false;

            // As Brio does: the look from the source, then once more from itself, which Penumbra and Glamourer need.
            var source = (Character*)local.Address;
            chara->CharacterSetup.CopyFromCharacter(source, CharacterSetupContainer.CopyFlags.WeaponHiding);
            chara->CharacterSetup.CopyFromCharacter(chara, CharacterSetupContainer.CopyFlags.None);

            // A step to the side of the user, facing the same way.
            var rotation = source->GameObject.Rotation;
            var position = (Vector3)source->GameObject.Position + new Vector3(MathF.Cos(rotation), 0f, -MathF.Sin(rotation));
            chara->GameObject.DefaultPosition = position;
            chara->GameObject.Position = position;
            chara->GameObject.DefaultRotation = rotation;
            chara->GameObject.Rotation = rotation;
            chara->GameObject.SetName("Entwine Companion");

            Say($"Made in slot {id} (object #{chara->GameObject.ObjectIndex}), waiting to be drawn.");
        }
        catch (Exception e)
        {
            Plugin.Log.Error(e, "The companion trial could not make its character.");
            Say($"Failed: {e.Message}");
            Forget();
        }
    }

    /// <summary> Every frame on the game's main thread: draws it once it is ready, and notes what becomes of it. </summary>
    public void Tick()
    {
        var gpose = Plugin.ClientState.IsGPosing;
        if (gpose != inGPose)
        {
            inGPose = gpose;
            if (Summoned)
            {
                FileLog.Write($"companion trial: GPose {(gpose ? "entered" : "left")} with the companion summoned");
                if (gpose)
                    Remove("GPose began");
            }
        }

        if (!Summoned)
            return;

        try
        {
            var chara = Mine();
            if (chara == null)
            {
                Say($"The game took it away by itself after {Seconds():F0} s.");
                Forget();
                return;
            }

            if (!drawn && chara->GameObject.IsReadyToDraw())
            {
                chara->GameObject.EnableDraw();
                drawn = true;
                Say($"Drawn after {Seconds():F1} s. It stays until you remove it, change zone, enter GPose or log out.");
            }
            else if (!drawn && Seconds() > 10f)
            {
                Remove("it was not ready to be drawn within 10 s");
            }
        }
        catch (Exception e)
        {
            Plugin.Log.Error(e, "The companion trial failed while looking after its character.");
            Say($"Failed: {e.Message}");
            Forget();
        }
    }

    /// <summary> Takes the copy away again, if it is still the one that was made. </summary>
    public void Remove(string why)
    {
        if (!Summoned)
            return;

        try
        {
            var manager = ClientObjectManager.Instance();
            if (manager != null && Mine() != null)
                manager->DeleteObjectByIndex((ushort)slot, 0);

            Say($"Removed after {Seconds():F0} s ({why}).");
        }
        catch (Exception e)
        {
            Plugin.Log.Error(e, "The companion trial could not remove its character.");
            Say($"Could not remove it: {e.Message}");
        }

        Forget();
    }

    public void Dispose()
    {
        Plugin.ClientState.TerritoryChanged -= OnTerritoryChanged;
        Plugin.ClientState.Logout -= OnLogout;
        Remove("Entwine unloads");
    }

    /// <summary> The character in the slot, if it is still the one made here; null when the slot is empty or holds another. </summary>
    private Character* Mine()
    {
        var manager = ClientObjectManager.Instance();
        if (manager == null || slot < 0)
            return null;

        var there = manager->GetObjectByIndex((ushort)slot);
        return there != null && (nint)there == made ? (Character*)there : null;
    }

    // A zone change empties the game's client-only slots by itself (Brio relies on that too): only note what is found.
    private void OnTerritoryChanged(uint territory)
    {
        if (!Summoned)
            return;

        var still = Mine() != null;
        Say($"Zone changed after {Seconds():F0} s: the game had {(still ? "kept" : "already taken away")} the companion.");
        if (still)
            Remove("zone change");
        else
            Forget();
    }

    private void OnLogout(int type, int code) => Remove("logged out");

    private float Seconds() => (Environment.TickCount64 - madeAt) / 1000f;

    private void Forget()
    {
        slot = -1;
        made = 0;
        drawn = false;
    }

    private void Say(string text)
    {
        Status = text;
        FileLog.Write($"companion trial: {text}");
    }
}
