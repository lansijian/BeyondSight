# AR status

**Current phase: AR03 — the battle by hand. A device test candidate (2026-12-01).** The whole battle can be
played with head and hands alone in the simulator, and the APK of it is built. No Rokid AR Studio has been
connected: nothing on the device is verified, and the phase is not accepted on the device until the user's
test of the candidate has been made. AR04 has not been started.

| | |
|---|---|
| Branch | `feature/ar03-device-candidate`, from `feature/ar02-spatial` (`c02d4313b0d147d79796af74240d46c12b2e8d45`) |
| Commits of the phase | `f91fef7…` the contract of spaces and the interface; `f211f6e…` the hygiene check; `2d8dc6e8efeae16ccdf988e97f4b188f99de7464` the panels as the first real renders showed them (facing the player, the tray, the fills) — the APK is made from it; the documents follow |
| Workspace | `E:\Rokid2027\界隙\BeyondSight-Development` (the only one for the main line); the XR build is made in `E:\Rokid2027\BeyondSight-XRBuild\<commit>` |
| Delivery | `E:\Rokid2027\BeyondSight-DeviceTest\` — the APK, the tools that install it, the listing's texts, the test guide and form, `READ_ME_FIRST.md` |
| Date | 2026-12-01 |

## Done, and how it is known

| Item | Status |
|---|---|
| **Gate 0 — the contract of spaces** (`BattlefieldSpace`): the scene is the battle frame; the rig placement's local space is the room; everything read from the scene goes through `ToTracking` (the Rokid source did not in AR02: the head moved with the battlefield); markers and proxies are made in the scene at `ToScene(LocalToWorld(p))`; the panels are children of the rig placement, in real metres. The inverse scheme is kept: the game's procedural animation works in scene coordinates (about 120 places would have to change to move the battlefield itself, and that was not a night's work), and the official `RKCameraRig` poses its camera in local space, so it follows its parent | STATIC VERIFIED; the XR rig's not being at unit scale: DEVICE NOT TESTED |
| The contract on the real objects: markers stand on the pads and the gates at four places and scales (in the scene and as the eye sees them); the ray hits the pad the eye sees; the head's pose does not change with the battlefield's place, and is what the real camera reads back; the panels keep a real size (9.9 cm between two cards, between half and double when the battlefield is resized); the same move of two hands moves the battlefield the same at twice the scale | SIM VERIFIED — PlayMode `Contract_MarkersStandOnThePads_…` |
| **Gate 1 — the interface in the room** (`ArBattleInterface`, uGUI + TextMeshPro in world space, hit by the hand's ray; no EventSystem, no GraphicRaycaster): GlobalHUD (wave, core's life, crystals, rift energy), BuildPalette (three cards: name, price, what it does, whether it can be paid), ContextPanel (the pad picked: empty, locked or its guard; deploy, unlock, close), RiftPanel (the three entries and where the chart leads them, which may be opened and why not, the cost, the duration, the cooldown), BattleControl (start the wave, pause and go on; restart with the battlefield's orders), UpgradePanel (the cards on offer, or skip), ResultPanel (victory or defeat, the core, kills, redirects, guards lost, play again), PlacementPanel (confirm, place again, reset the scale, close) | SIM VERIFIED: every panel is pressed by a hand's ray in PlayMode; the look judged on real renders (`SpatialScreenshotTests`, with a graphics device) |
| Every order goes through the rules: `BattleController.Spatial` → `Send`, the PC interface's own way; the interface changes no number and decides nothing | STATIC VERIFIED; a rejected order shows the rules' reason |
| A pinch counts when it is held 0.15 s on the same button, pad or gate (the time two hands take to begin a manipulation); two hands pinching press nothing; a hand lost in the hold presses nothing; the nearer of panel and pad takes the pinch; a pinch that turns into a two-hand gesture within the time presses nothing | SIM VERIFIED — PlayMode `Interface_TwoHandsPressNothing…`, EditMode `AfterATransform_APadAndAGate…` |
| **A whole battle by hands alone**: confirm the place, pick a pad, deploy, start the wave, pause and go on, open a rift, take a card, reach the result, play again — every step a pinch held through the spatial input source | SIM VERIFIED — PlayMode `Interface_AWholeBattleIsPlayedByHandsAlone_AndStartedAgain` (the test sends no command itself) |
| **Gate 2 — the first use**: the tray's line says what to do next at every step (look at the table; the battlefield follows your pointing; hold on 确认放置; a card, a pad, the pinch; both hands move it; start the wave); the placement orders say the same. Plane detection and anchors: not wired (the battlefield goes on a plane 35 cm below the eyes where the ray meets it) | SIM VERIFIED (the lines); placing on a detected plane NOT TESTED |
| Chinese: a subset of Noto Sans SC (SIL Open Font License 1.1) with every character the sources use, `Resources/Fonts/BSGameSans.otf` (632 glyphs, 118 KB), made by `Tools/py/make_game_font.py`; a TextMeshPro font made from it at start; every string of the panels asked of the font | SIM VERIFIED — PlayMode `Interface_TheChineseOfThePanelsCanBeDrawn`; no square seen in the renders |
| A two-hand gesture that lost a hand blocked one hand for good (AR02): it is over 0.4 s after nobody pinches | SIM VERIFIED — the EditMode and PlayMode tests of loss |
| The preview followed the ray that reached for 确认放置: it does not follow a ray a panel takes | SIM VERIFIED |
| PC regression: EditMode 146 of 146 (the 146 of AR02, two of them rewritten for the held pinch), PlayMode 6 of 6 (2 of AR02, 4 new; a 7th, the screenshots, is explicit and skipped), PC Player built from a clean tree (`Builds\PC\AR03B\BeyondSight.exe`), scripted standard battle `loghash=aa7b506143cf` | EDITOR VERIFIED (tests) and a Player run |
| Staged XR build from `2d8dc6e…`: `0.3.0-device-test`, versionCode 2, 87,057,055 bytes, sha256 `561119093317d6dfcd3eceeadbc988437f03a6cc201bb39e6284153da2ef6ed5`; 0 build errors; `com.beyondsight.game`, minSdk 28, targetSdk 36, `arm64-v8a`, IL2CPP, OpenGL ES 3; launcher `com.unity3d.player.UnityPlayerActivity`; OpenXR with Rokid's five features and Unity's Hand Tracking; signed with the **debug** certificate of Unity's keystore (SHA-256 `effe7e02eff65ed0fde1952b824a7c19255ab473110e5c2cff02d3ffc6561136`): a build for a device test, not a release for the store | APK BUILT — `E:\Rokid2027\BeyondSight-XRBuild\2d8dc6e8efea\Builds\Android\device-test\BeyondSight.apk`, and a copy in the delivery folder |
| The device tools: `Tools\xr\install_rokid.ps1` (check, install, launch, logcat) and the three scripts of the delivery folder that call it; `-Action check` ran once: no device attached | NOT TESTED on a device |
| Repository hygiene workflow | ran on GitHub at the push of the branch: see the run list of the branch |
| Anything on Rokid AR Studio: head tracking, hand tracking, the two-hand gesture, the look, comfort, frame rate, heat | NOT TESTED: no device has been connected |

## What AR03 did about AR02's review

The review found the risk of the inverse transform (the XR rig is moved, not the battlefield) and five points
under it. Four are settled by the contract and its tests (the head's pose read from the scene; the SDK's
poses brought to the room; markers and panels in one frame with the battlefield; the two-hand move not
amplified). The fifth — what a device makes of an XR rig that is not at unit scale — is kept as it is on
purpose (see Gate 0) and is DEVICE NOT TESTED. What the review had found in fact: the markers were not on
the pads (they took room positions for scene positions) and the head moved with the battlefield; both are
fixed and tested.

## Blockers

1. **No Rokid AR Studio has been connected.** The device path is compiled, packed and — for the first time —
   rendered in the simulator; it has never run on the device.
2. **The official Emulator was not obtained** and the official rig's input modules throw on entering play
   mode in the Editor (matrix, section 10).
3. **The APK is signed with a debug certificate.** Whether the store takes it, and with what key a release
   is to be signed, is to be read in the console after login (the documents of this session could not reach it).

## Known limits

- The PC game is unchanged in behaviour and in its manifest (no XR package; Input System 1.7.0 kept; the
  TextMeshPro package it already had is now used).
- The interface was laid out by renders of the simulator at a field of view of 90°. The field of view of
  Rokid Max Pro is narrower: the tray sits 30° under the horizon before the eyes, the panels by a pad or a
  gate keep their size in the view; whether all of it is in view and comfortable on the device is not judged.
- The thumb and index tips of the SDK's hand data are read as scene coordinates because the SDK's own ray
  code reads them so, and brought to the room through the rig placement; they are not measured on a device.
- Not made: taking over a guard by hand (the rules have no command for it: AR04), plane detection and
  anchors, a guard's range shown around it, the settings of the PC game (display, sound, keys) in the room.
- The battle's IMGUI HUD still exists and is still drawn by the head camera on a device (the tray is the
  interface there); it is small and far in the corner of the view. Removing it from a spatial launch is AR04's.
- Launch arguments are read in every build; the first-use lines are in the tray only.
- Every stage made for a commit stays under `E:\Rokid2027\BeyondSight-XRBuild\`.

## Next single task

The user's device test of the candidate (`E:\Rokid2027\BeyondSight-DeviceTest\READ_ME_FIRST.md`,
the guide and the form in `04_测试说明`); what it finds decides AR04.
