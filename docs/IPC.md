# Entwine IPC

For authors of sync plugins, and of plugins that play animations on several characters
([Playing an animation](#playing-an-animation)). Each player picks which parts their own character has. These calls let a sync plugin
carry that choice to the player's pairs, the same way the Simple Heels and Honorific calls work.

Entwine sends nothing through this by itself: you ask for the local setup, move it your own way, and hand it to
Entwine on the other side. (Entwine's own pairing is separate and off by default; see [RELAY.md](RELAY.md).)

API version **1.1**. The `Entwine.Anim` calls are new in 1.1 (Entwine 1.9); the rest is there since Entwine 0.2.0.0.

## Calls

| Name | Kind | Signature | What it does |
| --- | --- | --- | --- |
| `Entwine.ApiVersion` | function | `() -> (int Major, int Minor)` | Returns `(1, 1)`. |
| `Entwine.GetLocalSetup` | function | `() -> string` | The local player's setup. Empty when there is nothing to share. |
| `Entwine.SetSetup` | action | `(int objectIndex, string setup)` | Uses this setup for the character at that object table index. Empty does the same as `ClearSetup`. |
| `Entwine.ClearSetup` | action | `(int objectIndex)` | Stops using a received setup for that character. |
| `Entwine.Anim.Hold` | action | `(int[] objectIndexes, bool followsSpeed)` | You play an animation on these characters. Entwine leaves their time and place to you for 2 seconds. |
| `Entwine.Anim.Speed` | function | `() -> float` | How fast your clock should go right now. 1 is normal. |
| `Entwine.Anim.Link` | function | `(int giver, int receiver, int spot) -> string` | Whose penis goes where in this animation. Empty when taken, else why not, in words to show. |
| `Entwine.Anim.Stop` | action | `()` | The animation is over. |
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

## Playing an animation

For a plugin that lines characters up and keeps their animations in time itself.

```csharp
var hold = pluginInterface.GetIpcSubscriber<int[], bool, object?>("Entwine.Anim.Hold");
var speed = pluginInterface.GetIpcSubscriber<float>("Entwine.Anim.Speed");
var link = pluginInterface.GetIpcSubscriber<int, int, int, string>("Entwine.Anim.Link");
var stop = pluginInterface.GetIpcSubscriber<object?>("Entwine.Anim.Stop");

// Every frame while it plays:
hold.InvokeAction(indexes, true);
elapsed += frameSeconds * speed.InvokeFunc();   // your clock, instead of the time since the start

// Once, after the first Hold. When it says why not, ask again in a second:
string why = link.InvokeFunc(giverIndex, receiverIndex, 0);

// At the end:
stop.InvokeAction();
```

Call all four on the framework thread.

**Hold.** While it lasts, Entwine's Sync and Adjust rest for these characters and speeds set by hand don't count. Each
call replaces the one before. It runs out 2 seconds after the last call, so call it every frame, or at least once a
second. At most 16 characters. In GPose, pass the indexes of the GPose copies.

**Speed.** In intimate mode the two players can go slower or faster, and it slows down around the climax.

- With `followsSpeed` true, Entwine plays the held characters at exactly the speed this call returns. Move your clock on
  by it and the two stay together. The value changes smoothly, between 0.2 and 1.7.
- With `followsSpeed` false, Entwine leaves the speed alone and this always returns 1. Use this if your clock can't
  change speed; else you would keep setting the animation back.
- It is this screen's speed. Two paired players share the pace, but their clocks can drift a little apart. Everyone on
  one screen stays together.

**Link.** Tells Entwine which opening the animation is made for, so it doesn't have to go for the nearest.

| Spot | |
| --- | --- |
| 0 | Vagina |
| 1 | Anus |
| 2 | Mouth |
| 3, 4, 5 | Left hand, right hand, breasts: not taken yet, the answer says so |

- Hold both characters first. A link ends with the hold. Someone who gives has one link; a new one replaces it.
  Someone left out of a Hold for a moment, as while they are drawn anew, loses theirs. Asking again every second is fine.
- It only chooses. It turns no part on, and nothing goes in from out of reach. Both need the part on in their own
  Entwine setup and adult content on, and a pick in the intimate menu goes over it.
- Both characters have to be in Entwine's scene. Partners your plugin spawns in GPose usually aren't.

## Trying it without a sync plugin

`/entwine settings`, Tools page, "Pair sharing, tried out here": buttons that make these same calls, with your
target standing in for a pair.
