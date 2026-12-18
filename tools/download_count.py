"""Writes how often latest.zip was downloaded, over all releases, into DownloadCount in repo.json.
Needs gh, signed in (GH_TOKEN). Usage: python tools/download_count.py [repo.json]"""
import json
import re
import subprocess
import sys

REPO = "Kyuwu/Entwine"


def downloads():
    counts = subprocess.run(
        ["gh", "api", "--paginate", f"repos/{REPO}/releases?per_page=100",
         "--jq", '.[].assets[] | select(.name == "latest.zip") | .download_count'],
        check=True, capture_output=True, text=True).stdout.split()
    return sum(int(count) for count in counts)


def main():
    path = sys.argv[1] if len(sys.argv) > 1 else "repo.json"
    with open(path, encoding="utf-8-sig", newline="") as file:
        text = file.read()
    before = json.loads(text)[0]["DownloadCount"]
    # Never lower than it was: a deleted release takes its downloads along.
    now = max(before, downloads())
    text = re.sub(r'("DownloadCount":\s*)\d+', rf"\g<1>{now}", text, count=1)
    assert json.loads(text)[0]["DownloadCount"] == now
    with open(path, "w", encoding="utf-8", newline="") as file:
        file.write(text)
    print(f"DownloadCount: {before} -> {now}")


main()
