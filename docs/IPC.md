# Entwine IPC

For authors of sync plugins. Entwine links characters through their bones, and each player decides which parts
their own character has. These calls let a sync plugin carry that choice from a player to their pairs.

Through this interface Entwine sends nothing anywhere by itself. (Its own pairing, which a player has to switch on, is a separate thing: see [RELAY.md](RELAY.md).) A sync plugin asks for the local player's setup, moves it by its own
means, and hands it to Entwine on the other side for the character it belongs to. It works the same way as the
Simple Heels and Honorific calls.

API version: **1.0**. Available from Entwine 0.2.0.0.

## The calls

| Name | Kind | Signature | What it does |
| --- | --- | --- | --- |
| `Entwine.ApiVersion` | function | `() -> (int Major, int Minor)` | Returns `(1, 0)`. |
| `Entwine.GetLocalSetup` | function | `() -> string` | The setup of the local player's character. Empty when there is nothing to share. |
| `Entwine.SetSetup` | action | `(int objectIndex, string setup)` | Uses this setup for the character at that object table index. An empty string does the same as `ClearSetup`. |
| `Entwine.ClearSetup` | action | `(int objectIndex)` | Stops using a received setup for that character. |
| `Entwine.LocalSetupChanged` | event | `(string setup)` | The local player's setup changed. Carries the new value, which can be empty. |
| `Entwine.Ready` | event | `()` | Entwine has loaded and can be called. |
| `Entwine.Disposing` | event | `()` | Entwine is unloading. Every received setup is gone after this. |

A major version change breaks callers; a minor one only adds. Check for `Major == 1`.

## The setup string

One line of ASCII text that only Entwine needs to understand. Treat it as opaque: store it, send it, hand it
back unchanged.

- It starts with `ENT1:`, followed by base64.
- A typical one is around 500 characters; many hand-made parts make it longer. Entwine refuses anything over
  40 000.
- It holds the parts that are switched on, with their bone names and settings. It holds no character name, no
  world, and nothing about what the character is doing.
- Since 0.10 it also says, for each place on the body, whether a hand may rest there, take hold there, or pat and
  slap there, and three things the body's owner has the last word on: the hardest slap, how soft the body is, and
  whether their other pairs may see it. An older Entwine ignores what it does not know. Nothing changes for a
  sync plugin: it is still one string to pass on. What hands are doing from moment to moment is not in it, and
  does not go through sync plugins at all: Entwine tells that only to pairs made in Entwine itself.
- The same setup always gives the same string, so comparing strings tells whether anything changed.

**Empty means "nothing to share"**: the player has not switched sharing on, or is not logged in. Pass the
empty value on like any other, so that pairs stop using a setup they received earlier.

A setup in which every part is off is *not* empty. It means "I take no part", and the other side honours it.

## Sending: the local player

```csharp
var getLocalSetup = pluginInterface.GetIpcSubscriber<string>("Entwine.GetLocalSetup");
var localChanged = pluginInterface.GetIpcSubscriber<string, object?>("Entwine.LocalSetupChanged");

string setup = getLocalSetup.InvokeFunc();      // "" when there is nothing to share
localChanged.Subscribe(newSetup => Queue(newSetup));
```

- `GetLocalSetup` can be called from any thread.
- `LocalSetupChanged` is raised on the framework thread, and only when the string really differs from the last
  one. It fires when the player finishes an edit, not while a slider is dragged, and normally no more than
  once a second.
- Sharing is off until the player ticks it in Entwine. Until then both give an empty string.

## Receiving: a pair's character

```csharp
var setSetup = pluginInterface.GetIpcSubscriber<int, string, object?>("Entwine.SetSetup");
var clearSetup = pluginInterface.GetIpcSubscriber<int, object?>("Entwine.ClearSetup");

setSetup.InvokeAction(character.ObjectIndex, setupFromPair);
clearSetup.InvokeAction(character.ObjectIndex);
```

- Call `SetSetup` once the character exists in the object table. Any thread will do; it takes effect on the
  next frame.
- Entwine ties the setup to the character that is at that index at that moment. If the character leaves, the
  setup is dropped by itself, and whoever takes the index over later does not get it. So call `SetSetup` again
  whenever the character appears again, as with other plugins.
- Calling `SetSetup` again with the same string is cheap and disturbs nothing.
- `ClearSetup` for an index that holds nothing is fine.
- Use the index of the character in the world, not of its GPose copy. Entwine finds the copy by itself.

## What Entwine does with a received setup

- It is never written to disk and never passed on.
- Every value is forced into a safe range before use, and the number of parts is capped. Unpacking stops at
  200 kB. A string that cannot be read is refused and leaves the character without a received setup.
- It only ever changes how the *sender's own character* is set up on the *receiver's* screen. It cannot touch
  another character, a file, or a setting.
- The receiving player can switch the use of received setups off, and the main switch still decides whether
  Entwine changes any bone at all.

## Trying it without a sync plugin

Entwine's settings window (`/entwine settings`) has a Tools page with a section "Pair sharing, tried out here".
Its buttons make these same calls through the same gates, with the current target standing in for a pair.
