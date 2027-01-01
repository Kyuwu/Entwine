"""Builds Entwine's sound pack from a sound library on this computer.

  audition  measures the sounds each pool may draw from, pre-picks an even set, makes them
            ready to ship (trimmed, evened out, mono, Ogg) and writes a page to listen and tick.
  build     writes the pack from the ticked sounds: the Ogg files, pack.json and the credits.

  voices    writes the voices for moans into the pack: each part of a voice is one performance of one actor,
            its moans in their own order, as loud against each other as they were given, each with the breath after it.
            A voice marked "dull" in sources.json was recorded without highs: it is made as bright as the others.

With --only, each works on the named ones alone: the rest of the pack stays as it is.
Needs numpy, and ffmpeg on the path. Only the folders named in sources.json are read.
"""
import argparse, glob, hashlib, html, json, os, re, shutil, subprocess, sys, tempfile, wave
from concurrent.futures import ThreadPoolExecutor

import numpy as np

RATE = 48000
SKIP_FOLDERS = {"stereo", "sub enhanced", "originals", "original", "recording information"}
LOUDEST_WINDOW = 0.05
TARGET_LOUD = 10 ** (-23 / 20)
PEAK_CEILING = 10 ** (-1 / 20)
QUIET = 10 ** (-46 / 20)


def decode(ffmpeg, path):
    """A sound file as mono floats at the mix rate; None when it cannot be read."""
    done = subprocess.run([ffmpeg, "-v", "error", "-i", path, "-ac", "1", "-ar", str(RATE), "-f", "f32le", "-"],
                          capture_output=True)
    if done.returncode != 0 or len(done.stdout) < 4 * 64:
        return None
    return np.frombuffer(done.stdout, dtype="<f4").astype(np.float32)


def trimmed(samples):
    """Without the quiet before and after; and how loud its peak is."""
    peak = float(np.max(np.abs(samples))) if len(samples) else 0.0
    if peak <= 0.0:
        return samples[:0], 0.0
    loud = np.nonzero(np.abs(samples) > max(peak * 0.02, QUIET * peak))[0]
    lead = int(0.004 * RATE)
    tail = int(0.030 * RATE)
    return samples[max(0, loud[0] - lead): min(len(samples), loud[-1] + tail)], peak


def loudest(samples):
    """The loudness of the loudest twentieth of a second."""
    window = max(1, int(LOUDEST_WINDOW * RATE))
    if len(samples) <= window:
        return float(np.sqrt(np.mean(samples ** 2))) if len(samples) else 0.0
    squares = np.concatenate(([0.0], np.cumsum(samples.astype(np.float64) ** 2)))
    return float(np.sqrt(np.max(squares[window:] - squares[:-window]) / window))


def brightness(samples):
    """Where the weight of the sound sits, in Hz: low for a thump, high for a wet smack."""
    if len(samples) < 256:
        return 0.0
    spectrum = np.abs(np.fft.rfft(samples * np.hanning(len(samples))))
    total = float(np.sum(spectrum))
    return float(np.sum(spectrum * np.fft.rfftfreq(len(samples), 1 / RATE)) / total) if total > 0 else 0.0


def measure(ffmpeg, path):
    samples = decode(ffmpeg, path)
    if samples is None:
        return None
    cut, peak = trimmed(samples)
    if len(cut) == 0:
        return None
    clipped = float(np.mean(np.abs(cut) >= 0.999 * peak))
    return {"seconds": len(cut) / RATE, "peak": peak, "loud": loudest(cut), "bright": brightness(cut), "clipped": clipped}


def cuts(samples, gap=0.10, least=0.30, most=2.8, down=22.0):
    """Where the single sounds of a long recording are, in samples: between silences, none shorter or longer than asked."""
    frame = RATE // 100
    count = len(samples) // frame
    if count < 10:
        return []
    level = np.sqrt(np.mean(samples[:count * frame].reshape(count, frame).astype(np.float64) ** 2, axis=1))
    on = level > max(float(np.percentile(level, 97)) * 10 ** (-down / 20), float(np.percentile(level, 3)) * 2.2)
    runs, at = [], 0
    while at < count:
        if not on[at]:
            at += 1
            continue
        last = ahead = at
        while ahead < count and ahead - last <= gap * 100:
            if on[ahead]:
                last = ahead
            ahead += 1
        runs.append((at, last + 1))
        at = last + 1
    pieces = []
    for i, (first, last) in enumerate(runs):
        if not least <= (last - first) / 100 <= most:
            continue
        # A little of the quiet round it goes along, never any of its neighbours.
        before = max(first - 3, runs[i - 1][1] if i > 0 else 0, 0)
        after = min(last + 8, runs[i + 1][0] if i + 1 < len(runs) else count, count)
        pieces.append((before * frame, after * frame))
    return pieces


def pitch(samples):
    """How high a voice is, in Hz, over the parts of the sound that have a pitch; 0 for breath."""
    size, found = 2048, []
    for at in range(0, len(samples) - size, 960):
        spectrum = np.fft.rfft(samples[at:at + size] * np.hanning(size), 2 * size)
        match = np.fft.irfft(np.abs(spectrum) ** 2)[:size]
        if match[0] < 1e-6:
            continue
        lag = RATE // 700 + int(np.argmax(match[RATE // 700:RATE // 70]))
        if match[lag] > 0.6 * match[0]:
            found.append(RATE / lag)
    return float(np.median(found)) if found else 0.0


def crackle(samples):
    """How many short spikes a second a sound has above 5 kHz, against its own level there: lips, spit, a click; and its biggest jump from one sample to the next, against its peak."""
    peak = float(np.max(np.abs(samples)))
    spectrum = np.fft.rfft(samples)
    steps = np.fft.rfftfreq(len(samples), 1 / RATE)
    high = np.abs(np.fft.irfft(spectrum / np.sqrt(1 + (5000 / np.maximum(steps, 1)) ** 12), len(samples)))
    count = len(high) // 48
    tops = high[:count * 48].reshape(count, 48).max(axis=1)
    usual = np.array([np.median(tops[max(0, i - 15):i + 16]) for i in range(count)])
    return float(np.sum((tops > 5 * usual) & (tops > 0.01 * peak))) / (len(samples) / RATE), float(np.max(np.abs(np.diff(samples)))) / peak


def dips(samples, pieces, least=0.26, over=0.9, deep=7.0):
    """Moans that run into each other, cut apart where the voice dips between two: each of these pieces that is long, at every dip this many dB deep."""
    frame, made = RATE // 200, []
    for first, last in pieces:
        count = (last - first) // frame
        if count * frame <= over * RATE:
            made.append((first, last))
            continue
        level = np.sqrt(np.mean(samples[first:first + count * frame].reshape(count, frame).astype(np.float64) ** 2, axis=1))
        level = 20 * np.log10(np.convolve(level, np.ones(7) / 7, "same") + 1e-6)
        at, gap = [0], int(least * 200)
        for i in range(gap, count - gap):
            around = level[max(i - 12, at[-1]):i + 13]
            if i - at[-1] >= gap and level[i] <= np.min(around) and min(np.max(level[at[-1]:i]), np.max(level[i:i + 100])) - level[i] >= deep:
                at.append(i)
        made += [(first + a * frame, first + b * frame) for a, b in zip(at, at[1:] + [count])]
    return made


def whole(samples, down=32.0):
    """One sound a file already: all of it but the quiet before and after."""
    frame = RATE // 200
    count = len(samples) // frame
    if count < 10:
        return []
    level = np.sqrt(np.mean(samples[:count * frame].reshape(count, frame).astype(np.float64) ** 2, axis=1))
    on = np.flatnonzero(level > np.max(level) * 10 ** (-down / 20))
    return [(max(int(on[0]) - 3, 0) * frame, min(int(on[-1]) + 5, count) * frame)]


def takes(samples, count, runs, least, most, avoid=()):
    """So many moans of one performance, in the order they were given and each with the breath after it: in this many runs, the steadiest ones of it. Each as first, last and its own loudness. "avoid": what another part of the voice has of it already."""
    found = []
    pieces = dips(samples, cuts(samples, least=0.2, most=60.0), least=least)
    for k, (first, last) in enumerate(pieces):
        cut = samples[first:last]
        peak = float(np.max(np.abs(cut)))
        spikes, jump = crackle(cut) if peak > 0 else (99, 99)
        following = pieces[k + 1][0] if k + 1 < len(pieces) else len(samples)
        end = min(following, last + int(0.45 * RATE))
        good = not any(first < b and a < end for a, b in avoid) and peak > 0 and least <= (last - first) / RATE <= most and spikes <= 12 and jump <= 0.8 and np.mean(np.abs(cut) >= 0.997 * peak) < 0.0004
        found.append({"first": first, "last": end, "loud": loudest(cut), "pitch": pitch(cut), "good": good, "apart": (following - last) / RATE})
    each, picked = max(1, count // runs), []
    marks = []
    for at in range(0, len(found) - each + 1):
        some = found[at:at + each]
        good = [c for c in some if c["good"]]
        if len(good) < 0.8 * each:
            continue
        heights = [np.log2(c["pitch"]) for c in good if 90 < c["pitch"] < 690]
        loud = [20 * np.log10(c["loud"] + 1e-6) for c in good]
        # Steady in pitch, alive in loudness but without one that drowns, mostly voiced, and no long silence in it.
        cost = (np.median(np.abs(np.diff(heights))) * 3 if len(heights) > 2 else 2) + max(np.ptp(loud) - 12, 0) * 0.08 + (1 - len(heights) / len(good)) * 0.6 + sum(c["apart"] > 0.9 for c in some) * 0.25 + (each - len(good)) * 0.15
        marks.append((cost, at))
    for cost, at in sorted(marks):
        if len(picked) < runs and all(abs(at - other) >= each for other in picked):
            picked.append(at)
    return [[c for c in found[at:at + each] if c["good"]] for at in sorted(picked)]


def performed(samples, chosen, louder, level=None):
    """One run as it ships: all of it made as loud as the others, and not each moan by itself; only what is far too quiet beside the rest is brought nearer."""
    level = level or np.percentile([c["loud"] for c in chosen], 75)
    made = []
    for c in chosen:
        cut = samples[c["first"]:c["last"]].copy()
        own = (level / max(c["loud"], 1e-6)) ** 0.35
        gain = TARGET_LOUD * 10 ** (louder / 20) / level * own
        rise, fall = min(len(cut), int(0.008 * RATE)), min(len(cut), int(0.06 * RATE))
        cut[:rise] *= np.linspace(0.0, 1.0, rise, dtype=np.float32)
        cut[len(cut) - fall:] *= np.linspace(1.0, 0.0, fall, dtype=np.float32)
        made.append(cut * min(gain, PEAK_CEILING / max(float(np.max(np.abs(cut))), 1e-6)))
    return made


# How bright a voice that was recorded well is: each band in Hz, and how far it lies under what lies between 300 and 2000 Hz, in dB (the mean of Bright, Bold and Husky).
BRIGHT = [(2000, 2500, -23), (2500, 3200, -20), (3200, 4000, -17), (4000, 5000, -17), (5000, 6300, -24), (6300, 8000, -27), (8000, 10000, -26), (10000, 12500, -26), (12500, 16000, -32)]


def filtered(samples, gains):
    """Each frequency this much louder, in dB at some of them, with nothing moved in time."""
    size = 2 ** int(np.ceil(np.log2(len(samples) + RATE // 10)))
    at = np.fft.rfftfreq(size, 1 / RATE)
    curve = np.interp(np.log2(np.maximum(at, 20)), np.log2([f for f, _ in gains]), [g for _, g in gains])
    return np.fft.irfft(np.fft.rfft(samples, size) * 10 ** (curve / 20), size)[:len(samples)]


def between(samples, low, high):
    return filtered(samples, [(low * 0.84, -80), (low, 0), (high, 0), (high * 1.19, -80)])


def follows(samples, seconds=0.008):
    """How loud a sound is from moment to moment."""
    width = max(3, int(seconds * RATE)) | 1
    window = np.hanning(width)
    return np.sqrt(np.maximum(np.convolve(samples.astype(np.float64) ** 2, window / window.sum(), "same"), 0))


def bands(clips):
    """How far each band of BRIGHT lies under the middle of these sounds, in dB, where they are loud."""
    total = np.zeros(1025)
    for clip in clips:
        frames = np.lib.stride_tricks.sliding_window_view(np.pad(clip, (0, max(0, 2048 - len(clip)))), 2048)[::1024] * np.hanning(2048)
        loud = (frames ** 2).sum(axis=1)
        power = np.abs(np.fft.rfft(frames[loud > 0.1 * loud.max()])) ** 2
        mean = power.mean(axis=0)
        total += mean / mean.sum()
    at = np.fft.rfftfreq(2048, 1 / RATE)
    middle = total[(at >= 300) & (at < 2000)].sum()
    return [10 * np.log10(total[(at >= low) & (at < high)].sum() / middle + 1e-12) for low, high, _ in BRIGHT]


def overtones(samples):
    """What a voice has above 4 kHz, made from what it has below that: its own overtones, and a little breath, as loud from moment to moment as it is itself."""
    size = 2 ** int(np.ceil(np.log2(len(samples) + RATE // 10)))
    low = between(samples, 1600, 4300)
    # Twice the rate while it is bent, or what comes out above the top would fold back into the voice.
    wide = np.fft.irfft(np.concatenate([np.fft.rfft(low, size), np.zeros(size // 2)]), 2 * size)[:2 * len(low)] * 2
    loud = np.repeat(follows(low), 2)[:len(wide)] + 1e-7
    bent = (np.tanh(2.2 * wide / loud) + 0.7 * np.abs(wide / loud)) * loud
    back = np.fft.irfft(np.fft.rfft(bent, 2 * size)[:size // 2 + 1], size)[:len(samples)] / 2
    breath = np.random.default_rng(len(samples)).standard_normal(len(samples)) * follows(low, 0.015)
    tones, breath = filtered(back, [(3600, -80), (4500, 0)]), filtered(breath, [(3600, -80), (4500, 0)])
    scale = np.sqrt(np.mean(tones ** 2) / max(np.mean(breath ** 2), 1e-20))
    return tones + 0.3 * scale * breath


def livened(clips, darker, most=18.0, share=0.9):
    """The sounds of one part of a voice as bright as one that was recorded well, or so many dB darker: what is there is brought up by this share of what it lacks, by so many dB at the most, and what still lacks comes from its own overtones."""
    have = bands(clips)
    lacks = [max(want - darker - is_, 0) * share for (_, _, want), is_ in zip(BRIGHT, have)]
    middles = [(low * high) ** 0.5 for low, high, _ in BRIGHT]
    lifted = [filtered(clip, [(1500, 0)] + [(f, min(g, most)) for f, g in zip(middles, lacks)] + [(18000, 0)]) for clip in clips]
    made = [overtones(clip) for clip in clips]
    still = [max(want - darker - is_, 0) for (_, _, want), is_ in zip(BRIGHT, bands(lifted))]
    if max(still) > 3:
        # How loud the made ones are to be, band by band: so much of the middle of the voice as is missing.
        power = lambda sounds, low, high: sum(float(np.sum(between(sound, low, high) ** 2)) for sound in sounds)
        middle = power(clips, 300, 2000)
        gains = []
        for (low, high, want), f, missing in zip(BRIGHT, middles, still):
            if f < 3000:
                continue  # The overtones have nothing down there.
            there = power(made, low, high)
            gains.append((f, 10 * np.log10(middle * 10 ** ((want - darker) / 10) * (1 - 10 ** (-missing / 10)) / there) if missing > 3 and there > 0 else -60))
        lifted = [lift + filtered(tones, [(3000, -60)] + gains + [(19000, -60)]) for lift, tones in zip(lifted, made)]

    done = []
    for clip, lift in zip(clips, lifted):
        # In the quiet before and after it what was brought up is hiss: there it comes up less.
        loud = follows(clip, 0.03)
        held = np.clip((loud / max(float(loud.max()), 1e-7)) * 10 ** (26 / 20), 0, 1) ** 1.2
        done.append((clip + (lift - clip) * held).astype(np.float32))
    return done


def eased(samples):
    """A moan that begins or ends while it is still loud gets a softer edge there: one cut off at once is a pop."""
    samples, window = samples.copy(), RATE // 50
    top = max(float(follows(samples, 0.02).max()), 1e-7)
    for turned in (False, True):
        part = samples[::-1] if turned else samples
        edge = 20 * np.log10(max(float(np.sqrt(np.mean(part[:window] ** 2))), 1e-7) / top)
        length = min(len(part) // 3, int((np.interp(edge, [-36, -28, -18], [0.0, 0.09, 0.15]) if turned else np.interp(edge, [-30, -20, -10], [0.0, 0.03, 0.06])) * RATE))
        if length > 1:
            part[:length] *= (0.5 - 0.5 * np.cos(np.linspace(0, np.pi, length))).astype(np.float32)
    return samples


def ready(samples):
    """The sound as it ships: trimmed, with soft edges, and as loud as the others."""
    cut, _ = trimmed(samples)
    cut = cut.copy()
    rise = min(len(cut), int(0.002 * RATE))
    fall = min(len(cut), int(0.012 * RATE))
    cut[:rise] *= np.linspace(0.0, 1.0, rise, dtype=np.float32)
    cut[len(cut) - fall:] *= np.linspace(1.0, 0.0, fall, dtype=np.float32)
    loud, peak = loudest(cut), float(np.max(np.abs(cut)))
    if loud > 0 and peak > 0:
        cut *= min(TARGET_LOUD / loud, PEAK_CEILING / peak)
    return cut


def encode(ffmpeg, samples, target, quality="5"):
    os.makedirs(os.path.dirname(target), exist_ok=True)
    with tempfile.TemporaryDirectory() as scratch:
        plain = os.path.join(scratch, "clip.wav")
        with wave.open(plain, "wb") as out:
            out.setnchannels(1)
            out.setsampwidth(2)
            out.setframerate(RATE)
            out.writeframes((np.clip(samples, -1.0, 1.0) * 32767.0).astype("<i2").tobytes())
        done = subprocess.run([ffmpeg, "-v", "error", "-y", "-i", plain, "-c:a", "libvorbis", "-q:a", quality, "-ac", "1",
                               "-ar", str(RATE), "-map_metadata", "-1", target], capture_output=True)
        return done.returncode == 0


def files_of(library, source):
    """The sound files one source names, each once: copies in side folders are left out."""
    root = os.path.join(library, source["path"])
    if "files" in source:
        return sorted({os.path.normpath(path) for name in source["files"] for path in glob.glob(os.path.join(root, name)) if os.path.isfile(path)})
    found, seen = [], set()
    for folder, subfolders, names in os.walk(root):
        subfolders[:] = sorted(sub for sub in subfolders if sub.lower() not in SKIP_FOLDERS)
        for name in sorted(names):
            if name.lower().endswith(".wav") and name.lower() not in seen:
                seen.add(name.lower())
                found.append(os.path.join(folder, name))
    return found


def spread(items, count):
    """Up to count of the items, evenly over the list."""
    if count >= len(items):
        return list(items)
    return [items[int(i * len(items) / count)] for i in range(count)]


def pools_of(args):
    """The list of pools and makers, with the pools named by --only alone where that is given."""
    spec = json.load(open(args.sources, encoding="utf-8"))
    if args.only:
        wanted = args.only.split(",")
        unknown = set(wanted) - {pool["id"] for pool in spec["pools"]}
        if unknown:
            sys.exit(f"no such pool: {', '.join(sorted(unknown))}")
        spec["pools"] = [pool for pool in spec["pools"] if pool["id"] in wanted]
    return spec


def audition(args):
    spec = pools_of(args)
    out = os.path.abspath(args.out)
    os.makedirs(out, exist_ok=True)
    shown_all, notes = [], []
    with ThreadPoolExecutor(max_workers=args.jobs) as pool_of_workers:
        found = {}
        for pool in spec["pools"]:
            keep, show = pool["keep"], int(round(pool["keep"] * args.extra))
            shortest, longest = pool["seconds"]
            candidates = []
            for source in pool["sources"]:
                files = files_of(args.library, source)
                if not files:
                    notes.append(f'{pool["id"]}: nothing found in {source["path"]}')
                    continue
                looked = spread(files, max(8, show * 3 // len(pool["sources"])))
                for path, measured in zip(looked, pool_of_workers.map(lambda p: measure(args.ffmpeg, p), looked)):
                    if measured is None:
                        continue
                    if measured["clipped"] > pool.get("limited", 0.002) or not shortest <= measured["seconds"] <= longest:
                        continue
                    if measured["peak"] < 10 ** (-34 / 20):
                        continue
                    candidates.append({"path": path, "by": source["by"], "from": source["path"], **measured})

            found[pool["id"]] = candidates

        for pool in spec["pools"]:
            keep, show = pool["keep"], int(round(pool["keep"] * args.extra))
            candidates = found[pool["id"]]
            per_source = {}
            for candidate in candidates:
                per_source.setdefault(candidate["from"], []).append(candidate)
            shown = []
            for group in per_source.values():
                group.sort(key=lambda c: c["bright"])
                shown += spread(group, max(1, round(show * len(group) / max(1, len(candidates)))))
            shown.sort(key=lambda c: (c["from"], c["bright"]))
            ticked = {id(c) for c in spread(shown, keep)}
            def make(candidate, pool=pool):
                relative = os.path.relpath(candidate["path"], args.library).replace("\\", "/")
                name = pool["id"] + "." + hashlib.sha1(relative.encode("utf-8")).hexdigest()[:8]
                samples = decode(args.ffmpeg, candidate["path"])
                if samples is None:
                    return None
                clip = ready(samples)
                file = f'clips/{name}.ogg'
                if not encode(args.ffmpeg, clip, os.path.join(out, file)):
                    return None
                return {"id": name, "pool": pool["id"], "file": file, "by": candidate["by"], "source": relative,
                        "seconds": round(len(clip) / RATE, 3), "bright": round(candidate["bright"]),
                        "keep": id(candidate) in ticked}

            made = [clip for clip in pool_of_workers.map(make, shown) if clip]
            shown_all += made
            print(f'{pool["id"]:14s} {len(candidates):4d} fit, {len(made):3d} to hear, {sum(c["keep"] for c in made):3d} pre-ticked (wanted {keep})')

    listing = {"pools": [{k: pool[k] for k in ("id", "group", "says", "keep")} for pool in spec["pools"]], "clips": shown_all}
    json.dump(listing, open(os.path.join(out, "candidates.json"), "w", encoding="utf-8"), indent=1)
    page = open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "audition.html"), encoding="utf-8").read()
    open(os.path.join(out, "index.html"), "w", encoding="utf-8").write(page.replace("/*DATA*/null", json.dumps(listing)))
    for note in notes:
        print("note:", note)
    size = sum(os.path.getsize(os.path.join(out, clip["file"])) for clip in shown_all)
    print(f'{len(shown_all)} sounds, {size / 1e6:.1f} MB, page: {os.path.join(out, "index.html")}')


def build(args):
    spec = pools_of(args)
    audition_folder = os.path.abspath(args.audition)
    listing = json.load(open(os.path.join(audition_folder, "candidates.json"), encoding="utf-8"))
    if args.picks:
        kept = set(json.load(open(args.picks, encoding="utf-8"))["keep"])
        said = f"the picks in {args.picks}"
    else:
        kept = {clip["id"] for clip in listing["clips"] if clip["keep"]}
        said = "the pre-ticked sounds (no picks file given)"
    out = os.path.abspath(args.out)
    os.makedirs(out, exist_ok=True)

    # Nothing is deleted before all that takes its place is there.
    empty = [pool["id"] for pool in spec["pools"] if not any(clip["pool"] == pool["id"] and clip["id"] in kept for clip in listing["clips"])]
    if empty:
        sys.exit(f"the audition has no sounds for {', '.join(empty[:6])}{' and more' if len(empty) > 6 else ''}: name the pools it is for with --only")
    lost = [clip["file"] for clip in listing["clips"] if clip["id"] in kept and not os.path.isfile(os.path.join(audition_folder, clip["file"]))]
    if lost:
        sys.exit(f"{len(lost)} sounds of the audition are gone, such as {lost[0]}")
    stays = []
    if os.path.isfile(os.path.join(out, "pack.json")):
        now = json.load(open(os.path.join(out, "pack.json"), encoding="utf-8"))
        stays = [pool for pool in now["pools"] if pool["id"] not in {made["id"] for made in spec["pools"]} and (args.only or pool["id"].startswith("voice."))]
    gone = [clip["file"] for pool in stays for clip in pool["clips"] if not os.path.isfile(os.path.join(out, clip["file"]))]
    if gone:
        sys.exit(f"{len(gone)} sounds that stay in the pack are not in {out}, such as {gone[0]}")
    kept_files = {clip["file"] for pool in stays for clip in pool["clips"]}
    for old in os.listdir(out):
        if old.endswith(".ogg") and old not in kept_files:
            os.remove(os.path.join(out, old))

    pools, used, size = list(stays), {}, 0
    for pool in stays:
        for clip in pool["clips"]:
            size += os.path.getsize(os.path.join(out, clip["file"]))
            used.setdefault(clip["by"], set()).add(pool["group"])
    for pool in spec["pools"]:
        clips = []
        for clip in listing["clips"]:
            if clip["pool"] != pool["id"] or clip["id"] not in kept:
                continue
            name = f'{pool["id"]}.{len(clips) + 1:02d}.ogg'
            shutil.copyfile(os.path.join(audition_folder, clip["file"]), os.path.join(out, name))
            size += os.path.getsize(os.path.join(out, name))
            clips.append({"file": name, "seconds": clip["seconds"], "by": clip["by"]})
            used.setdefault(clip["by"], set()).add(pool["group"])
        pools.append({"id": pool["id"], "group": pool["group"], "clips": clips})
        print(f'{pool["id"]:14s} {len(clips):3d} sounds{"" if clips else "   (EMPTY)"}')

    credits = credits_of(spec, used)
    with open(os.path.join(audition_folder, "pack.json"), "w", encoding="utf-8") as made:
        json.dump({"version": 1, "rate": RATE, "pools": pools, "credits": credits}, made, indent=1)
    shutil.copyfile(os.path.join(audition_folder, "pack.json"), os.path.join(out, "pack.json"))
    print(f'{sum(len(p["clips"]) for p in pools)} sounds, {size / 1e6:.2f} MB, from {said}')
    print("made by:", ", ".join(f'{c["name"]} ({", ".join(c["groups"])})' for c in credits))
    if args.contributors:
        write_contributors(args.contributors, credits)


# A voice's parts: how many moans, in how many runs, how much louder than the calmest in dB, and the shortest moan in seconds.
PARTS = {"soft": (18, 2, 0, 0.26), "full": (24, 2, 3, 0.26), "high": (24, 2, 4.5, 0.26), "peak": (8, 1, 5.5, 0.26), "mouth": (12, 1, 1, 0.26), "after": (8, 1, -3, 0.26)}


def numbered(ffmpeg, folder):
    """A folder with one sound a file, numbered as they were performed: each with its loudness, pitch and length."""
    def read(path):
        samples = decode(ffmpeg, path)
        piece = whole(samples, 38.0) if samples is not None else []
        number = re.findall(r"(\d+)\.\w+$", path)
        return None if not piece else {"n": int(number[0]) if number else 0, "samples": samples[piece[0][0]:piece[0][1]]}
    with ThreadPoolExecutor(8) as workers:
        found = [c for c in workers.map(read, glob.glob(os.path.join(folder, "*.wav"))) if c]
    for c in found:
        c.update(loud=loudest(c["samples"]), pitch=pitch(c["samples"]), first=0, last=len(c["samples"]))
    return sorted(found, key=lambda c: c["n"])


def neighbours(found, count, runs, level, least, used):
    """Runs of files that follow each other, from so loud to so loud (in percent of them all)."""
    loud = np.array([20 * np.log10(c["loud"] + 1e-6) for c in found])
    (low, high), each, marks, picked = np.percentile(loud, level), count // runs, [], []
    for at in range(len(found) - 2 * each + 1):
        some = [k for k in range(at, at + 2 * each) if found[k]["last"] >= least * RATE and k not in used][:each]
        heights = [np.log2(found[k]["pitch"]) for k in some if 90 < found[k]["pitch"] < 690]
        if len(some) == each and len(heights) > 1:
            marks.append((np.median(np.abs(np.diff(heights))) * 3 + np.mean((loud[some] < low) | (loud[some] > high)) * 1.5 + max(np.ptp(loud[some]) - 14, 0) * 0.05, some))
    for _, some in sorted(marks, key=lambda mark: mark[0]):
        if len(picked) < runs and not used.intersection(some):
            picked.append(some)
            used.update(some)
    return [[found[k] for k in some] for some in sorted(picked)]


def alike(one, other):
    """The same recording, wherever in it each begins."""
    size = 2 * max(len(one), len(other))
    both = np.fft.irfft(np.fft.rfft(one, size) * np.conj(np.fft.rfft(other, size)), size)
    return float(np.max(np.abs(both))) > 0.8 * float(np.linalg.norm(one) * np.linalg.norm(other))


def made_of(made, voice):
    return [clips for pool, clips in made.items() if pool.startswith(f"voice.{voice}.")]


def voices(args):
    """Every voice, or those of --only, out of whole performances: one recording a part, its moans in their own order, straight into the pack."""
    spec = json.load(open(args.sources, encoding="utf-8"))
    out = os.path.abspath(args.out)
    pack = json.load(open(os.path.join(out, "pack.json"), encoding="utf-8"))
    known = {voice["id"] for voice in spec["voices"]}
    wanted = set(args.only.split(",")) if args.only else known
    if wanted - known:
        sys.exit(f"no such voice: {', '.join(sorted(wanted - known))}")
    made, folders = {}, {}
    for voice in spec["voices"]:
        if voice["id"] not in wanted:
            continue
        root, used = os.path.join(args.library, voice["path"]), {}
        for part, (count, runs, louder, least) in PARTS.items():
            source, clips = voice[part], []
            if isinstance(source, dict):
                folder = os.path.join(root, source["folder"])
                found = folders.setdefault(folder, None) or numbered(args.ffmpeg, folder)
                folders[folder] = found
                count, runs = source.get("count", count), source.get("runs", runs)
                for run in neighbours(found, count, runs, source["loud"], source["least"], used.setdefault(folder, set())):
                    level = np.percentile([c["loud"] for c in run], 75)
                    for c in run:
                        clips += performed(c["samples"], [c], louder, level)
            else:
                path = next(iter(sorted(glob.glob(os.path.join(root, source), recursive=True))), None)
                if path is None:
                    sys.exit(f'{voice["id"]}: {source} is not in {root}')
                samples, mine, chosen = decode(args.ffmpeg, path), used.setdefault(path, []), []
                for shortest in (least, 0.22, 0.18):
                    chosen = takes(samples, count, runs, shortest, 3.2, mine)
                    if sum(map(len, chosen)) >= 0.7 * count:
                        break
                mine += [(c["first"], c["last"]) for run in chosen for c in run]
                for run in chosen:
                    clips += performed(samples, run, louder)
            # The same sound may lie in two folders under two names.
            clips = [clip for clip in clips if not any(abs(len(clip) - len(other)) < RATE // 10 and alike(clip, other) for _, others in made_of(made, voice["id"]) for other in others)]
            if len(clips) < 4:
                sys.exit(f'{voice["id"]}.{part}: only {len(clips)} moans in it')
            made[f'voice.{voice["id"]}.{part}'] = (voice["by"], clips)
            print(f'voice.{voice["id"]}.{part:6s} {len(clips):3d} moans, {sum(map(len, clips)) / RATE:5.1f} s')
        if voice.get("dull"):
            # Each part is a recording of its own; a calm one and one with the mouth shut are a little darker, and breath has highs of its own.
            for part, darker, share in (("soft", 5, 0.9), ("full", 1, 0.9), ("high", 1, 0.9), ("peak", 1, 0.9), ("mouth", 7, 0.9), ("after", 4, 0.5)):
                pool = f'voice.{voice["id"]}.{part}'
                by, clips = made[pool]
                bright = livened(clips, darker, share=share)
                made[pool] = (by, [eased(clip * min(1.0, PEAK_CEILING / max(float(np.max(np.abs(clip))), 1e-6))) for clip in bright])

    # Nothing is deleted before all that takes its place is there.
    with tempfile.TemporaryDirectory() as scratch:
        names = [(f"{pool}.{k:02d}.ogg", clip) for pool, (_, clips) in made.items() for k, clip in enumerate(clips, 1)]
        with ThreadPoolExecutor(8) as workers:
            if not all(workers.map(lambda one: encode(args.ffmpeg, one[1], os.path.join(scratch, one[0]), "3"), names)):
                sys.exit("not every moan could be written")
        gone = {pool["id"] for pool in pack["pools"] if pool["id"].startswith("voice.") and (pool["id"] in made or pool["id"].split(".")[1] not in known)}
        for old in os.listdir(out):
            if old.endswith(".ogg") and old.rsplit(".", 2)[0] in gone:
                os.remove(os.path.join(out, old))
        for name, _ in names:
            shutil.copyfile(os.path.join(scratch, name), os.path.join(out, name))
    pack["pools"] = [pool for pool in pack["pools"] if pool["id"] not in gone] + [
        {"id": pool, "group": "Moan", "clips": [{"file": f"{pool}.{k:02d}.ogg", "seconds": round(len(clip) / RATE, 3), "by": by} for k, clip in enumerate(clips, 1)]} for pool, (by, clips) in made.items()]
    used = {}
    for pool in pack["pools"]:
        for clip in pool["clips"]:
            used.setdefault(clip["by"], set()).add(pool["group"])
    pack["credits"] = credits_of(spec, used)
    with open(os.path.join(out, "pack.json"), "w", encoding="utf-8") as written:
        json.dump(pack, written, indent=1)
    # A voice that stays may be missing in this copy of the pack.
    files = [os.path.join(out, clip["file"]) for pool in pack["pools"] for clip in pool["clips"]]
    size = sum(os.path.getsize(file) for file in files if os.path.isfile(file))
    print(f'{sum(len(pool["clips"]) for pool in pack["pools"])} sounds, {size / 1e6:.2f} MB')
    if args.contributors:
        write_contributors(args.contributors, pack["credits"])


def credits_of(spec, used):
    return [{"name": name, "link": spec["creators"].get(name, {}).get("link", ""), "terms": spec["creators"].get(name, {}).get("terms", ""), "groups": sorted(groups)}
            for name, groups in sorted(used.items(), key=lambda pair: pair[0].lower())]


def said_for(groups):
    """What someone's sounds are for, in a few words: "Thrusts, mouth and climax sounds"."""
    names = [groups[0]] + [name.lower() for name in groups[1:]]
    return (names[0] if len(names) == 1 else ", ".join(names[:-1]) + " and " + names[-1]) + " sounds"


def write_contributors(path, credits):
    """Puts the pack's makers in the Sounds group of the plugin's list of contributors; other groups stay."""
    data = json.load(open(path, encoding="utf-8")) if os.path.isfile(path) else {"groups": []}
    people = [{"name": c["name"], "for": said_for(c["groups"]), "link": c["link"]} for c in credits]
    people.append({"name": "OpenNSFW SFX Pack", "for": "The free library most of the other sounds come from", "link": "https://x.com/OpenNSFWSP"})
    others = [group for group in data["groups"] if group["title"] != "Sounds"]
    data["groups"] = [{"title": "Sounds", "people": people}] + others
    with open(path, "w", encoding="utf-8", newline="\r\n") as out:
        json.dump(data, out, indent=2)
        out.write("\n")
    print(f"contributors: {len(people)} under Sounds in {path}")


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    here = os.path.dirname(os.path.abspath(__file__))
    commands = parser.add_subparsers(dest="command", required=True)
    one = commands.add_parser("audition")
    one.add_argument("--library", required=True, help="the folder the sound library is in")
    one.add_argument("--out", required=True, help="where the page and its sounds go")
    one.add_argument("--sources", default=os.path.join(here, "sources.json"))
    one.add_argument("--extra", type=float, default=2.0, help="how many times the wanted number to offer")
    one.add_argument("--ffmpeg", default="ffmpeg")
    one.add_argument("--jobs", type=int, default=8)
    two = commands.add_parser("build")
    two.add_argument("--audition", required=True, help="the folder audition wrote")
    two.add_argument("--out", required=True, help="where the pack goes")
    two.add_argument("--picks", help="picks.json saved from the page; without it, the pre-ticked sounds")
    two.add_argument("--contributors", help="the plugin's contributors.json, to bring its Sounds group in step")
    two.add_argument("--sources", default=os.path.join(here, "sources.json"))
    three = commands.add_parser("voices")
    three.add_argument("--library", required=True, help="the folder the voices are in")
    three.add_argument("--out", required=True, help="the plugin's sound pack")
    three.add_argument("--contributors", help="as for build")
    three.add_argument("--sources", default=os.path.join(here, "sources.json"))
    three.add_argument("--only", help="only these voices, as bright,warm; the others stay as they are")
    three.add_argument("--ffmpeg", default="ffmpeg")
    for command in (one, two):
        command.add_argument("--only", help="only these pools, as moan.soft,moan.high; the rest of the pack stays as it is")
    args = parser.parse_args()
    {"audition": audition, "build": build, "voices": voices}[args.command](args)


if __name__ == "__main__":
    main()
