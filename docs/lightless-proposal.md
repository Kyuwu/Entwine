# Proposal: carry Entwine setups between pairs

To the Lightless Sync team, from the author of Entwine.

## In short

Entwine is a Dalamud plugin that lets characters touch: hands take hold of each other, and body parts built on
the IVCS skeleton fit together. It is an adult (18+) plugin. Each player decides which parts their own character
has.

I would like Lightless to carry that choice from a player to their pairs, as **one more optional character
integration: a single player-scoped string**, the same shape as Simple Heels and Honorific. Entwine already
ships the IPC for it. I am offering to write the pull requests.

- Entwine: https://github.com/Kyuwu/Entwine
- Its IPC, in full: [IPC.md](IPC.md)

## Why

Today every Entwine user has to tell their own client what *other* people's characters have, by hand, or by
pasting codes sent over chat. That is fiddly, and it puts the decision in the wrong hands: the viewer decides
what somebody else's character is.

With Lightless carrying the setup, each player decides for their own character only, and their pairs see
exactly that. It is the model Lightless users already know from Customize+ and Simple Heels.

## What would travel

One short ASCII string per player, opaque to Lightless.

| | |
| --- | --- |
| Size | Around 500 characters as a rule. Entwine refuses anything over 40 000; a lower cap on your side is fine. |
| Content | Which parts are switched on, with their bone names and settings. |
| Not in it | No character name, no world, nothing about what the character is doing, no files. |
| How often | Only when the player edits their setup, and when they log in. Entwine raises its change event when an edit is finished, not while a slider moves. |
| Object kinds | Player only. |
| Empty | Means "nothing to share", and clears on the other side. That fits your rule that an empty field means cleared. |

Only the *setup* is synced, never motion. Each client still works out the links by itself from the poses it
sees, so there is no per-frame traffic and no timing to keep.

## The IPC Entwine offers

| Name | Kind | Signature |
| --- | --- | --- |
| `Entwine.ApiVersion` | function | `() -> (int, int)`, now `(1, 0)` |
| `Entwine.GetLocalSetup` | function | `() -> string` |
| `Entwine.SetSetup` | action | `(int objectIndex, string setup)` |
| `Entwine.ClearSetup` | action | `(int objectIndex)` |
| `Entwine.LocalSetupChanged` | event | `(string setup)` |
| `Entwine.Ready` | event | `()` |
| `Entwine.Disposing` | event | `()` |

Things that should make it easy to host:

- `SetSetup` with the same string again is cheap and disturbs nothing, so reconciling can repeat it freely.
- Entwine ties a received setup to the character that is at the index at that moment, by its game object id.
  When that character goes, the setup is dropped by itself, and whoever takes the index over later never gets
  it. A missed `ClearSetup` therefore cannot leak one player's setup onto another.
- `ClearSetup` for an index that holds nothing is fine.
- All calls catch their own errors; a bad string is refused and logged, it never throws into the caller.
- If you would rather have other names, types or a base64 wrapper like Honorific's, say so. No sync plugin
  depends on this yet, so I can still change it.

## What it would take in Lightless

This is written. I have it on a branch, `choco/entwine-integration`, in LightlessClient and in LightlessAPI,
cut from `dev-next2` (1f70b69f) and `gateways2` (9e45b9e). It is a new integration and no change to the core:
two new files, and about thirty changed lines in six others. It follows `HonorificIntegration` and
`IpcCallerHonorific`. The client compiles with it; it has not run against a live pair yet. The code below is
what is on the branch, shortened.

### LightlessAPI

```csharp
// Data/Enum/PairChangeType.cs
Entwine = 1 << 9,          // and added to VisualMask

// Data/CharacterData.cs
public string EntwineData { get; set; } = string.Empty;
```

`CharacterData` is keyed by property name, so a client built before this simply does not see the field, and
one built after it reads an empty setup from an older client. I checked both directions with MessagePack
3.1.12.

The server, as I read `LightlessHub.Push.cs` on `master`:

- `UserPushData` hands the whole `CharacterData` on. The server therefore has to be built against the updated
  API, or the field is dropped on that route.
- `PairPushVisualSingle` and `PairPushVisualDelta` hand entries on with their type as a number, so a change on
  its own already passes through a server built on the old API.
- I found nothing that would have to validate this field. Please correct me if the DTO is checked or rebuilt
  somewhere else.

### LightlessClient

`Interop/Ipc/CharacterIntegrationIpcContracts.cs`

```csharp
internal interface IEntwineCharacterIpc : ICharacterIntegrationIpc
{
    ValueTask<string> CaptureSetupAsync(CancellationToken cancellationToken);
    bool TryApplyOnFrameworkThread(int objectIndex, string setup);
    bool TryClearOnFrameworkThread(int objectIndex);
}
```

`Interop/Ipc/IpcCallerEntwine.cs`

```csharp
public sealed class IpcCallerEntwine : IpcServiceBase, IEntwineCharacterIpc
{
    private readonly DalamudUtilService _dalamudUtil;
    private readonly ICallGateSubscriber<(int, int)> _apiVersion;
    private readonly ICallGateSubscriber<string> _getLocalSetup;
    private readonly ICallGateSubscriber<int, string, object?> _setSetup;
    private readonly ICallGateSubscriber<int, object?> _clearSetup;

    public IpcCallerEntwine(ILogger<IpcCallerEntwine> logger, IDalamudPluginInterface pi,
        DalamudUtilService dalamudUtil, LightlessMediator mediator)
        : base(logger, mediator, pi, new IpcServiceDescriptor("Entwine", "Entwine", new Version(0, 0, 0, 0)))
    {
        _dalamudUtil = dalamudUtil;
        _apiVersion = pi.GetIpcSubscriber<(int, int)>("Entwine.ApiVersion");
        _getLocalSetup = pi.GetIpcSubscriber<string>("Entwine.GetLocalSetup");
        _setSetup = pi.GetIpcSubscriber<int, string, object?>("Entwine.SetSetup");
        _clearSetup = pi.GetIpcSubscriber<int, object?>("Entwine.ClearSetup");
        SubscribeIpc(pi.GetIpcSubscriber<string, object?>("Entwine.LocalSetupChanged"),
            setup => Mediator.Publish(new EntwineSetupMessage(setup)));
        SubscribeIpc(pi.GetIpcSubscriber<object?>("Entwine.Disposing"), OnDisposing);
        SubscribeIpc(pi.GetIpcSubscriber<object?>("Entwine.Ready"), CheckAPI);

        CheckAPI();
    }

    // Empty is a complete answer here: the player shares nothing.
    // Bounded() turns anything over 40 000 characters into an empty setup, so nothing longer is ever sent.
    ValueTask<string> IEntwineCharacterIpc.CaptureSetupAsync(CancellationToken cancellationToken)
        => new(CaptureAuthoritativeAsync(_dalamudUtil, () => Bounded(_getLocalSetup.InvokeFunc()), cancellationToken));

    bool IEntwineCharacterIpc.TryApplyOnFrameworkThread(int objectIndex, string setup)
        => CallIpcOr(() =>
        {
            _dalamudUtil.EnsureIsOnFramework();
            if (string.IsNullOrEmpty(setup) || setup.Length > MaxSetupLength)
                _clearSetup.InvokeAction(objectIndex);
            else
                _setSetup.InvokeAction(objectIndex, setup);
            return true;
        }, false, "Could not apply Entwine data for object index {objectIndex}", objectIndex);

    bool IEntwineCharacterIpc.TryClearOnFrameworkThread(int objectIndex)
        => CallIpcOr(() =>
        {
            _dalamudUtil.EnsureIsOnFramework();
            _clearSetup.InvokeAction(objectIndex);
            return true;
        }, false, "Could not clear Entwine data for object index {objectIndex}", objectIndex);

    protected override IpcConnectionState EvaluateState()
        => EvaluateAvailableState(() => _apiVersion.InvokeFunc() is { Item1: 1, Item2: >= 0 }
            ? IpcConnectionState.Available
            : IpcConnectionState.VersionMismatch);

    // OnConnectionStateChanged and OnDisposing as in IpcCallerHonorific, with PairChangeType.Entwine.
}
```

`PlayerData/Integrations/Character/EntwineIntegration.cs`

```csharp
internal sealed class EntwineIntegration(IEntwineCharacterIpc ipc)
    : SingleFieldCharacterIntegration(FieldDefinition),
        IFrameworkCharacterApplyStep,
        IPluginStateCleanup
{
    private readonly PlayerStringCaptureSlot _captureSlot = new(FieldDefinition, ipc.CaptureSetupAsync);

    // Does not depend on mods or appearance, so it can be applied before the baseline.
    internal static readonly PlayerStringCharacterFieldDefinition FieldDefinition = new(PairChangeType.Entwine, 750,
        static data => data.EntwineData, static (data, value) => data.EntwineData = value, true);

    public override string DisplayName => "Entwine";
    public override LocalCaptureSlot CaptureSlot => _captureSlot;
    public IpcConnectionState IpcState => ipc.State;

    public override void Subscribe(LocalChangeSubscriptionContext context)
    {
        context.On<EntwineSetupMessage>(message => _captureSlot.Invalidate(message.NewSetup));
        context.OnIntegrationReady(FieldDefinition.Type, () => _captureSlot.Invalidate());
        context.OnIntegrationDisabled(FieldDefinition.Type, () => _captureSlot.Invalidate(string.Empty));
    }

    // ApplyOnFrameworkThread and RestoreAsync as in HonorificIntegration.
}
```

And the wiring:

- `Services/Mediator/Messages.cs`: `public record EntwineSetupMessage(string NewSetup) : MessageBase;`
- `SyncIntegrationServiceCollectionExtensions`: one `AddIntegration<EntwineIntegration, IpcCallerEntwine, IEntwineCharacterIpc>` line.
- `IntegrationRegistry`: added to `SchemaFields`, `CaptureIntegrations`, `AfterPenumbraManipulation` and
  `PluginStateCleanups`. Order among the others does not matter to Entwine.
- `CharaDataFileHandler.ProjectPlayerData`: the field is emptied, like Pulsar's, so saved character data never
  carries a setup.
- `SettingsUi`: one row in the optional plugin list, shown only to users who have Entwine installed. It is
  looked up through `IpcManager.FindService`, like Intoner, so `IpcManager` itself is untouched.

## Privacy and consent

This is an adult plugin, so I would rather it err on the quiet side.

- **Off until asked for.** A player's setup is only handed to Lightless after they tick "Share my setup with my
  pairs" in Entwine. Until then `GetLocalSetup` returns an empty string.
- **Only what is on.** Parts the player switched off are not in the string at all.
- **Receivers choose too.** Each player can switch off the use of received setups in Entwine. Your pause and
  pair permissions apply to this field as to any other.
- **Please leave it out of `OptionalPluginWarnings`.** That list tells a user that a pair uses a plugin they do
  not have. For this plugin, that would tell people something about a pair that the pair may not want told. A
  user without Entwine should simply notice nothing.
- If you want a setting on your side as well, for example a global "sync Entwine data" switch or a per-pair
  permission, I am glad to build to whatever you prefer.

## Safety on the receiving end

A received setup is untrusted input, and Entwine treats it that way.

- The string is length-checked, unpacking stops at 200 kB, every number is forced into a fixed range, and the
  number of parts is capped (4 plugs, 8 sockets, 4 hands, 12 reacting bones per socket).
- It is never written to disk and never passed on.
- It can only change how the sender's own character is set up on the receiver's screen. It cannot reach
  another character, a file, a mod or a setting.
- Entwine only ever changes bone poses in memory, for the frame being drawn, and puts them back. Its main
  switch turns all of it off.
- These paths are covered by offline tests in the repository (`Entwine.Tests`, `PairTests` and `ShareTests`),
  including hostile strings and an index being taken over by another character.

## What I am offering

- The pull requests for LightlessAPI and LightlessClient, written to your conventions, and changes to them
  until you are happy.
- Changes to Entwine's IPC if you would like it shaped differently.
- A test build of Entwine and a second pair of hands for testing.

## Questions for you

1. Is an 18+ plugin something you are willing to integrate at all? If not, I would rather know before
   building anything on your side.
2. As far as I can see the server only needs a rebuild against the updated API. Is that right?
3. Do you want a Lightless-side switch or pair permission for this field?
4. The branch is cut from `dev-next2`. Is that the right base for the pull requests?

Thank you for reading, and for Lightless.
