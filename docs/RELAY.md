# The mailbox (Entwine.Relay)

Entwine's own pairing lets two players hand each other the setups of their characters without any other plugin.
The two plugins never talk to each other directly. Each leaves its setup, locked, in a small mailbox on the
internet, and picks the other's up from there. This page says what that mailbox is, what it gets to see, and how
to run one.

Pairing is off until a player switches it on (settings window, Pairs page). While it is off, Entwine makes no
connection to the mailbox or to anything else.

## How pairing works

1. Two players stand in sight of each other. Each targets the other and presses **Pair**.
2. Each plugin makes a one-time key pair and leaves a *promise* (a hash of its public key) at a meeting place on
   the mailbox. The address of the meeting place is a hash of the two characters' names and home worlds, so both
   plugins find it without being told.
3. Once a plugin holds the other's promise, it leaves its key. Because both promises are made before either key
   is shown, nobody in between can choose a key to suit.
4. From the two keys each plugin works out the same secret (ECDH on P-256, then HKDF over everything both sides
   said), and from it three words. Both players see three words and compare them, in chat or out loud.
5. Same words: both press **They match**, and each plugin saves the secret. Different words, or the other player
   sees none: somebody else was at the meeting place, and the pair is not made.

The three words are what ties the pair to the two people. The mailbox cannot know who is who, and a stranger who
pretends to be the other character ends up with words the real one does not have.

## After pairing

Each side keeps one box per pair for its own setup:

- The **address** of the box is an HMAC of the pair's secret and the sender's name, cut to 32 hex digits. Only
  the two plugins can work it out.
- The **content** is the setup code, the sender's name and the time, locked with AES-256-GCM under a key that
  also comes from the pair's secret. The address is bound into the lock, so a box moved to another address does
  not open.
- A plugin writes its box when its setup changes, and again every 15 minutes so it does not run out. It looks
  into a pair's box when that pair's character comes into sight, and every 20 seconds while it stays (every 5
  seconds during the first minute, as long as nothing has come out of it yet).
- A box older than the one already seen is ignored, so an old box played back is not taken for news.
- Switching "share" off for a pair, removing a pair, or switching pairing off writes an empty setup as a last
  word, so the other side stops using what it had.

## What the mailbox sees

- Boxes of up to 4096 bytes under addresses that mean nothing to it. It cannot open them, and no request ever
  carries a character's name, a world, an account or a content id.
- The internet address of whoever writes or reads, as every web server does, and when. From that, whoever runs
  the mailbox could tell that two internet addresses use the same pair of boxes, and at what times.
- While two players pair, the address of their meeting place. It is a hash of the two characters' names and home
  worlds. Names cannot be read out of it, but somebody who runs the mailbox and already suspects which two
  characters are pairing could check that guess against it. Meeting places are gone after three minutes.
- It keeps no log of addresses or contents. The only thing it writes to disk is the setup boxes themselves, so
  a restart does not empty them.

What it cannot do: read a setup, change one without the receiver noticing, write into a box somebody else wrote
first, or pair two players with itself in the middle without their three words differing.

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
| `ASPNETCORE_URLS` | Where it listens, e.g. `http://+:8080`. |
| `ENTWINE_DATA` | File the setup boxes are saved to every five minutes and on shutdown. Unset: nothing is kept across a restart, and plugins fill their boxes again by themselves within 15 minutes. |
| `ENTWINE_TRUST_PROXY` | `1` when it runs behind a reverse proxy: the caller is then the last address in `X-Forwarded-For`. Leave it unset when it faces the internet directly. |

To use another mailbox than Entwine's own, both players of a pair put its address in the settings window: Pairs
page, "The mailbox".

## What it answers

| Request | Answer |
| --- | --- |
| `GET /` | `{"name":"entwine-mailbox","version":1}` |
| `PUT /v1/meet/{address}` and `PUT /v1/box/{address}`, body: the bytes, header `X-Write-Token` | `{"etag":"..."}`. `403` when somebody else wrote this box first, `413` when it is too large, `507` when the mailbox is full, `400` for anything malformed. |
| `POST /v1/meet/read` and `POST /v1/box/read`, body `{"ids":[...],"have":{"address":"etag"}}` | `{"found":{"address":{"etag":"...","data":"base64"}},"same":["address"]}`. A box that is not there is in neither list. At most 64 addresses at a time. |

An address is 32 lowercase hex digits. The write token is any 16 to 128 characters; the first one used for a box
owns it until the box runs out. Plugins derive theirs from random bytes kept in their own settings.

Limits: a meeting box holds 256 bytes and lasts 3 minutes; a setup box holds 4096 bytes and lasts 30 days after
its last write. One caller may make 90 requests at once and 1.5 per second after that; beyond it the answer is
`429`. There is room for 20 000 meeting boxes and 50 000 setup boxes, which is about 200 MB at the very most.

## Checked how

`Entwine.Tests` runs pairing between two plugins through a mailbox in memory: the arithmetic, the exchange,
somebody in the middle who swaps keys or plays both sides, boxes that are changed, played back or moved, and the
server's own rules. One round goes through the real server on the local machine. `Entwine.Preview` then pairs
two whole plugins (settings, scene and all) and checks whose setup ends up on which character.
