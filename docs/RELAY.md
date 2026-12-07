# The mailbox (Entwine.Relay)

Entwine's own pairing lets two players hand each other the setups of their characters without any other plugin.
The two plugins never talk to each other directly. Each leaves its setup, locked, in a small mailbox on the
internet, and picks the other's up from there. This page says what that mailbox is, what it gets to see, and how
to run one.

Pairing is off until a player switches it on (settings window, Pairs page). While it is off, Entwine makes no
connection to the mailbox or to anything else.

## How pairing works

1. One player asks: they right-click the other's character and choose **Send Entwine Pair Request**, or target
   them and press **Pair** on the Pairs page.
2. Their plugin makes a one-time key pair and leaves a *promise* (a hash of its public key) at a meeting place on
   the mailbox. The address of the meeting place is a hash of the two characters' names and home worlds, so both
   plugins find it without being told.
3. With **Accept pair requests** on, the other player's plugin looks into the meeting places of the players near
   it every few seconds, finds the promise, and shows a notification with **Accept** and **Decline**. Pressing Pair
   at each other works as well, and is how older versions pair.
4. Accept: that plugin leaves its own promise, and once a plugin holds the other's promise it leaves its key.
   Because both promises are made before either key is shown, nobody in between can choose a key to suit.
   Decline: it leaves a "no" in its own box at the meeting place, and the asking side stops at once.
5. From the two keys each plugin works out the same secret (ECDH on P-256, then HKDF over everything both sides
   said) and saves it: asking and accepting were the yes.

Once two plugins really are paired with each other, nobody else can read or change what they send. What the two
players cannot check is that they did pair with each other: earlier versions showed three words for them to
compare, and Entwine no longer does. So whoever runs the mailbox could pair with each side under the other's name,
and so could somebody who knows both names and gets to the meeting place first. Pair through a mailbox you trust.

**Being found** is a separate switch, off until a player turns it on. While it is on, the plugin leaves a small
mark under its own character's name and home world (a hash of them), writes it again every minute, and takes it
back when the switch goes off. It also looks for the marks of the players near it, and lists who has the switch on
too. Only players near you are looked up, and only while your own switch is on. A mark is no proof: its address
is public and the first writer owns the box, so somebody else could put one up under a name, or take the place of
one. Players who already had pairing on before requests came keep requests off until they switch them on.

**Auto-pair with people my sync plugin syncs me with** is a third switch, off until a player turns it on. It
notices the players near you that Lightless, Snowcloak, PlayerSync (or a Mare fork) syncs you with, as a pair or
through a syncshell, if they have the switch on too, and asks each of you once whether to pair: one click on each
side the first time, and nothing is paired without both:

1. A few seconds apart, the plugin asks each sync plugin over Dalamud IPC which characters it syncs
   (`<Plugin>.GetHandledAddresses`). A sync plugin that is not there, or answers wrongly, counts as syncing nobody.
2. For each of those players near you who is not paired with you yet, the plugin leaves a small mark at the
   meeting place of your two names (one more box there, next to the promise and key boxes), writes it again every
   minute, and takes it back once it no longer wants to pair. It looks every few seconds at the same place for the
   other side's mark. No mark goes up for a player you are already paired with, unless that pair has come apart
   (the other side's last word was an empty setup, or the pair's box no longer opens or is held elsewhere).
3. When both marks are up, the side whose name comes first in an ordinal comparison shows an "Auto-pair"
   notification with Accept and Decline ("Emi Ouroboros (synced through Lightless) also uses Entwine. Pair with
   them?"), even with pair requests off. Nothing starts by itself: only after a click on Accept does it send a
   request, which is the normal keyed handshake above.
4. The other side shows that request as the same notification, again only while its own switch is on and only for
   a player its own sync plugin syncs it with. It never answers by itself: only a click on Accept pairs.
5. On either side, declining, or letting the notification run out, takes that side's mark down (which ends an
   attempt the other side had started) and keeps that player away until the switch goes off and on. An accepted
   attempt that fails, or that its user cancels, is asked about again after a few minutes, with a new click.
6. Auto-pairs are saved like other pairs, so meeting again needs no new handshake (the clicks are needed once), and
   show apart on the Pairs page, where each can be paused (it then gets nothing from you) or removed. A pair that
   stands is never made again by itself; one that has come apart is only made anew through a fresh notification
   that both sides accept. A removed one is not asked about again until the switch goes off and on. Switching it
   off removes every auto-pair at once, each told as a last word that it gets nothing more; pairs made by asking
   stay. A pair made by asking is never turned into an auto-pair, nor doubled by one.

The mark proves nothing either: anybody who knows both names could put one up, and ask under one of them. That is
why neither side starts or answers without its user's click. A notification that names a synced player still
leads to whoever answers at the meeting place: the mailbox, or somebody who knows both names and gets there
first, could pose as that player, on either side, exactly as with a plain request (see above). Accept only
someone you expect.

## After pairing

Each side keeps one box per pair for its own setup:

- The **address** of the box is an HMAC of the pair's secret and the sender's name, cut to 32 hex digits. Only
  the two plugins can work it out.
- The **content** is the setup code, the sender's name and the time, locked with AES-256-GCM under a key that
  also comes from the pair's secret. The address is bound into the lock, so a box moved to another address does
  not open.
- A plugin writes its box when its setup changes, and again every 15 minutes so it does not run out. For a pair
  in sight it writes a quarter of a second after the last change, so a slider being dragged is one write, not
  fifty; for pairs who are away, after eight seconds of quiet.
- It looks into a pair's box for as long as that pair's character is in sight, and asks the mailbox to hold the
  question for up to 20 seconds while nothing is new. The answer comes the moment the box is written, so a
  change shows on the other side well within a second. A mailbox that cannot hold a question is asked every
  2 seconds instead.
- A box older than the one already seen is ignored, so an old box played back is not taken for news.
- Switching "share" off for a pair, removing a pair, or switching pairing off writes an empty setup as a last
  word, so the other side stops using what it had.

### Companions: a second box per pair

With companions out (and "Pairs see my companions" on), a plugin also says which of them are out, in a second box
per pair and side: a setup box like the first, at an address of its own (an HMAC of the pair's secret, the label
`entwine/companions/v1` and the sender's name), locked the same way. It holds a few hundred bytes (under a kilobyte
with four companions out): each companion's name, its look by the game's own numbers (no mods), whether it follows
or where it stays, where it last came to rest while following (and where its owner stood then; said once per stop,
never while it walks), and what it plays. Where a companion walks is never sent; the other side works it out from
where its owner walks on that screen. The box is written only to pairs in sight, only once there was something to
say, and again when that changes (a click, a stop) or every two minutes while any is out, so a box whose plugin
stopped without a word is recognised as stale. An older plugin never looks at that address. Nothing on the mailbox
changed for this.

A companion Glamourer dressed also sends its exact look (Glamourer's own text for its state, usually 1 to 3 KB) in a
*look box*: one per companion that can be out, per pair and side, at addresses of their own (label
`entwine/companion-look/v1/<n>`), locked like the others. The companion box names each look by a short fingerprint;
a look is written once per pair in sight when it changes, and read once by a pair that shows that companion. A look
too big for a box is not sent; the pair then sees the plain look. Nothing on the mailbox changed for this either.

## What hands are doing: live boxes

With "Grab" on, a plugin also tells its pairs in sight what its player's hands are doing right now, so the other
side can show the same. It goes into a third sort of box, a *live box*:

- One per pair and direction, at an address and under a key that both come from the pair's secret (apart from the
  setup box's, and of another sort), locked with AES-256-GCM like a setup. It is always 349 bytes, whatever it
  says, so its size tells nothing.
- It holds a picture of the moment, not a stream: the last few pats and slaps, each with a number and how long
  before the write it happened, and the holds that go on. A box written over before it was read so loses nothing.
  Where on the body, how hard, which way and how far a hold pulls are inside, locked; a third character is named
  by a few bytes only the pair can make sense of.
- It is written when something happens (to the one touched at once, and up to four times a second while a hold
  is dragged; to a pair who only watches less often), and again every second while a hold goes on. The plugin
  keeps count of its own requests and slows down before the mailbox would have to refuse.
- It is read with a held question, like setups, on a round of its own: trouble there never holds up a setup.
- The mailbox says how long ago each live box was written. A slap is only played if it happened no more than
  0.4 s ago by that clock; a hold is only taken up from a box younger than a second, and ends when a newer box
  no longer has it, when nothing was heard of it for 3 s, or when the box has run out. A box whose own time is
  more than a minute off is not believed. So whoever runs the mailbox can at the worst show once more a slap of
  the last minute to a plugin that just started, or keep a hold showing for 3 s; it can never make an act up.
- The receiving plugin decides by its own player's settings whether an act may be: only on a place switched on
  for it, no harder than its owner allows, only from a pair it shares with. On a third character only if that
  character's setup came from its own player, who lets pairs watch.
- A mailbox says in its greeting that it carries live boxes. One that does not is never written to or asked for
  any, and grabs and slaps then show on the player's own screen only.

## What the mailbox sees

- Boxes of up to 4096 bytes under addresses that mean nothing to it. It cannot open them, and no request ever
  carries a character's name, a world, an account or a content id.
- The internet address of whoever writes or reads, as every web server does, and when. From that, whoever runs
  the mailbox could tell that two internet addresses use the same pair of boxes, and at what times.
- While two players pair, the address of their meeting place. It is a hash of the two characters' names and home
  worlds. Names cannot be read out of it, but somebody who runs the mailbox and already suspects which two
  characters are pairing could check that guess against it. Meeting places are gone after three minutes.
- With pair requests on: the meeting-place addresses a plugin looks up for the players near it, every few
  seconds. They are hashes of pairs of names, so whoever runs the mailbox and has a list of names could work out
  who was near whom.
- With being found on: the mark under the character's name. Anybody, not only the mailbox, who knows the name and
  home world can look up whether that character uses Entwine and has the switch on.
- With auto-pair on: every few seconds a look at your two names' meeting place for each player near you that a
  sync plugin syncs you with, and a mark there for each of them you are not paired with yet (or whose pair with you has come apart, or was paused on their side). Like the meeting places themselves, these are hashes
  of pairs of names: whoever runs the mailbox and has a list of names could work out who was near whom, and that
  the two use a sync plugin together. Which sync plugin, or what it syncs, never leaves your computer.
- While pairing is on, about once a minute: a random token the plugin makes each time pairing goes on (so after
  every start of the game, too), to count how many are online. The mailbox keeps each token in memory only, for
  two and a half minutes after it was last sent, next to the caller's internet address (only to limit how many
  one address can add), and then forgets it. It is not tied to any box or name, and never written to disk. From
  it, whoever runs the mailbox could tell how long one internet address had pairing on.
- With grabbing and slapping on: live boxes of 349 bytes each under addresses that mean nothing to it, written
  while two paired players in sight of each other touch. It cannot open them. From when they are written, whoever
  runs the mailbox could tell when two internet addresses touch, and roughly whether it was one touch or a hold
  (one write, or one every second, or several a second while dragging); never where, how hard, or on whom of
  those nearby. A live box is kept in memory only, and is gone 20 seconds after it was last written.
- It keeps no log of addresses or contents. The only thing it writes to disk is the setup boxes themselves, so
  a restart does not empty them. The online tokens and the live boxes are never written anywhere.

What it cannot do, between two players who really are paired with each other: read a setup, change one without
the receiver noticing, or write into a box somebody else wrote first. What it could do while two players pair is
said above: stand in between them.

What it can do: refuse service, delete boxes, or keep someone from pairing by sitting at their meeting place.
None of that reveals anything; pairing then simply does not work.

## Running one

The mailbox is `Entwine.Relay`, an ASP.NET Core program with no database and no accounts. Everything it holds is
in memory, with the setup boxes saved to one file.

With Docker, behind the Traefik that already serves the website (this is what `compose.yml` in this folder does,
for `relay.entwine.kyuwu.com`):

```
docker compose up -d --build
```

The name has to point at the server (an A record for `relay.entwine.kyuwu.com`). If the name goes through a
proxy such as Cloudflare, switch the proxy off for it ("DNS only"): the mailbox limits how often one caller may
ask, and behind such a proxy all players would look like a handful of callers.

Without Docker:

```
dotnet run --project Entwine.Relay -c Release -- --urls http://127.0.0.1:8080
```

and put a web server with a certificate in front of it. Players' plugins only talk to `https://` addresses
(plain `http://` is accepted for `localhost` alone, for trying things out).

Settings, as environment variables:

| Name | Meaning |
| --- | --- |
| `ASPNETCORE_URLS` | Where it listens, e.g. `http://+:8080`. The container listens on 8080 without it. |
| `ENTWINE_DATA` | File the setup boxes are saved to every five minutes (when something changed) and on shutdown. Unset: nothing is kept across a restart, and plugins fill their boxes again by themselves within 15 minutes. |
| `ENTWINE_TRUST_PROXY` | When it runs behind a reverse proxy: the proxy's own addresses or networks, separated by commas (e.g. `172.30.255.254`), or `1` for any peer. The caller is then the last address in `X-Forwarded-For`, believed only from those. Leave it unset when it faces the internet directly. |

To use another mailbox than Entwine's own, both players of a pair put its address in the settings window: Pairs
page, "The mailbox".

## What it answers

| Request | Answer |
| --- | --- |
| `GET /` | `{"name":"entwine-mailbox","version":1,"wait":25,"online":1,"live":1}`. `wait` is how many seconds a read may be held; a mailbox that does not say so is not asked to hold one. `"online":1` says it counts who is online; a mailbox that does not say so (an older one) is never asked, and the plugins simply show no number. `"live":1` says it carries live boxes; one that does not say so is never asked for any. |
| `PUT /v1/live/{address}` and `POST /v1/live/read` | As for the two sorts of box below, for live boxes. Each box found is answered with `"age"` as well: how many milliseconds ago it was last written. |
| `PUT /v1/meet/{address}` and `PUT /v1/box/{address}`, body: the bytes, header `X-Write-Token` | `{"etag":"..."}`. `403` when somebody else wrote this box first, `413` when it is too large, `507` when the mailbox is full, `400` for anything malformed. |
| `POST /v1/meet/read` and `POST /v1/box/read`, body `{"ids":[...],"have":{"address":"etag"},"wait":20}` | `{"found":{"address":{"etag":"...","data":"base64"}},"same":["address"]}`. A box that is not there is in neither list. At most 64 addresses at a time. With `wait` (seconds, at most 25; left out or 0 for an answer at once) the answer is held while every box asked about is as the caller has it, and sent the moment one of them is written. One caller may have 8 questions held at a time; a ninth is answered at once. |
| `POST /v1/online`, body `{"token":"..."}` or `{"token":"...","gone":true}` | `{"online":37}`: how many tokens were sent in the last two and a half minutes, this one included. A token stays with the address that sent it first; the same token from another address counts as a new one there, under that address's own limit. `gone` takes the token off at once (only what that address itself sent). `400` for anything malformed. |

An address, and an online token, is 32 lowercase hex digits. The write token is any 16 to 128 characters; the first one used for a box
owns it until the box runs out. Plugins derive theirs from random bytes kept in their own settings.

Limits: a meeting box holds 256 bytes and lasts 3 minutes; a setup box holds 4096 bytes and lasts 30 days after
its last write. A request may carry at most 16 KB. One caller (an IPv4 address, or an IPv6 /64) may make 120
requests at once and 3 per second after that, have at most 32 going at the same time, and make 256 new setup boxes
a day and 64 new meeting boxes every 3 minutes (writing its own boxes again does not count); beyond any of these
the answer is `429`. There is room for 20 000 meeting boxes and 50 000 setup boxes, which is about 230 MB at the
very most. A live box holds 512 bytes and lasts 20 seconds after its last write; there is room for 20 000 (10 MB
at the most). Requests for live boxes come out of an allowance of their own, apart from all of the above: 60 at
once and 15 per second after that, and 256 new live boxes every ten minutes, so neither sort of traffic can
starve the other. One caller counts at most 16 online tokens at a time, and the mailbox at most 200 000.

## Checked how

`Entwine.Tests` runs pairing between two plugins through a mailbox in memory: the arithmetic, the exchange,
somebody in the middle who swaps keys or plays both sides, boxes that are changed, played back or moved, and the
server's own rules. One round goes through the real server on the local machine. It also checks the online count
(tokens counted once, run out, capped per caller, two addresses never more than twice the cap however they share
tokens; through the real server; and an older mailbox, which is never asked), and auto-pairing's marks and the
asking of sync plugins that are missing, throw or answer wrongly. It checks live boxes as well: that one cannot be opened or passed off as a setup box, that what is over is not
played and nothing is played twice, that a box written over loses nothing, that a hold ends when its sender goes
quiet, who gets to see, a mailbox that lies about a box's age, the pace with four players all acting at once, an
older mailbox that carries none, and the server's own rules for them. `Entwine.Preview` then pairs two whole plugins
(settings, scene and all) and checks whose setup ends up on which character, and auto-pairs whole plugins: both on,
each side is asked once and nothing pairs until both accept, then exactly once; a request declined or left to
run out keeps that player away until the switch goes off and on; one side off or somebody not in the sync plugin's
list is never asked; a broken or missing sync plugin, a pair that already exists, pausing, removing, and the switch
going off; and a stranger who poses as a synced player, in either order of the two names, first or with the real
player on too, gets only a request shown, never a pair without a click, and never takes over a pair that exists.
