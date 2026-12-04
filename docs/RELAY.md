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
- It keeps no log of addresses or contents. The only thing it writes to disk is the setup boxes themselves, so
  a restart does not empty them.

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
| `GET /` | `{"name":"entwine-mailbox","version":1,"wait":25}`. `wait` is how many seconds a read may be held; a mailbox that does not say so is not asked to hold one. |
| `PUT /v1/meet/{address}` and `PUT /v1/box/{address}`, body: the bytes, header `X-Write-Token` | `{"etag":"..."}`. `403` when somebody else wrote this box first, `413` when it is too large, `507` when the mailbox is full, `400` for anything malformed. |
| `POST /v1/meet/read` and `POST /v1/box/read`, body `{"ids":[...],"have":{"address":"etag"},"wait":20}` | `{"found":{"address":{"etag":"...","data":"base64"}},"same":["address"]}`. A box that is not there is in neither list. At most 64 addresses at a time. With `wait` (seconds, at most 25; left out or 0 for an answer at once) the answer is held while every box asked about is as the caller has it, and sent the moment one of them is written. One caller may have 8 questions held at a time; a ninth is answered at once. |

An address is 32 lowercase hex digits. The write token is any 16 to 128 characters; the first one used for a box
owns it until the box runs out. Plugins derive theirs from random bytes kept in their own settings.

Limits: a meeting box holds 256 bytes and lasts 3 minutes; a setup box holds 4096 bytes and lasts 30 days after
its last write. A request may carry at most 16 KB. One caller (an IPv4 address, or an IPv6 /64) may make 120
requests at once and 3 per second after that, have at most 32 going at the same time, and make 256 new setup boxes
a day and 64 new meeting boxes every 3 minutes (writing its own boxes again does not count); beyond any of these
the answer is `429`. There is room for 20 000 meeting boxes and 50 000 setup boxes, which is about 230 MB at the
very most.

## Checked how

`Entwine.Tests` runs pairing between two plugins through a mailbox in memory: the arithmetic, the exchange,
somebody in the middle who swaps keys or plays both sides, boxes that are changed, played back or moved, and the
server's own rules. One round goes through the real server on the local machine. `Entwine.Preview` then pairs
two whole plugins (settings, scene and all) and checks whose setup ends up on which character.
