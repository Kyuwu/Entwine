"""Builds Entwine's sound pack from a sound library on this computer.

  audition  measures the sounds each pool may draw from, pre-picks an even set, makes them
            ready to ship (trimmed, evened out, mono, Ogg) and writes a page to listen and tick.
  build     writes the pack from the ticked sounds: the Ogg files, pack.json and the credits.

Needs numpy, and ffmpeg on the path. Only the folders named in sources.json are read.
"""
import argparse, hashlib, html, json, os, shutil, subprocess, sys, tempfile, wave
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


def ready(samples):
    """The sound as it ships: trimmed, with soft edges, as loud as the others."""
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


def encode(ffmpeg, samples, target):
    os.makedirs(os.path.dirname(target), exist_ok=True)
    with tempfile.TemporaryDirectory() as scratch:
        plain = os.path.join(scratch, "clip.wav")
        with wave.open(plain, "wb") as out:
            out.setnchannels(1)
            out.setsampwidth(2)
            out.setframerate(RATE)
            out.writeframes((np.clip(samples, -1.0, 1.0) * 32767.0).astype("<i2").tobytes())
        done = subprocess.run([ffmpeg, "-v", "error", "-y", "-i", plain, "-c:a", "libvorbis", "-q:a", "5", "-ac", "1",
                               "-ar", str(RATE), "-map_metadata", "-1", target], capture_output=True)
        return done.returncode == 0


def files_of(library, source):
    """The sound files one source names, each once: copies in side folders are left out."""
    root = os.path.join(library, source["path"])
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


def audition(args):
    spec = json.load(open(args.sources, encoding="utf-8"))
    out = os.path.abspath(args.out)
    os.makedirs(out, exist_ok=True)
    shown_all, notes = [], []
    with ThreadPoolExecutor(max_workers=args.jobs) as pool_of_workers:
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
    spec = json.load(open(args.sources, encoding="utf-8"))
    audition_folder = os.path.abspath(args.audition)
    listing = json.load(open(os.path.join(audition_folder, "candidates.json"), encoding="utf-8"))
    if args.picks:
        kept = set(json.load(open(args.picks, encoding="utf-8"))["keep"])
        said = f"the picks in {args.picks}"
    else:
        kept = {clip["id"] for clip in listing["clips"] if clip["keep"]}
        said = "the pre-ticked sounds (no picks file given)"
    out = os.path.abspath(args.out)
    if os.path.isdir(out):
        for old in os.listdir(out):
            if old.endswith(".ogg") or old == "pack.json":
                os.remove(os.path.join(out, old))
    os.makedirs(out, exist_ok=True)

    pools, used, size = [], {}, 0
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

    credits = [{"name": name, "link": spec["creators"].get(name, {}).get("link", ""),
                "terms": spec["creators"].get(name, {}).get("terms", ""), "groups": sorted(groups)}
               for name, groups in sorted(used.items(), key=lambda pair: pair[0].lower())]
    json.dump({"version": 1, "rate": RATE, "pools": pools, "credits": credits},
              open(os.path.join(out, "pack.json"), "w", encoding="utf-8"), indent=1)
    print(f'{sum(len(p["clips"]) for p in pools)} sounds, {size / 1e6:.2f} MB, from {said}')
    print("made by:", ", ".join(f'{c["name"]} ({", ".join(c["groups"])})' for c in credits))
    if args.contributors:
        write_contributors(args.contributors, credits)


def said_for(groups):
    """What someone's sounds are for, in a few words: "Thrusts, mouth and climax sounds"."""
    names = [groups[0]] + [name.lower() for name in groups[1:]]
    return (names[0] if len(names) == 1 else ", ".join(names[:-1]) + " and " + names[-1]) + " sounds"


def write_contributors(path, credits):
    """Puts the pack's makers in the Sounds group of the plugin's list of contributors; other groups stay."""
    data = json.load(open(path, encoding="utf-8")) if os.path.isfile(path) else {"groups": []}
    people = [{"name": c["name"], "for": said_for(c["groups"]), "link": c["link"]} for c in credits]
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
    args = parser.parse_args()
    (audition if args.command == "audition" else build)(args)


if __name__ == "__main__":
    main()
