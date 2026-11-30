# Device runbook

How the game is simulated on the PC, built for Android (the PC game and the Rokid XR build), put on Rokid
AR Studio and checked there. Each section says how far it has been executed (AR02, 2026-11-30). Status
words: `Docs/AR_STATUS.md`.

## 1. Simulation on the PC — SIM VERIFIED

No device and no SDK is needed; the PC game has no Rokid package.

**The spatial simulator.** In the Editor (Unity 2022.3.62f3c1, project folder `UnityProject`) open
`Assets/_Game/Scenes/XRSimulation.unity` and press **Play**. The scene's one object starts
`SpatialSimulator` (Editor and development builds only): a head camera and two made-up hands that write
the same `ISpatialInputSource` the Rokid source writes. The game is then started the way the Rokid boot
starts it — the camera under `LaunchContext.RigPlacement`, the battlefield placed by
`SpatialBattlefieldController` — so the simulator drives the one production path. The overlay at the top
left says `SPATIAL SIMULATOR - SIMULATED, not a device`.

| Key | What it does |
|---|---|
| **F1 / F2 / F3 / F4** | what the mouse moves: left hand / right hand / both hands / head only |
| mouse | moves the selection in the view plane, at the hands' depth |
| hold **Left Shift** | pinch (in "both", both hands pinch) |
| **[** and **]** | hands nearer / farther |
| **T** / **Y** (both) | hands closer / farther apart — the battlefield scales |
| **G** / **H** (both) | turn the line between the hands — the battlefield turns about the vertical |
| **W A S D** or arrows, **Q** / **E** | move the head; down / up |
| hold the **right mouse button** and move | look around |
| **F5** / **F6** | left hand lost / right hand lost |
| **F7** or **F9** | all lost (head too); **F8** or **F10**: back |
| **F12** | place the battlefield again (it follows the ray until confirmed) |
| **Tab** | confirm the placement (a pinch with the ray on the panel's button does the same) |

What is visible: spheres for thumb tip, index tip and pinch point of each hand, the rays, the two hands'
midpoint while a two-hand gesture is at work, the extent of the battlefield, a marker on every pad and
rift gate (gold under the ray, orange when picked), the panel of orders — *Confirm place*, *Place again*,
*Reset scale*, *Cancel* — with the state and the scale, above the battlefield's far corner.

What starts: the battlefield comes up at 0.9 m wide on a plane 35 cm below the eyes, a metre ahead, and
follows the pointing hand's ray until it is confirmed. Both hands pinching for 0.15 s begin a
manipulation; moving the midpoint translates, the distance scales (0.6–2.0 of the placed scale), the turn
of the line rotates. Letting go keeps the place. A hand that is lost ends the gesture and keeps the last
valid place; nothing moves until a new gesture begins.

What the simulation does **not** exercise: the IMGUI HUD of the battle (it still takes the real mouse and
is not drawn into a headset), hand tracking, a real room. Those are AR03 and the device.

Automated: PlayMode test `SpatialSimulation_TheSceneStartsTheGameOnAHeadAndHands_…`; the controller's
behaviour (placing, translate, scale, turn, loss, return, mutual exclusion, picking pads and gates after
a transform, orders, head tracking lost) in the EditMode tests of `SpatialBattlefieldTests`.

**The pointer simulation of AR01** (the battle on a simulated pointer and buttons, F9/F10 for the hands)
is kept for its PlayMode test and is started by `BootEntry.StartGame()` with the XRSimulation mode when
no spatial source is bound; in a Player with `-bsLaunch xrsim`.

```
D:\Unity\Editor\Unity.exe -batchmode -nographics -projectPath UnityProject -runTests -testPlatform PlayMode -testResults Evidence\playmode.xml -logFile Evidence\unity_playmode.log
```

(`Tools\unity_tests.ps1 -Platform PlayMode -Tag <name>`; `-Filter <name>` runs one fixture or test.)

## 2. Android toolchain

| Part | On the development machine | How to see it in the Editor |
|---|---|---|
| Editor | Unity 2022.3.62f3c1, Android Build Support module | Hub → Installs |
| JDK | 11, external: `D:\Unity\tools\jdk-11` | Edit → Preferences → External Tools → JDK |
| Android SDK | `D:\Android\Sdk` (build-tools 34.0.0 / 36.1.0 / 37.0.0, platforms android-34 / 36 / 36.1) | same, Android SDK |
| NDK | 23.1.7779620 (r23b) | same, NDK |
| adb | `D:\Android\Sdk\platform-tools\adb.exe` (not on `PATH`) | — |

Rokid UXR 3.0.3 asks for: Minimum API Level 28, ARM64 only, IL2CPP, OpenGL ES 3; the adapter sets them.
Unity's Android tools refuse a project path with characters outside ASCII, and one build was lost to a
cleanup of the system's temporary folder: the staged build below has an ASCII path and a `TEMP`/`TMP` of
its own (`E:\Rokid2027\BeyondSight-BuildTemp`).

## 3. Building an APK

### 3.1 The Rokid XR build of the game — the staged workspace

The XR build is made from a commit, never from a working tree, and never by keeping a second copy of the
game. `Tools\xr\prepare_xr_stage.ps1` exports the commit (plain `git archive`: no history, no Library, no
evidence) into `E:\Rokid2027\BeyondSight-XRBuild\<first 12 of the sha>` and writes the XR manifest over the
game's: the Rokid registry (`https://npm.rokid.com/`, scope `com.rokid`), `com.rokid.xr.unity` 3.0.3,
Input System 1.8.1, the two modules the SDK needs and does not declare, and the adapter
`com.beyondsight.rokidxr` from the same commit (`file:../../XRSdk/com.beyondsight.rokidxr`). The PC
game's own manifest is not touched and keeps Input System 1.7.0 and no XR package.

```
cd E:\Rokid2027\界隙\BeyondSight-Development
powershell -NoProfile -ExecutionPolicy Bypass -File Tools\xr\prepare_xr_stage.ps1 -SourceRepo . -Commit <sha>
powershell -NoProfile -ExecutionPolicy Bypass -File Tools\xr\build_rokid.ps1 -Stage E:\Rokid2027\BeyondSight-XRBuild\<sha12> [-Name rokid] [-Dev]
```

`build_rokid.ps1` takes the Unity lock, runs `BeyondSight.XR.Editor.XRStageSetup.Prepare` (the Android
settings, the OpenXR loader for Android with Rokid's five features and Unity's Hand Tracking — the steps
that worked in the probe of AR01 — and the XR launch scene `XRLaunch.unity`, which holds one object), then
`XRStageSetup.BuildApk`. It accepts the result only on evidence: the APK and its `BUILD_INFO.txt` written
by that run, no compile error, no shader error, no failed build in the logs, the package read from the
APK (`com.beyondsight.game`), the XR native libraries and the game's data in it. Output:
`<stage>\Builds\Android\<name>\BeyondSight.apk`.

Measured on the development machine (2026-11-30, commit `6f2686ecdb41…`): a new stage opens and imports the
game in about 2½ minutes, `prepare` took 3 min 39 s and the build 7 min 46 s; the APK is 85.9 MB with
0 build errors. What cost runs on the way, for the next script: `tar` on this machine is GNU tar, which
reads `E:` in an archive name as a remote host (the script gives it relative paths); a PowerShell string
that opens with `'` and closes with `"` keeps a whole script from parsing — parse a script with
`[System.Management.Automation.Language.Parser]::ParseFile` before a long run; and code that is not in the
PC project is compiled for the first time in the stage, where the Android player compile is a second
gate after the Editor's.

The first APK with the game in it: `E:\Rokid2027\BeyondSight-XRBuild\6f2686ecdb41\Builds\Android\rokid\BeyondSight.apk`
(sha256 `ae1dc23dcc3f5df53d9b990e5546eb0ba65ab8b0000dc8ecdc767dcd636e50e4`), never installed anywhere.

What the XR launch does (`XRSdk/com.beyondsight.rokidxr/Runtime/BeyondSightXrBoot.cs`): AppRoot →
SpatialAnchorRoot → XrRigPlacement → the official `RKCameraRig` (its camera is the only camera and its
listener the only one); the SDK's gesture module; `RokidSpatialInputSource`; `XRSessionController`
(observing when XR Plug-in Management starts the loader itself, as it is set to here); then
`BootEntry.StartGame()`. The game makes no camera of its own, no tactical camera, and in AR shows no
skybox, no fog and no far mountains with the cloud sea: the room is the background, the floating
battlefield stays. When the XR runtime fails, a text in front of the camera says `XR FAILED` and the log
has `[XR] FAILED: …`; there is no fallback to the desktop.

The stage is a build artefact: not committed, nothing in it edited by hand, made again for each commit.

### 3.2 The PC game as a plain Android app

`Tools\android_build.ps1 -Build <name>` (entry `BootBuild.BuildAndroid`) still builds the PC battle as an
Android app. Since AR02 an Android build without `-bsLaunch desktop` is a RokidDevice launch, and that
needs the rig the XR build brings: a plain Android build of the PC game has no camera to show anything.
NOT TESTED in AR02.

### 3.3 The isolated probe of AR01

`E:\Rokid2027\BeyondSight-XRProbe` (the SDK alone, its samples, a minimal scene and its APK) is kept as
it was; its script is `Tools/xrprobe/XRProbeSetup.cs`.

## 4. Installing on the device

```
powershell -NoProfile -ExecutionPolicy Bypass -File Tools\xr\install_rokid.ps1 -Action check
powershell -NoProfile -ExecutionPolicy Bypass -File Tools\xr\install_rokid.ps1 -Action info
powershell -NoProfile -ExecutionPolicy Bypass -File Tools\xr\install_rokid.ps1 -Action install -Apk <apk> [-Serial <serial>]
powershell -NoProfile -ExecutionPolicy Bypass -File Tools\xr\install_rokid.ps1 -Action launch  [-Serial <serial>]
powershell -NoProfile -ExecutionPolicy Bypass -File Tools\xr\install_rokid.ps1 -Action logcat  [-Serial <serial>] [-LogcatLines 500]
```

`check` lists the devices (`adb devices -l`) and reads model, Android release, SDK, ABI and firmware of the
one it will use; `install` does `adb -s <serial> install -r` and reads the version back; `launch` resolves
the launcher activity from the device (`cmd package resolve-activity`) and starts it; `logcat` writes a
bounded log and prints the lines that begin with `[XR]`, `[HOST]`, `[CAMERA]`, `[SPATIAL]`, `[WORLD]`.
One device at a time: with several attached and no `-Serial` it refuses; with none it says NOT TESTED once
and exits — it never waits or scans again.

## 5. Device preparation — NOT TESTED

Developer options and USB debugging on Station Pro; Max Pro connected to Station Pro; the ADB authorisation
dialogue accepted on the device; the model, system version and ABI read with `-Action check`; the Rokid
firmware compared with the SDK's compatibility list; first the probe's APK, then the game's.

## 6. Acceptance list on the device — all NOT TESTED

No Rokid AR Studio has been connected. What each item rests on in the meantime:

| # | Item | On the device | On the PC |
|---|---|---|---|
| 1 | The APK installs and starts | NOT TESTED | APK BUILT: 85.9 MB, commit `6f2686ecdb41…`, 2026-11-30 (see `AR_STATUS.md`) |
| 2 | Real 6DoF head tracking | NOT TESTED | the head is a made-up pose |
| 3 | Left and right eye shown correctly | NOT TESTED | — |
| 4 | The battlefield is placed and can be re-placed | NOT TESTED | SIM VERIFIED |
| 5 | Hand tracking | NOT TESTED | — |
| 6 | Pinch confirms | NOT TESTED | SIM VERIFIED (pinch as a state and as edges) |
| 7 | Two hands translate, rotate, scale | NOT TESTED | SIM VERIFIED |
| 8 | Guards and rifts picked by ray | NOT TESTED | SIM VERIFIED (a pad and a gate by their rules index, after a transform) |
| 9 | Upgrade chosen | NOT TESTED | AR03 |
| 10 | A guard taken over | NOT TESTED | AR04 |
| 11 | Tracking lost and back | NOT TESTED | SIM VERIFIED (a hand, the head; no jump on return) |
| 12 | Pause, background, resume | NOT TESTED | `XRSessionController` has the states; never ran |
| 13 | Four waves and the Boss to the end | NOT TESTED | the PC game does; on the device the battle has no interface yet |
| 14 | Audio and where it comes from | NOT TESTED | — |
| 15 | Frame rate and heat over time | NOT TESTED | AR05 |
| 16 | Interface readable and comfortable | NOT TESTED | AR03 |

A row becomes DEVICE VERIFIED only by a run on the real device, with the device's serial, its firmware
and the APK's version written down.

## 7. Android permissions

The SDK's archives bring `CAMERA`, `RECORD_AUDIO`, `READ_EXTERNAL_STORAGE`, `WRITE_EXTERNAL_STORAGE`,
`VIBRATE` and `WRITE_SETTINGS` into the merged manifest (read from the probe's APK in AR01). None was
removed in AR02: which of them the SDK needs to work is not known without a device, and the game itself
records nothing — no camera picture, no hand image, no room data leaves the device. Deciding what may go
is a device test (AR06).

## 8. Release

- Store: `https://open.rokid.com/` — AR Studio Store → 空间应用 → Rokid Max Pro (to confirm in the
  console). NOT VERIFIED.
- Contest: `https://spatialjoy.rokid.com/2026` — the AR game track's format to be read from the page.
  NOT VERIFIED. Android games are not submitted through the AIUI platform.
- Publishing, submitting, paid apps and agreements are decided by the user.
