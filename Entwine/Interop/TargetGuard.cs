using System;
using Dalamud.Hooking;
using Entwine.Companions;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;

namespace Entwine.Interop;

/// <summary>
/// Lets a companion be the game's target without the game's server hearing of it. The game tells its server whom its player targets, and a companion is nobody the server knows.
/// Four of the game's functions are watched: the one that tells of a new target, the one that sends an emote or a soft target with whom it is for, the one that carries out an action,
/// and the one that says who has a right-click menu (inviting and the like go by name, which may be a real player's).
/// <para> All four or none: whatever is not found or cannot go in leaves companions untargetable. For anybody but a companion every one of them does just what it did. </para>
/// </summary>
internal sealed unsafe class TargetGuard : IDisposable
{
    /// <summary> Tells the server of a new target, from its first byte on. </summary>
    private const string TellSignature = "40 53 48 83 EC 60 48 8B 05 ?? ?? ?? ?? 48 33 C4 48 89 44 24 50 48 85 D2 74 ?? 48 8B 02 48 8B CA FF 50 08 48 0F BA E0 20";
    private const int TellLooked = 0x70;

    /// <summary> Where an emote is sent (command 0x1F4), up to the call of the sender that takes an id. </summary>
    private const string EmoteSends = "B9 F4 01 00 00 44 89 74 24 20 E8 ?? ?? ?? ??";
    private const int EmoteCallAt = 10;

    /// <summary> How that sender begins. Another begins the same, so it alone does not tell which it is. </summary>
    private const string SendSignature = "48 89 5C 24 08 48 89 6C 24 10 48 89 74 24 18 57 48 81 EC 80 0F 00 00 48 8B 05 ?? ?? ?? ?? 48 33 C4 48 89 84 24 70 0F 00 00 8B E9 41 8B D9 48 8B 0D ?? ?? ?? ?? 41 8B F8 48 8B F2";

    /// <summary> How the question for a menu begins, which also goes for its neighbour; and how much is looked through of the function that asks it. </summary>
    private const string MenuSignature = "40 53 48 83 EC 20 48 8B D9 48 85 D2 74 ?? 48 83 3D ?? ?? ?? ?? 00 74 ?? E8 ?? ?? ?? ?? 48 8B C8 E8 ?? ?? ?? ?? 84 C0 75";
    private const int MenuLooked = 0x70;

    private delegate void TellTarget(TargetSystem* self, GameObject* target);

    private delegate void SendWithId(int command, ulong id, int one, int two, int three, int four);

    private delegate byte MayHaveMenu(AgentContext* self, Character* who);

    private readonly Func<nint, bool> isBody;
    private readonly Func<ulong, bool> isId;

    private Hook<TellTarget>? tell;
    private Hook<SendWithId>? send;
    private Hook<ActionManager.Delegates.UseActionLocation>? act;
    private Hook<MayHaveMenu>? menu;

    // Kept apart from the hooks: one of them may still be running while they are taken out.
    private TellTarget? tellGame;
    private SendWithId? sendGame;
    private ActionManager.Delegates.UseActionLocation? actGame;
    private MayHaveMenu? menuGame;

    private bool standing, failed;
    private int notes;

    /// <param name="isBody"> Whether the character at an address is a companion. </param>
    /// <param name="isId"> Whether an id of the game's is a companion's. </param>
    public TargetGuard(Func<nint, bool> isBody, Func<ulong, bool> isId) {
        (this.isBody, this.isId) = (isBody, isId);

        // Looked for as the plugin loads, not in the middle of the game: going through all its code takes a moment.
        try
        {
            Make();
        }
        catch (Exception e)
        {
            Fail(e);
        }
    }

    /// <summary> True once nothing about a companion can get out: puts the guards in the first time it is asked. On the game's main thread. </summary>
    public bool Stands()
    {
        if (standing || failed)
            return standing;

        try
        {
            tell!.Enable();
            send!.Enable();
            act!.Enable();
            menu!.Enable();
            standing = true;
            FileLog.Write("companions: can be targeted; the game's server is told of nobody then");
        }
        catch (Exception e)
        {
            Fail(e);
        }

        return standing;
    }

    private void Fail(Exception e)
    {
        failed = true;
        TakeOut();
        FileLog.Write($"companions: cannot be targeted: {(e is NotFound ? e.Message : $"{e.GetType().Name}: {e.Message}")}");
        Plugin.Log.Warning($"Entwine's companions cannot be targeted: {e.Message}");
    }

    private sealed class NotFound(string what) : Exception($"{what} (the game was probably patched)");

    private void Make()
    {
        var scanner = Plugin.SigScanner;

        var tells = scanner.ScanAllText(TellSignature);
        if (tells.Length != 1 || CallIn(tells[0], TellLooked, [0x41, 0x8D, 0x49, 0x03], []) != (nint)GameMain.Addresses.ExecuteCommand.Value)
            throw new NotFound("what tells of a new target was not found");

        var emotes = scanner.ScanAllText(EmoteSends);
        var sends = emotes.Length == 1 ? CallAt(emotes[0] + EmoteCallAt) : nint.Zero;
        if (sends == nint.Zero || Array.IndexOf(scanner.ScanAllText(SendSignature), sends) < 0)
            throw new NotFound("what sends an emote was not found");

        // Asked for in the game's own "open the menu of this target": mov rcx, rax; call; test al, al; je.
        var opens = (nint)AgentHUD.Addresses.OpenContextMenuFromTarget.Value;
        var asks = opens == nint.Zero ? nint.Zero : CallIn(opens, MenuLooked, [0x48, 0x8B, 0xC8], [0x84, 0xC0, 0x74]);
        if (asks == nint.Zero || Array.IndexOf(scanner.ScanAllText(MenuSignature), asks) < 0)
            throw new NotFound("what says who has a menu was not found");

        var acts = (nint)ActionManager.Addresses.UseActionLocation.Value;
        if (acts == nint.Zero)
            throw new NotFound("what carries out an action was not found");

        tell = Plugin.Interop.HookFromAddress<TellTarget>(tells[0], TellDetour);
        send = Plugin.Interop.HookFromAddress<SendWithId>(sends, SendDetour);
        act = Plugin.Interop.HookFromAddress<ActionManager.Delegates.UseActionLocation>(acts, ActDetour);
        menu = Plugin.Interop.HookFromAddress<MayHaveMenu>(asks, MenuDetour);
        (tellGame, sendGame, actGame, menuGame) = (tell.Original, send.Original, act.Original, menu.Original);
    }

    /// <summary> Where the call at that place goes. </summary>
    private static nint CallAt(nint call) => *(byte*)call == 0xE8 ? call + 5 + *(int*)(call + 1) : nint.Zero;

    /// <summary> Where the first call goes that has these bytes right before it and those right after. </summary>
    private static nint CallIn(nint start, int length, ReadOnlySpan<byte> before, ReadOnlySpan<byte> after)
    {
        var code = new ReadOnlySpan<byte>((void*)start, length);
        for (var i = before.Length; i + 5 + after.Length <= length; i++)
        {
            if (code[i] == 0xE8 && code[(i - before.Length)..i].SequenceEqual(before) && code.Slice(i + 5, after.Length).SequenceEqual(after))
                return CallAt(start + i);
        }

        return nint.Zero;
    }

    private void TellDetour(TargetSystem* self, GameObject* target)
    {
        if (target != null && Asked(isBody, (nint)target))
        {
            Note("it is your target; the server was told you target nobody");
            target = null;
        }

        tellGame!(self, target);
    }

    private void SendDetour(int command, ulong id, int one, int two, int three, int four)
    {
        if (Asked(isId, id))
        {
            Note($"command {command} was for it; sent as for nobody");
            id = CompanionTargets.Nobody;
        }

        sendGame!(command, id, one, two, three, four);
    }

    private bool ActDetour(ActionManager* self, ActionType type, uint action, ulong target, System.Numerics.Vector3* location, uint extra, byte last)
    {
        if (Asked(isId, target))
        {
            Note($"action {action} was for it; not used");
            return false;
        }

        return actGame!(self, type, action, target, location, extra, last);
    }

    private byte MenuDetour(AgentContext* self, Character* who) => who != null && Asked(isBody, (nint)who) ? (byte)0 : menuGame!(self, who);

    /// <summary> Nothing may be thrown into the game from here. </summary>
    private static bool Asked<T>(Func<T, bool> question, T about)
    {
        try
        {
            return question(about);
        }
        catch (Exception)
        {
            return false;
        }
    }

    private void Note(string what)
    {
        if (notes++ < 12)
            FileLog.Write($"companions: targeting: {what}");
    }

    private void TakeOut()
    {
        standing = false;
        foreach (var hook in new IDisposable?[] { tell, send, act, menu })
        {
            try
            {
                hook?.Dispose();
            }
            catch (Exception e)
            {
                FileLog.Write($"companions: targeting: a hook did not come out cleanly ({e.GetType().Name}: {e.Message})");
            }
        }

        (tell, send, act, menu) = (null, null, null, null);
    }

    /// <summary> After the last companion is gone, and with it anything there was to guard. </summary>
    public void Dispose()
    {
        failed = true;
        TakeOut();
    }
}
