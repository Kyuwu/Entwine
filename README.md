# Entwine

A Dalamud plugin for Final Fantasy XIV that lets characters actually touch. It links characters to each other
through their bones, on top of whatever animation is playing:

- **Hands** take hold of another character's hand when the two come close, and let go when they drift apart.
- **Plugs and sockets** (the adult parts of bodies built on the IVCS skeleton, plus mouth and tongue) bend toward
  each other, go in, and react to depth.
- **Your own parts**: any chain of bones can be a plug, any bone a socket, any limb a hand. You add them by
  clicking on the character's skeleton.
- **Your character, your choice**: you decide which parts your own character has. A sync plugin that supports
  Entwine can pass that on to your pairs, and theirs to you.

It works in GPose and in the normal world, and it runs after animation, physics, Customize+ and posing tools, so
it builds on what they did instead of fighting them.

This is an adult (18+) plugin.

Website: https://entwine.kyuwu.com

## Install

1. In game, type `/xlsettings` and open the **Experimental** tab.
2. Under **Custom Plugin Repositories**, add this address and press the plus button, then save:

   ```
   https://raw.githubusercontent.com/Kyuwu/Entwine/main/repo.json
   ```

3. Type `/xlplugins`, search for **Entwine** and install it.

## Use

Type `/entwine` to open the window. The switch at the top right turns Entwine on and off.

1. **My character** tab: switch on what your own character has. Every part says whether your body has the bones
   for it. The sliders button beside a part holds the one or two settings most people touch.
2. **Scene** tab: "Add character" adds who takes part (your target, yourself, or anyone nearby). The **Party**
   switch adds your party for you.
3. Switch Entwine on. Parts link to the nearest matching part on another character by themselves.
4. Hand-holding is its own switch on the Scene tab: **Hands**.

Everything that is set once and left alone sits in the settings window: the gear button, or `/entwine settings`.

`/entwine off` stops all bone changes at once; `/entwine on` allows them again.

## With pairs

Everything is worked out on your own computer from the characters you see, so what you see is only on your
screen. For somebody else to see the same, they run Entwine too, and both sides need to know what each
character has. There are two ways to get there.

**Through a sync plugin.** Switch on "Share my setup with my pairs" on the My character tab. A sync plugin that
supports Entwine then picks up the parts you switched on and passes them to your pairs; their Entwine uses them
for your character, and yours uses theirs. Each player decides for their own character and nobody else's. What
is passed on: the parts that are on, with their bones and settings. Not your name, and nothing about what your
character does. It is off until you switch it on, and Entwine itself still sends nothing anywhere: without such
a sync plugin, nothing leaves your computer.

No sync plugin supports this yet. What Entwine offers them is described in [docs/IPC.md](docs/IPC.md).

**By hand.** The settings window keeps the way Entwine worked before, on its "Other characters" page: with "Set
up other characters by hand" on (it is, to begin with), you decide there what any other character has, saved
under its name on your computer. "Copy code" and "Paste code" pass a character's setup along as one line of
text, by whatever means you like. A character that sends its own setup uses that one instead.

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

## Website

`web/` is the site at https://entwine.kyuwu.com: plain static files, served by `compose.yml` and `Caddyfile`
in this folder behind the server's Traefik. See [web/README.md](web/README.md).

## Tests

The maths, the link logic, the bone writer and the handling of setups from pairs are checked offline, the link
logic and the bone writer against made-up skeletons laid out in memory the way the game lays out its own:

```
dotnet build Entwine.Tests/Entwine.Tests.csproj -c Release
Entwine.Tests/bin/Release/net10.0/Entwine.Tests.exe
```

## Seeing the windows without the game

`Entwine.Preview` draws the plugin's real windows with Dalamud's own ImGui library, on made-up characters that
the real link engine works on, and saves every tab and page as a picture. A change to the look can be judged
before anybody loads the plugin:

```
dotnet run --project Entwine.Preview/Entwine.Preview.csproj -c Release -- some/folder
```

## Thanks

To the people behind Customize+, Ktisis, Brio and FFXIVClientStructs, whose open work showed where in the frame a
skeleton can be read and changed safely. The settings window borrows its layout from Lightless Sync: a list of
pages on the left, the page beside it. The colours are Entwine's own: pink for you, blue for the others.
