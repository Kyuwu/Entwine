# Entwine

A Dalamud plugin for FFXIV that lets characters touch: hands that hold, hugs, petting, the animations for two in your
mods with one click, and (18+) parts that go in and react.

Website: https://entwine.kyuwu.com · Discord: https://discord.gg/aSdR25rjAg

**Custom Plugin Repositories**, add this address and save:

   ```
   https://raw.githubusercontent.com/Kyuwu/Entwine/main/repo.json
   ```

## 18+

Adult content is for players 18 and over, and off until you switch it on in **Settings > General**. While it is
off, nothing adult is shown, done or sent to pairs. A body drawn as a Lalafell or a child never takes part. The ready-made
parts need the IVCS skeleton. Intimate mode has its own switch on the **Intimate** tab.

## What it sends

Nothing, until you turn on pairing. Then it leaves locked boxes for your pairs in a small mailbox online: your
setup (18+ also the voice you picked, never a recording), the companions you have out, what your hands do, on others and on yourself, and in intimate mode the pace and
the climax timing, for that partner and for the pairs near you who have adult content on. Sync and Adjust go to the one you use them with. So does an animation you play
together: its title, how the two of you move, and which faces, sounds and effects belong to it, but never the mod or a
file of it. A solo or a dance goes to the pairs near you in the same way, without its title. What you play
with a pair also goes to the pairs near you, title and all, but it takes a piece from each of you to open: only who is paired
with both of you can, and sees it.
Nobody else can read any of this. With anything on that finds people near you (such as Others may ask me), it also
looks up the players near you by a hash of their names. The mailbox is never told names, but it does see your IP
address. Toys talk only to Intiface Central on your own computer. Details: [docs/RELAY.md](docs/RELAY.md).

## AI use

People ask whether Entwine is "vibe coded". It is not.

It is designed and planned by hand: what it does, how it works and what it has to get right were worked out over
weeks before being built. An AI coding assistant (Claude Code) is used to build faster. It wrote most of the tests
and helps write the code, to that plan. My poor 20 euro plan almost does more overtime work than me...

- A person decides what gets built and tests each release in the game.
- No AI runs in the plugin. Nothing you do in game is sent to an AI service.
Using AI is, in general, not a sin, and it's time we all grew up a little and accept that :)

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

## Thanks

To the people behind Customize+, Ktisis, Brio and FFXIVClientStructs, whose open work showed where a skeleton can
be read and changed safely. The settings layout borrows from Lightless Sync.

The voices are by LecheryAmoreVA, きみりんこ。素材（CV口谷亜夜） and Audio Elk (CC BY-SA 4.0, cut and evened out), the other sounds by SquishSuccubus,
That1LewdDude and sengjinn, most of them from the OpenNSFW SFX Pack, all used on the terms they shared them under. They
are in `Entwine/SoundPack` with a list that says who made each one; the plugin thanks them under What's new, Contributors.

## License

Copyright (C) 2026 Choco

AGPL-3.0-or-later: free to use, change and share, as long as what you release (or run as a mailbox for
others) stays under the same license with its source open. See [LICENSE](LICENSE). Versions up to 1.3.0.0 were
released under MIT; everything after is AGPL. The sounds in `Entwine/SoundPack` are not under the AGPL: each stays under
its maker's own terms, listed in `Entwine/SoundPack/pack.json`.
