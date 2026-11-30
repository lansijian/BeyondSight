# Development status (Q197)

What the code on the `baseline-q197` tag does, what it half does, and what it does not do. Written from
a review of the source on 2026-11-30. "Implemented" here means the code is there and the EditMode tests
and a scripted battle pass; it does not mean a person has played and approved it.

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

Everything that turns the game into an AR game for Rokid glasses:

- AR session, XR origin, tracking (none of the XR packages is in `manifest.json`).
- Rokid SDK integration.
- Hand tracking: joint data, gestures, pointing, pinching, grabbing.
- Spatial anchors: placing and keeping the battlefield on a table or a room.
- Head pose and a first-person view.
- Manual control of a guard ("take over a turret": aiming and firing by hand or by gaze). The rules
  have no such command: `CommandType` has none, guards pick their targets themselves, and the core's
  attack picks its target itself.
- Touch input. The game is played with mouse and keyboard through the legacy Input Manager.
- An Android build. No Android build of this project was ever made.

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

| What the AR version needs | State in Q197 |
|---|---|
| A rules engine that does not depend on the scene | Present. `BeyondSight.Core` has no UnityEngine reference and is tested on its own. |
| An input adapter that turns device events into `GameCommand`s | The seam exists (`GameCommand`: "input adapters translate device events into these"); the only adapter is mouse and keyboard in `BattleController.Update`. |
| A rule for manual fire | Absent. Needs a new command and rules for aiming, a hand's reach, and cooldown. |
| Input system | Legacy Input Manager (`activeInputHandler: 0`). The Input System package is installed but unused. XR plugins require the Input System package; switching touches every input call. |
| Camera | A screen-space orbit camera on a flat battlefield seen from above and behind. A first-person or head-locked camera has no code. |
| UI | IMGUI, which draws to the game view. It is not a world-space interface and does not fit a stereo, head-mounted display. |
| World placement | The battlefield is built at the world origin from baked coordinates (`WorldMap`). There is no anchor, no scale relative to a room, no placement step. |
| Rendering | Universal RP 14 with its renderer asset under `Assets/_Game/Settings`. No XR settings, no stereo rendering, no single-pass instanced setup. |
| Build target | Windows 64-bit only (`BootBuild.BuildPlayer`). |

## 6. Blockers and technical debt

- **Input system.** Moving to the Input System package is a prerequisite for XR and touches every
  input call in the battle controller.
- **The HUD is IMGUI.** It cannot be shown in a head-mounted display as it is. A world-space interface
  is a rewrite of the HUD's drawing, not a setting.
- **Camera and world placement.** The game assumes one fixed overhead view on a battlefield at the
  origin. AR needs the battlefield placed on an anchor and viewed from inside the scene, which changes
  the sizes and positions the presentation was tuned for.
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
