# AGENTS.md — how work is done on BeyondSight

Rules for every agent and every session. The roadmap is `Docs/AR_ROADMAP.md`; where things stand is
`Docs/AR_STATUS.md`; start each session by reading those two and nothing else of the past.

## 1. Manner of work

Engineering mode, not research mode:

    locate → smallest change → targeted check → commit → update the status

- Begin each turn with at most 300 characters of goal and steps, then act.
- Read only the code the task touches; do not re-read a file that has not changed.
- Use `git diff`, `rg`, line ranges and script summaries. Never load a whole repository or a whole log.
- Large logs are read through a script that extracts errors, exceptions, warnings and the result line.
- The same fix twice without success: change the method. One blocker: at most three sensible paths, then
  record BLOCKED and carry on with what does not depend on it.
- A dependency that is missing is recorded; it is never faked to get past a check.
- While a build or a test runs, do not poll it and do not re-think what is already decided.
- One status record per phase (`Docs/AR_STATUS.md`), about 600 characters of prose. No report per change.
- Do not add tests, screenshots or builds to show effort. Stop when the phase's gate is met.

## 2. Git

- The authority is `https://github.com/lansijian/BeyondSight`. The old private repository and its evidence
  are history only: never edit it, never copy from it into the game.
- One workspace for the main line: `E:\Rokid2027\界隙\BeyondSight-Development` (a clone). No second clone
  of the main line in use at the same time.
- At the start of a session: `git fetch origin --tags`, compare `origin/main` with the last accepted
  phase's commit, make sure the tree is clean.
- One branch per phase, from the accepted HEAD of the phase before:
  `feature/ar01-foundation`, `feature/ar02-spatial`, `feature/ar03-ui`, `feature/ar04-turret`,
  `feature/ar05-balance`, `feature/ar06-device`.
- Commit when a piece is complete. At the end of a phase: push the branch, open a PR (Draft is fine), stop.
- Never: merge into `main` yourself, move the `baseline-q197`, `v0.3.5` or `baseline-ar03-v8` tags, force-push,
  `reset --hard`, `clean -fd`, delete evidence, delete anything in the old private repository. (`main` was
  advanced once, by fast-forward and on the user's explicit authorization, on 2026-12-02.)
- Commit identity: `lansijian <147810225+lansijian@users.noreply.github.com>`, set in the clone's own
  config. Never write a personal e-mail address into a commit.
- Never committed: `Evidence/`, `Builds/`, `Library/`, `Temp/`, `Logs/`, recordings, keystores, any SDK
  binary that is not licensed for redistribution (the Rokid SDK is fetched from its registry, not stored).

Before every push: `git status`, read the list of changed files, `git diff --cached --check` (leaving
out `*.meta`, `*.unity`, `*.asset`, `*.mat`, `*.prefab`: Unity writes a space after empty keys in its
YAML), the tests that the change touches have passed, README and status say what is true.

## 3. What may not change

- The rules core (`UnityProject/Assets/_Game/Runtime/Core/Rules`, `BeyondSight.Core`) decides every number,
  hit, cost and phase. Presentation never writes rule state; all change goes through `GameCommand`.
- The map, the art, the rift mechanic and the stable rules of the baseline. The PC game keeps working with
  no XR device and no XR package installed: `UnityProject/Packages/manifest.json` has no XR package.
- The editor stays on Unity 2022.3.62f3c1 and URP 14.0.12 until a change is verified and accepted.
- The Rokid SDK code stays in the adapter (`XRSdk/`), never in `BeyondSight.Core`.
- No other game project's code is brought in.

## 4. Status words

Use exactly these, one per item, never mixed:

| Word | Means |
|---|---|
| STATIC VERIFIED | read in code or configuration; compiled where compilation is part of it |
| EDITOR VERIFIED | ran in the Unity Editor |
| SIM VERIFIED | ran with simulated input in the Editor |
| APK BUILT | an Android build succeeded |
| DEVICE VERIFIED | ran on the real Rokid AR Studio |
| BLOCKED | a real blocker exists; it is named |
| NOT TESTED | not executed |

"Simulated" input is never evidence of what a device does. No device has been connected so far: nothing is
DEVICE VERIFIED.

## 5. Checks and their cost

- Day to day: a targeted compile, the tests the change touches, `git diff`.
- At a phase gate: all EditMode tests, the PlayMode tests, one complete PC regression (Player build and a
  scripted standard battle at normal speed), an Android build when the phase touches Android or XR.
- The PC regression is `Tools\verify_chain.ps1 -Build <name>` (compile check, backup, EditMode tests, the
  Player) followed by `Tools\player_run.ps1` with `-Shots "result@end+2" -Extra "-bsBattle -bsAuto
  -bsGateTimeout 400 -bsSound 0"`. The `[AUTO] RESULT` line's `loghash` is the number to compare.
- PlayMode: `Unity.exe -batchmode -nographics -projectPath UnityProject -runTests -testPlatform PlayMode
  -testResults <xml>`.
- A failed full build is retried once, then the cause is found. No rows of intermediate builds.
- Evidence: at most six key screenshots and one demo recording per phase; they stay in ignored folders.
  Never frame-by-frame captures, never whole-disk scans.

## 6. Input and device facts to remember

- The battle reads its input through `BattleInput` → `InputRouter.Source` (`IBattleInputSource`). Desktop,
  simulated and device sources are swapped there; the battle code names no device.
- Launch modes: `-bsLaunch desktop|xrsim|rokid`; `XRSimulation.unity` forces the simulation.
- `XRSdk/com.beyondsight.rokidxr` is the Rokid adapter. It is not in the game's manifest: the SDK starts
  itself in every Player it is in and calls Android-native code. Adding it is an AR02 decision.
- Unity's Android tools refuse a project path with non-ASCII characters: an APK is built from an ASCII path.
- One Unity process at a time (`Tools\unity_lock.ps1`); never delete `UnityProject\Temp\UnityLockfile`.
- The machine is shared: no real mouse or keyboard automation while someone is using it.

## 7. Phases

AR01 → AR06 in order; a phase is entered only after the user has accepted the one before. At the end of a
phase: commit, push the branch, update `Docs/AR_STATUS.md`, give the summary in the agreed form, stop. A
phase with a BLOCKED key item is not declared complete: what passed is kept and the blocker is named.

## 8. Files that are kept

| File | What it is |
|---|---|
| `AGENTS.md` | this file, under 150 lines |
| `Docs/AR_ROADMAP.md` | the phases and their gates |
| `Docs/AR_STATUS.md` | phase, HEAD, done, blockers, next step |
| `Docs/ROKID_DEVICE_MATRIX.md` | the SDK, the device, the interfaces, each with how it is known |
| `Docs/DEVICE_RUNBOOK.md` | simulation, APK, adb, device, release |
| `Docs/BASELINE_Q197.md` | the baseline this roadmap started from |
| `Docs/NEXT_PHASE_AR04.md` | the next phase's requirements (not started) |
