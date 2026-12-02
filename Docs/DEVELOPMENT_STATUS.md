# Development status (V8 baseline)

What the code on `main` at the V8 baseline (tags `v0.3.5` and `baseline-ar03-v8`) does, what it half does,
and what it does not do. Sections 1, 2 and 4 describe the PC game and were written from a review of the
source on 2026-11-30 (Q197): its rules and presentation are unchanged since. Sections 3, 5 and 6 were
brought up to date on 2026-12-02 for the AR version (AR01 to AR03, `Docs/AR_STATUS.md`). "Implemented"
here means the code is there and the EditMode tests and a scripted battle pass; it does not mean a person
has played and approved it — except where the text says so of the AR version on the device.

## 1. Implemented

**Rules (`UnityProject/Assets/_Game/Runtime/Core/Rules`)** - pure C#, 111 tests

- A run of four waves and a Boss fight on three lanes, with seven guard pads.
- Three guards (bolt, piercer, frost) with distinct roles; three enemies (armoured soldier, spearman,
  runner).
- Rifts: a chart of allowed links is rolled for every wave; the player links an outer gate to an inner
  gate, spends rift energy, and enemies passing the entry are carried to the exit.
- The core (界核) has an attack of its own.
- Twenty-six upgrades; three cards are offered after each cleared wave, a fourth before the Boss.
- The Boss (断界将): escort shield, telegraphed strikes on pads, a lane break at 70% life, rage at 35%.
- Three difficulties (Standard by default), deterministic runs from a seed, an append-only event log,
  and number sets for comparing candidate values.

**Battle and presentation (`Runtime/Battle`, `Runtime/Boot`)**

- Place a guard by click or by dragging its card onto a pad; preview of placement; range shown.
- Guards turn, kick and fire; bolts fly; the piercer's bolt goes on through; frost spreads.
- Enemies walk with planted feet, wind up, throw spears, are hit, slow, die; carried through a rift they
  are taken apart at the entry and put together at the exit.
- Rift gates with a portal shader; the open link drawn as a ribbon of light with travelling pulses.
- The core's attack, the Boss's entrance, shield and telegraphs.
- A skinned HUD in IMGUI: top bar, guard cards with pictures, the rift chart panel, hint bar, enemy and
  guard bars, toasts, pause and result panels.
- The upgrade choice as cards; a settings panel (display, sound, keys).
- An orbit camera with zoom, move, turn and a key back to the home view; a jolt when the core is hit.
- All sound is synthesised at start (`SoundKit`); no audio files.
- The world is assembled at run time from Blender-exported modules: islands, roads, stairs, the temple,
  far mountains with pines, a cloud-sea shader, a sky.

**Tooling (`Tools/`)**: build chain, EditMode test runner, Player capture runner, balance simulator,
Blender modelling and export scripts, texture packing.

## 2. Partially implemented

| Area | What exists | What is missing |
|---|---|---|
| Save / continue | `SaveData`, `SaveOps` (snapshot, validation, schema 4) and `GameState.Snapshot()` / `ApplyPrepSnapshot`. | Nothing writes a save file or offers to continue. The comments name a `Battle.SaveBridge` that does not exist. |
| Moving a guard, buying a pad | The commands `MoveGuard` and `UnlockSlot` are in the rules. | No control in the HUD sends them. |
| Difficulty | `RulesConfig.difficulty` and three scaling tables. | No choice in the game; a player launch always gets Standard. |
| Balance | Every number is in `RulesConfig`; the simulator measures candidate sets. | The numbers are a first pass. The project's own notes call them "C-grade, not tuned"; the values of several upgrades were measured with scripted strategies only. |
| Audio | Layered synthesised sounds on six buses, with volumes in the settings. | The sources state that nobody had listened to the sounds by ear at the time; they were judged by level, spectrum and the events that trigger them. |
| Polishing of the fight | Weapon fire, hit reactions and the core's attack were redone in the last days, after feedback on an earlier build that the sources quote. | For the later changes the sources cite captures and scripted runs; they record no play session. |

## 3. Not implemented

Of the AR version for Rokid AR Studio (Rokid Max Pro + Station Pro):

- Manual control of a guard ("take over a turret": aiming and firing by hand or by gaze). The rules
  have no such command: `CommandType` has none, guards pick their targets themselves, and the core's
  attack picks its target itself. Planned as AR04, not started (`Docs/NEXT_PHASE_AR04.md`).
- Plane detection and persistent spatial anchors: the battlefield is placed once from the head's steady
  pose on a plane 35 cm below the eyes; nothing finds a real table or keeps the place across launches.
- Health bars of the units on the AR battlefield, and the rift gates as a deeper strategic mechanism
  (`Docs/NEXT_PHASE_AR04.md`).
- The store release: the APK is signed with the debug certificate; the signing key for a release has not
  been chosen.
- The dedicated tests of frame rate, heat, comfort and stereo rendering on the device. The user wore the
  device and accepted the overall experience of V8; no measurement was made.

Done since Q197 and verified in the simulator (the user's acceptance on the device is stated in
`Docs/AR_STATUS.md`): the AR session on Rokid's OpenXR runtime; the Rokid UXR SDK 3.0.3 behind an adapter
(`XRSdk/`) that the PC game's manifest never imports; the battlefield placed once in the room
(`Runtime/Spatial/`); the Station Pro's controller ray as the only input — hand tracking and two-hand
gestures are not in the game; a world-space interface that follows the head (`Runtime/Ar/`); the Android
XR build of the game made from a commit in a generated workspace (`Tools/xr/`).

Of the PC game: touch input (it is played with mouse and keyboard through the legacy Input Manager).

## 4. In the history but not in this version

- **Nothing of an earlier AR prototype is in this code.** The repository's own history is 14 commits
  of pipeline work and blockout. The only code taken from earlier projects is the rules core
  (`Docs/legacy/RULES_PROVENANCE.md`). The project was built from scratch around it.
- A search of the whole working area of the project (outside Unity's `Library`, `Evidence` and
  `Builds`) finds no file that uses `UnityEngine.XR`, ARFoundation, anchor or hand subsystems.
- Earlier design packages on the developer's disk are documents, not code that could be connected.

Code in the repository that nothing uses any more:

- `Runtime/Boot/Blockout.cs` - the clay proxy of the first days, referenced by nothing.
- `UpgradeCatalog.Offers` - the panel's own roll of the cards before the rules did it; the rules roll
  the offers now.
- `Resources/Models/_test/AxisMarker.fbx`, `Resources/Materials/TestLit.mat`, `Scenes/Test_Content.unity`
  and `Editor/ImportProbe.cs`, `Editor/PipelineProbeAssets.cs` - probes that the pipeline was set up
  with.
- `Tools/blender/enemies_audit.py`, `enemies_retheme.py` (with `enemies_lib.py`) - a study of third-party
  enemy rigs; the shipped enemies are the project's own models.

## 5. AR technical base, as it stands

| What the AR version needs | State at V8 (what Q197 had is in the repository's history of this document) |
|---|---|
| A rules engine that does not depend on the scene | Present. `BeyondSight.Core` has no UnityEngine reference and is tested on its own. |
| An input adapter that turns device events into `GameCommand`s | Present: the pointer's contract (`Runtime/Input/SpatialInput.cs`, one `PointerState` a frame) is written by the simulator's mouse or by the Station Pro's controller (`XRSdk/`); the interface turns it into the orders of `BattleController.Spatial`, which send `GameCommand`s. The PC keeps its mouse-and-keyboard adapter in `BattleController.Update`. |
| A rule for manual fire | Absent. Needs a new command and rules for aiming, a hand's reach, and cooldown. |
| Input system | The PC game keeps the legacy Input Manager (`activeInputHandler: 0`). The generated Android workspace adds the Input System 1.8.1 that the Rokid SDK asks for; the PC game's input calls were not touched. |
| Camera | The PC game has its screen-space orbit camera. On a spatial launch the camera is the XR rig's head camera (`LaunchContext.Camera`), given by the Rokid boot; the PC camera and the tactical camera are not made. |
| UI | The PC game keeps its IMGUI HUD. On a spatial launch it is not drawn: the interface is world-space uGUI + TextMeshPro — a HUD above the line of sight and a tray below it that follow the head, hit by the controller's ray (`Runtime/Ar/`). |
| World placement | The PC game builds the battlefield at the origin. On a spatial launch `BattlefieldSpace` puts it once in the room — from the head's steady pose, 0.9 m wide, as far as makes its width fit the device's field of view — and nothing moves it after; the rig is placed at the inverse of that transform, so the scene itself is not touched. |
| Rendering | Universal RP 14 with its renderer asset under `Assets/_Game/Settings`. Stereo rendering comes from OpenXR in the generated Android workspace; there the sun casts no shadows and the PC post-processing is off; whether every shader is correct for stereo and what the frame rate is on the device have not been measured. |
| Build target | Windows 64-bit (`BootBuild.BuildPlayer`) and, from a commit in a generated workspace, Android arm64 IL2CPP OpenXR (`Tools/xr/prepare_xr_stage.ps1`, `Tools/xr/build_rokid.ps1`). |

## 6. Blockers and technical debt

- **Input system, HUD, camera and placement for AR** were blockers at Q197. They were solved for the AR
  version without touching the PC game: the pointer's contract and the device source, a world-space
  interface of its own, the XR rig's camera, and `BattlefieldSpace`. What remains open is in sections 3
  and 5 and in `Docs/AR_STATUS.md` (the device's field of view is not measured; the interface is laid
  out by the device's field of view as 44° across and 25.8° up and down).
- **`BattleController.cs` is 4,336 lines in one class (about 6,700 with its six parts).** It holds the frame,
  the input, the scripted player, the HUD's panels and the evidence switches. Input from a new device
  would add to it unless the adapter part is separated first.
- **`GameState.cs` is 2,096 lines** that hold the rules, the upgrades and the Boss together.
- **About a hundred `-bs...` launch arguments** live in the shipped Player. They were added for
  evidence runs and A/B comparisons; there is no list of them outside the code.
- **Three paths written into `Tools/`** for the machine the scripts were made on (`Docs/BUILD_GUIDE.md`,
  section 8).
- **Not portable to .NET:** two wave rewards depend on Mono's float behaviour
  (`(int)Math.Round(55 * 1.1f)` is 61 on Mono, 60 on .NET). The simulator runs on the editor's Mono for
  that reason.
- **Unity edition.** Made with the Unity China edition `2022.3.62f3c1`; the international edition has
  not been tried.
- **Three compiler warnings** in the Player build (two unused fields, one obsolete property); no error.
