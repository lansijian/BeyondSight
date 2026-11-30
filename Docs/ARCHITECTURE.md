# Architecture

How the Q197 code is put together. Written from the source in `UnityProject/Assets/_Game` (69 C# files,
about 23,500 lines). Paths are relative to the repository root.

## 1. Shape of the whole

```
Boot.unity (empty)  ──RuntimeInitializeOnLoadMethod──►  BootEntry ──► Host (one GameObject)
                                                                              │
              ┌───────────────────────────────────────────────────────────────┤
              ▼                               ▼                               ▼
       WorldBuilder                    TacticalCamera                 BattleController
       (env models, gates,             (the camera the                 (the adapter)
        rift gate views)                player holds)                      │
                                                                          │ GameCommand / Tick / read state
                                                                          ▼
                                                                 BeyondSight.Core (rules)
                                                                 pure C#, no UnityEngine
```

Three assemblies, each in its own asmdef:

| Assembly | Folder | References | Role |
|---|---|---|---|
| `BeyondSight.Core` | `Runtime/Core/Rules` | nothing (`noEngineReferences: true`) | The rules. Everything authoritative: economy, phases, enemies, hits, rift routing, upgrades, the Boss, the event log. |
| `BeyondSight.Runtime` | `Runtime/Boot`, `Runtime/Battle` | `BeyondSight.Core`, URP runtime | Boot, world assembly, the battle adapter, all presentation, the HUD, audio, settings. |
| `BeyondSight.Tests.EditMode` | `Tests/EditMode` (Editor only) | the two above, NUnit | 111 EditMode tests. |

The code in `Assets/_Game/Editor` is a fourth group without an asmdef: it compiles into the default
editor assembly (`Assembly-CSharp-Editor`).

The one rule that keeps the layers apart, as the adapter's header states it: *the rules core is the
single source of truth; the adapter only sends `GameCommand`s, advances `Tick`, and draws what the
rules report; visual-only effects never write rule state.*

## 2. Startup and initialization

`Runtime/Boot/BootEntry.cs`

- `Boot.unity` has no root objects, lights, canvases or prefab instances. Nothing of the game lives in
  a scene; it is all made at run time.
- `BootEntry.Start` runs from `[RuntimeInitializeOnLoadMethod(AfterSceneLoad)]`, creates the GameObject
  `BeyondSight.Host` (not destroyed on scene load) and adds `Host` to it.
- `Host.Awake` reads what the player saved (`DisplaySetup.Start`) and sets the quality level: what the
  player chose, else the level the project names for the platform (a launch with `-bsQuality` overrides
  it for that launch).
- `Host.Start` (a coroutine) builds the lighting look (`ApplyLook`: sun, three-colour ambient, sky
  exposure, fog, one real-time reflection probe, URP post-processing), assembles the world with
  `WorldBuilder.Build` and `CloudLook.Setup`, then adds the battle:
  - battle is the default: `BattleController` is added unless the launch is a capture launch without
    `-bsBattle`;
  - `TacticalCamera.Create` gives the player the camera (a capture launch gets none unless asked);
  - a capture launch (`-bsShotDir`) adds `ShotRunner`, and `-bsPerf 1` adds `PerfProbe`.

`Runtime/Boot/WorldBuilder.cs` places the exported environment modules (`Resources/Models/Env/*.fbx`),
the props and the six rift gates from `Battlefield` (rules coordinates), `WorldMap` (rules unit to
metre) and `WorldLayoutData` (generated walk heights). `Runtime/Boot/RiftGateView.cs` is the look of one
gate. `Runtime/Boot/CloudLook.cs` makes the noise the cloud shader reads and applies `-bsCloud`.

`Runtime/Boot/Blockout.cs` is not referenced by anything. It is the clay proxy of the first days.

## 3. Rules core: `BeyondSight.Core`

`Runtime/Core/Rules/`

| File | Lines | What it holds |
|---|---|---|
| `GameState.cs` | 2,096 | The run: phase, economy, guards, enemies, the rift link, the core's attack, upgrades, the Boss. Entry points: `ApplyCommand(GameCommand)`, `Tick(float dt)`, `ApplyPrepSnapshot(SaveData)`. |
| `RulesConfig.cs` | 427 | Every number of the rules: difficulties, guard definitions, enemy definitions, waves, the rift chart, the core's attack, upgrades, the Boss. `RulesConfig.Default()` is the game as it is played. |
| `Battlefield.cs` | 202 | The field as logic geometry: three lanes (L, M, R), the rift nodes, the guard slots. Generated in part by `Tools/py/layout.py`. |
| `GameCommand.cs` | 51 | `CommandType` and the `GameCommand` struct with its idempotency key (`runId`, `phaseId`, `commandId`). |
| `EventLog.cs` | 106 | The append-only log of everything the rules decided (`EventType`, `GameEvent`). |
| `SaveData.cs` | 126 | The save DTO and `SaveOps` validation. A snapshot is taken at preparation safe points only. No file IO here. |
| `SeededRandom.cs` | 27 | The deterministic random source. |
| `NumberSets.cs` | 261 | Named alternative configurations for the balance simulator and `-bsCandidate`. Decides no number of the default game. |

Phases are `Prep`, `Wave`, `Finished`; results `Running`, `Victory`, `Defeat`, `Aborted`. Commands:
`SelectGuardType`, `PreviewPlacement`, `ConfirmPlacement`, `CancelSelection`, `SelectRiftEntry`,
`SelectRiftExit`, `ActivateRift`, `BeginWave`, `MoveGuard`, `UnlockSlot`, `ChooseUpgrade`, and
`Recenter` (logged only).

A run is four waves and then the Boss fight. After each cleared wave the rules offer three upgrades
(`UpgradeOffers`); the fourth is offered before the Boss. The core has an attack of its own (`TickCore`)
and the Boss has its own step (`TickBoss`).

Where the rules came from and every patch applied to them is in `Docs/legacy/RULES_PROVENANCE.md`.

## 4. Battle controller (the adapter)

`Runtime/Battle/BattleController*.cs` is one partial class in seven files:

| File | Lines | Part |
|---|---|---|
| `BattleController.cs` | 4,336 | The frame (`Update`, `LateUpdate`), input to commands (`Send`), the step of the rules, `SyncEnemies` / `SyncTowers` / `SyncCarriedDead`, the scripted player (`-bsAuto`), the HUD's panels (`OnGUI`, `DrawTopBar`, `DrawCards`, `DrawResult`, `DrawPause`, ...). |
| `BattleController.Rift.cs` | 505 | The rift chart as the player reads it: the panel of allowed links, the lines on the field, picking a link. |
| `BattleController.Core.cs` | 377 | The core's attack and health on screen (lock, charge, the bolt, the rings). |
| `BattleController.Boss.cs` | 473 | The Boss fight on screen: entrance, life bar, shield, telegraphs. |
| `BattleController.Drag.cs` | 237 | Dragging a guard from its card onto a pad. |
| `BattleController.Pad.cs` | 178 | The seventh pad before the core and what hides it. |
| `BattleController.Weapons.cs` | 558 | The weapons' fire: wind-up, release, flight, impact, and the enemies' answer. |

A frame, in order: `Update` reads input and panels, sends commands, steps the rules (`_state.Tick`),
and plays presentation; `LateUpdate` follows; `OnGUI` draws the HUD from the rules' state.

## 5. Towers (guards)

- Rules: `RulesConfig` guard definitions (bolt, piercer, frost), the slots (`Battlefield.Slots`, seven),
  placement and move commands, slot unlocking, life.
- View: `TowerView.cs` turns the head to its target and kicks when it fires (`Aim`, `Fire`, `Muzzle`).
  The look of each shot is in `BattleController.Weapons.cs`.

## 6. Rifts

- Rules: a chart of allowed links is rolled per wave (`GameState.RollChart`, `RulesConfig.riftChartMode`,
  default `CrossLane`); the player picks an entry (an outer gate) and an exit (an inner gate) and
  activates the link (`SelectRiftEntry`, `SelectRiftExit`, `ActivateRift`); the link costs rift energy
  and lasts `riftDuration` seconds; a unit passing the entry is carried to the exit.
- View: `RiftGateView.cs` (a gate's mouth, tunnel and edge), `RiftLinkView.cs` (the ribbon of light
  between the two gates, its pulses and the comet of a carried unit), `BattleController.Rift.cs`.

## 7. Upgrades

- Rules: twenty-six upgrades (U01-U12 from the GDD, U13-U26 added later), rolled by
  `GameState.UpgradeOffers`, taken with the command `ChooseUpgrade`, applied by `GameState`.
- View: `UpgradeCatalog.cs` describes the cards; `UpgradePanel.cs` draws the choice between waves. The
  panel never writes `GameState`.

## 8. Boss

- Rules: `RulesConfig.boss` (`BossDef`) and `GameState.TickBoss`: the Boss (断界将) enters at the middle
  outer gate, is escorted, strikes pads (telegraphed), breaks a lane at 70% life, rages at 35%, and
  strikes the core at the forecourt. Its death ends the run.
- View: `BattleController.Boss.cs`. `EnemyRig.cs` poses the model.

## 9. UI

Everything is IMGUI (`OnGUI`), laid out from the screen edges in a 1600 x 900 reference frame and
scaled by the screen height.

| File | Role |
|---|---|
| `HudSkin.cs` | The look: colours, fonts, the controls' styles. |
| `HudTheme.cs` | The materials of the panels, strips, tokens and cards (textures drawn at run time). |
| `HudWidgets.cs` | Small controls: choice rows, sliders, lists, hover amounts. |
| `HudDraw.cs` | Helpers for text that sits on the 3D scene. |
| `HudCharset.cs` | Generated by `Tools/py/hud_charset.py`: every non-ASCII character the HUD uses, so that no glyph is first drawn mid-battle. |
| `UpgradePanel.cs`, `SettingsPanel.cs` | The two panels besides the HUD proper. |

## 10. Camera

`TacticalCamera.cs`: an orbit about a point on the ground, with bounds and damping. The wheel and the
+/- keys change the distance; W/A/S/D or the arrow keys move it; Q and E turn it; F (and Home) brings it
back to its home pose, the old fixed camera. A knock ("jolt") is applied when the core is hit.

## 11. Audio and effects

- `SoundKit.cs` (pure C#, 1,050 lines): the recipes of every sound. `BattleSound.cs` makes the
  `AudioClip`s from them when a battle starts and runs them on six software buses. There is no audio
  asset in the project.
- `BattleFx.cs`: ground rings (telegraphs, impacts) as one dynamic mesh, and floating damage numbers.
- `BattleParticles.cs`: world-space particles as one dynamic mesh and one draw call.
- `EnemyRig.cs` (1,054 lines): poses an enemy model from what the rules report: gait, foot IK, wind-up,
  hit reaction, death; being carried through a rift.
- Shaders in `Resources/Shaders`: `BS_Cloud` (with `BS_CloudCore.hlsl`), `BS_FarRock`, `BS_Hologram`,
  `BS_Mist`, `BS_Overlay`, `BS_ParticleAdd`, `BS_RiftPortal`, `BS_Shield`.

## 12. Input

The legacy Input Manager (`UnityEngine.Input`; `activeInputHandler: 0` in the project settings). The
Input System package is in the manifest but no script uses it. Mouse and keys go through
`BattleController.Update` and the IMGUI controls and become `GameCommand`s.

| Input | Action |
|---|---|
| Left click on a card, then a pad; or drag the card onto a pad | Choose a guard and place it |
| Enter | Confirm a placement |
| 1, 2, 3 | Choose a guard type |
| Esc | Cancel; close a panel |
| Click a row of the rift chart (or an entry gate, an exit gate), then R | Pick and activate a rift link |
| Space | Begin the next wave |
| P | Pause |
| M | Sound on / off |
| W A S D, arrows, Q, E, wheel, +/-, F | Camera (section 10) |
| F11 | Full screen / window |
| Alt+Enter | Full screen (the Player's own switch) |

## 13. Settings

`GameSettings.cs` keeps what the player chose (display mode, window size, display, quality level,
volumes) in one JSON file under `Application.persistentDataPath`. `DisplaySetup.cs` applies it, watches
for changes made outside the game (Alt+Enter, a window resized by hand) and saves them. A launch with
evidence arguments does not read the file.

## 14. Diagnostics and development-only code

| File | When it runs |
|---|---|
| `ShotRunner.cs` | Only with `-bsShotDir`. Takes screenshots on the real swap chain at named gates, writes metadata, `probe.txt`, and quits. |
| `PerfProbe.cs` | Only with `-bsPerf 1`. Frame-time and load measurement; writes `perf_frames.csv`, `perf_summary.txt`. |
| `MainThreadWatch.cs` | Only in a development Player with `-bsWatch`. Suspends the main thread to read where it is. |
| `FirstUse.cs` | Always; logs the first use of each visual system, to read slow frames against. |
| `RigDemo.cs` | Only with `-bsRigDemo`. The enemy rigs on a fixed clock; not a battle. |
| `Runtime/Battle/BattleController.cs` (`-bsAuto`, ...) | The scripted player and about a hundred `-bs...` switches for evidence runs. |

## 15. Editor tooling (`Editor/`)

| File | Role |
|---|---|
| `BootBuild.cs` | The build entry (`BeyondSight.EditorTools.BootBuild.BuildPlayer`). Checks that the Boot scene is empty, keeps the fog switch in it, runs `MaterialBuilder.EnsureAll` and `LookSetup.Apply`, builds the Windows 64-bit Player to `<repo>/Builds/PC/<name>`, writes `BUILD_INFO.txt`. |
| `MaterialBuilder.cs` | Builds `Art/Materials/BS_*.mat` from `Tools/blender/material_table.json`. Idempotent; keeps GUIDs. |
| `LookSetup.cs` | Gives the URP renderer its post-processing data, ambient occlusion and HDR grading. Idempotent. |
| `ProjectSetup.cs` | One-shot project configuration (pipeline assets under `Settings/`, quality levels). |
| `ArtImportPostprocessor.cs` | Import rules: normal maps, linear `_MS` maps, material remap by name for FBX under `Resources/Models`. |
| `ImportProbe.cs`, `PipelineProbeAssets.cs` | Probes of the first days (axis marker, `Test_Content.unity`). |

## 16. Tests

`Tests/EditMode` (`BeyondSight.Tests.EditMode.asmdef`, Editor platform only, constraint
`UNITY_INCLUDE_TESTS`):

| File | Tests | Covers |
|---|---|---|
| `RulesCoreTests.cs` | 22 | The GDD invariants of the rules |
| `RulesConfigTests.cs` | 8 | The configuration and the pinned baseline |
| `CorePlayTests.cs` | 48 | Whole scripted runs: the core's attack, piercer and frost, walkers, upgrades, saves, pads |
| `BossTests.cs` | 17 | The Boss fight |
| `RiftLinkCometTests.cs` | 3 | The comet of the rift link |
| `HudSkinSizeTests.cs` | 2 | The HUD's sizes |
| `HudCharsetTests.cs` | 1 | `HudCharset.cs` is not older than the sources |
| `PolishSettingsTests.cs` | 10 | Settings and display code |
| **Total** | **111** | |

Run them with `Tools/unity_tests.ps1` (see `Docs/BUILD_GUIDE.md`). The balance simulator
(`Tools/sim/run.ps1`) is a separate harness: it compiles the rules core outside Unity and plays
scripted strategies over many seeds; its results are labelled `[SIM]`.

## 17. Module boundaries

| Module | May depend on | Must not |
|---|---|---|
| `BeyondSight.Core` | the BCL only | reference UnityEngine, read files, draw |
| `BattleController` | the rules' public state and commands, the view classes | write rule state from a visual effect |
| View classes (`*View`, `*Rig`, `BattleFx`, `BattleParticles`, `BattleSound`) | what the adapter hands them | read the rules, change the run |
| `SoundKit` | `System.Math` | reference UnityEngine (so the console harness can run it) |
| Scenes | nothing | hold lights, canvases, prefabs or content |
