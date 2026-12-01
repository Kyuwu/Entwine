# Entwine

A Dalamud plugin for Final Fantasy XIV that lets characters actually touch. It links characters to each other
through their bones, on top of whatever animation is playing:

- **Hands** take hold of another character's hand when the two come close, and let go when they drift apart.
- **Plugs and sockets** (the adult parts of bodies built on the IVCS skeleton, plus mouth and tongue) bend toward
  each other, go in, and react to depth.
- **Your own parts**: any chain of bones can be a plug, any bone a socket, any limb a hand. You add them by
  clicking on the character's skeleton.

It works in GPose and in the normal world, and it runs after animation, physics, Customize+ and posing tools, so
it builds on what they did instead of fighting them.

This is an adult (18+) plugin.

## Install

1. In game, type `/xlsettings` and open the **Experimental** tab.
2. Under **Custom Plugin Repositories**, add this address and press the plus button, then save:

   ```
   https://raw.githubusercontent.com/Kyuwu/Entwine/main/repo.json
   ```

3. Type `/xlplugins`, search for **Entwine** and install it.

## Use

Type `/entwine` to open the window.

1. **Scene** tab: add the characters that take part (your target, yourself, or anyone nearby). "Add my party
   automatically" does it for you.
2. Press the big button so it reads **Entwine is ON**. Parts link to the nearest matching part on another
   character by themselves.
3. **Set up** tab: tick what each character has. Every part says whether that body has the bones for it. "Adjust"
   holds the one or two settings most people touch.
4. Hand-holding is its own switch on the Scene tab: "Hands hold each other when close".

`/entwine off` stops all bone changes at once; `/entwine on` allows them again.

## With friends

Everything is worked out on your own computer from the characters you see. Nothing is sent anywhere, so what you
see is only on your screen. For a friend to see the same, they install Entwine too; each side then works out the
same links by itself. "Copy code" and "Paste code" on the Set up tab pass a character's setup along as one line
of text, by whatever means you like.

## What it changes

Only the pose of skeletons in memory, for the current frame, and only while the main switch is on. It changes no
game files and no mods. Where a posing tool holds a pose between frames, Entwine undoes its own change every frame
before redoing it, so switching it off leaves the pose exactly as it was.

If a game patch moves the function it hooks, the plugin switches itself off and says so instead of guessing.

## Building

Needs the .NET 10 SDK and a Dalamud development install (XIVLauncher).

```
dotnet build Entwine/Entwine.csproj -c Release
```

The plugin ends up in `Entwine/bin/Release/`, with `Entwine/latest.zip` next to it for a release.

## Tests

The maths, the link logic and the bone writer are checked offline, the latter two against made-up skeletons laid
out in memory the way the game lays out its own:

```
dotnet build Entwine.Tests/Entwine.Tests.csproj -c Release
Entwine.Tests/bin/Release/net10.0/Entwine.Tests.exe
```

## Thanks

To the people behind Customize+, Ktisis, Brio and FFXIVClientStructs, whose open work showed where in the frame a
skeleton can be read and changed safely.
