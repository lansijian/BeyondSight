# AR status

**Current phase: AR03 — the battle by hand. A device test candidate (2026-12-01).** The whole battle — four
waves, 断界将, the result, a new battle — can be played with head and hands alone in the simulator, and the APK
of it is built. No Rokid AR Studio has been connected: nothing on the device is verified, and the phase is not
accepted on the device until the user's test of the candidate has been made. AR04 has not been started.

| | |
|---|---|
| Branch | `feature/ar03-device-candidate`, from `feature/ar02-spatial` (`c02d4313b0d147d79796af74240d46c12b2e8d45`) |
| Compare with main | https://github.com/lansijian/BeyondSight/compare/main...feature/ar03-device-candidate (no pull request was made: this machine has no token for the GitHub API) |
| Commits of the phase | `f91fef7…` the contract of spaces and the interface; `f211f6e…` the hygiene check; `2d8dc6e…` the panels as the first real renders showed them; `afa1699…` a chosen card and a pinch on the pad set the guard, the battle by hands through the Boss; `4fc1c926838c…` the character set and the font follow the new words — the APK is made from it; the documents follow |
| Workspace | `E:\Rokid2027\界隙\BeyondSight-Development` (the only one for the main line); the XR build is made in `E:\Rokid2027\BeyondSight-XRBuild\<commit>` |
| Delivery | `E:\Rokid2027\BeyondSight-DeviceTest\` — the APK, the tools that install it, the listing's texts, the test guide and form, `READ_ME_FIRST.md` |
| Date | 2026-12-01 |

## Done, and how it is known

| Item | Status |
|---|---|
| **Gate 0 — the contract of spaces** (`BattlefieldSpace`): the scene is the battle frame; the rig placement's local space is the room; everything read from the scene goes through `ToTracking` (the Rokid source did not in AR02: the head moved with the battlefield); markers and proxies are made in the scene at `ToScene(LocalToWorld(p))`; the panels are children of the rig placement, in real metres. The inverse scheme is kept: the game's procedural animation works in scene coordinates (about 120 places would have to change to move the battlefield itself, and that was not a night's work), and the official `RKCameraRig` poses its camera in local space, so it follows its parent | STATIC VERIFIED; the XR rig's not being at unit scale: DEVICE NOT TESTED |
| The contract on the real objects: markers stand on the pads and the gates at four places and scales (in the scene and as the eye sees them); the ray hits the pad the eye sees; the head's pose does not change with the battlefield's place, and is what the real camera reads back; the panels keep a real size (9.9 cm between two cards, between half and double when the battlefield is resized); the same move of two hands moves the battlefield the same at twice the scale | SIM VERIFIED — PlayMode `Contract_MarkersStandOnThePads_…` |
| **Gate 1 — the interface in the room** (`ArBattleInterface`, uGUI + TextMeshPro in world space, hit by the hand's ray; no EventSystem, no GraphicRaycaster): GlobalHUD (wave, core's life, crystals, rift energy), BuildPalette (three cards: name, price, what it does, whether it can be paid), ContextPanel (the pad picked: empty, locked or its guard; deploy, unlock, close), RiftPanel (the three entries and where the wave's chart leads them, which may be opened and why not — the rules' own verdict — the cost, the duration, the cooldown; the link the PC game's scripted player would open is marked), BattleControl (start the wave, pause and go on; restart with the battlefield's orders), UpgradePanel (the cards on offer, or skip), ResultPanel (victory or defeat, the core, kills, redirects, guards lost, play again), PlacementPanel (confirm, place again, reset the scale, close) | SIM VERIFIED: every panel is pressed by a hand's ray in PlayMode; the look judged on real renders (`SpatialScreenshotTests`, with a graphics device) |
| **Select the guard, point at the pad, pinch**: a guard card held on the tray is chosen (jade); a pinch held on an empty pad sets that guard there at once, and the card stays chosen for the next pad; held again, the choice is let go. The pad's panel still opens for a pad that is taken, locked or cannot be paid for, and says why | SIM VERIFIED — five guards of the whole-battle test are set this way |
| Every order goes through the rules: `BattleController.Spatial` → `Send`, the PC interface's own way; the interface changes no number and decides nothing | STATIC VERIFIED; a rejected order shows the rules' reason |
| A pinch counts when it is held 0.15 s on the same button, pad or gate (the time two hands take to begin a manipulation); two hands pinching press nothing; a hand lost in the hold presses nothing; the nearer of panel and pad takes the pinch | SIM VERIFIED — PlayMode `Interface_TwoHandsPressNothing…`, EditMode `AfterATransform_APadAndAGate…` |
| **A whole battle by hands alone, through the Boss**: confirm the place; two guards by the pad's panel; start the wave; pause and go on; open rifts; take a card between waves; set guards by a chosen card and a pinch on the pad; the preparation before 断界将 (its own *开始决战*); 断界将 on the field; the result; *再玩一次* — every step a pinch held through the spatial input source. The test asserts that the preparation before the Boss and the Boss itself were reached and that the battle was decided in the last wave | SIM VERIFIED — PlayMode `Interface_AWholeBattleIsPlayedByHandsAlone_ThroughTheBoss_AndStartedAgain`. **The outcome: Defeat by 断界将** (at twice the PC's pace; 断界将 at 17 % when the core fell; 100 kills, 19 redirects, 5 guards by card, 2 guards lost). The PC game's scripted player, with the same plan and frame-exact timing, wins; the hands are slower to open a link. At the PC's own pace the test ran out of its time with the core at 10 and 断界将 at 81 % (not concluded) |
| **Gate 2 — the first use**: the tray's line says what to do next at every step (look at the table; the battlefield follows your pointing; hold on 确认放置; a card, a pad, the pinch; both hands move it; start the wave); the placement orders say the same. Plane detection and anchors: not wired (the battlefield goes on a plane 35 cm below the eyes where the ray meets it) | SIM VERIFIED (the lines); placing on a detected plane NOT TESTED |
| Chinese: a subset of Noto Sans SC (SIL Open Font License 1.1) with every character the sources use, `Resources/Fonts/BSGameSans.otf`, made by `Tools/py/make_game_font.py`; a TextMeshPro font made from it at start; every string of the panels asked of the font | SIM VERIFIED — PlayMode `Interface_TheChineseOfThePanelsCanBeDrawn`; no square seen in the renders |
| A two-hand gesture that lost a hand blocked one hand for good (AR02): it is over 0.4 s after nobody pinches. The preview followed the ray that reached for 确认放置: it does not follow a ray a panel takes | SIM VERIFIED |
| **7.1, what was done**: on a spatial launch the PC sky, the clouds and the far mountains are hidden; the interface creates no material instance in a frame (the markers and the proxies read `sharedMaterial`; before, the panel's images made one per frame); nothing of the interface logs in a frame. **7.1, what was not done** (each needs a device to judge its effect, and there was none): the realtime reflection probe (rendered once at the start, as on the PC) and the post-processing of the PC look are not reduced or switched off for AR; the game's shaders were not checked for stereo rendering (multiview / instancing); the transparent particles of the battle's effects are not limited on AR. No frame rate is claimed for the device | the first part STATIC VERIFIED; the rest NOT DONE |
| PC regression: EditMode 146 of 146 (the 146 of AR02, two of them rewritten for the held pinch), PlayMode 6 of 6 (2 of AR02, 4 new; a 7th, the screenshots, is explicit and skipped), PC Player built from it (`Builds\PC\AR03C\BeyondSight.exe`; one document was being edited in the tree, nothing of the game), scripted standard battle `loghash=aa7b506143cf` | EDITOR VERIFIED (tests) and a Player run |
| Staged XR build from `4fc1c92…`: `0.3.0-device-test`, versionCode 3, 87,056,955 bytes, sha256 `6c4810b75d3469756de66a33e1af1a1cd0cf3516d3f7728038eea0da77c5d869`; 0 build errors; `com.beyondsight.game`, minSdk 28, targetSdk 36, `arm64-v8a`, IL2CPP, OpenGL ES 3; launcher `com.unity3d.player.UnityPlayerActivity`; OpenXR with Rokid's five features and Unity's Hand Tracking; signed with the **debug** certificate of Unity's keystore (SHA-256 `effe7e02eff65ed0fde1952b824a7c19255ab473110e5c2cff02d3ffc6561136`): a build for a device test, not a release for the store | APK BUILT — `E:\Rokid2027\BeyondSight-XRBuild\4fc1c926838c\Builds\Android\device-test\BeyondSight.apk`, and a copy in the delivery folder |
| The device tools: `Tools\xr\install_rokid.ps1` (check, install, launch, logcat) and the three scripts of the delivery folder that call it; `-Action check` ran: no device attached | NOT TESTED on a device |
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

- **The battle by the scripted plan ends in a defeat by 断界将 when it is played by the test's hands** (above).
  Whether a person playing at the device's pace, rebuilding guards during the Boss and choosing cards with
  more thought, wins is not known: it is the first thing for the device test.
- The PC game is unchanged in behaviour and in its manifest (no XR package; Input System 1.7.0 kept; the
  TextMeshPro package it already had is now used).
- The interface was laid out by renders of the simulator at a field of view of 90°. The field of view of
  Rokid Max Pro is narrower: the tray sits 30° under the horizon before the eyes, the panels by a pad or a
  gate keep their size in the view; whether all of it is in view and comfortable on the device is not judged.
- The thumb and index tips of the SDK's hand data are read as scene coordinates because the SDK's own ray
  code reads them so, and brought to the room through the rig placement; they are not measured on a device.
- Not made: taking over a guard by hand (the rules have no command for it: AR04), plane detection and
  anchors, a guard's range drawn around it, the settings of the PC game (display, sound, keys) in the room,
  the three points of 7.1 above.
- The battle's IMGUI HUD still exists and is still drawn by the head camera on a device (the tray is the
  interface there); it is small and far in the corner of the view. Removing it from a spatial launch is AR04's.
- Launch arguments are read in every build; the first-use lines are in the tray only.
- Every stage made for a commit stays under `E:\Rokid2027\BeyondSight-XRBuild\`.

## Next single task

The user's device test of the candidate (`E:\Rokid2027\BeyondSight-DeviceTest\READ_ME_FIRST.md`,
the guide and the form in `04_测试说明`); what it finds decides AR04.
