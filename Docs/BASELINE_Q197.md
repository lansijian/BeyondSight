# Baseline Q197

What the `baseline-q197` tag is, where it comes from, what was checked, and what is known to be wrong
with it. All times are local time of the developer's machine (UTC+8), date 2026-11-30.

## 1. The private repository it was taken from

| | |
|---|---|
| Repository | The private development repository of the project (not published) |
| HEAD | `df914d233cc26e2e548f5f27870ab5e2560e1ae7`, branch `main`, 2026-11-22 20:34, "ENV_Temple: seat gate ring on stage top" |
| History | 14 commits (2026-11-20 to 2026-11-22): pipeline set-up, blockout, first art modules. No remote, no tags. |
| Tracked files | 848 |
| Working tree at the time of the release | 74 tracked files modified; 1,988 untracked entries (94,779 files, of which 94,559 are evidence captures) |

**Every line of the game as it is played today was uncommitted.** The last commit predates the battle,
the HUD, the rifts, the Boss and the polish phase. That is why the baseline was made from the working
tree and not from a commit, and why this repository starts with a new history instead of importing the
old one.

## 2. What "Q197" is

Builds of the game are numbered; every build attempt takes the next number. **Q197** is the 197th, a
Windows 64-bit Player built from the working tree on 2026-11-30 at 13:20. Its build record
(`BUILD_INFO.txt`) names `git_sha=df914d23…` and `git_dirty=1979`: the commit the tree was based on and
the number of changed or untracked entries. "Q197" therefore means: *that working tree, at that moment*.

The chain that made it: compile check outside Unity → backup → EditMode tests (`rules_Q197.xml`,
111 of 111) → the Player. A scripted standard battle played on it at normal speed ended with
`loghash=aa7b506143cf`.

How it got there:

| Build | Date | What it is |
|---|---|---|
| Q102 | 2026-11-27 | The last build of the first "new core play" round: the random rift chart, the core's attack, the seventh pad, upgrades between waves. |
| Q115 | 2026-11-28 | The first build with the Boss fight. |
| Q164 | 2026-11-29 | The build the project owner played. EditMode 101 of 101. A full offline snapshot of the private repository exists for this build (its tree object is `5998b5c6eda8c839f3b657cd3b5015cd626cd761`, 690 files). |
| Q165 to Q197 | 2026-11-29 to 2026-11-30 | The polish phase: display and camera, the towers' fire, a first pass on the HUD, sound, the rift link hints, the core's attack, the Boss's telegraphs, the far mountains, the settings panel. Presentation only. |

**Q197 plays the rules of Q164.** The eight files of the rules core
(`UnityProject/Assets/_Game/Runtime/Core/Rules`) are byte for byte the same in the Q164 snapshot and in
the Q197 working tree (`diff -rq`: no difference). Comparing the whole of `Assets` between the two gives
46 differing entries, all presentation, HUD, camera, sound and settings files, plus one new test file
(tests 101 → 111). The same event-log hash, `aa7b506143cf`, was recorded for seven runs of Q164, two of
Q187, one of Q194 and two of Q197, all at normal speed with the official numbers.

## 3. How this repository was made from it

A new folder beside the private repository was filled by a whitelist copy of the working tree, made on
2026-11-30 between 14:29 and 14:31, while nothing was being built. The private repository was not
changed: no file in it was written, moved or deleted, its history, branches and index are as they were,
and it still has no remote.

Copied:

| From | To | Files | Checked with |
|---|---|---|---|
| `UnityProject/Assets` (all) | same | 367 | `diff -rq`: identical before Unity opened the project |
| `UnityProject/Packages`, `UnityProject/ProjectSettings` (all) | same | 2 + 20 | `diff -rq`: identical |
| `Tools` (all but `__pycache__`) | same | 84 | `diff -rq -x __pycache__`: identical |
| `ArtSource/Blender/*.blend` (not the `.blend1` backups) | same | 18 | `diff -rq`: identical |
| `AssetManifest/world_layout.json`, `env_outlines.json`, `ASSET_IMPORT_MANIFEST.csv` | same | 3 | copies |
| `ThirdParty/LICENSE_REGISTER.csv`, `Quaternius_Mech/License.txt` | same | 2 | copies |
| `Docs/RULES_PROVENANCE.md`, `PROJECT_LOGIC.md`, `ART_CONVENTIONS.md` | `Docs/legacy/` | 3 | copies, see below |

Written new: `README.md`, `.gitignore`, `.gitattributes`, `Docs/ARCHITECTURE.md`, `Docs/BUILD_GUIDE.md`,
`Docs/DEVELOPMENT_STATUS.md`, `Docs/THIRD_PARTY_NOTICES.md`, `Docs/legacy/README.md`, this file.

Not copied (they stayed where they are): the evidence folder (95,199 files, 31.4 GB), all Player builds
(252 build folders, 41,001 files, 45.6 GB), Unity's `Library`, `Logs`, `UserSettings`, the raw
third-party downloads (181 files, 0.33 GB, of which two text files were kept; CC0,
`Docs/THIRD_PARTY_NOTICES.md` says how to get them again), the Blender backup files, the concept
paint-overs, the rest of the development documents
(logs, decision records, research notes), old cleanup manifests, Python bytecode caches, and a stray
empty folder.

### Where this tree is not byte for byte the private working tree

1. **24 texture meta files.** When Unity imported the project in the new folder it wrote its default
   Android platform block (`overridden: 0`, thirteen lines) into the meta file of every packed texture:
   `Art/Textures/{Bricks113A, Marble014, Metal008, Metal046B, Metal048A, Rock051, Rock060, Tiles143}/*_{Base.jpg,MS.png,Normal.jpg}.meta`.
   The GUID and every other field are the same in all 24. The re-serialized files are what is committed,
   because Unity writes them again on every fresh import: with the old bytes a clone would show 24
   modified files after its first open. No other file under `Assets`, `Packages` or `ProjectSettings`
   differs after the first open and a build.
2. **Three local absolute paths in the carried-over documents** were replaced by a neutral description
   (`Docs/legacy/README.md` says which). No code or number was touched.
3. **`.table_stamp`** (`Assets/_Game/Art/Materials`) is not committed. It is a cache file of the
   material builder that held the path of the private repository; the builder writes it again on the
   first build.

## 4. Version correspondence

| | |
|---|---|
| Tag | `baseline-q197` |
| Code | The working tree of the private repository as built into Q197 on 2026-11-30, 13:20 |
| Unity | 2022.3.62f3c1 (revision `1623fc0bbb97`) |
| Packages | Universal RP 14.0.12, Input System 1.7.0, Test Framework 1.1.33, TextMeshPro 3.0.9, uGUI 1.0.0 |
| Rules hash | `aa7b506143cf` (standard battle, normal speed, scripted player, `candidate=official`) |
| Tests | 111 EditMode tests |

A comparable battle: `Tools\player_run.ps1` with `-Shots "result@end+2" -Extra "-bsBattle -bsAuto
-bsGateTimeout 400 -bsSound 0"`. The full line to compare is in `Docs/BUILD_GUIDE.md`, section 7.
Runs at another speed, with other switches, or with a long capture list give other hashes by design.

## 5. What was verified, and where

Each row names the tree it was run on. Nothing was carried over from one tree to another.

| Check | Private repository (Q197 build) | Release folder (before the first commit) | Fresh clone from GitHub |
|---|---|---|---|
| Unity opens the project from an empty `Library` | not applicable (it grew over weeks) | yes, 14:33-14:37 | yes, 14:47-14:50 |
| Scripts compile | 0 errors | 0 errors | 0 errors |
| Missing scripts | none reported in the build log | none reported in the build log | none reported in the build log |
| EditMode tests | 111 / 111 (`rules_Q197.xml`, 13:20) | 111 / 111 (14:37) | 111 / 111 (14:50) |
| PC Player build | ok, 200,366,982 bytes (13:20) | ok, 200,366,982 bytes (14:38), 0 shader errors | ok, 200,366,982 bytes (14:52), 0 shader errors |
| Scripted standard battle, normal speed | `loghash=aa7b506143cf` (13:30) | `loghash=aa7b506143cf` (14:43), 0 exceptions | `loghash=aa7b506143cf` (14:57), 0 exceptions |
| Played by a person | once, on Q164 (the project owner) | no | no |

The build in the release folder reports `git_sha=unknown` because the folder was not yet a Git
repository when it was built.

## 6. Acceptance of the GitHub baseline

Repository: https://github.com/lansijian/BeyondSight (public, default branch `main`).

| Check | Result |
|---|---|
| First commit on `main` | `57b76322a45c4b3408ff0db4038756183990e`, 2026-11-30 14:45, "chore: establish BeyondSight Q197 production baseline": 508 files, 74.78 MB |
| Push | 14:46, as a new branch; the repository was empty before (no branch, no tag); nothing was forced |
| Fresh clone | 14:47, over HTTPS without any credential, into a new folder on another drive whose path shares nothing with the private repository. `HEAD` and the tree hash equal the pushed commit (`b7bc3f4ec65fc0d4df04917ed1e954528d01160b`); 508 tracked files; working tree clean |
| Clone against the private working tree | `Packages`, `ProjectSettings`, `Tools`, `ArtSource/Blender`: no difference. `Assets`: only the 24 texture meta files of section 3, and `.table_stamp`, which is not committed |
| Meta files | 201; every asset has one; the GUID of every one is the private tree's |
| Git LFS | not used: no pointer file, nothing to fetch. No symlinks, no submodules; all 508 entries are ordinary files |
| Local absolute paths in the tree | none |
| Unity on the clone, from an empty `Library` | opened 14:47-14:50; 0 compile errors; no missing script reported |
| EditMode tests on the clone | 111 / 111 (14:50) |
| PC Player from the clone | ok at 14:52; 200,366,982 bytes, the size of the private Q197 build; 0 shader errors; `BUILD_INFO.txt` reads `git_sha=57b76322…`, `git_dirty=0` |
| Scripted standard battle on that Player | 14:57: the whole `[AUTO] RESULT` line is the private Q197 run's, `loghash=aa7b506143cf`; 0 exceptions |
| Clone's working tree after open, build and run | clean (the outputs are ignored) |
| Not tested | the international Unity edition; macOS or Linux; Android; a person playing the clone |

This section was added in a second commit that changes this file only
(`git diff 57b76322 HEAD` lists `Docs/BASELINE_Q197.md`). The tag `baseline-q197` points at that second
commit, so that the tagged tree is the one these lines describe; its `UnityProject`, `Tools`, `ArtSource`,
`AssetManifest` and `ThirdParty` folders are those of the commit that was cloned and verified.

## 7. Known defects and open points

From the code review (`Docs/DEVELOPMENT_STATUS.md` has the full list):

- No save file and no way to continue a run; `MoveGuard` and `UnlockSlot` exist in the rules and have no
  control; the difficulty is fixed to Standard.
- The balance numbers are a first pass. The sounds had not been listened to by ear when the baseline was
  taken.
- Three compiler warnings in the Player build: two fields assigned and never used
  (`BattleController._autoRiftSerial`, `_fireWave`) and one obsolete property
  (`Resolution.refreshRate` in `PerfProbe.cs`).
- The HUD is IMGUI and the input is the legacy Input Manager; both have to be replaced for an AR version.
- `Tools/` carries three paths of one machine (`Docs/BUILD_GUIDE.md`, section 8).
- Made with the Unity China edition; the international edition and any system other than Windows were
  not tried.
- The first frame of a launch is black on purpose; it is not a defect.
