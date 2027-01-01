# Releasing Entwine

Every release goes the same way: `release/x.y.z`, then testers, then one pull request to `main`, then `main` back into `dev`.

```mermaid
gitGraph
    commit id: "1.8.0" tag: "v1.8.0.0"
    branch dev
    commit id: "work on 1.9"
    checkout main
    branch release/1.8.1
    commit id: "fix"
    commit id: "testing build" type: HIGHLIGHT
    checkout main
    merge release/1.8.1 tag: "v1.8.1.0"
    checkout dev
    merge main
    commit id: "more of 1.9"
    branch release/1.9.0
    commit id: "testing build 1.9" type: HIGHLIGHT
    checkout main
    merge release/1.9.0 tag: "v1.9.0.0"
    checkout dev
    merge main id: "main into dev"
```

## The branches

| Branch | What it is | Branch it from |
|---|---|---|
| `main` | What everyone has. Changes only by a merged pull request (and the workflow's own `repo.json` commits). | |
| `dev` | The next version. Nothing on it reaches anyone. | |
| `release/x.y.z` | One release on its way out. What testers have. | `main` for a quick fix, `dev` for a new version |

## A release, step by step

1. **Branch.** For a quick fix:

   ```powershell
   git fetch origin
   git switch --no-track -c release/1.8.1 origin/main
   ```

   For a new version, the same from `dev`: `git switch -c release/1.9.0 dev`.

2. **Version and notes.** Set `<Version>` in `Entwine/Entwine.csproj` and add the same version at the top of `Entwine/changelog.json`. The workflow stops when the two differ, when the tagline is longer than 42 characters, or when the file has characters outside ASCII. Mark sections for adults with `"adult": true`.

   Commit files by name, not with `git add -A`: the notes and drafts under `docs` stay out. Before the push, look for the folder of a Windows user in what is committed:

   ```powershell
   git grep -n -i -E "c:[\\/]+users[\\/]"
   ```

   It may only show the made-up paths in `Entwine.Preview/Shots.CompanionMore.cs` and `Entwine.Tests/VoicePackTests.cs`.

3. **Testing build.** Push the branch, then on GitHub: Actions, Release, Run workflow. Pick the branch, switch testing on, leave the tag empty. Or:

   ```powershell
   gh workflow run release.yml --ref release/1.8.1 -f testing=true
   ```

   It builds and runs all offline checks side by side, then publishes a pre-release `testing-1.8.1.0`, tells `repo.json` and looks whether testers really get it. Only those who opted in do. It only takes a `release/` branch, and it stops within a minute when the number would reach nobody.

   To see whether all is well without anything going out, add `-f publish=false`.

   The offline checks take 4 to 10 minutes, and the same code gets them once. After that a testing build, a push that only changes the website or notes outside the plugin, and the merge itself take about two minutes. The build says so and links to where it passed. To check all the same, press Re-run all jobs.

4. **A bug in it?** Fix it on the same branch, raise the last number (1.8.1.0 to 1.8.1.1) in both files, and run step 3 again. Dalamud never updates to a number it already has, so the workflow refuses one that is out already from other code. When 1.8.1 is out to everyone by then, it is a quick fix of its own: a new branch from `main`, called after its number (`release/1.8.1.1`).

5. **Release to everyone.** Open a pull request from the release branch to `main`. When the testers are happy and the check is green, merge it with "Create a merge commit", not squash. Merging tags the version, publishes the release and updates `repo.json`.

6. **Back into `dev`, straight away:**

   ```powershell
   git switch dev
   git fetch origin
   git merge origin/main
   ```

   Then the fix is in the next version too, and `dev` has the newest workflow. The release branch can be deleted.

## How testers get it

In Dalamud's settings, under Experimental, switch on plugin testing builds. Then right-click Entwine in the plugin installer and choose to receive testing versions. The words can differ a little between Dalamud versions. For anything pairs see, both players need the testing build.

A testing build stays with its testers when an older version goes out to everyone meanwhile. Once the same version or a newer one is released, they get that.

## Rules that keep it easy

- **Commit on `dev` often**, half-finished work too. Work that is not committed cannot be merged, moved or got back.
- **Each big feature in commits of its own.** Then one of them can go into a quick fix with `git cherry-pick`.
- **Never a pull request from `dev` straight to `main`.** The workflow still takes one, but it goes past the testers.
- **One fix, one place.** Fix a release on its release branch and let step 6 bring it to `dev`, never by hand in both.

The website does not go out with a release.

## What the workflow does

| Job | What it does | May write |
|---|---|---|
| Plan | Which version this is, whether it may go out, and whether its code was checked before | no |
| Build | Builds the plugin and looks into its zip | no |
| Check | The offline checks, at the same time as Build; skipped for code that passed before | no |
| Publish | The release with the very zip of Build, `repo.json` on `main`, and a look at what people get | yes |

What is behind Plan and Publish is in `tools/release.py`. A file that is out is never replaced.

When something went wrong halfway, a release without its `repo.json` for one: press Re-run failed jobs. It goes on where it stopped.
