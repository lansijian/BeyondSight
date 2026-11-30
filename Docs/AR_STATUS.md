# AR status

**Current phase: AR01 — Rokid SDK and XR foundation.** Its work is committed and pushed on
`feature/ar01-foundation`; it waits for the user's review. Nothing after AR01 has been started.

| | |
|---|---|
| Branch | `feature/ar01-foundation`, from `baseline-q197` (`beb3fb4ae383c5ccfa8adf0241589003ace783ab`) |
| Code commit of the phase | `85607cf3871b66f69c255bf5dc14744cbbd002e4` (the documents follow it on the same branch) |
| Workspace | `E:\Rokid2027\界隙\BeyondSight-Development` (the only one for the main line) |
| Date | 2026-11-30 |

## Done, and how it is known

| Item | Status |
|---|---|
| SDK identity: UXR 3.0 as `com.rokid.xr.unity` 3.0.3 + `com.rokid.openxr` 3.0.3 from `https://npm.rokid.com/`; checksums; the registry's own note that AR Studio takes 3.0.3 and not 4.x | STATIC VERIFIED |
| Interfaces of the SDK (head, hands, joints, pinch, rays, planes, anchors, session) with namespace, type, member and source file; Android requirements; the OpenXR features | STATIC VERIFIED (`Docs/ROKID_DEVICE_MATRIX.md`) |
| Probe project: package imports, compiles with the official samples and the adapter; settings, XR loader and the five Rokid features made by script | STATIC VERIFIED |
| Probe project: minimal scene with the official `RKCameraRig` | EDITOR VERIFIED (the object is made) |
| Probe project: minimal XR APK, 37.9 MB, `arm64-v8a`, minSdk 28, package `com.beyondsight.xrprobe` | APK BUILT |
| The official rig in play mode in the Editor without a device | BLOCKED: its input modules throw `NullReferenceException` on entering play mode |
| Official Emulator | BLOCKED: not in the SDK packages, no registry package, the documentation page could not be reached with the tools of this session |
| Official samples imported and compiled; none of them run | the run: NOT TESTED |
| Input layer of the game: `IBattleInputSource`, `InputRouter`, `BattleInput`, Desktop and Simulated sources, semantic actions; the battle names no device | STATIC VERIFIED, 12 EditMode tests |
| Simulation scene `XRSimulation.unity` on the simulated source, an action reaching the rules, loss and return of tracking | SIM VERIFIED (1 PlayMode test, passed); the scene opened as the first scene of play mode also ran: EDITOR VERIFIED by its log lines (`[CAMERA] mode=XRSimulation`, `[INPUT] source=SimulatedXR`) |
| Launch modes and camera mode; the battle is bound to its camera and rig before its first frame | STATIC VERIFIED (the Desktop launch) and SIM VERIFIED (the simulation launch) |
| Rokid adapter `XRSdk/com.beyondsight.rokidxr` | STATIC VERIFIED: compiled against the real SDK in the probe; never ran |
| Android build entry `BootBuild.BuildAndroid`, `Tools\android_build.ps1` | STATIC VERIFIED; the game's own APK: NOT TESTED |
| PC regression: EditMode 123 of 123 (the 111 of the baseline unchanged, 12 new), PlayMode 1 of 1, PC Player built (0 errors, the three warnings of the baseline), scripted standard battle `loghash=aa7b506143cf`, its result line identical to the baseline's | EDITOR VERIFIED (tests) and a Player run |
| Repository hygiene workflow (`.github/workflows/hygiene.yml`) | ran on GitHub at the push of the branch: **success** (run 46415876170); no Unity license involved |
| Anything on Rokid AR Studio | NOT TESTED: no device has been connected |

## Blockers

1. **The official Emulator was not obtained** (details in the matrix, section 7). Until it is, the project's own simulated source stands in, and the official rig cannot be exercised in the Editor.
2. **The SDK starts itself in every Player it is in** and calls Android-native code there. That is why it is not in the game's manifest. Before a device build exists, one of two ways has to be chosen and verified: prove what a PC build does with it, or build the Android XR app from a project of its own that takes the game as a package.

## Known limits

- The PC game is unchanged in behaviour and in its manifest (no XR package, Input System 1.7.0 kept); its Player is 18.7 KB larger for the input assembly.
- An Android build needs a project path with ASCII characters only; the development clone has none such.
- A `-bsLaunch rokid` launch has no camera until the XR rig is added (AR02); an Android build of the game therefore plays the PC battle.
- The IMGUI HUD still takes the real mouse; the simulated pointer drives the battle code only (the native interface is AR03).
- `GestureBean`'s coordinate space, pinch timing and the permissions of the SDK's own archive are to be measured on the device.
- Launch arguments are read in every build; separating them into development builds is not done.

## Next single task

When AR01 is accepted: AR02 — first decide how the SDK enters an Android build without touching the PC build, then the battlefield in space (`BattlefieldSpace`).
