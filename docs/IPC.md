# Entwine IPC

For sync plugin authors. Each player picks which parts their own character has. These calls let a sync plugin
carry that choice to the player's pairs, the same way the Simple Heels and Honorific calls work.

Entwine sends nothing through this by itself: you ask for the local setup, move it your own way, and hand it to
Entwine on the other side. (Entwine's own pairing is separate and off by default; see [RELAY.md](RELAY.md).)

API version **1.0**, since Entwine 0.2.0.0.

## Calls

| Name | Kind | Signature | What it does |
| --- | --- | --- | --- |
| `Entwine.ApiVersion` | function | `() -> (int Major, int Minor)` | Returns `(1, 0)`. |
| `Entwine.GetLocalSetup` | function | `() -> string` | The local player's setup. Empty when there is nothing to share. |
| `Entwine.SetSetup` | action | `(int objectIndex, string setup)` | Uses this setup for the character at that object table index. Empty does the same as `ClearSetup`. |
| `Entwine.ClearSetup` | action | `(int objectIndex)` | Stops using a received setup for that character. |
| `Entwine.LocalSetupChanged` | event | `(string setup)` | The local setup changed. Carries the new value, which can be empty. |
| `Entwine.Ready` | event | `()` | Entwine has loaded. |
| `Entwine.Disposing` | event | `()` | Entwine is unloading. Received setups are gone after this. |

A new major version breaks callers; a minor one only adds. Check for `Major == 1`.

## The setup string

Treat it as opaque: store it, send it, hand it back unchanged.

- One line of ASCII: `ENT1:` and base64. Usually under 2 000 characters; Entwine refuses anything over 40 000.
- It holds the parts that are on and where others may touch, with bone names and settings. Not the player's own name
  or world, and nothing about what the character is doing. Another character's name can be in it: a hand put on them
  by dragging it there, as Entwine did before 1.7, keeps their name and the place.
- The same setup always gives the same string, so comparing strings tells you if anything changed.
- **Empty means "nothing to share"** (nobody is logged in). Pass it on like any other value, so pairs drop what they
  had.
- A setup with every part off is not empty. It means "I take no part".

What hands are doing from moment to moment never goes through sync plugins.

## Sending

```csharp
var getLocalSetup = pluginInterface.GetIpcSubscriber<string>("Entwine.GetLocalSetup");
var localChanged = pluginInterface.GetIpcSubscriber<string, object?>("Entwine.LocalSetupChanged");

string setup = getLocalSetup.InvokeFunc();      // "" when there is nothing to share
localChanged.Subscribe(newSetup => Queue(newSetup));
```

- `GetLocalSetup` works from any thread.
- `LocalSetupChanged` fires on the framework thread, only when the string really changed, and normally at most
  once a second.
- Both give the setup whenever a character is logged in; Entwine has no switch that turns sharing off.

## Receiving

```csharp
var setSetup = pluginInterface.GetIpcSubscriber<int, string, object?>("Entwine.SetSetup");
var clearSetup = pluginInterface.GetIpcSubscriber<int, object?>("Entwine.ClearSetup");

setSetup.InvokeAction(character.ObjectIndex, setupFromPair);
clearSetup.InvokeAction(character.ObjectIndex);
```

- Call `SetSetup` once the character is in the object table, from any thread. It takes effect next frame.
- The setup belongs to whoever is at that index right now. When they leave it is dropped, so call `SetSetup` again
  when they come back.
- Calling it again with the same string is cheap. `ClearSetup` on an empty index is fine.
- Use the index of the character in the world, not its GPose copy.

A received setup is never saved or passed on. Every value is clamped, parts are capped, and unpacking stops at
200 kB. It only changes the sender's own character on the receiver's screen. The receiver can turn received setups
off.

## Trying it without a sync plugin

`/entwine settings`, Tools page, "Pair sharing, tried out here": buttons that make these same calls, with your
target standing in for a pair.
