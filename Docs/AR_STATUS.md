# AR status

**Current phase: AR02 — Spatial battlefield and native Rokid integration. A development candidate.** Its
work is committed on `feature/ar02-spatial`: the first Rokid XR APK with the game in it is built, and
nothing on Rokid AR Studio is verified, because no device has been connected. The phase is not accepted on
the device until it has been. AR03 has not been started.

| | |
|---|---|
| Branch | `feature/ar02-spatial`, from `feature/ar01-foundation` (`ff6787d47f58d83ff5f12d72e28f991be59f315b`) |
| Commits of the phase | `2a3af8e68170692bd096c63ea89bfce577798aab` the phase's code; `54cf19245ab0…`, `4dca309ab25c…`, `2f721838b005…`, `6f2686ecdb41…` what the first compile of the adapter and the first runs of the build scripts asked for; the documents follow |
| Workspace | `E:\Rokid2027\界隙\BeyondSight-Development` (the only one for the main line); the XR build is made in `E:\Rokid2027\BeyondSight-XRBuild\<commit>`, a managed stage that is never edited |
| Date | 2026-11-30 |

## Done, and how it is known

| Item | Status |
|---|---|
| Input frames: a click is one frame's Down and Up, so a short pulse is not lost; one snapshot a frame, every reader sees the same; an event that arrives after the snapshot waits for the next frame; a lost hand lets go of what it held and does not click | EDITOR VERIFIED — `InputLayerTests` (12, one of AR01's rewritten for the pulse), `SpatialInputTests` (5) |
| Each hand on its own: `ISpatialInputSource`, `SpatialInputFrame`, `HandState` (tracked, timestamp, thumb tip, index tip, pinch point, pinch strength and state, pinch edges, aim pose, ray valid), `HeadPoseState`, `TrackingState`. The PC battle keeps `IBattleInputSource`; the Rokid bridge (`RokidXRInputProvider`) writes one hand at a time — the active one | STATIC VERIFIED, and exercised by the tests of this table |
| `XRSessionController`: Uninitialized, Initializing, Running, Paused, Failed, Stopped; Start and Stop idempotent; it observes when XR Plug-in Management starts the loader itself, which is how the XR build is set | STATIC VERIFIED: compiled in the staged workspace; never ran |
| `BattlefieldSpace`: rules ↔ battlefield local ↔ XR world, positions, directions, distances, rotations, rays; rules coordinates and `WorldMap.S` untouched; identity on the desktop; the game's objects are never moved — the XR rig is placed by the inverse | EDITOR VERIFIED — `BattlefieldSpaceTests` (9): round trips, each part of a transform, the 7 pads and 6 rift gates by rules index, the rules of a seed unchanged |
| Placing the battlefield (WaitingForTracking → PlacementPreview → Placed; Manipulating, TrackingLost, Recovery), 0.9 m wide from its real extent, moved by two hands: translate, scale 0.6–2.0 of the placed scale, rotate about the vertical around the pivot; a base taken once per gesture, so nothing accumulates; a hand or the head lost ends the gesture, keeps the place, and nothing jumps on return; two hands at work block a single hand's pick; the numbers in `SpatialConfig` | SIM VERIFIED — `SpatialBattlefieldTests` (9) |
| Ray picks: a pad and a rift gate, by rules index, after the battlefield was moved; no ray, no hit, no old hit | SIM VERIFIED — the same tests |
| The spatial panel (confirm place, place again, reset scale, cancel) and its orders | SIM VERIFIED — `Orders_ResetScale_PlaceAgain_Cancel`; the panel's look is not judged |
| The simulator in `XRSimulation.unity`: a head and two made-up hands on the production path, proxies, keys | SIM VERIFIED — PlayMode 2 of 2 (`XRSimulationPlayModeTests`): the scene starts the game on a head and hands, no tactical camera, the preview 0.9 m wide, the camera at the inverse place, confirm and place again |
| The Rokid adapter of the device build: `BeyondSightXrBoot` (AppRoot → anchor → rig placement → the official `RKCameraRig`; the SDK's gesture module; `RokidSpatialInputSource`; `XRSessionController`; then the whole game), AR background without sky, fog and far mountains, a text in front of the camera when the XR runtime fails | STATIC VERIFIED: compiled for the Editor and for Android in the staged workspace; never ran |
| Staged XR workspace: `Tools\xr\prepare_xr_stage.ps1` (the commit exported, the XR manifest written), `Tools\xr\build_rokid.ps1` (prepare, build, acceptance on evidence). The PC game's manifest is untouched: Input System 1.7.0, no XR package | ran end to end; the last run, from `6f2686ecdb41…`: prepare 3 min 39 s, build 7 min 46 s |
| The game's XR APK: 85,912,309 bytes, sha256 `ae1dc23dcc3f5df53d9b990e5546eb0ba65ab8b0000dc8ecdc767dcd636e50e4`; package `com.beyondsight.game`, versionCode 1; minSdk 28, targetSdk 36; `arm64-v8a`, IL2CPP, OpenGL ES 3; 0 build errors; launcher `com.unity3d.player.UnityPlayerActivity`; OpenXR with Rokid's five features and Unity's Hand Tracking; active input handling Both; the SDK's six permissions, none removed | APK BUILT — `E:\Rokid2027\BeyondSight-XRBuild\6f2686ecdb41\Builds\Android\rokid\BeyondSight.apk`, written by that build; its content read back from the APK: the game's three assemblies and the adapter, the SDK and the XR packages, the XR loader's pre-load, the launch scene of one object |
| `Tools\xr\install_rokid.ps1 -Action check` | ran once: no device attached — NOT TESTED |
| PC regression: EditMode 146 of 146 (the 123 of AR01 unchanged, 23 new), PlayMode 2 of 2, PC Player built, scripted standard battle `loghash=aa7b506143cf`, its result line identical to the baseline's | EDITOR VERIFIED (tests) and a Player run |
| Repository hygiene workflow (`.github/workflows/hygiene.yml`) | ran on GitHub at the push of the branch: see the run list of the branch |
| Anything on Rokid AR Studio | NOT TESTED: no device has been connected |

## What AR02 did about AR01's review

Fixed, each with a test that fails without it: the pulse of one frame (`Simulated_APinchIsAButtonForOneFrame…`),
the one snapshot a frame (`OneSnapshotAFront_EveryReaderSeesTheSame…`), the pinch nobody read and the
loss during a pinch (`AHandLostWhilePinching…`, `AHandLostDuringManipulation…`), two hands writing one
button (the spatial contract; the bridge writes the active hand only), the ray of the SDK
(`GesEventInput.GetRayPose(hand)` in both Rokid sources; no ray → no hit), the assumed space of
`GestureBean.position` (not assumed: read from the SDK's own use, kept behind a function, not measured),
and the SDK's lifecycle (`XRSessionController`, started by the XR boot alone or observed when XR
Plug-in Management starts the loader). Not reproduced: none of them was found to be wrong as reported.

## Blockers

1. **No Rokid AR Studio has been connected.** The whole device path of this phase is compiled and packed, not run.
2. **The official Emulator was not obtained** (matrix, section 7) and the official rig's input modules throw on entering play mode in the Editor (matrix, section 10): the Rokid sources and the XR boot cannot be exercised without a device.
3. **The battle has no interface on the device yet.** The HUD of the PC battle reads the mouse and is drawn on the screen; in the XR build the battlefield can be placed, moved and pointed at, and no wave can be begun. That is the work of AR03.

## Known limits

- The PC game is unchanged in behaviour and in its manifest (no XR package, Input System 1.7.0 kept).
- The thumb and index tips of the SDK's hand data are read as world positions because the SDK's own ray code reads them so; they are not measured on a device. The two-hand gesture depends on them.
- The battlefield is placed on a plane 35 cm below the eyes where the pointing hand's ray meets it. Plane detection and anchors exist in the SDK and are not wired in; nothing is kept from one launch to the next.
- The two-hand gesture does not look at the battle's panels: they cannot be reached by hand yet.
- The device's rendering settings (MSAA, the URP asset, the Rokid recommendations), comfort, frame rate and heat are not touched; they are AR05.
- Launch arguments are read in every build.
- Every stage made for a commit stays under `E:\Rokid2027\BeyondSight-XRBuild\` (about 2–5 GB each); nothing is deleted by the scripts.

## Next single task

When AR02 is accepted: AR03 — the battle by hand, on the spatial input of this phase: a world-space
interface in place of the screen-space HUD (choose a guard, pinch to set it on a pad, open a rift link),
verified in the simulator. And, as soon as a device is connected, the acceptance list of
`Docs/DEVICE_RUNBOOK.md` on this phase's APK.
