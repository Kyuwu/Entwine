# Entwine

A Dalamud plugin for FFXIV that lets characters touch: hands that hold, hugs, petting, and (18+) parts that fit together.

Website: https://entwine.kyuwu.com · Discord: https://discord.gg/aSdR25rjAg

## Features

- **Holding hands**: hands that come close take hold, and let go when you drift apart.
- **Hugs**: stand close, face to face, and you hug. Both of you switch it on.
- **Touch**: a free hand rests on a shoulder, a waist or a head. Everyone picks where others may touch them.
- **Placed hands**: drag one of your hands onto someone. It stays while you're close.
- **Pet and hold with the mouse** (switch it on first): hold Alt and click someone to pet them. Keep the button down to hold.
- **Companions**: characters of your own that follow you, hold hands and hug.
- **Pairing**: pair with a friend and your plugins share the parts you each chose.
- **Adult content** (18+, off until you switch it on): plugs and sockets that react to depth, and toys through Intiface Central.

It works in GPose and in the world, on top of animation, physics, Customize+ and posing tools. It changes only
poses in memory, never game files or mods.

## Install

1. Type `/xlsettings` and open **Experimental**.
2. Under **Custom Plugin Repositories**, add this address and save:

   ```
   https://raw.githubusercontent.com/Kyuwu/Entwine/main/repo.json
   ```

3. Type `/xlplugins`, find **Entwine** and install it.

## Use

1. `/entwine` opens the window. A short guide opens the first time; `/entwine guide` brings it back.
2. On **My character**, switch on what your character has. Only here to hold hands? Press **Hands only**.
3. Turn Entwine on with the switch at the top.
4. In **Settings > Pairs**, turn on pairing. Then right-click a friend and pick **Send Entwine Pair Request**.
5. The **Touch** card on My character has everything hands do, and where others may touch you.

`/entwine off` stops everything at once. `/entwine on` starts it again.

## Privacy

Entwine connects to nothing unless you turn on pairing. With pairing on, your setup and what your hands do go
through a small mailbox, locked so only your pair can read them. The mailbox is never told names, but does see your
IP address; see [docs/RELAY.md](docs/RELAY.md).

Toys talk only to Intiface Central on your own computer. While adult content is off, nothing adult is shown or
sent. A body drawn as a Lalafell never takes part in adult content.

## Sync plugins

A sync plugin that supports Entwine can carry your setup to your pairs there (Settings > Sharing). None does yet.
The calls are in [docs/IPC.md](docs/IPC.md).

## Building

Needs the .NET 10 SDK and a Dalamud dev install (XIVLauncher).

```
dotnet build Entwine/Entwine.csproj -c Release
```

Offline tests, on made-up skeletons and a mailbox in memory:

```
dotnet build Entwine.Tests/Entwine.Tests.csproj -c Release
Entwine.Tests/bin/Release/net10.0/Entwine.Tests.exe
```

`Entwine.Preview` draws the real windows without the game and saves them as pictures:

```
dotnet run --project Entwine.Preview/Entwine.Preview.csproj -c Release -- some/folder
```

`Entwine.Relay/` is the mailbox and `web/` the website, both served by `compose.yml`. See
[docs/RELAY.md](docs/RELAY.md) and [web/README.md](web/README.md).

## Thanks

To the people behind Customize+, Ktisis, Brio and FFXIVClientStructs, whose open work showed where a skeleton can
be read and changed safely. The settings layout borrows from Lightless Sync.
