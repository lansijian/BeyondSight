# Device runbook

How the game is simulated on the PC, built for Android, put on Rokid AR Studio and checked there. Each
section says how far it has been executed (AR01, 2026-11-30). Status words: `Docs/AR_STATUS.md`.

## 1. Simulation on the PC — SIM VERIFIED

No device and no SDK is needed.

- In the Editor (Unity 2022.3.62f3c1, project folder `UnityProject`): open
  `Assets/_Game/Scenes/XRSimulation.unity` and press **Play**. The scene holds one object, `XRSimulationBoot`,
  which makes the game boot as an *XRSimulation* launch: the PC camera, the battle, and
  `SimulatedInputDriver`, which feeds the simulated XR source (`SimulatedXRInputProvider`) from the PC's own
  mouse and keyboard. The battle then reads that source exactly as a device build will read the Rokid source.
- The same in a Player: `BeyondSight.exe -bsLaunch xrsim` (or `-bsLaunch desktop` to force the PC launch,
  `-bsLaunch rokid` to select the device launch, which has no XR rig yet).
- Keys: as the PC game (1 2 3, Enter, Esc, Space, R, P, M; camera W A S D, Q E, wheel, + -, F). **F9** loses
  the hands: everything held is let go and nothing is held until **F10** brings tracking back.
- The overlay at the top left says `SIMULATION - not a device`, the source, tracking, launch mode, pointer
  and pinch. It is built into the Editor and development builds only.
- What the simulation does **not** exercise: the IMGUI controls of the HUD still take the real mouse events,
  and there is no head pose, no hand joints and no battlefield in space yet. Those come with AR02 (space and
  hands) and AR03 (native interface).

Automated: the PlayMode test `XRSimulationPlayModeTests` boots the game on the simulated source and gives an
action through it to the rules.

```
D:\Unity\Editor\Unity.exe -batchmode -nographics -projectPath UnityProject -runTests -testPlatform PlayMode -testResults Evidence\playmode.xml -logFile Evidence\unity_playmode.log
```

## 2. Android toolchain

| Part | On the development machine | How to see it in the Editor |
|---|---|---|
| Editor | Unity 2022.3.62f3c1, Android Build Support module | Hub → Installs |
| JDK | 11, external: `D:\Unity\tools\jdk-11` | Edit → Preferences → External Tools → JDK |
| Android SDK | `D:\Android\Sdk` (build-tools 34.0.0 / 36.1.0 / 37.0.0, platforms android-34 / 36 / 36.1) | same, Android SDK |
| NDK | 23.1.7779620 (r23b) | same, NDK |
| adb | `D:\Android\Sdk\platform-tools\adb.exe` (not on `PATH`) | — |

Rokid UXR 3.0.3 asks for: Minimum API Level 28, ARM64 only, IL2CPP, OpenGL ES 3 (the SDK's fixer would also
force the internet permission, switch off optimized frame pacing, and set Portrait as the default
orientation; its colour-space and graphics-API checks are switched off — `Docs/ROKID_DEVICE_MATRIX.md`).

**A project path with characters outside ASCII cannot build an APK** (Unity: "Invalid project path …
Android Tools don't work properly with non-ASCII paths"). The development clone is under such a path:
build Android from a clone at an ASCII-only path. `Tools\android_build.ps1` refuses to start otherwise.

## 3. Building an APK

### 3.1 The isolated probe (the Rokid SDK and the official rig)

The probe project is not part of the repository. It lives at `E:\Rokid2027\BeyondSight-XRProbe` and holds:
URP 14.0.12, the scoped registry `https://npm.rokid.com/` (`com.rokid`), `com.rokid.xr.unity` 3.0.3, the
SDK's own sample scenes under `Assets/UXRSamples`, a copy of the game's input contract, the adapter package
as an embedded package, and one Editor script, `XRProbeSetup.cs`:

```
D:\Unity\Editor\Unity.exe -batchmode -nographics -projectPath E:\Rokid2027\BeyondSight-XRProbe -quit -executeMethod XRProbeSetup.Prepare   -logFile <log>   % settings, XR features, the minimal scene
D:\Unity\Editor\Unity.exe -batchmode -nographics -projectPath E:\Rokid2027\BeyondSight-XRProbe -quit -executeMethod XRProbeSetup.BuildApk  -logFile <log>   % APK
```

`Prepare` does what the SDK's "Project Environment Fix" and the XR Plug-in Management window do, by script:
the Android player settings, a URP asset, the XR settings asset, the OpenXR loader for Android, the OpenXR
package settings and their feature sets, and the Rokid features enabled (the five Rokid features and Unity's
Hand Tracking Subsystem). `MakeScene` saves `Assets/XRProbe/XRMin.unity`: the official `RKCameraRig`
prefab, a ground plane and a cube. `BuildApk` writes `Builds/Android/xr-probe/beyondsight-xr-probe.apk`
(package `com.beyondsight.xrprobe`) and `Builds/Android/xr-probe-report.txt`.

To recreate the probe on another machine: make an empty project, put this in `Packages/manifest.json` —
`com.unity.render-pipelines.universal` 14.0.12, `com.unity.inputsystem` 1.8.1, `com.unity.textmeshpro`
3.0.9, `com.unity.ugui` 1.0.0, `com.rokid.xr.unity` 3.0.3, `com.unity.modules.androidjni`,
`com.unity.modules.unitywebrequesttexture`, the usual modules (animation, audio, imageconversion, imgui,
jsonserialize, particlesystem, physics, ui, uielements, unitywebrequest, video), and the scoped registry —
then copy `Tools/xrprobe/XRProbeSetup.cs` (this repository) into the project's `Assets/Editor/` and run
the two commands. `Active Input Handling` has to be "Both" or "Input System Package (New)".

Status of the probe (2026-11-30): packages resolved, compiled, configured; the minimal scene made; the APK
built (APK BUILT, 37.9 MB). The official rig does not run in the Editor without a device or the Emulator
(`Docs/ROKID_DEVICE_MATRIX.md`, section 2a). Start Unity with a temporary folder of the probe's own
(`TEMP` and `TMP` pointing into it): one build was lost to a cleanup of the system's temporary folder.

### 3.2 The game

```
git clone git@github.com:lansijian/BeyondSight.git E:\bs-android\BeyondSight      % an ASCII-only path
cd E:\bs-android\BeyondSight
powershell -NoProfile -ExecutionPolicy Bypass -File Tools\android_build.ps1 -Build ar01
```

Output: `Builds\Android\ar01\BeyondSight.apk` and `BUILD_INFO.txt`. Package `com.beyondsight.game`, version
from the Player settings (`1.0`), minimum API 28, ARM64, IL2CPP, OpenGL ES 3. `-Dev` makes a development
build (script debugging, the overlay). The entry point is `BeyondSight.EditorTools.BootBuild.BuildAndroid`;
the PC entry `BuildPlayer` is unchanged and switches the editor back to the Windows platform itself.

What the game's APK contains in AR01: the PC battle, played with the PC camera — no XR runtime (the Rokid
SDK is not in the game's manifest; `AGENTS.md` section 3 and `XRSdk/…/README.md` say why). A launch on the
glasses before AR02 would show the PC battle without head tracking and without a way to give input.

Launch arguments (`-bsLaunch`, the `-bs*` evidence switches) are read in every build; separating them into
development builds only is not done yet.

## 4. Installing on the device

The install script is AR06's work. Until then, by hand (all NOT TESTED — no device has been connected):

```
D:\Android\Sdk\platform-tools\adb.exe devices -l                                   % one line per device: serial, state, model
D:\Android\Sdk\platform-tools\adb.exe -s <serial> install -r <apk>
D:\Android\Sdk\platform-tools\adb.exe -s <serial> shell dumpsys package com.beyondsight.game | findstr versionName
D:\Android\Sdk\platform-tools\adb.exe -s <serial> shell cmd package resolve-activity --brief com.beyondsight.game
D:\Android\Sdk\platform-tools\adb.exe -s <serial> shell am start -n <package>/<activity>
D:\Android\Sdk\platform-tools\adb.exe -s <serial> logcat -d -t 500 > logcat.txt
```

The package and the launcher activity are read from the built APK, never guessed (`aapt dump badging` on
the APK gives both). With several devices attached, every command names its serial: nothing is ever sent
to all devices. With no device attached, the item is NOT TESTED and the port is not scanned again.

## 5. Device preparation (AR06) — NOT TESTED

Developer options and USB debugging on Station Pro; Max Pro connected to Station Pro; the ADB authorisation
dialogue accepted on the device; model, system version and ABI read with `adb shell getprop`; the Rokid
firmware version compared with the SDK's compatibility list; the official sample (`uxr000-HelloRokid` or
`uxr001-HeadTracking`) installed and run first.

## 6. Acceptance list on the device — all NOT TESTED

| # | Item | Status |
|---|---|---|
| 1 | The APK installs and starts | NOT TESTED |
| 2 | Real 6DoF head tracking | NOT TESTED |
| 3 | Left and right eye shown correctly | NOT TESTED |
| 4 | The battlefield is placed and can be re-placed | NOT TESTED (AR02) |
| 5 | Hand tracking | NOT TESTED |
| 6 | Pinch confirms | NOT TESTED |
| 7 | Two hands translate, rotate, scale | NOT TESTED (AR02) |
| 8 | Guards and rifts picked by ray | NOT TESTED (AR03) |
| 9 | Upgrade chosen | NOT TESTED (AR03) |
| 10 | A guard taken over | NOT TESTED (AR04) |
| 11 | Tracking lost and back | NOT TESTED |
| 12 | Pause, background, resume | NOT TESTED |
| 13 | Four waves and the Boss to the end | NOT TESTED |
| 14 | Audio and where it comes from | NOT TESTED |
| 15 | Frame rate and heat over time | NOT TESTED |
| 16 | Interface readable and comfortable | NOT TESTED |

A row becomes DEVICE VERIFIED only by a run on the real device, with the device's serial, firmware and
the APK's version written down.

## 7. Release

- Store: `https://open.rokid.com/` — AR Studio Store → 空间应用 → Rokid Max Pro (the console's real
  categories are to be confirmed when an account is used). NOT VERIFIED.
- Contest: `https://spatialjoy.rokid.com/2026` — the AR game track's material format to be read from the
  page. NOT VERIFIED. Android games are not submitted through the AIUI platform.
- Materials to prepare: the APK, a description, the interaction description, a demonstration recording, a
  privacy note. Publishing, submitting, paid apps and agreements are decided by the user.
