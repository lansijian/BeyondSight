# AR status

**Current phase: AR03-H3 — the battlefield fixed, the game's own ray (2026-12-01, late night).** With version 6 on the
device the user saw the battlefield and the whole interface swing with the Station in the hand, never saw a ray, and
could not click *确认放置*. Three causes, three changes on `fix/ar03-static-battlefield`: the battlefield is placed
**once** (from the head's steady pose, the bounds and the device's field of view) and nothing moves it after — not the
ray, not the head, not the tracking coming back, not a new battle; the tray and the one order beside it are put once
with it and their place, turn and scale are never written again; the ray is the **game's own** (a cyan line and a
cursor, made on a device as in the simulator, never asleep, never hidden over a panel, drawn from the same pointer
frame the hits are made with), and the SDK interactor's own visuals are switched off. Version 7 carries it. What a
Station and the glasses make of it is to be read on the device and confirmed by the user: **DEVICE VERIFIED is not
claimed.** AR04 has not been started.

| | |
|---|---|
| Branch | `fix/ar03-static-battlefield` (from `fix/ar03-controller-only` `72cdfcd`). Not merged |
| Compare with main | https://github.com/lansijian/BeyondSight/compare/main...fix/ar03-static-battlefield (no pull request was made: this machine has no token for the GitHub API) |
| Commits of the phase | `d0ab301…` the battlefield placed once and never moved; the tray fixed with it; the game's own ray; the tests; `267cb6c…` a string literal repaired in the device source — version 7 is built from it; the documents follow |
| Workspace | `E:\Rokid2027\界隙\BeyondSight-Development` (the only one for the main line); the XR build is made in `E:\Rokid2027\BeyondSight-XRBuild\<commit>` |
| Delivery | `E:\Rokid2027\BeyondSight-DeviceTest\` — `01_APK\v7_static-pointer-test\BeyondSight-DeviceTest-v7.apk` is the one to test (v6, v5 and v3 stay for comparison); the tools, the texts, the guide and the form; the logs of the device sessions under `05_device_logs\` (`H3` for this one) |
| Date | 2026-12-01 |

## AR03-H3 — the battlefield fixed and the game's own ray (2026-12-01, late night)

What the device said of version 6 (the user, with the glasses on): turning the Station moved the whole interface; no
ray was visible; *确认放置* could not be clicked — so the battlefield, which followed the ray until confirmed,
never stopped moving. What the log said: the module active, the ray valid, the confirm key `JoystickButton0` nine
times, and no click — nothing to click on was reachable without a ray.

| Item | Status |
|---|---|
| **The battlefield placed once** (`SpatialBattlefieldController`): `WaitingForTracking` until the head has been tracked steadily for 0.4 s, then `PlaceOnce` — the origin on a plane 35 cm below the eyes, `+z` away from where the head looks, 0.9 m wide, far enough that the width fills no more than 85 % of the device's horizontal field of view at the nearest edge of the ground (the Rokid Max Pro's 50° diagonal taken as 44° across; not measured), never nearer than 0.9 m nor farther than 2.6 m — and `Placed` at once: no preview, no order to confirm, the whole interface shown. After that nothing writes the space: not the ray (the preview that followed it is deleted), not the head, not a tracking loss and recovery (`TrackingLost → Recovery → Placed`, the place kept), not 再玩一次. The orders 移动 / 放大 / 缩小 / 左旋 / 右旋 / 重新放置 / 复位 and their keys are gone from the game (the simulator's F12 and Tab with them); `Reanchor()` is one explicit call that places it anew from where the head is — nothing in the interface calls it | SIM VERIFIED — EditMode: placed once before the eyes as configured; 120 ray directions with the button down and up move nothing; tracking lost and back places nothing again; PlayMode `Static_TheStationTurnsAndTheHeadMoves_…` |
| **The panels fixed** (`ArBattleInterface`): when the battlefield is placed the tray goes once before the near edge of its ground (a hand's width in front of it, 3 cm above its plane, leaning 40° towards where the head was) and the one order beside it (重新开始) up and to the left; `PlacePanels` writes these values every frame from what was set then — never from where the head or the pointer is now — and the pad's, the rift's and the modal panels are turned to the head's pose of the placement or of the opening. The head-following tray of AR03 (`_trayFollowing`, the lerp) is deleted | SIM VERIFIED — the tray's place, turn and scale are the same after a sweep of the ray and a walk of the head; the tray is 0.35–1.5 m before the eyes it was placed for |
| **The game's own ray** (`SpatialBattlefieldView`): a `LineRenderer` and a sphere cursor under the application root (the scene, unit scale), made whenever there is a graphics device — on a device as in the simulator, `IsSimulated` is not asked; 4 mm wide and 10–16 mm across in real metres, set every frame as real metres ÷ the battlefield's scale so that the inverse transform of the rig does not shrink them; cyan, the cursor gold on a hit. It ends where the hits are: a panel's surface (`UnderRayDistance`), a pad or a gate (`HoverDistance`), else 2.5 m of air. It does not sleep and it is not hidden over a panel; it is hidden only when the pointer gives no ray or the head is not tracked, and then the tray's line says *控制器射线不可用 · 晃动一下 Station Pro 或按任意键*. The SDK's interactor keeps giving the pose; its own renderers are disabled (`HideSdkRay`, again whenever the module wakes them) and what was found there is logged once | SIM VERIFIED for the end of the ray (`Static_TheRayEndsWhereTheHitsAre`: on the button, on the pad by the controller's own distance, 2.5 m of air, nowhere when the pointer is lost); **seen on the device: NOT VERIFIED** |
| **One ray, one frame**: the order of a frame is the controller's hover (this frame's ray) → the interface (reads the ray, the button; decides whether a panel is nearer than the pad by this frame's hover, not the last frame's) → the controller's step (the click by that decision) → the drag's hologram → the ray drawn from the same `PointerState`. The button's edges are read once a frame (`_edgesFrame`) | SIM VERIFIED (the PlayMode suite) |
| **Mouse semantics**: down records the target, up clicks it if the ray is still on it — one press one order; a card pressed and carried off is dragged (the hologram, the disc and the range follow; only they move), released on a pad it deploys or the rules refuse it and nothing is spent; the cancel key lets go one thing at a time; a pointer lost cancels a drag and a press. Way A (click the card, click the pad) and way B (drag) both deploy. State changes are logged, not frames: `[AR] battlefield placed once`, `[AR] tray fixed at`, `[AR] pointer lost/back`, `[AR] primary down on`, `[AR] click Console/start`, `[AR] drag card n begins / released on pad k verdict v -> deployed`, `[AR] cancel key` | SIM VERIFIED — PlayMode `Static_AGUardIsDeployedByClickAndByDrag_…`, `Static_ALostPointerCancelsTheDrag_…`, `Interface_AClickPressesOnce…` |
| A whole battle by one controller, from the placement by itself to the result and 再玩一次 on the same tray | SIM VERIFIED — `Interface_AWholeBattleIsPlayedByOneController_…` (the outcome is in the test's log line) |
| PC regression of the branch: EditMode 156 of 156; PlayMode 10 of 10 (the screenshot test explicit and skipped); PC Player `Builds\PC\AR03H3` (`267cb6c`, the game's code; two documents and the three materials the PlayMode run touches were uncommitted in the tree); the scripted standard battle at the PC's pace: Victory, `loghash=aa7b506143cf` — the Q197 baseline, the rules unchanged | EDITOR VERIFIED (tests) and a Player run |
| Staged XR build from `267cb6c…`: `0.3.4-static-pointer-test`, versionCode 7, 87,073,275 bytes, sha256 `2724f573b96694326bdc3b543a88f96f58bad4b75fbbbe9ca8dcc84cc2eed31d`; the same package, libraries and debug certificate; everything v6 kept (the define, the always included Unlit, the hand features off, the AR performance switches). A first attempt from `d0ab301` failed at the staged compile (a string literal broken across lines in the device source) and made no APK | APK BUILT — `E:\Rokid2027\BeyondSight-XRBuild·cb6cc2c6a\Builds\Android\device-test\BeyondSight.apk`, and a copy in the delivery folder; installed by `adb install -r` on the Station Pro. **Its log on the device (23:47, the glasses not attached): RUNTIME VERIFIED** — the boot as before, no exception, `[AR] the game's own ray made (line + cursor, Universal Render Pipeline/Unlit) under AppRoot`, `[XR] controller: the SDK interactor ThreeDofRayInteractor active True, 3 renderers switched off` (`RayVisual` with `Rokid/RayMaskShader`, the cursors with `HandCursor` materials — the likely reason the SDK's ray was never seen; not proven on a picture), `[XR] controller active | ray valid`, `[AR] pointer lost (head False …) | head tracking lost` (no glasses: the battlefield waits for the head, as it is made to), no `GL_INVALID_OPERATION`. **With the glasses on: NOT TESTED** — the eight points of the acceptance are the user's |

## AR03-H2 — the controller instead of the hands (2026-12-01, night)

*History: AR03-H2 as it stood before the battlefield was fixed (the late night of 2026-12-01). Its rows about the
preview, the move order, the scale and turn orders, the tray that followed the head and the SDK's ray are history —
AR03-H3 above replaced them. The input contract, the SDK's 3DoF module as the device source, the keys read on the
device and the first build's log still stand.*

What the device said before the work (the user's run of version 5 with the glasses on, 21:37): the glasses are read as
`Rokid Max Pro`, head tracking works (no failed head pose), the runtime lists a `gamepad` device besides the hands —
the Station's controller; and the battle drew at **16–17 frames a second, gpu 98–99 %**, with the
`GL_INVALID_OPERATION` of the first session still one a frame.

| Item | Status |
|---|---|
| **The pointer's contract** (`Runtime/Input/SpatialInput.cs`): `PointerState` — tracked, a ray and whether it is valid, the primary button's press / hold / release, a cancel, direction steps — and the head; `SpatialInputBuffer` makes the edges of the button, a pointer lost while pressed lets go (the release is reported, a press nobody read is dropped). `HandState`, the pinch thresholds, `TwoHandGesture` and the adapter's gesture bridge are deleted (in the history of `fix/ar03-device-bootstrap`) | STATIC VERIFIED; EditMode `SpatialInputTests` (4) |
| **The device source** (`XRSdk/.../RokidSpatialInputSource.cs`): the SDK's own 3DoF module for the Station Pro, `com.rokid.xr.unity@3.0.3` `ThreeDofEventInput` — its `ThreeDofRayInteractor` is the official ray and cursor, `GetRayPose().RayPose` the ray (brought to the room through the rig's parent), its `ThreeDofSelector` (`JoystickButton0` / mouse 0) the confirm key; `RKNativeInput` gives the back key and the directions. The module is started in `BeyondSightXrBoot.Start`, once the game's camera is the main camera (the module's Awake reads the camera rig), after a bare `EventSystem` is made (the SDK's `ActiveModule` writes `EventSystem.current`; no input module on it — the interface hits its panels by its own ray). The SDK's gesture module is never initialised; the staged build enables Rokid's features except `RokidHandTrackingAim` and `RokidHandTrackingProfile`, and not Unity's `HandTracking` | written against the SDK's source; **on the device: NOT TESTED** (version 6 is the first build with it) |
| The keys of a Station, read on the device before the work: `adb shell getevent -l /dev/input/event2` while the user pressed — the confirm key is the Linux key `KEY_SELECT` (a click and a long press alike), the back key `KEY_BACK`, the directions `KEY_UP` / `KEY_DOWN` (the device's `gpio-keys.kl` maps the back key to `BUTTON_X` and the arrows to the d-pad; `KEY_SELECT` falls to the generic layout's `BUTTON_START`). Which Unity or Rokid key code each becomes inside the app is **not guessed**: the confirm is read as the SDK's selector, the joystick buttons a Start can be, Enter, or the Rokid `KEY_OK` / `KEY_SELECT` / `KEY_START` / `KEY_MOUSE_FIRST`; the cancel as `KEY_BACK`, Escape or `BUTTON_X`'s two possible numbers; and `[CTRL] key …` lines in the log (first 90 s, 40 lines) say what a Station really reports | read on the device, version 6 (2026-12-01 22:48): the confirm key arrives in the app as **`JoystickButton0`** (`[CTRL] key unity JoystickButton0 DOWN … up`) — the code the SDK's own selector reads — and any key wakes the SDK's ray; the back key and the directions have not been pressed in a run that was read: **the confirm key CONTROLLER VERIFIED by the log; a click on a button, the back key and the directions NOT VERIFIED** |
| **The interface** (`Ar/ArBattleInterface.cs`): a button under the ray lights; the button pressed and released on it is pressed once (the 0.15 s hold is gone); a guard card pressed and carried off (the ray turned 2.5° or moved 2 cm) is dragged — `BattleController.SpatialDrag.cs` shows the PC's drag: the hologram of the guard, the disc on the pad (jade / amber / red), a ring of its range — and the release on a pad sends `ArDeploy` (the rules refuse an illegal place; nothing is spent); the cancel key lets go one thing at a time (a drag, the move mode, the pad's panel, the rift panel, the chosen card); a pointer that stops tracking cancels the drag. Way A (click the card, click the pad) and way B (drag) both deploy. The orders of the battlefield replace the two-hand gestures: 移动 (a press on the battlefield drags it along its plane by the ray's point on it, released it stays, cancelled or lost it goes back), 放大 / 缩小 (a tenth of the scale, within the limits), 左旋 / 右旋 (15°), 重新放置, 复位. Every word that asked for a hand is gone; the PC's screen interface is not drawn on a spatial launch | SIM VERIFIED — PlayMode: a click presses once and a press carried off presses nothing; a card dragged to a pad deploys and an illegal release spends nothing; the orders move / scale / turn the battlefield and a lost pointer cancels the move; the Chinese of the panels |
| **A whole battle by one controller** (`Interface_AWholeBattleIsPlayedByOneController_ThroughTheBoss_AndStartedAgain`): place; two guards (one by the pad's panel, one by a drag); pause and go on; rifts; a card between waves; the preparation before 断界将; 断界将; the result; 再玩一次 | SIM VERIFIED. **The outcome: Defeat by 断界将** (twice the PC's pace; the core fell with 断界将 at 7 %; 115 kills, 11 redirects, 5 guards by a chosen card, 3 guards lost). The scripted plan loses at the hands' pace too (the first session); the PC game's scripted player, frame-exact, wins |
| **AR performance**: on a spatial launch the sun casts no shadows and the post-processing of the PC look is off (tone mapping, the grade, vignette, occlusion); the realtime probe that lights the metals is rendered once, as on the PC, and stays; the hand tracking of the SDK is no longer run by the game. The PC keeps everything it had. What this gives on the device — frames a second, the `GL_INVALID_OPERATION` — is to be read in the device's log of version 6, not said here | STATIC VERIFIED; on the device (without the glasses): the `GL_INVALID_OPERATION` is gone; frames a second with the glasses on: NOT MEASURED |
| PC regression of the branch: EditMode 157 of 157; PlayMode 7 of 7 (the screenshot test explicit and skipped); PC Player `Builds\PC\AR03H2` (clean tree, `a792c9d`); the scripted standard battle at the PC's pace: Victory, `loghash=aa7b506143cf` — the Q197 baseline, the rules unchanged | EDITOR VERIFIED (tests) and a Player run |
| Staged XR build from `bffba9d…`: `0.3.3-controller-test`, versionCode 6, 87,073,427 bytes, sha256 `585698b1a24b7e69a765b0b043a329e04198169757bb008c63ea4bf0c23cb6eb`; the same package, libraries and debug certificate as v5; Rokid's features on except the two of hand tracking, Unity's HandTracking off; the define and the always included Unlit of the first session kept | APK BUILT — `E:\Rokid2027\BeyondSight-XRBuildffba9df9c3a\Builds\Android\device-test\BeyondSight.apk`, and a copy in the delivery folder; installed by `adb install -r` on the Station Pro (the first build of version 6, from `a792c9d`, stood at "active False" and is kept aside in the delivery folder). **Its log on the device (22:47, the glasses not attached): RUNTIME VERIFIED** — the boot as before, `[HOST] AR performance…`, no exception of the game, `[XR] controller: the SDK's 3DoF module started (ThreeDofEventInput), interactor True, type StationPro`, `OnModuleChange None → ThreeDof`, `[XR] controller active | ray valid`, the ray asleep ten seconds later and awake at the first key; **no `GL_INVALID_OPERATION` in the run** (the runs of version 5 without glasses had one a frame); the runtime's frame lines read 16–17 with the glasses off, which is not a measurement of the device with them on |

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

*AR03 as it stood before the hands were taken out (the night of 2026-12-01). The rows about the pinch, the two-hand
gesture, the tray's lines that asked for a hand and the gesture module are history: the pointer replaced them
(AR03-H2, above). The rest still stands.*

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

1. **Version 7 is not verified on the device.** It is the first build with the battlefield placed once, the fixed
   tray and the game's own ray; whether the ray is seen, whether the tray stands where the eyes find it, whether a
   click reaches a button — all of it is to be read in the device's log (`[AR] …`) and confirmed by the user with
   the glasses on. The confirm key (`JoystickButton0`) and the SDK's module were verified by the log of version 6.
2. **The official Emulator was not obtained** and the official rig's input modules throw on entering play
   mode in the Editor (matrix, section 10).
3. **The APK is signed with a debug certificate** (versions 3 to 6 with the same one, so `adb install -r` replaces
   one by the other). Whether the store takes it, and with what key a release is to be signed, is to be read in the
   console after login (the documents of this session could not reach it).

## Known limits

- **The battle by the scripted plan ends in a defeat by 断界将 when it is played by the test's pointer** (every build
  since AR03; and by the test's hands before). Whether a person playing at the device's pace, rebuilding guards during the Boss and
  choosing cards with more thought, wins is not known: it is the first thing for the device test.
- The PC game is unchanged in behaviour and in its manifest (no XR package; Input System 1.7.0 kept; the
  TextMeshPro package it already had is now used); its screen interface, its shadows and its post-processing are
  what they were.
- The interface was laid out by renders of the simulator at a field of view of 90°. The field of view of
  Rokid Max Pro is narrower: the tray sits 30° under the horizon before the eyes, the panels by a pad or a
  gate keep their size in the view; whether all of it is in view and comfortable on the device is not judged. The
  ray of a Station starts under the view (the SDK's `ThreeDofRayPose`), where the simulator's starts at the eyes.
- The ray is the game's own since AR03-H3; the SDK interactor's visuals are switched off. Nothing is drawn in a
  batch run without a graphics device (a line renderer drawn by the null device crashes Unity): there the end of the
  ray is computed, not drawn, and the test says so.
- The SDK's 3DoF module puts its own ray to sleep after about ten seconds without a move; the pose is read all the
  same, so the game's ray does not sleep.
- The battlefield's place is made from the Rokid Max Pro's field of view as 44° across (50° diagonal by the
  specification): whether the battlefield and the tray stand well for the user's eyes is for the device test.
- The battlefield cannot be placed again from the interface in this build (`Reanchor()` has no button).
- Not made: taking over a guard (the rules have no command for it: AR04), plane detection and anchors, a guard's
  range drawn round a placed guard (it is drawn while a card is dragged), the settings of the PC game (display,
  sound, keys) in the room; of the mobile points, the realtime reflection probe is still rendered once and stays,
  the shaders were not checked for stereo rendering, the transparent particles of the battle's effects are not
  limited on AR.
- The battle's IMGUI HUD is not drawn on a spatial launch any more (the tray is the interface there); it is still
  the PC's.
- Launch arguments are read in every build; the first-use lines are in the tray only.
- Every stage made for a commit stays under `E:\Rokid2027\BeyondSight-XRBuild\`.

## Next single task

The user's device test of version 7 (`E:\Rokid2027\BeyondSight-DeviceTest\READ_ME_FIRST.md`, the guide and the form
in `04_测试说明`): the battlefield seen at once without a click, still while the Station turns; the ray seen and
following; a card clicked, a pad clicked, a drag, a wave started. What it finds decides the next step; AR04 is not
started.
