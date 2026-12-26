"""What the Release workflow (.github/workflows/release.yml) does beside building and checking.

  python tools/release.py plan       which version this is, whether it may go out, and whether its code was checked before
  python tools/release.py publish    the release, repo.json on main, and a look at what people get now

Runs on GitHub; everything it goes by is in the environment (see the workflow). "plan" changes nothing anywhere."""
import hashlib
import json
import os
import pathlib
import re
import subprocess
import sys
import time
import urllib.request

RELEASES = "https://github.com/Kyuwu/Entwine/releases/"
ZIP = "latest.zip"

# What the offline checks have nothing to do with. Whatever is not named here counts, so something new is checked rather than missed.
BESIDE = {".gitignore", "Caddyfile", "compose.yml", "docs", "Entwine.Preview", "Entwine.WebPreview", "insights", "LICENSE", "README.md", "repo.json", "tools", "web"}


def env(name):
    return os.environ.get(name, "")


def yes(name):
    return env(name) == "true"


def run(*command, check=True):
    done = subprocess.run(command, capture_output=True, text=True, encoding="utf-8")
    if check and done.returncode != 0:
        stop(f"{' '.join(command[:3])} failed: {(done.stderr or done.stdout).strip()[:600]}")
    return done.stdout.strip() if done.returncode == 0 else ""


def stop(*problems):
    for problem in problems:
        print("::error::" + problem.replace("\n", " "))
    sys.exit(1)


def tell(line):
    print(line)
    if env("GITHUB_STEP_SUMMARY"):
        with open(env("GITHUB_STEP_SUMMARY"), "a", encoding="utf-8") as summary:
            summary.write(line + "\n\n")


def output(**values):
    with open(env("GITHUB_OUTPUT"), "a", encoding="utf-8") as out:
        for name, value in values.items():
            out.write(f"{name}={str(value).lower() if isinstance(value, bool) else value}\n")


def number(version):
    return tuple(int(part) for part in version.split("."))


# ---- plan ----

def problems_of(version, project, changelog_text):
    """What is wrong with a version's number and its notes."""
    problems = []
    if not re.fullmatch(r"\d+\.\d+\.\d+\.\d+", version):
        return [f"\"{version}\" is not <major>.<minor>.<patch>.<build>"]
    if project != version:
        problems.append(f"Entwine.csproj says {project or 'no version'}, the tag {version}")
    top = json.loads(changelog_text)["versions"][0]
    if top["number"] != version:
        problems.append(f"the newest changelog entry is {top['number']}, the version {version}")
    if len(top.get("tagline", "")) > 42:
        problems.append("the changelog tagline is longer than 42 characters")
    if any(ord(letter) > 127 for letter in changelog_text):
        problems.append("changelog.json has characters outside ASCII")
    return problems


def may_go_out(version, testing, asked, commit, tagged, feed):
    """Whether this may be published: (yes or no, what to say about it, whether that is an error).
    tagged: the commit its tag is on by now, or empty. feed: repo.json as it is on main."""
    out, tests = feed["AssemblyVersion"], feed["TestingAssemblyVersion"]
    if tagged == commit:
        return True, "", False  # The same once more, after something went wrong halfway.
    if testing:
        if tagged:
            return False, f"Testing build {version} is out already, from other code. Raise the version: Dalamud never updates to a number it already has.", True
        if number(version) <= max(number(out), number(tests)):
            return False, f"{version} would reach nobody: people have {out}, testers {tests}. Raise the version.", True
        return True, "", False
    if tagged:
        # Merged without a new version, a change to the website for one.
        return False, f"{version} is released already. Raise the version to release something new.", False
    if not asked and number(version) <= number(out):
        return False, f"{version} is older than what people have ({out}).", True
    return True, "", False


def plan():
    asked, testing, event = env("ASKED_TAG"), yes("TESTING"), env("GITHUB_EVENT_NAME")
    publish = yes("MAY_PUBLISH")
    if event == "workflow_dispatch":
        if testing and asked:
            stop("Give a tag to release, or switch testing on, not both.")
        if publish and not testing and not asked:
            stop("Give a tag to release, or switch testing on. To only build and check, switch publish off.")
        if testing and not env("GITHUB_REF_NAME").startswith("release/"):
            stop(f"A testing build goes out from a release/ branch, not from {env('GITHUB_REF_NAME')} (docs/RELEASING.md).")

    project = re.search(r"<Version>([^<]+)</Version>", pathlib.Path("Entwine/Entwine.csproj").read_text(encoding="utf-8-sig"))
    project = project.group(1) if project else ""
    version = asked.removeprefix("v") if asked else project
    wrong = problems_of(version, project, pathlib.Path("Entwine/changelog.json").read_text(encoding="utf-8-sig"))
    if wrong:
        stop(*wrong)

    tag = ("testing-" if testing else "v") + version
    commit = run("git", "rev-parse", "HEAD")
    tagged = run("git", "rev-parse", "-q", "--verify", f"refs/tags/{tag}^{{commit}}", check=False)
    feed = json.loads(run("git", "show", "origin/main:repo.json").lstrip("\ufeff"))[0]
    may, why, wrong = may_go_out(version, testing, asked, commit, tagged, feed)
    if publish and not may:
        if wrong:
            stop(why)
        print("::notice::" + why)
        publish = False
    elif not may:
        print("::notice::" + why)

    name, before = checked()
    output(version=version, tag=tag, commit=commit, publish=publish, checked=name, before=bool(before), dalamud=dalamud_number())
    tell(f"**Entwine {version}**{' (testing)' if testing else ''} from `{commit[:8]}`: "
         + ("goes out when all is well." if publish else "built and checked only, nothing goes out."))
    if before:
        link = f"{env('GITHUB_SERVER_URL')}/{env('GITHUB_REPOSITORY')}/actions/runs/{before['id']}"
        tell(f"The offline checks are skipped: this code [passed them before]({link}).")


def dalamud_number():
    return hashlib.sha256(pathlib.Path(env("DALAMUD_ZIP")).read_bytes()).hexdigest()


def checked():
    """The name this code has among what was checked, by what is in the files and not by the commit, and the run that checked it."""
    code = [line for line in run("git", "ls-tree", "HEAD").splitlines() if line.split("\t", 1)[1] not in BESIDE]
    name = "checked-" + hashlib.sha256("\n".join([*code, dalamud_number(), run("dotnet", "--version")]).encode()).hexdigest()[:24]
    if env("GITHUB_RUN_ATTEMPT") != "1":
        return name, None  # Re-run all jobs: checked again, whatever was.
    try:
        ask = urllib.request.Request(f"{env('GITHUB_API_URL')}/repos/{env('GITHUB_REPOSITORY')}/actions/artifacts?per_page=100&name={name}",
                                     headers={"Authorization": f"Bearer {env('GH_TOKEN')}", "Accept": "application/vnd.github+json"})
        with urllib.request.urlopen(ask, timeout=30) as answer:
            found = json.load(answer)["artifacts"]
    except Exception as e:
        print(f"::notice::Could not ask what was checked before ({type(e).__name__}), so it is checked now.")
        return name, None
    # Only from this repository itself: a fork's run may call anything by that name.
    return name, next((one["workflow_run"] for one in found if one["name"] == name and not one["expired"]
                       and one["workflow_run"]["head_repository_id"] == one["workflow_run"]["repository_id"]), None)


# ---- publish ----

def notes(changelog_text):
    top = json.loads(changelog_text)["versions"][0]
    lines = [f"**{top['tagline']}**", ""]
    for section in top.get("sections", []):
        lines.append(f"### {section['title']}")
        lines += [f"- {item}" for item in section.get("items", [])]
        lines.append("")
    return "\n".join(lines)


def new_feed(text, version, testing, now):
    """repo.json with this version in it. It never goes back: an older one run again leaves it as it is."""
    entry = json.loads(text)[0]
    said = {}
    if testing:
        if number(version) > max(number(entry["AssemblyVersion"]), number(entry["TestingAssemblyVersion"])):
            said = {"TestingAssemblyVersion": version, "DownloadLinkTesting": f"{RELEASES}download/testing-{version}/{ZIP}"}
    elif number(version) > number(entry["AssemblyVersion"]):
        said = {"AssemblyVersion": version}
        # A newer testing build goes on for those who have it.
        if number(version) >= number(entry["TestingAssemblyVersion"]):
            said |= {"TestingAssemblyVersion": version, "DownloadLinkTesting": f"{RELEASES}latest/download/{ZIP}"}
    if not said:
        return text
    for name, value in said.items():
        text = re.sub(rf'("{name}":\s*)"[^"]*"', rf'\g<1>"{value}"', text, count=1)
    text = re.sub(r'("LastUpdate":\s*)\d+', rf"\g<1>{now}", text, count=1)
    entry = json.loads(text)[0]
    assert all(entry[name] == value for name, value in said.items())
    return text


def release(tag, version, commit, testing, package):
    """Makes the release. One that is out keeps its file: people may have it already."""
    repository = env("GITHUB_REPOSITORY")
    there = run("gh", "release", "view", tag, "--json", "assets", check=False)
    if there:
        on = run("gh", "api", f"repos/{repository}/commits/{tag}", "--jq", ".sha")
        if on != commit:
            stop(f"{tag} is out already, from {on[:8]}. This is {commit[:8]}: raise the version.")
        if any(asset["name"] == ZIP for asset in json.loads(there)["assets"]):
            print(f"{tag} is out already, from this very code: its file stays as it is")
            return False
        run("gh", "release", "upload", tag, package)
        return True

    said = pathlib.Path(env("RUNNER_TEMP"), "notes.md")
    said.write_text(notes(run("gh", "api", "-H", "Accept: application/vnd.github.raw+json", f"repos/{repository}/contents/Entwine/changelog.json?ref={commit}").lstrip("\ufeff")), encoding="utf-8")
    # A pre-release is never the latest one, which is what everybody else downloads.
    out = json.loads(pathlib.Path("repo.json").read_text(encoding="utf-8-sig"))[0]["AssemblyVersion"]
    kind = ["--prerelease"] if testing else [f"--latest={str(number(version) >= number(out)).lower()}"]
    run("gh", "release", "create", tag, package, "--title", f"Entwine {version}{' (testing)' if testing else ''}", "--notes-file", str(said), "--target", commit, *kind)
    return True


def feed(version, testing):
    """repo.json on main, from its newest commit each time: the daily count may push at the same moment."""
    run("git", "config", "user.name", "github-actions[bot]")
    run("git", "config", "user.email", "41898282+github-actions[bot]@users.noreply.github.com")
    path = pathlib.Path("repo.json")
    for turn in range(5):
        run("git", "fetch", "origin", "main")
        run("git", "reset", "--hard", "FETCH_HEAD")
        text = path.read_bytes().decode("utf-8-sig")
        path.write_bytes(new_feed(text, version, testing, int(time.time())).encode("utf-8"))
        # The release is out already: a count that fails is left for the daily job.
        run(sys.executable, str(pathlib.Path(__file__).with_name("download_count.py")), check=False)
        if not run("git", "status", "--porcelain", "--", "repo.json"):
            return
        run("git", "commit", "-m", f"repo.json: {version}{' (testing)' if testing else ''}", "--", "repo.json")
        if subprocess.run(["git", "push", "origin", "HEAD:main"]).returncode == 0:
            return
        time.sleep(2 * turn + 1)
    stop("The release is out, but repo.json on main could not be written, so nobody is told of it. Re-run failed jobs.")


def seen(tag, version, testing, package, fresh):
    """What is wrong with what people get now; empty when all is well."""
    repository = env("GITHUB_REPOSITORY")
    entry = json.loads(run("gh", "api", "-H", "Accept: application/vnd.github.raw+json", f"repos/{repository}/contents/repo.json?ref=main").lstrip("\ufeff"))[0]
    says = entry["TestingAssemblyVersion" if testing else "AssemblyVersion"]
    if number(says) < number(version):
        return f"repo.json on main says {says}"
    asset = json.loads(run("gh", "api", f"repos/{repository}/releases/tags/{tag}", "--jq", f'[.assets[] | select(.name == "{ZIP}")][0]') or "null")
    if not asset or asset["state"] != "uploaded":
        return f"{tag} has no {ZIP}"
    if fresh and asset.get("digest") and asset["digest"] != "sha256:" + hashlib.sha256(pathlib.Path(package).read_bytes()).hexdigest():
        return f"the {ZIP} of {tag} is not the one that was built"
    if says != version:
        return ""  # Something newer is out meanwhile, and that is what they get.
    if not testing and run("gh", "api", f"repos/{repository}/releases/latest", "--jq", ".tag_name") != tag:
        return f"the latest release is not {tag}, so its link gives another one"
    link = entry["DownloadLinkTesting" if testing else "DownloadLinkInstall"]
    # Only asked for, not fetched: it would count as a download.
    answer = run("curl", "-sIL", "--max-time", "30", "-o", os.devnull, "-w", "%{http_code}", link, check=False)
    return "" if answer == "200" else f"{link} answers {answer or 'nothing'}"


def publish():
    tag, version, commit, testing, package = env("TAG"), env("VERSION"), env("COMMIT"), yes("TESTING"), env("PACKAGE")
    fresh = release(tag, version, commit, testing, package)
    feed(version, testing)
    for turn in range(6):
        wrong = seen(tag, version, testing, package, fresh)
        if not wrong:
            break
        time.sleep(10)
    else:
        stop(f"{tag} is published, but people do not get it: {wrong}.")
    tell(f"**Entwine {version} is out{' to testers' if testing else ' to everyone'}**: [{tag}]({RELEASES}tag/{tag}). repo.json says so and its link works.")
    tell("Next: a pull request from this branch to `main` once the testers are happy." if testing else "Next: `main` back into `dev` (docs/RELEASING.md, step 6).")


if __name__ == "__main__":
    {"plan": plan, "publish": publish}[sys.argv[1]]()
