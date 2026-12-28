# The mailbox (Entwine.Relay)

Entwine's own pairing lets two players share their setups, their companions, what their hands do, intimate
mode and an animation played together, without any other plugin. The two plugins never talk directly: each leaves what it shares, locked, in a small
mailbox online and picks up the other's from there.

Pairing is off until a player turns it on (Settings, Pairs). While it is off, Entwine sends nothing online. It goes in
stages, each doing what the one before does and more: Off, By hand (you ask, below), Auto-ask (auto-pair, below) and Everyone
(below).

## Pairing

1. One player right-clicks the other and picks **Send Entwine Pair Request** (or targets them and presses **Pair**).
2. Their plugin makes a one-time key pair and leaves a promise (a hash of its public key) at a meeting place on the
   mailbox. The meeting place's address is a hash of both names and home worlds, so both plugins find it.
3. With **Accept pair requests** on, the other plugin checks the meeting places of nearby players every few
   seconds and shows **Accept** / **Decline**.
4. On Accept it leaves its own promise; each plugin shows its key only once it holds the other's promise, so nobody
   in between can pick a key to suit. Decline leaves a "no" and the asker stops.
5. Both work out the same secret (ECDH on P-256, then HKDF over the whole exchange) and save it.

Once two plugins are paired, nobody else can read or change what they send. What players can't check is that they
paired with each other: whoever runs the mailbox, or someone who knows both names and gets to the meeting place
first, could pose as the other side. Pair through a mailbox you trust.

**Being found** (off by default) leaves a mark under your name and home world (hashed), renewed every minute, and
looks for the marks of nearby players. Anyone who knows your name can check for it.

**Auto-pair** (the stage Auto-ask in Settings, Pairs; off by default) pairs you with people Lightless, Snowcloak or PlayerSync syncs you with, if they have
it on too. Entwine asks each sync plugin over IPC which characters it syncs (`<Plugin>.GetHandledAddresses`),
leaves a mark at your two names' meeting place, and when both marks are up asks one of you whether to send a pair
request; the other one gets that request. Nothing pairs without a yes on both sides (Send request, then Accept); then it
is the normal handshake above. Declining keeps that
player away until you let them back (Settings, Pairs, Auto-paired). Turning it off lets the auto-pairs rest: each gets an
empty setup as a last word and nothing after it, and the pair goes on when it is on again. A mark proves nothing, so the
same warning as above applies: accept only people you expect.

**Everyone** (off by default; needs a mailbox with brief boxes) pairs you with every player within 50 yalms who is on it
too, the nearest 16, without a question on either side. Each plugin keeps a mark in a meeting box under a hash of its
character's name and home world (`entwine/open/v1`), renewed every minute: a version and a public key (P-256), made anew each
time Entwine starts. Two who see each other's mark work out the same secret from the two keys, both names and the numbers the game's
server knows the two characters by (ECDH, then HKDF), with no more messages. The numbers are the same on every screen the two are
on and are never sent, so a mark left from afar under somebody's name comes to no secret its writer has: they can't tell by the
boxes beside whom you stand. There is no promise first, as nobody compares anything: whoever is in the same place, or was since the
two logged in, could leave a mark in a player's place. With the same player a pair is made anew three
times in a row at the most, and then once a minute, whatever their mark does. Such a pair is a light one. It is kept in memory only, ends two minutes after the two lost sight of each other
or at once when a mark is taken back, and takes none of the places of real pairs. In a duty or fight Entwine waits for, the
mark is taken back.

What light pairs get is written to brief boxes (see the limits), again every 4 minutes; changes to the setup go out once they
are 8 seconds old. Only the nearest 8 have live boxes. Their setup has nothing for adults, no kiss, no hug from behind, and
only the places head, shoulders, arms and back; the one who reads it cuts it down to that as well. They are never asked to play
an animation, get no exact looks of companions and hear of no companion's hand on a place for adults, and of what you play from Dances and Solo only what is not for adults.
With **Adult content with Everyone** on, the setup box says so. Once both boxes say it, each gets what a real pair does,
except that animations are not asked for. While one of the two does not, nothing for adults is put into their boxes at all.

## After pairing

- Each side has one box per pair for its setup. The address is an HMAC of the pair's secret and the sender's name;
  the content (setup, name, time) is locked with AES-256-GCM under a key from the same secret, bound to the
  address.
- A plugin writes its box when the setup changes (a quarter second after the last change for pairs in sight, eight
  seconds for pairs away) and every 15 minutes so it doesn't run out.
- It reads a pair's box while that pair is in sight, with the question held up to 20 seconds, so changes arrive
  within a second. An older box than the one already seen is ignored.
- Sharing nothing, removing a pair or turning pairing off writes an empty setup as a last word.
- The setup box also says, in one number, what the plugin can do with a pair, so that nobody is asked for something
  their Entwine does not know yet. The live box says that number again, and since 1.10.0 only there one thing more: that
  an animation for two stands still outside on this screen until a place is picked. That is said only while its switch,
  adult content and intimate mode are on, as it is a setting and not something a version can or cannot do.

**Companions** go in a second box per pair (another HMAC label, same lock): which companions are out, their look by
the game's own numbers (no mods), what they do, and where one came to rest while following (once per stop). Under a
kilobyte, written only to pairs in sight, on change and every two minutes. A companion Glamourer dressed also sends
its exact look (1 to 3 KB) in a look box of its own, written when it changes; one too big is not sent and the pair
sees the plain look.

**Live boxes** carry what happens right now: one per pair and direction, always 349 bytes, locked the same way,
written only to pairs in sight and read like setups. They are used for pets and holds, for hands and feet kept on things, for intimate mode, and for an animation played together. A
live box nobody writes is gone after 20 seconds.

**What hands do**: the last few pets and the holds going on, with where and how firmly,
inside the lock. It goes to the one touched and to your other pairs in sight (a pair on an older version
can still keep their own out of it). On your own body it goes to every pair in sight, also at a place that is closed to
others, but not in a round alone. Written when something happens and every second during a hold. A pet is played only if it happened within
0.4 s by the mailbox's clock, and a hold ends after 3 s without word. So a mailbox can at worst replay a recent pet
once, keep a hold showing for 3 s or a hand or foot on a thing for 10 s; it can't make one up. The receiver checks its own player's settings before
anything plays.

**Intimate mode**, with adult content and intimate mode on: while it is on with a pair, your live box for that partner holds one more record of 30 bytes. Nobody
else's box gets that one (what the other pairs near get of a round is below). It says whether the mode is on or over, the pace, a change number, and the climax: when it
starts (or how long ago it did) and which of you pressed it. Also which opening is picked, and since 1.8 whether it stays outside, whether the climax ends
inside or pulled out, and where it is aimed (the last pick is said again as a round begins). Since 1.9.2 it also says in one byte whether your own hips
rock by themselves when it is you who gives, and since 1.10.0 in another whether an animation of the Animations tab rests on your screen after a climax
until one of you goes on, and whether it stands still there just outside until one of you picks a place (Pause on Outside); plugins from before neither write nor read them. Written at once when something changes and every
second while the mode is on, also with no hands busy. The partner's plugin takes it only while its own screen
has the two of you in intimate mode, only within 3 s by the mailbox's clock, and never from a box older than the
last one it read. A record never starts intimate mode: each screen starts it from what it sees itself. So a mailbox
can at worst hold changes back or put the two screens a few seconds apart; it can't make a change up.

**A round, for those who watch** (since 1.9.2): while intimate mode is on, with a pair, a companion, somebody who is no pair or alone, the live box of every pair in sight who is not in it, whose plugin knows of it, and whose setup says adult content is on, holds one record of 30 bytes (kind 24). It says the same as the partner's record does (on or over, the pace, the climax and when it starts, what is picked, pull-out and aim), and with it that it is you who gives, that a pull-out is picked by either of you, that your hips rock by themselves, that your animations make a final thrust, since 1.10.0 that the two of you rest where that ended and that the animation stands still outside until a place is picked, that it is a round alone and whether it is your looping animation the pace moves then, and who the round is with, named as a hand on a third character is: four bytes made of that pair's secret and the other one's name, and nothing (four zeroes) where it is with nobody they could know. In a round alone your hands on yourself go to pairs as they do outside one. Written when something changes and every 3 s. Their plugin shows it on your character only: how your body takes the climax, how fast your looping animation or your own hand goes, and where your own part goes or stays out. Whoever reads it needs adult content on, not intimate mode. What the other one's body does it shows by what that one says. It never begins or changes a round on anybody's screen, counts for 10 s, and plugins from before skip it.

**Where Adjust or Line up draws you, for those who watch** (since 1.9.2): while Adjust or Line up draws your own character somewhere else than the game has it, the live box of every pair in sight who is not the one it is with, whose plugin knows of rounds for watchers and whose setup says adult content is on, holds one record of 30 bytes (kind 25): whether it is on, whether you are the one who moves, the offset (forward, right, up in millimetres and the turn in hundredths of a degree), and who it is with, named as a hand on a third character is. As the one who moves it is where you are drawn against where the other one is drawn; as the one who stays, against where the game has you. With a companion of yours it is always the second, with nobody named (four zeroes): where the companion stands goes with your setup as before. Their plugin draws only your character by it, never the other one, who is drawn by their own word or where the game has them. Whoever moves the other one on their own screen says nothing for them. Written with the round's record where there is one, else every 3 s while it is on, a change at most once a second, and the word that it is off for 6 s; it counts for 10 s, and plugins from before skip it.

**Cum**, with adult content and cum on: for 3 s after you press Cum, push out, clean yourself or begin a climax as the one who gives (since 1.8 the climax of a round on your own goes out as a press of Cum; since 1.9.1.1 each of two in a round also says when the first pulse sets off, so that those who only watch see it), the live box for each pair in sight holds one more record of 30 bytes (kind 19): a number for the event, how long ago it was, a seed for the shapes, what it was and how often you cleaned up. A shot is played only within 3 s; plugins from before skip the record.

**Hands and feet on things** (kind 20): while you keep a hand or foot on the ground, a wall or furniture, the live box for each pair in sight holds one record of 30 bytes per limb: which limb, a number for the placing, and where, as an offset from your own character's feet and facing (8 m at the most), with the way the surface faces and the way the fingers or toes lie. Never a place in the world, a zone, or what the thing is. Written when a limb is put down, moved or lifted, and every 3 s while it stays; a pair's screen lets go after 10 s without word, and takes a new one only from a box at most 4 s old. Plugins from before skip the record and show the plain animation.

**An animation together**: a click in the Animations tab with a pair picked asks them, and nothing plays on either screen before their yes. What they get for that is the animation's title and the two movements,
bone by bone, which part whoever asked would like and which of the two gives: not which mod it is from, who made it or where it lies. (A mod with a single animation is often called the same, and then the title is that name.) With them go the two ways into the movements where there is room, and which faces, sounds and effects come when: a sound or effect of the game by its path, one of a mod only as eight bytes of a hash of its path, never the file. (Since 1.10.0, where a mod has several files for one path, as with songs to pick from, the hash is of which of them it is as well.) It is 2 to 5 KB as a rule and at most 12, locked like a setup, in one to three boxes of their own for each
pair and direction (HMAC labels `entwine/anim/v1/0` to `2`), always the same ones. It lies there from the question on, so that the other plugin can look at it before it asks its player, and is emptied when the animation
is over, when the answer is no, and when pairing or Entwine goes off. After a crash it stays, locked, until the next one or until the box runs out.

What goes on between the two is one record of 30 bytes (kind 21) in the live box, for that pair only: which animation is on there, which one is asked for and where it lies, what is said to a question, how far the
animation is, the pace, whether the parts are swapped, and how far the two were set apart with Adjust: ahead, sideways and up in millimetres and the turn in tenths of a degree, a metre at the most. The first builds that
play together leave that out and show the two as the animation has them. Since 1.10.0 either of the two can be moved: while the one at whose spot it is played was put anywhere else, a second record of 30 bytes (kind 26) says
where, in the same numbers, with the number of the animation. Written at once when something changes and every second while a question is open or an animation is on; one more box without it says that it is over. The
receiver opens a question only if its own plugin would play the animation (the bodies, adult content, what its player does), checks every number and how the two bodies move in it, set apart as they are, and refuses the rest; with adult content off it does the same when they are set another way while it plays, and tells the other plugin that they stay as they were. After a no the same pair
is not let through again for 30 seconds, then 2 minutes, then 10; after a question nobody answered for 30 seconds; and one that is asked and taken back again and again waits 5 seconds, then 10, then 20, up to 10 minutes. A yes
counts until one of the two stops, moves off or is gone, and never for the first one for adults after everyday ones; given with adult content off it is for that one animation only. Nothing heard for 3 s ends it. The time a box was written is locked into it, so one that took over 3 s longer
than the quickest counts as not heard, whatever the mailbox says of its age. How long a box is on its way is taken off on either side, by how long the mailbox takes to answer, so both screens are at the same moment. So a mailbox
can at worst keep one going for 6 s, and by holding boxes back a little more each time for half a second longer for each minute it has been on, hold changes back or put the two screens a little apart; it can't start one.
Plugins from before skip the record and are never asked.

**A solo or a dance**: what is played from the folders Dances and Solo goes to the pairs in sight whose plugin knows of it, the nearest eight at the most, and nobody is asked: it is only ever laid on whoever plays it. Each pair gets their own copy, locked with the secret of the two, once it has been on for 1.5 s, so clicking through a few sends only the last. In it are the movement, bone by bone, the way into it, whether it is for adults, and the same list of faces, sounds and effects as above; not its title, nor which mod it is from. It is 1 to 5 KB as a rule and at most 24, in one to six boxes of their own (HMAC labels `entwine/anim/v1/3` to `8`), emptied when it is over, when the pair is out of sight, and when pairing or Entwine goes off. One record of 30 bytes (kind 22) in the live box says which one is on, how far it is, its pace and whether it goes on while they walk, at once when that changes and every 3 s while it goes on; nothing heard for 9 s ends it. The receiver looks through the whole movement by the same measure as the animations in its own mods: what shows that it is for adults, or is said to be, is shown only with adult content on, and one whose hips go further than 3 m from their spot is not shown at all.

**An animation of two, for those who watch**: each of two who play together also tells the other pairs in sight whose plugin knows of it, the nearest eight at the most. Each speaks for their own body only. What they put there is the same animation the two have (title included, by which the other plugin judges whether it is for adults; it is shown to nobody), locked once more with a key of two halves: each gives one half, both made of the secret the two share, the number of the animation and the animation itself (HMAC labels `entwine/anim/couple/v1/<number>/here` and `/comes`). So only a pair of both can open it; to a pair of one it says that they play with somebody, about how large it is and its pace. It lies in the same boxes a solo would, four at the most. One record of 30 bytes (kind 23) in the live box says how far it is and its pace, which of the two movements is theirs, whether it is played where they stand, how the two are set apart, since 1.10.0 also where the one at whose spot it is played was put, in whole centimetres and degrees, whether it goes on while they walk, and a number that is the same from both and says nothing to anybody else. It is shown only while two pairs, and no third, say the same number with the two different movements and both put the very same animation there, after the plugin has looked at the two bodies together as it does before a yes, and those for adults only with adult content on. The partner gets none of this a second time.

## What the mailbox sees

- Locked boxes of up to 4096 bytes under addresses that mean nothing to it. No request carries a name, world,
  account or content id.
- Your IP address and when you read or write, like any web server, and the Entwine version (in the User-Agent).
- While two players pair: their meeting place address. Someone who suspects which two are pairing could check it.
- With pair requests, being found, auto-pair or Everyone on: lookups for nearby players. These are hashes of names, so
  someone with a list of names could work out who was near whom.
- While pairing is on: a random token about once a minute, to count who is online. Kept in memory for two and a
  half minutes, never on disk, not tied to a box or name. It is kept with your IP address only so one address
  can't add more than 16.
- When live boxes are written, so roughly when someone touches someone or something, or two players
  are in intimate mode or play an animation, and for how long; a hand or foot kept on a thing writes every 3 s while it stays. The boxes look the same either way and say nothing of where or on whom.
  Live boxes live in memory for 20 seconds.
- When someone asks for an animation, or takes it away again, and about how large it is: its boxes always have the same
  addresses. Not which animation, and not what for. The same for a solo or a dance, and to how many pairs it goes.
- It counts what it does for whoever runs it: requests by sort and answer, boxes held, bytes, and check-ins by
  Entwine version. Counts only: no address, token, name or IP is in them. See "Insights" below.
- It keeps no logs. Only setup boxes are saved to disk.

It cannot read a setup, change one unnoticed, or write into a box someone else wrote first. It can refuse service,
delete boxes, or block someone's meeting place; pairing then just doesn't work.

## Running one

An ASP.NET Core program with no database and no accounts. With Docker, behind Traefik (what `compose.yml` does for
`relay.entwine.kyuwu.com`):

```
docker compose up -d --build
```

Point the name at the server. If it goes through a proxy like Cloudflare, set it to "DNS only": the rate limits are
per caller, and behind a proxy everyone looks like a few callers.

Without Docker:

```
dotnet run --project Entwine.Relay -c Release -- --urls http://127.0.0.1:8080
```

and put a web server with a certificate in front. Plugins only use `https://` (plain `http://` only for localhost).

| Variable | Meaning |
| --- | --- |
| `ASPNETCORE_URLS` | Where it listens, e.g. `http://+:8080`. The container listens on 8080 without it. |
| `ENTWINE_DATA` | File the setup boxes are saved to every five minutes (when they changed) and on shutdown. The container sets `/data/boxes.bin`. Unset: nothing survives a restart; plugins refill their boxes within 15 minutes. |
| `ENTWINE_TRUST_PROXY` | Behind a reverse proxy: its addresses or networks, comma-separated, or `1` for any. The caller is then read from `X-Forwarded-For`. Leave unset when facing the internet. |
| `ENTWINE_INSIGHTS_PORT` | A second port it listens on (add it to `ASPNETCORE_URLS` or `ASPNETCORE_HTTP_PORTS`) where its numbers are read at `/metrics`. Nothing else answers there, and the mailbox's own port never shows them. Keep it off the internet. Unset: no numbers are handed out. |

To use another mailbox, both players of a pair set its address under Settings, Pairs, "The mailbox".

## Insights

The mailbox counts what it does and shows the counts, in Prometheus's format, at `/metrics` on its own port
(`ENTWINE_INSIGHTS_PORT`; `compose.yml` sets 9464, which Traefik does not route to). `insights/` holds a Prometheus
that reads them every 15 seconds and keeps them 90 days, and a Grafana with a ready dashboard:

1. Point `insights.entwine.kyuwu.com` (or another name, `INSIGHTS_HOST`) at the server.
2. In `insights/`, copy `.env.example` to `.env` and put a password in it.
3. `docker compose up -d` there. Log in as `admin` with that password.

The dashboard shows who is online and on which Entwine version, whether the mailbox is up and how often it
restarted, requests by sort and answer, held reads and how they end, boxes held and how full it is, answer time,
memory and processor.

| Number | Meaning |
| --- | --- |
| `entwine_online` | Plugins with pairing on. |
| `entwine_checkins_total{version}` | Check-ins as online, about one a minute per plugin. At most 48 versions (a new one takes the place of one not heard from for an hour); the rest and anything that is no plain version number count as `other`. |
| `entwine_requests_total{route,kind,code}` | Requests answered. `route`: `hello`, `online`, `put`, `read`, `other`. `code` 499: the caller left first. |
| `entwine_request_seconds` | How long a request took. Held reads are left out. |
| `entwine_held_reads`, `entwine_held_reads_ended_total{kind,why}` | Reads held now, and how they ended: `written`, `waited`, `left`. |
| `entwine_boxes{kind}`, `entwine_boxes_room{kind}`, `entwine_box_bytes{kind}` | Boxes held, the most it may hold, and their bytes. |
| `entwine_bytes_in_total{kind}`, `entwine_bytes_out_total{kind}` | Bytes written into boxes and handed out. |
| `entwine_boxes_run_out_total` | Boxes thrown away because nobody wrote them again in time. |
| `entwine_callers` | Addresses with a request going or an allowance in use. |
| `entwine_saves_total`, `entwine_saves_failed_total`, `entwine_saved_time_seconds`, `entwine_boxes_loaded` | The file of setup boxes. |
| `process_start_time_seconds`, `process_resident_memory_bytes`, `process_cpu_seconds_total`, `entwine_heap_bytes`, `entwine_threads`, `entwine_work_waiting` | The program itself. |

## API

| Request | Answer |
| --- | --- |
| `GET /` | `{"name":"entwine-mailbox","version":1,"wait":25,"online":1,"live":1,"brief":1}`: how long a read may be held, and whether it counts who is online, carries live boxes and has brief ones. A mailbox that doesn't say so is never asked for those. |
| `PUT /v1/meet/{address}`, `PUT /v1/box/{address}`, `PUT /v1/live/{address}`; body: the bytes; header `X-Write-Token` | `{"etag":"..."}`. `403` if someone else wrote the box first, `413` too large, `507` full, `400` malformed. |
| `POST /v1/meet/read`, `/v1/box/read`, `/v1/live/read`; body `{"ids":[...],"have":{"address":"etag"},"wait":20}` | `{"found":{"address":{"etag":"...","data":"base64"}},"same":["address"]}`, live boxes with `"age"` in ms. At most 64 addresses. With `wait` (up to 25 s) the answer is held until one of the boxes changes; 8 held questions per caller. |
| `POST /v1/online`; body `{"token":"..."}` or with `"gone":true` | `{"online":37}`: tokens seen in the last two and a half minutes. `gone` removes yours. |

Addresses and online tokens are 32 lowercase hex digits. A write token is 16 to 128 characters; the first one used
for a box owns it until the box runs out.

Limits: meeting boxes hold 256 bytes for 3 minutes, setup boxes 4096 bytes for 30 days after the last write, live
boxes 512 bytes for 20 seconds. A setup box written with `?brief=1` is a brief one: read like any other, kept for 10 minutes
after the last write, never saved to disk, and with room of its own. A box stays the sort it was made as, however it is written later. Requests carry at most 16 KB. Per caller (IPv4 address or IPv6 /64): 120 requests at
once then 3 a second, 32 in flight, 256 new setup boxes a day and 64 new meeting boxes per 3 minutes; live boxes have
their own allowance (60 at once, 15 a second, 256 new per 10 minutes), and 600 new brief boxes per 10 minutes. Over a limit the answer is `429`. Room for
20 000 meeting, 50 000 setup, 20 000 live and 40 000 brief boxes.

## Tests

`Entwine.Tests` pairs two plugins through a mailbox in memory, including someone in the middle, tampered and
replayed boxes, live boxes, intimate mode, animations, the online count and auto-pair, and once through the real server. It
also checks the mailbox's numbers: that they count, and that nobody's address, token or content is in them.
`Entwine.Preview` pairs and auto-pairs two whole plugins.
