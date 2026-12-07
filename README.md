# Entwine

> **Entwine has been taken down and will not be continued.** Thank you to everyone who tested it.
> If you still have it installed, remove it in `/xlplugins` and remove the Entwine address from your
> Custom Plugin Repositories in `/xlsettings`.
>
> Copyright (c) 2026 Choco. All rights reserved. The source is visible for reading only; copying,
> modifying or redistributing any part of it is not permitted. See [LICENSE](LICENSE).

A Dalamud plugin for Final Fantasy XIV that lets characters actually touch. It links characters to each other
through their bones, on top of whatever animation is playing:

- **Hands** take hold of another character's hand when the two come close, and let go when they drift apart.
- **Touch**: a hand can rest on a shoulder, a waist, the back, the top of a head and more. Everyone switches on
  the places on their own body that others may touch, and whether their own hands reach out. You can also drag
  one of your hands onto a place in the game, where it stays whenever the two of you are close enough.
- **Hugs**: stand face to face close for a moment and the arms go round each other, one pair over the shoulders
  and the other round the waist, with the upper bodies leaning in and the heads beside each other. Both sides
  switch it on.
- **Grab, slap and pat**: hold a key and click on a place somebody has switched on for it. A click is a pat, a
  flick of the mouse a slap, harder the faster the flick; holding the button takes hold, and dragging pulls. Your
  own hand reaches out and does it, the body gives under it and swings back, and the upper body leans over for a
  place the arm would fall short of. Whose body it is decides where, and how hard at the most.
- **One thing at a time**: each hand does one thing at once. A grab or slap of your own comes first, then a hand
  you placed, then a hug, then holding hands, then reaching out on its own.
- **Plugs and sockets** (the adult parts of bodies built on the IVCS skeleton, plus mouth and tongue) bend toward
  each other, go in, and react to depth. Adult content only.
- **Toys** (adult content only): your toys follow what your own character feels, through Intiface Central on
  your own computer.
- **Companions**: characters of your own that you summon beside you. Each has its own look (yours, a Glamourer
  design, its own Penumbra collection and Customize+ profile), follows you, plays emotes and poses, does what you
  do if you like, can be targeted and looks at you, and can stand exactly in your place for an emote so that
  animations made for two line up. They exist on your computer only: nobody else sees them.
- **Your own parts**: any chain of bones can be a plug, any bone a socket, any limb a hand. You add them by
  clicking on the character's skeleton.
- **Your character, your choice**: you decide which parts your own character has. Pair with a friend in Entwine
  itself and your two plugins hand that to each other; a sync plugin that supports Entwine can pass it on too.

It works in GPose and in the normal world, and it runs after animation, physics, Customize+ and posing tools, so
it builds on what they did instead of fighting them.

This is an adult (18+) plugin. Everything for adults sits behind one switch, **Adult content (18+)** on the
General page of the settings window. It is off for new installs: then Entwine is hands, touch, hugs and pats,
nothing adult shows or does anything, and nothing adult is sent to your pairs. A body drawn as a Lalafell takes
no part in anything for adults, whatever the switch or any setup says; everyday touches work for everyone.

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
   for it. The sliders button beside a part holds the one or two settings most people touch, and for sockets and
   hands three more (X, Y, Z) that move the spot where the part takes hold, its "hitbox", for bodies where the bone
   does not sit quite where things should meet. While those are on screen, a pink ring on the body shows the spot.
2. **Scene** tab: "Add character" adds who takes part (your target, yourself, or anyone nearby). The **Party**
   switch adds your party for you.
3. Switch Entwine on. Parts link to the nearest matching part on another character by themselves.
4. What your hands do is on the **Touch** card of the My character tab, one switch a row: holding hands, hugs,
   reaching out, placed hands, and grabbing.

5. Grabbing, slapping and patting is its own switch as well: **Grab**, on the Scene tab. Then hold **Alt** and the
   places you may act on show as rings on the others: click for a pat, flick the mouse across one for a slap,
   hold the button to take hold and drag to pull. The left button is your left hand, the right button your right;
   with **Ctrl** instead, both hands go to both sides at once. Both keys can be changed on the General page of the
   settings, and "Keep on" on the Touch card shows the rings without a key. Not in combat.
6. What others may do to you is yours to say, on the Touch card of **My character**: above the places, choose
   Rest, Grab or Pat and slap, and tick the places for each. Nobody can do anything anywhere else. Further down
   are the hardest slap anybody may give you (a harder one lands as that one), how soft your body is, and whether
   your other pairs may see it.

7. **Companions** tab, between Scene and My character: "New" makes a companion, "Summon" puts it beside you. Click
   one in the list and everything about it shows in its own card: name, look, what it does, and the emote or pose
   it plays (the poses are in the same list: Stand pose, Sit (chair), Ground sit and Sleep, each with its
   numbers). On its line are Dismiss, a crosshairs button that targets it, and a pin that makes it stay or calls it.
   A summoned companion is also a character on the Scene tab, like anybody else.

Everything that is set once and left alone sits in the settings window: the gear button, or `/entwine settings`.

`/entwine off` stops all bone changes at once; `/entwine on` allows them again.

`/entwine guide` shows the short guide again.

`/entwine changelog` shows what each version brought ("What's new"). It also opens by itself once after an update.

## Toys

With adult content on, the **Toys** page of the settings window connects to
[Intiface Central](https://intiface.com/central/) running on your own computer, and only there: Entwine refuses
any address that is not on this computer. Your toys then follow what your own character feels: being entered,
entering, being touched, holding hands, being hugged, being grabbed (a steady level) or being slapped or patted (a
short pulse, as strong as it was hard). Each toy has its own start, maximum and curve, and one
ceiling holds for all of them. Nobody else can drive your toys, and nothing about them leaves your computer.

"Stop all toys" on that page, or `/entwine toys stop`, stops every toy at once. They also go still when you
change area or log out, when Entwine or adult content is switched off, after an error, and in combat unless you
say otherwise. The toy link is off until you switch it on.

## With pairs

Everything is worked out on your own computer from the characters you see, so what you see is only on your
screen. For somebody else to see the same, they run Entwine too, and both sides need to know what each
character has. There are three ways to get there.

**Pair in Entwine.** No other plugin needed. Open the settings window, go to the **Pairs** page and switch
pairing on. Then right-click a friend's character and choose **Send Entwine Pair Request** (or target them and
press **Pair**). They get a notification with Accept and Decline, and once they accept, your two plugins hand each
other the parts you chose for your own characters whenever you meet. Each pair can be switched to "share
nothing" or removed again on the same page, where you can also switch pair requests off, or let nearby Entwine users find
you. Next to "Connected" it says how many Entwine users have pairing on right now, and the main window shows the
same number small at the top right.

**Auto-pair.** With "Auto-pair with people my sync plugin syncs me with" on (Pairs page, off to begin with),
Entwine notices the players near you that Lightless, Snowcloak or PlayerSync syncs you with, if they have the
switch on too; nobody else is ever asked about. The first time, each of you gets an "Auto-pair" notification
("Emi Ouroboros (synced through Lightless) also uses Entwine. Pair with them?") and accepts it once, even with pair
requests off: one click on each side. After that the pair is remembered and never made again by itself; only if it
comes apart (the other side switched auto-pair off and on again, say) can a new notification come, and again it takes both clicks. Nothing
is paired without your own click on Accept. Declining, or letting it run out, keeps that player away until you
switch auto-pair off and on. As with any pair request, the mailbox or someone who knows both names could pose as a
synced player, so accept only someone you expect. Auto-pairs show in their own folded group, where each can be
paused or removed (a removed one stays away until you switch auto-pair off and on). Switching it off removes all
auto-pairs; pairs made by asking stay.

**What pairs see of grabs and slaps.** With "Grab" on at both ends, a pair you made in Entwine itself sees your
hand do it, and their body gives on your screen as on theirs: your plugin tells theirs what your hand does, and
theirs decides by its own player's settings whether that may be. Your other pairs nearby see it too if they are
paired with that person as well, unless that person switched "My pairs may see it" off. A pair you share nothing
with is told nothing and cannot touch you. A sync plugin carries setups only, so pairs who know you only through
one see none of it; and what you do to a character you set up by hand stays on your own screen.

The two plugins do not talk to each other directly. Each leaves its setup in a small mailbox on the internet,
locked so that only the other can open it. What hands are doing goes the same way, in small boxes of their own
that are gone after seconds. The mailbox cannot read a setup and is never told a character's name;
it does see your internet address, as any website does, with pair requests, being found or auto-pair on,
addresses worked out from the names of the players near you, once a minute a random token that only serves
to count who is online, and with Grab on, when you and a pair in sight touch each other (not where or how). Pairing is off until you switch it on, and while it is
off Entwine connects to nothing on the internet. How it works, what the mailbox sees, and how to run your own:
[docs/RELAY.md](docs/RELAY.md).

**Through a sync plugin.** Switch on "Share my setup through a sync plugin" on the My character tab. A sync
plugin that supports Entwine then picks up the parts you switched on and passes them to your pairs there; their
Entwine uses them for your character, and yours uses theirs. Each player decides for their own character and
nobody else's. What is passed on: the parts that are on, with their bones and settings, and nothing about what
your character does. It is off until you switch it on.

No sync plugin supports this yet. What Entwine offers them is described in [docs/IPC.md](docs/IPC.md).

**By hand.** For characters whose players do not run Entwine, switch on "Set up other characters by hand" on
the Tools page of the settings. An "Other characters" page appears where you decide what any other character has, saved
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

## The mailbox

`Entwine.Relay/` is the mailbox that pairing in Entwine goes through, served by the same `compose.yml` at
`relay.entwine.kyuwu.com`. See [docs/RELAY.md](docs/RELAY.md).

## Tests

The maths, the link logic, the bone writer, grabbing and slapping, the handling of setups from pairs, Entwine's own
pairing and what it tells pairs of hands are checked offline: the link logic and the bone writer against made-up skeletons laid out in memory the way the
game lays out its own, pairing between two plugins through a mailbox in memory (with somebody in the middle, too)
and once through the real mailbox server on the local machine:

```
dotnet build Entwine.Tests/Entwine.Tests.csproj -c Release
Entwine.Tests/bin/Release/net10.0/Entwine.Tests.exe
```

## Seeing the windows without the game

`Entwine.Preview` draws the plugin's real windows with Dalamud's own ImGui library, on made-up characters that
the real link engine works on, and saves every tab and page as a picture. A change to the look can be judged
before anybody loads the plugin. Before the pictures it pairs two whole plugins with each other and checks whose
setup ends up on which character:

```
dotnet run --project Entwine.Preview/Entwine.Preview.csproj -c Release -- some/folder
```

## Thanks

To the people behind Customize+, Ktisis, Brio and FFXIVClientStructs, whose open work showed where in the frame a
skeleton can be read and changed safely. The settings window borrows its layout from Lightless Sync: a list of
pages on the left, the page beside it. The colours are Entwine's own: pink for you, blue for the others.
