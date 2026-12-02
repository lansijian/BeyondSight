# Build guide

How to go from a clone of this repository to a running game, to the tests, and to a PC build.

What is written as **verified** was done on 2026-11-30 on Windows 11 (10.0.22631) with Unity
**2022.3.62f3c1**, the revision named in `UnityProject/ProjectSettings/ProjectVersion.txt`. Everything
else is marked **NOT TESTED**.

## 1. Requirements

| Needed for | What |
|---|---|
| Opening, playing, testing, building | Unity **2022.3.62f3c1** (the Unity China edition; revision `1623fc0bbb97`) with the Windows build-support module. Git. About 2 GB of disk for the `Library` folder Unity creates. |
| Running the scripts in `Tools/` | Windows PowerShell 5.1. |
| Art pipeline (`Tools/blender`) | Blender (the scripts were written against Blender 4.4 and 5.3), Python 3 with Pillow and NumPy. |
| Balance simulator (`Tools/sim`) | Nothing to install: it uses the C# compiler and the Mono that ship with the Unity editor. |

The editor used here is the Unity China build. The international edition of the same version is
expected to open the project, but that is **NOT TESTED** (section 8).

## 2. Clone

```
git clone https://github.com/lansijian/BeyondSight.git
cd BeyondSight
git checkout v0.3.5               # the V8 baseline (main); baseline-q197 is the older PC-only baseline
```

The Unity project is the folder `UnityProject` inside the repository, not the repository root.

## 3. Open the project

1. Start the Hub, choose **Add project from disk**, select `UnityProject`.
2. Unity reads `UnityProject/Packages/manifest.json` and downloads the packages from its registry:
  Universal RP 14.0.12, Input System 1.7.0, TextMeshPro 3.0.9, uGUI 1.0.0, Test Framework 1.1.33 and
  the built-in modules. They are not part of the repository.
3. The first open imports everything into `UnityProject/Library`. On the machine of the verification
  this took about three minutes; it is the only slow open.

`UnityProject/Packages/packages-lock.json` was written by an editor whose registry is
`packages.unity.cn`. An editor configured for `packages.unity.com` is expected to resolve the same
versions from its own registry and to rewrite the `url` fields of the lock file. That case is
**NOT TESTED**. If the Package Manager reports that it cannot resolve the packages, look at its
Registry page: the versions listed above are the ones the project needs.

## 4. Play in the editor

Open `Assets/_Game/Scenes/Boot.unity` and press **Play**. The Boot scene is empty on purpose; the game
is assembled at run time and a plain launch goes straight into a battle. The first frame is black by
design (a cover while the reflection probe renders).

## 5. Run the EditMode tests

```
powershell -NoProfile -ExecutionPolicy Bypass -File Tools\unity_tests.ps1 -Tag my_tests
```

Starts the editor in batch mode on `UnityProject`, runs the EditMode tests, and writes
`Evidence\my_tests.xml` and `Evidence\unity_my_tests.log`. The console ends with a line such as
`total=161 passed=161 failed=0 result=Passed`. The exit code is 0 only when every test passed and the
scripts compiled. Use a new `-Tag` each time: a result file of the same name is removed first.

The same tests are in the editor's Test Runner window (EditMode tab): 161 tests, all expected to pass.

## 6. Build the PC Player

```
powershell -NoProfile -ExecutionPolicy Bypass -File Tools\build_retry.ps1 -Build my_build
```

- Builds through `BeyondSight.EditorTools.BootBuild.BuildPlayer` into `Builds\PC\my_build\`
  (`BeyondSight.exe`, about 200 MB with its data folders). `Builds\` is not committed.
- `build_retry.ps1` waits until no Unity editor is running, then calls `unity_build.ps1`; it succeeds
  only if the `.exe` was written by that attempt. `BUILD_INFO.txt` next to the `.exe` records the time,
  the Unity version, the commit and whether the tree was dirty.
- A shader that fails to compile does not fail the build. `verify_chain.ps1` (below) reads the build log
  for `Shader error`; when building by hand, look for that line in `Evidence\my_build\unity_build.log`.
- Add `-Dev` for a development Player. It links the profiler; never give that one to a player.

The whole chain in one command, each step only when the previous one exited with 0:

```
powershell -NoProfile -ExecutionPolicy Bypass -File Tools\verify_chain.ps1 -Build my_build
```

It runs: compile check outside Unity → backup of `UnityProject` to `%TEMP%` → EditMode tests → the
Player. **On a project that was never opened, the first step fails**: the compile check takes URP's
assemblies from `UnityProject\Library\ScriptAssemblies`, which exist only after the first open. Open
the project once (section 3) or run the tests once (section 5) before using the chain.

## 7. Run a Player with a recorded result

```
powershell -NoProfile -ExecutionPolicy Bypass -File Tools\player_run.ps1 -Build my_build -Evidence my_run ^
    -Shots "result@end+2" -Extra "-bsBattle -bsAuto -bsGateTimeout 400 -bsSound 0"
```

Launches the Player, lets its scripted player play one standard battle at normal speed, takes one
screenshot at the end and writes `Evidence\my_run\` (`player.log`, `probe.txt`, `result.json`). The log's
last `[AUTO] RESULT` line carries `loghash=<12 hex digits>`, a hash over the battle's event log. On the
baseline the line reads:

```
[AUTO] RESULT Victory reason=断界将 defeated; core standing core=48 waves=4 kills=114 hits=682 redirects=11 ... events=1537 loghash=aa7b506143cf candidate=official t=262.7
```

A run that is comparable has to be at normal speed (`-bsSlow`, 4x speed and long capture runs change
the scripted player's timing). This is a machine run labelled `AUTO`, not a play session.

## 8. Paths written into the tools

The scripts locate the repository from their own place, so they work from any clone. Three things are
written for the machine they were made on and have to be changed elsewhere:

| In | Written as | What it is |
|---|---|---|
| `unity_build.ps1`, `unity_tests.ps1`, `unity_run.ps1` | `D:\Unity\Editor\Unity.exe` | the editor |
| `csc_precheck.ps1`, `sim\run.ps1`, `blender\launch_gui.ps1` | `D:\Unity\Editor\Data` | the editor's compilers and Mono |
| `player_run.ps1` | `D:\miniconda\python.exe` | Python with Pillow, for the JPEG copies and the exposure measure |

Changing them in the scripts is allowed; nothing else depends on those paths.

## 9. Art pipeline and simulator

- **Blender**: every script under `Tools/blender/` runs inside Blender with the environment variable
  `BS_ROOT` set to the repository root: `set BS_ROOT=<repo>` then
  `blender -b --python Tools\blender\model_twr_frost.py`. Conventions are in `Docs/legacy/ART_CONVENTIONS.md`.
  The scripts read the `.blend` sources in `ArtSource/Blender/` and write `.fbx` files into
  `UnityProject/Assets/_Game/Resources/Models/`.
- **Textures**: `python Tools\py\pack_textures.py` packs the ambientCG source sets into
  `UnityProject/Assets/_Game/Art/Textures/`. The source sets are not in the repository
  (`Docs/THIRD_PARTY_NOTICES.md`).
- **Materials**: `Tools\unity_run.ps1 -Method BeyondSight.EditorTools.MaterialBuilder.Run -LogName unity_materials.log`
  rebuilds `Assets/_Game/Art/Materials/BS_*.mat` from `Tools/blender/material_table.json`. The Player
  build does the same by itself when the table or the builder changed.
- **Balance simulator**: `Tools\sim\run.ps1 -Mode runs -Out my_sim` plays scripted strategies over many
  seeds on the rules core alone and writes `Evidence\my_sim\`. `-Mode loghash` compares two copies of the
  rules core by the hash of their event logs; `-Mode config` dumps every value of a number set.

## 10. Android and Rokid AR Studio: built, run on the device, accepted as V8

The PC project itself has no Android configuration: its settings carry Unity's Android defaults (minimum
API level 22), no XR package and no Rokid SDK, and it is to stay that way. The Rokid XR build of the game
is made from a commit: `Tools\xr\prepare_xr_stage.ps1` exports the commit into an ASCII-path stage
(`E:\Rokid2027\BeyondSight-XRBuild\<commit>`: a path without spaces or non-ASCII characters, with a
private TEMP) whose manifest holds the Rokid SDK (`com.rokid.xr.unity` 3.0.3 from Rokid's npm registry) and
the adapter package (`XRSdk/`, by a `file:` reference), and `Tools\xr\build_rokid.ps1` builds and checks the
APK there (arm64, IL2CPP, OpenXR; signed with Unity's debug key unless a keystore is given). The steps, the
toolchain they need and how the APK is installed and read are in `Docs\DEVICE_RUNBOOK.md`, sections 2 to 4.

Version 8 (`0.3.5-adaptive-hud`, versionCode 8, from commit `8c228f2`) has run on Rokid AR Studio worn by
the user, who accepted the overall experience; the state of the device work — what is verified, what is
not — is in `Docs\AR_STATUS.md`, and `Docs\DEVELOPMENT_STATUS.md` lists what the AR version still needs.
Pipelines need an Android SDK and NDK that Unity's version accepts; the versions used are in the runbook.
