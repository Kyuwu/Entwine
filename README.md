# Entwine

A Dalamud plugin for FFXIV that lets characters touch: hands that hold, hugs, petting, and (18+) parts that go in
and react.

Website: https://entwine.kyuwu.com · Discord: https://discord.gg/aSdR25rjAg

## Features

- **Holding hands**: hands that come close take hold, and let go when you drift apart. Three or four can close a
  ring, and walking hand in hand holds through turns.
- **Hugs**: stand close, face to face, and you hug. Both of you switch it on.
- **Touch**: a free hand rests on a shoulder, a waist or a head. Everyone picks where others may touch them.
- **Placed hands**: drag one of your hands onto someone. It stays while you're close.
- **Pet and hold** (switch it on first): hold Alt and click someone to pet them. Keep the button down to hold.
- **Companions**: characters of your own that follow you, hold hands and hug. Your pairs see them too.
- **Pairing**: pair with a friend, or with people Lightless, Snowcloak or PlayerSync syncs you with. Your plugins
  then share the parts you each chose.
- **Sync and Line up**: put someone's animation in step with yours, and draw them on your spot, facing the same
  way. A paired friend's screen does the same.
- **Adult content** (18+, off until you switch it on): plugs and sockets that react to depth, and bodies that
  respond, as much as each of you sets. Intimate mode starts once you're joined: a small menu sets the pace for
  both of you, lets the one giving pick where, and you finish together. Toys through Intiface Central follow along.

It works in GPose and in the world, on top of animation, physics, Customize+ and posing tools. It all happens in
memory on your screen. No game files or mods are changed.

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
4. The **Touch** tab has everything hands do, and where others may touch you.
5. To pair, turn on pairing in **Settings > Pairs**, right-click a friend and pick **Send Entwine Pair Request**.

`/entwine sync` and `/entwine lineup` work on the one you're with, else the nearest within 3 m.

`/entwine off` stops everything at once. `/entwine on` starts it again.

## 18+

Adult content is for players 18 and over, and off until you switch it on in **Settings > General**. While it is
off, nothing adult is shown, done or sent to pairs. A body drawn as a Lalafell never takes part. The ready-made
parts need the IVCS skeleton. Intimate mode has its own switch on the Touch tab, and **Settings > Intimate** can
keep it to your own screen.

## What it sends

Nothing, until you turn on pairing. Then it leaves locked boxes for your pairs in a small mailbox online: your
setup, the companions you have out, what your hands do (with Pet and hold on), and in intimate mode the pace and
the climax timing, for that partner only. Only you and that pair can read them. With pair requests on, it also
looks up the players near you by a hash of their names. The mailbox is never told names, but it does see your IP
address. Toys talk only to Intiface Central on your own computer. Details: [docs/RELAY.md](docs/RELAY.md).

## AI use

People ask whether Entwine is "vibe-coded". It is not.

It is designed and planned by hand: what it does, how it works and what it has to get right were worked out over
weeks before being built. An AI coding assistant (Claude Code) is used to build faster. It wrote most of the tests
and helps write the code, to that plan. My poor 20 euro plan almost does more overtime work than me...

- A person decides what gets built and tests each release in the game.
- No AI runs in the plugin. Nothing you do in game is sent to an AI service.

## Is the mailbox safe?

- Nothing is sent until you turn pairing on.
- There are no accounts and no login.
- What you share with a pair is end-to-end encrypted. The mailbox holds locked boxes it can't open, and is never
  told your name or world.
- It does see your IP address and when you connect, like any website.
- The weak spot: while two people pair, whoever runs the mailbox could pose as one of them. After that, nobody can.
  It has had no outside audit yet.

You don't have to take this on trust. The code is open under AGPL, so every fork and every mailbox someone else
runs has to stay open too, and you can run your own. Details: [docs/RELAY.md](docs/RELAY.md).

## About the author

Entwine is made by Choco, who mainly worked on Lightless Sync.

## For developers

Besides the mailbox, a sync plugin can carry your setup to your pairs there (Settings > Sharing). None does yet;
auto-pair only asks them who they sync you with. The calls are in [docs/IPC.md](docs/IPC.md).

Building needs the .NET 10 SDK and a Dalamud dev install (XIVLauncher). The tests run offline, on made-up
skeletons and a mailbox in memory. `Entwine.Preview` draws the real windows without the game and saves pictures.
`Entwine.Relay/` is the mailbox ([docs/RELAY.md](docs/RELAY.md)), `web/` the website ([web/README.md](web/README.md)).

```
dotnet build Entwine/Entwine.csproj -c Release
dotnet build Entwine.Tests/Entwine.Tests.csproj -c Release
Entwine.Tests/bin/Release/net10.0/Entwine.Tests.exe
dotnet run --project Entwine.Preview/Entwine.Preview.csproj -c Release -- some/folder
```

## Thanks

To the people behind Customize+, Ktisis, Brio and FFXIVClientStructs, whose open work showed where a skeleton can
be read and changed safely. The settings layout borrows from Lightless Sync.

The sounds are by SquishSuccubus, That1LewdDude and sengjinn, used on the terms they shared them under. They are in
`Entwine/SoundPack` with a list that says who made each one; the plugin thanks them under What's new, Contributors.

## License

Copyright (C) 2026 Choco

AGPL-3.0-or-later: free to use, change and share, as long as what you release (or run as a mailbox for
others) stays under the same license with its source open. See [LICENSE](LICENSE). Versions up to 1.3.0.0 were
released under MIT; everything after is AGPL. The sounds in `Entwine/SoundPack` are not under the AGPL: each stays under
its maker's own terms, listed in `Entwine/SoundPack/pack.json`.
