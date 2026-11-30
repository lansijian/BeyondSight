# AR roadmap

From the PC battle of Q197 to a spatial AR game on Rokid AR Studio (Rokid Max Pro + Rokid Station Pro),
Unity native, Android, 6DoF. The phases run in order; each is accepted by the user before the next starts.
Where things stand: `Docs/AR_STATUS.md`. The device and SDK facts: `Docs/ROKID_DEVICE_MATRIX.md`.

What never changes on the way: the rules core decides everything; the map, the art and the rift mechanic
stay; the PC game keeps running without any XR device or package.

## AR01 — Rokid SDK and XR foundation

Goal: know the SDK, have it working in isolation, and give the game the seams a device needs.

| Task | Gate |
|---|---|
| SDK identity, interfaces and requirements recorded from the installed package | `ROKID_DEVICE_MATRIX.md` complete, every row with how it is known |
| Isolated probe project: the official package imports, compiles, the official rig is placed, a minimal XR APK builds | APK BUILT, or the real blocker recorded |
| Input layer: `IBattleInputSource`, `InputRouter`, `BattleInput`, `DesktopInputProvider`, `SimulatedXRInputProvider`, `BattleInteractionService`; the battle reads no device directly | three sources can be plugged in; PC behaviour unchanged |
| Launch configuration Desktop / XRSimulation / RokidDevice; `CameraModeController`; the battle is given its camera and rig before its first frame | one camera at a time, no empty camera |
| Simulation scene `XRSimulation.unity` with `SimulatedInputDriver` | SIM VERIFIED |
| Rokid adapter `XRSdk/com.beyondsight.rokidxr` (`RokidXRInputProvider`, `XRSessionController`) | compiled against the real SDK |
| Android build entry (`BootBuild.BuildAndroid`, `Tools\android_build.ps1`) | STATIC VERIFIED |
| PC regression | all EditMode tests pass; the baseline tests unchanged; standard battle `loghash=aa7b506143cf` |
| Docs and hygiene workflow | pushed on `feature/ar01-foundation` |

## AR02 — The battlefield in space, and two hands

| Area | What |
|---|---|
| Coordinates | `BattlefieldSpace`: rules space → battlefield local → XR world. Rules coordinates untouched; `WorldMap.S` untouched. Root chain XR Origin → SpatialAnchorRoot → BattlefieldTransformRoot → EnvironmentRoot → BattlePresentationRoot → WorldUIRoot. Everything (scene, towers, enemies, rifts, particles, colliders, audio, markers) moves together. |
| Placing | Wait for tracking → preview → ray confirms → locked → preparation. Planes if the SDK proves reliable, else ray point / fixed distance. Recentring is an explicit action. Tracking lost: spatial input stops; nothing drifts. |
| Two hands | SDK joints and pinch. State machine Idle, SingleHandPointing, SingleHandSelect, DualHandPending, DualHandManipulation, TrackingLost, Cancelled. Two-hand pinch: translate, scale (distance), rotate about the vertical (line direction). One hand ray + pinch: select. Station Pro ray: fallback. Parameters in one place: about 150 ms to confirm, different enter/exit pinch thresholds, filtering, scale 0.6–2.0 of the initial size, initial size from the battlefield's bounds. Two hands block one-hand clicks. A lost hand cancels; on return the gesture's base is taken anew. |
| Simulator | Scene runnable from the Editor: head 6DoF, both hands, thumb/index pinch, translate/rotate/scale, ray pick, lose left/right/both, session pause/resume, re-place. Overlay: provider, tracking, pinch, interaction mode, scale, anchor, FPS. Editor and development builds only. |

Gate: place, translate, rotate, scale and reset; seven pads and six rift nodes still selectable after a
transform; enemy paths and hits unchanged; rules identical before and after scaling; loss, return and mode
conflicts handled; the simulator plays the whole battlefield; PC baseline regression passes.

## AR03 — Native interface

uGUI + TextMeshPro with the XR UI ray system. No WebView, no porting the screen-edge panels.
Panels: GlobalHUD, BuildPalette, ContextPanel, RiftPanel, WorldMarker, UpgradePanel, PauseSettingsPanel,
ResultPanel. PC and AR share data, button logic and semantic actions, not necessarily layout. The IMGUI HUD
stays as the fallback until the new UI is stable. Hover, pinch-confirm, no double trigger from one pinch,
feedback on illegal actions, sizes for the real field of view, no reliance on true black, nothing covering
the core, enemies or the Boss, always a way out, pause/resume consistent. A world-space canvas counts only
when a ray can really click it.

Gate: from preparation to the result screen without a keyboard — pick a guard, deploy it, begin the wave,
choose and open a rift, choose an upgrade, pause, resume, restart, see the result — with simulated input.

## AR04 — Taking over a guard

Two modes on one `GameState`: spatial command and first-person guard. Enter by ray on a deployed guard;
the other guards keep firing; everything else keeps running; leave at any time. Leave is forced when the
guard falls, the run ends, the game pauses or tracking is lost. PC: the guard's own camera, aimed with the
mouse. AR: a first-person window (RenderTexture or the SDK's way) showing the same battle; the headset
camera's transform is never moved and no camera shake is applied to the headset. Three guards on one
interface, bolt first: bolt (aim, charge, area blast), piercer (precise, pierces a column, armour), frost
(choose a control area, slow or freeze). The rules get commands for a manual shot that shares cooldown,
resources, upgrades, range, target checks and damage events with the automatic fire; no double shot, no
cooldown reset by switching; input jitter never enters the rules. A new hash is allowed and recorded.

Gate: any legal guard can be taken over; the three manual attacks work; no duplicate fire; switching does
not reset cooldowns; safe exit on guard lost and run end; the automatic mode still wins; PC and simulation
both complete the loop.

## AR05 — Balance, quality, performance

Simulator (`Tools/sim`): no-play, beginner, pure towers, rift-first, manual guard, mixed, extreme economy;
30 seeds for screening, 200 for the final candidate; all by program. Core attack range candidates 4.5 /
5.2 / 5.6 / 6.1 with everything else fixed, before anything else is touched. Manual play should be worth
15–35 %, and towers plus rifts must still win alone. Core attack effects redone with the visual range equal
to the rule's range. Boss readability, enemy readability, spatial audio. A Rokid performance tier decided
from device measurements; PC quality is not the AR default; no frame rate promised before it is measured.

## AR06 — On the device and out

`Docs/DEVICE_RUNBOOK.md`: device preparation, an install script (find adb, check the device, one device or a
named serial, `adb install -r`, start the real launcher activity, bounded logcat, version of the APK), a
16-point acceptance list on the real device. Store: `https://open.rokid.com/` (AR Studio Store → 空间应用 →
Rokid Max Pro, to confirm in the console). Contest: `https://spatialjoy.rokid.com/2026`. Publishing,
submitting, paid apps and agreements are the user's decisions.
