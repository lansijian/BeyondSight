# AR status

**Current phase: AR03 — the battle by hand. A device test candidate (2026-12-01); the first run on a device the same
evening.** The whole battle — four waves, 断界将, the result, a new battle — can be played with head and hands alone in
the simulator. The user put version 3 on a Rokid Station Pro: the Unity logo, then nothing. The log of the device named
three defects of the bootstrap; they are fixed on `fix/ar03-device-bootstrap` and version 5 boots on the device as far as
the making of the spatial interface — **RUNTIME VERIFIED by the device's log**. The glasses were not attached to the
Station during those runs, so what is seen through them, head tracking, hand tracking and comfort are **DEVICE NOT
TESTED**: the phase is not accepted on the device until the user's test with the glasses on has been made. AR04 has not
been started.

| | |
|---|---|
| Branch | `fix/ar03-device-bootstrap` (from `feature/ar03-device-candidate`, `edbb144`), which is from `feature/ar02-spatial` (`c02d4313b0d147d79796af74240d46c12b2e8d45`). Not merged |
| Compare with main | https://github.com/lansijian/BeyondSight/compare/main...fix/ar03-device-bootstrap (the candidate's: https://github.com/lansijian/BeyondSight/compare/main...feature/ar03-device-candidate ; no pull request was made: this machine has no token for the GitHub API) |
| Commits of the phase | `f91fef7…` the contract of spaces and the interface; `f211f6e…` the hygiene check; `2d8dc6e…` the panels as the first real renders showed them; `afa1699…` a chosen card and a pinch on the pad set the guard, the battle by hands through the Boss; `4fc1c926838c…` the character set and the font follow the new words — version 3 of the APK is made from it; `edbb144…` the documents; **`34b00cf…`** the window setup of a desktop no longer stops `Host.Awake` on Android, and the SDK's define is set — version 4; **`f2eaf57…`** the spatial view is made in a build without the pipeline's Unlit shader — version 5 |
| Workspace | `E:\Rokid2027\界隙\BeyondSight-Development` (the only one for the main line); the XR build is made in `E:\Rokid2027\BeyondSight-XRBuild\<commit>` |
| Delivery | `E:\Rokid2027\BeyondSight-DeviceTest\` — `01_APK\v5_0.3.2-device-test\BeyondSight-DeviceTest-v5.apk` is the one to test (version 3 stays there for comparison); the tools that install it, the listing's texts, the test guide and form, `READ_ME_FIRST.md`, `BUILD_INFO.txt`; the logs of the device session under `05_device_logs\H1\` |
| Date | 2026-12-01 |

## The first run on a device (2026-12-01 evening, AR03-H1)

Station Pro (`RG-stationPro`, Android 12, SDK 32), the glasses Rokid Max Pro. The user installed version 3 by ADB and
saw the Unity logo and nothing else. What the device's log said, and what was done:

| What the log said | Why | The fix | Status |
|---|---|---|---|
| The process lived for minutes and was force-stopped by the task manager: no native crash, no Java crash, no ANR. The OpenXR session reached `FOCUSED`, the SLAM gave 6DoF poses, the runtime rendered 80 frames a second. Nothing of the game was ever logged | `Host.Awake` stopped at its first line: `DisplaySetup.Start()` asks `Screen.mainWindowDisplayInfo`, which throws `NotSupportedException` off a desktop (the window setup of 2026-11-29 was never run on Android). No camera, world, spatial interface or battle was made | `DisplaySetup` manages the window on a desktop Player only (`WindowIsOurs`); elsewhere the defaults stand. Tests: 9 | version 4; on the device `Host.Awake` went through: `[HOST] AR background…`, `[WORLD] built: gates=6 pads=7`, `[CAMERA] mode=RokidDevice`, `[BATTLE] new run` |
| About 4000 log lines a second: `DllNotFoundException: GfxPluginRokidXRLoader` from every native call of the Rokid SDK (`MRCLoader.Update`, `UXRSDK.Load`, `FollowCamera`, `InputModuleManager`) | The SDK names its native library by the define `USE_ROKID_OPENXR` and adds it itself only when `com.rokid.openxr` lies as a folder under `Packages/` (`Editor/DefineMacroOnImport.cs`). In the staged build it is a registry dependency, so the define was never set and the SDK looked for the legacy library, which no build of this project has | `XRStageSetup.Configure` sets the define for Android; every call now goes to `rokid_openxr_api`, the library in the APK | version 4: no such exception; the gesture subsystem starts (`RokidHandTrackingAim CreateHands()`) |
| `ArgumentNullException: shader` in `SpatialBattlefieldView.MakeMaterials` — after the first fix, on the device only | `Shader.Find("Universal Render Pipeline/Unlit")` gives null in a build: no material of this project uses that shader and it is not among the always included shaders. `Awake` stopped before `MakeMarkers` and before `ArBattleInterface` was added: no tray, nothing to place the battlefield with | `ResolveShader`: the pipeline's Unlit when the build has it, else `Sprites/Default`, else nothing — and never throws; the interface is made all the same. The stage puts the Unlit among the always included shaders. Tests: 3 | version 5: `[AR] font BSGameSans made` (`ArBattleInterface.Awake`), then `[XR] started: … gesture module True | camera True`; no exception of the game in the whole boot |

How it was read: the whole `main` buffer of the game's process (`adb logcat -d -b main -b system -b crash --pid=<pid>`,
no line limit) after one launch; a host-side logcat stream and a device-side logcat file both stopped by themselves about
15 s after the game began to render on this Station. The scripts are in the delivery folder's `05_device_logs\H1\`
(`gate0_capture.ps1` the state without touching the app, `h1_launch_dump.ps1` a launch and one read, `extract*.py`
bounded digests); `Tools\xr\install_rokid.ps1 -Action logcat` reads the same way now.

What the device said and is **not** explained or done:

- one `OPENGL NATIVE PLUG-IN ERROR: GL_INVALID_OPERATION` a frame, from the first rendered frame of the game on
  (none while version 3 rendered an empty scene); the render loop runs at 15–16 frames a second with the runtime's
  `gpu` reading at 99 % (Medium, the realtime reflection probe and the post-processing of the PC look);
- with no glasses attached the runtime fails every `oxr_getHeadPose` with `-101` (`getAttachedGlassInfo: count = 0`,
  `未成功获取眼镜sn`) and the SDK logs `HandTracking: 功能不支持, 眼镜设备模型:` with an empty model — the state of
  the room during these runs, not a verdict on the game.

PC regression of the fix branch: EditMode 158 of 158; PlayMode, the markers' contract test, 1 of 1; no PC Player was
built from it (the changes are on the Android boot path, the staged build's settings and a tool).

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
| Staged XR build from `4fc1c92…`: `0.3.0-device-test`, versionCode 3, 87,056,955 bytes, sha256 `6c4810b75d3469756de66a33e1af1a1cd0cf3516d3f7728038eea0da77c5d869`; 0 build errors; `com.beyondsight.game`, minSdk 28, targetSdk 36, `arm64-v8a`, IL2CPP, OpenGL ES 3; launcher `com.unity3d.player.UnityPlayerActivity`; OpenXR with Rokid's five features and Unity's Hand Tracking; signed with the **debug** certificate of Unity's keystore (SHA-256 `effe7e02eff65ed0fde1952b824a7c19255ab473110e5c2cff02d3ffc6561136`): a build for a device test, not a release for the store | APK BUILT — **on the device: the game is not made** (the three defects above) |
| Staged XR build from `f2eaf57…`: `0.3.2-device-test`, versionCode 5, 87,070,915 bytes, sha256 `95c5c4926426463b2653cd02628117db3cfa37d9886ef4936a02f3a777da82f3`; the same package, libraries and certificate; the define `USE_ROKID_OPENXR` in the stage's Android symbols (`GfxPluginRokidXRLoader` is gone from the metadata, `rokid_openxr_api` is there) and the pipeline's Unlit among the always included shaders | APK BUILT — `E:\Rokid2027\BeyondSight-XRBuild\f2eaf5774b66\Builds\Android\device-test\BeyondSight.apk`, and a copy in the delivery folder; installed by `adb install -r` on the Station Pro; **boot RUNTIME VERIFIED by the log** (above) |
| The device tools: `Tools\xr\install_rokid.ps1` (check, install, launch, logcat) and the three scripts of the delivery folder that call it. On 2026-12-01 evening: `check` read the Station Pro (`RG-stationPro`, Android 12); `install` was done with `adb install -r` (versions 4 and 5 over 3); `logcat` now reads the whole buffers of the game's process in one go (a stream stopped by itself on this Station) | used on the Station Pro; the glasses: NOT TESTED |
| Repository hygiene workflow | ran on GitHub at the push of the branch: see the run list of the branch |
| Anything on Rokid AR Studio: what the glasses show, head tracking, hand tracking, the two-hand gesture, the look, comfort, frame rate, heat | NOT TESTED: the Station Pro has run the game, the glasses were not attached to it |

## What AR03 did about AR02's review

The review found the risk of the inverse transform (the XR rig is moved, not the battlefield) and five points
under it. Four are settled by the contract and its tests (the head's pose read from the scene; the SDK's
poses brought to the room; markers and panels in one frame with the battlefield; the two-hand move not
amplified). The fifth — what a device makes of an XR rig that is not at unit scale — is kept as it is on
purpose (see Gate 0) and is DEVICE NOT TESTED. What the review had found in fact: the markers were not on
the pads (they took room positions for scene positions) and the head moved with the battlefield; both are
fixed and tested.

## Blockers

1. **The device has run the game once, without the glasses on.** The Station Pro was connected on 2026-12-01 evening
   and version 5 was installed and launched on it by ADB: its boot is read from the log (above). The glasses were not
   attached to the Station during those runs, so nothing of what they show, of head and hand tracking and of comfort is
   known. The next run is the user's, with the glasses on.
2. **The official Emulator was not obtained** and the official rig's input modules throw on entering play
   mode in the Editor (matrix, section 10).
3. **The APK is signed with a debug certificate** (versions 3, 4 and 5 with the same one, so `adb install -r` replaces
   one by the other). Whether the store takes it, and with what key a release is to be signed, is to be read in the
   console after login (the documents of this session could not reach it).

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

The user's device test of version 5 with the glasses on (`E:\Rokid2027\BeyondSight-DeviceTest\READ_ME_FIRST.md`,
the guide and the form in `04_测试说明`; the first thing to look at is whether the tray is in view and whether a pinch
reaches it); what it finds decides AR04.
