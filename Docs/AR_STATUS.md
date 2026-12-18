## 7°视角修正版 · 2026-12-18 · APK BUILT / DEVICE VERIFIED
用户反馈 20°仍偏高，现将保持正面朝向的 AR 战场俯视角调为 7°。版本提升为 0.9.6-overhead-7-front（17）。XR 构建 0 错误、16 警告，SHA-256 `5a44dcd86910875aef66f39ff17c9f8a5c1f3d59aff707b10dd9807b222b149f`。已覆盖安装并启动于 Station Pro，OpenXR 到达 FOCUSED，日志无致命或 Unity 异常。APK 与日志在 `BeyondSight-DeviceTest/Competition_V1.0/01_APK/ReleaseCandidate_Overhead7_Front`。

---
## 20°视角修正版 · 2026-12-18 · APK BUILT / DEVICE VERIFIED
用户反馈 50°过高，现将保持正面朝向的 AR 战场俯视角调为 20°。版本提升为 0.9.5-overhead-20-front（16）。XR 构建 0 错误、16 警告，SHA-256 `2dc57f8a63442166073585743a0ab8b8369267c3e7164682380e9b4692ffe1bc`。已覆盖安装并启动于 Station Pro，OpenXR 到达 FOCUSED，日志无致命或 Unity 异常。APK 与日志在 `BeyondSight-DeviceTest/Competition_V1.0/01_APK/ReleaseCandidate_Overhead20_Front`。

---
## 50°俯视方向修正版 · 2026-12-18 · APK BUILT / DEVICE VERIFIED
修正空间战场放置的旋转链路。原配置虽写 45°，`BattlefieldSpace.Set` 只保留 yaw，导致设备仍接近平视。现在保留控制器提供的俯视旋转，并将默认俯视角改为 50°。上一版 0.9.4-overhead-50（14）暴露底座背面，原因是俯视符号反向。本次改为面向玩家的 −50°俯视，版本提升为 0.9.4-overhead-50-front（15）。XR 构建 0 错误、16 警告，SHA-256 `bcc894711c72e4243259461943231775c2eb5dcc80d20cceda7e7674b94c9a18`。已覆盖安装并启动于 Station Pro，OpenXR 到达 FOCUSED，日志无致命或 Unity 异常。APK 与日志在 `BeyondSight-DeviceTest/Competition_V1.0/01_APK/ReleaseCandidate_Overhead50_Front`。XR 构建 0 错误、16 警告，SHA-256 `8e0d65e07475ad03d2c0a38a51a7ece2bc0614370a18797260f320abed884f9c`。已覆盖安装并启动于 Station Pro，OpenXR 到达 FOCUSED，日志无致命或 Unity 异常。APK 与日志在 `BeyondSight-DeviceTest/Competition_V1.0/01_APK/ReleaseCandidate_Overhead50`。平台上传路径已确认为 Rokid Open Platform 的 AR Studio Store，正式提交仍需正式签名、账号认证和平台审核信息，步骤见 `Docs/ROKID_PLATFORM_PUBLISHING.md`。

---
## 自动裂隙与战斗数值 Test5 · 2026-12-18 · APK BUILT / DEVICE VERIFIED
战斗规则改为每潮开场免费随机选有刷怪的路线开门，之后在有敌人接近时按当前潮合法路线随机开启，持续循环且不耗裂能；移除 AR/PC 路线手动选择，旧规则命令会拒绝。击杀奖励 +2 晶石，界核释放间隔 0.52 秒并保持 0.6 秒蓄能，总攻击周期由 2.8 秒降至 1.12 秒（2.5 倍）。Test5 已构建，XR 0 错误、16 警告，APK 0.9.3-auto-rift-random（13），SHA-256 `62c1b614029810b9af7e70504363526d40863d7781b9cab2a4ffd059c5e59c7c`。已覆盖安装并启动于 Station Pro，OpenXR 到达 FOCUSED，启动日志无致命异常或 Unity 异常。APK 与日志位于 `BeyondSight-DeviceTest/Competition_V1.0/01_APK/Test5`。玩家佩戴体验、随机传送、收益节奏与射速仍待验收。游戏中的随机传送表现、收益节奏、实际射速与佩戴观感仍待用户试玩验收。

---
# AR status

## 裂隙潮汐与 45°战场升级 · 2026-12-18 · APK BUILT / 已安装待佩戴

每个有刷怪的普通潮开场，免费开启一条短时裂隙，入口按本潮实际刷怪数量最多的行路选择，使第一潮起就能看到敌人传送；其他裂隙仍可手动选择。AR 战场锚点增加 45°俯视倾角，射线使用同一空间变换。Blender 5.3 重导出敌人模型并优化掷矛者、疾影的装甲细节；界核祭坛加入十二枚金属刻度，ENV_Far 山体横向扩大 10%，道路与高度保持原样。Android ARM64 IL2CPP 构建 0 errors，16 warnings。最终提交 `12d9188` 的 APK 0.9.2-rift-overlook（11）已覆盖安装并启动于 Station Pro，OpenXR 到达 FOCUSED；未见 Android 崩溃。日志见交付目录。画面、45°观感、帧率和佩戴体验仍由用户实测验收。

---

以下为此前记录。


以下为 V8 及更早的记录。

# H4 section text for Docs/AR_STATUS.md (kept in Evidence; inserted by insert_status.py)
**Current phase: AR03-H4 — the HUD and the tray follow the head (2026-12-02).** With version 7 on the device the
user, with the glasses on, accepted the battlefield, the ray and the basic interaction, and reported: a large panel
stood before the view at the opening; the three guard cards and the start button stayed where they had been put, so
from another side of the field they could not be worked; the wave and the core's life were hard to see; the cards of
the upgrade are as they should be and stay. Two causes: the tray and the order panel were **fixed** at the
battlefield's near edge, turned to where the head had been at the placement — before the field in the device's
narrow field of view (25.8° up and down), and behind the player's back from another side; and the state of the
battle was on that tray's top row, low and leaning away. Changes on `fix/ar03-adaptive-hud`: the interface follows
the **head's position and turn** — never the controller, never where the head looks: a **HUD** above the line of
sight (the wave and the phase, the core's life and its bar, the crystals, the rift energy, the Boss's life), a
**tray** on the plane of the field before its near edge along the line before the eyes (the guard cards,
开始潮汐 / 开始决战, 暂停, a hint), both laid out again only when the head has moved more than a dead zone (10 cm,
10°) and going there in 0.2 s; the pad's panel and the rift panel open where the tray was; **the order panel is
gone** — 重新开始 is in a pause menu and asks twice; the cards of the upgrade and the result are as the user
approved them. A ray has one target; a release after a cancel, a loss or a modal orders nothing; nothing moves the
battlefield (its tests unchanged). Version 8 carries it. What the glasses make of the new layout is to be confirmed
by the user: **DEVICE VERIFIED is not claimed.** AR04 has not been started.

**Baseline (2026-12-02).** After this the user wore Rokid AR Studio, played version 8 and was satisfied with the
overall experience. On that, version 8 is the stable baseline of the game: `main` was advanced by fast-forward to
the branch's head and tagged `v0.3.5` and `baseline-ar03-v8` (the code of the APK is commit `8c228f2`; the
commit after it changed documents only). The device has been put away; no further device test is planned for
now. **The acceptance is of the whole, not of each item**: the form's thirteen items of group A were not filled
in one by one and stay NOT TESTED as written, and what was not measured (the field of view of the glasses, the
frame rate, comfort) is still not measured. The next phase's requirements are in `Docs/NEXT_PHASE_AR04.md`;
nothing of it is started.

| | |
|---|---|
| Branch | `fix/ar03-adaptive-hud` (from `fix/ar03-static-battlefield` `0ee2918`). Not merged |
| Compare with main | https://github.com/lansijian/BeyondSight/compare/main...fix/ar03-adaptive-hud (no pull request was made: this machine has no token for the GitHub API) |
| Commits of the phase | `8c228f2fec37dd93bd9458c63cead2df56aaac17` the HUD and the tray follow the head; the pause menu; one target a ray; the hidden panels; the tests; the documents follow |
| Workspace | `E:\Rokid2027\界隙\BeyondSight-Development` (the only one for the main line); the XR build is made in `E:\Rokid2027\BeyondSight-XRBuild\<commit>` |
| Delivery | `E:\Rokid2027\BeyondSight-DeviceTest\` — `01_APK\v8_adaptive-hud\BeyondSight-DeviceTest-v8.apk` is the one to test (the older APKs, the old PC builds and the raw device logs were removed in the consolidation of 2026-12-02; `01_APK\Diagnostic` holds the XR probe APK); the tools, the texts, the guide and the form; the logs of the device sessions under `05_device_logs\` (`H4` for this one) |
| Date | 2026-12-02 |

## AR03-H4 — the HUD and the tray follow the head (2026-12-02)

What the device said of version 7 (the user, with the glasses on): the battlefield, the ray and the basic interaction
are as they should be; *开局存在一块较大的 UI 遮挡*; *三张守卫卡片及开始战斗按钮固定在初始位置，玩家走到战场其他方向时
无法方便操作*; *当前潮次、界核血量等战斗信息不容易看到*; the upgrade screen meets the requirement and must stay. Read with the
code: with version 7 the tray (38 × 9.5 cm) stood 20 cm before the field's near edge, 3 cm above its plane and
leaning 40° away, and the order panel (20 × 4.6 cm) 17 cm above it — both turned to where the head had been at the
placement. In the device's field of view the tray's top edge rose over the line to the near edge (it hid the near
strip of the field) and the order panel stood over the far half; the wave, the core's life, the crystals and the
rift energy were the tray's top row, seen from 20° below and leaning away. From another side of the table both were
out of sight. The renders through the device's field of view of 2026-12-02 are what showed each of these; the
simulator's own wide view never had.

| Item | Status |
|---|---|
| **The HUD** (`ArBattleInterface`): 36 × 6.2 cm, 1.0 m before the eyes along their turn and 15 cm above them — its centre 8.5° up, its lower edge 6.7° (above the ring over the core, 4.8° in the render), its upper edge 10.3°, inside the view with the head upright (12.9°). The wave and the phase (*第 n / N 潮 · 整备 / 进行中*, *决战将至*, *决战 · 断界将 n %* with a bar), the core's life and its bar (red under a third), the crystals, the rift energy; the line of hint while the tray is not shown. No button: a ray through it reaches what is behind it. Not shown while the upgrade or the result is up | SIM VERIFIED — its words are the snapshot's at the opening, after a deploy, at every step of a whole battle (the core hurt seen) and after 再玩一次; its angles measured from the head against the device's field of view; three renders through that field (`Evidence/ar03/screenshots/01–03_*_设备视场.png`, not committed) |
| **The tray**: on the plane the field stands on, 4.5 cm above it (its lower edge clears the plaza by a centimetre), its centre three tenths of the way back from where the horizontal line before the eyes meets the field's ground — at the opening 1.33 m away, so the tray is 0.93 m away, its centre 18° down and its top edge 15.9°, two centimetres under the line to the near edge (14.7°), the same from every side of the field; never nearer than 0.3 m nor farther than 1.1 m; when the line misses the ground, or the eyes are over it, 0.85 m before the eyes and 28.5 cm below them. 38 × 6.9 cm leaning back 30°: the three guard cards, 开始潮汐 / 开始决战, 暂停, a one-line hint. The state of the battle is no longer on it | SIM VERIFIED — no line from the eyes to anything drawn on the field's ground passes through a point of it: at the opening, from five places round the field and from close by; it is under the bottom of the view with the head upright and whole in view with the head tipped ten degrees down; renders |
| **The follower** (`ArFollower`): the HUD's and the tray's place is made from the head's position and turn (the tracking-space pose, never the ray; the height is taken from the horizontal, so a nod moves nothing) when the head has gone beyond 10 cm or 10° from the pose the last layout was made for, and the panel goes there in 0.2 s. While the button is down or a card is dragged the tray stands still; if the locked head goes beyond twice the dead zone the press or the drag is let go first (the release after it deploys nothing) and the tray follows. While the head is not tracked the last layout stands; at the recovery nothing jumps and the battlefield is not placed again. The controller's turn moves nothing of the interface | EditMode `ArFollowerTests` (5); PlayMode `Follow_…` (3): a shake or a nod moves neither panel by a millimetre; a turn of 40° or a walk of 0.5 m moves both and only them; walking round the field keeps both before the eyes; the tray stands still under a press and a drag |
| **The pad's panel and the rift panel** (38 × 8.4 cm, leaning 40°) open in the tray's place — the tray steps aside while one is up — turned to the head's turn as it is then, never to the head of the placement; the cancel key or *收起* closes them and the tray is back | SIM VERIFIED — the whole battle (a pad's panel and the rift panel open where the tray was, the tray is back after); `Paused_…` (the cancel key closes the pad's panel); a render |
| **The pause menu** (28 × 11 cm, where the head is when the game is paused): *继续*; *重新开始*, which asks — the first click changes the button and nothing else, the second begins the battle again through the rules (the new battle is not paused; nothing of the old one is selected). The order panel of versions 6 and 7 is gone | SIM VERIFIED — the whole battle: deploy, pause, restart once (nothing), restart twice (a new battle) |
| **The cards of the upgrade and the result**: as the user approved them — where the head is when they open, there they stay; their text is cleared when the result comes | kept; SIM VERIFIED as before (the whole battle) |
| **One target a ray** (`ArBattleInterface.Step`, `SpatialBattlefieldView`): the controller's hover (this frame's ray) → the interface finds the button under the ray → the target is the button when one is under the ray and no pad or gate is nearer along it, else the pad or the gate → only the target acts (the button's press, the controller's click), and the ray ends on it; the view no longer makes the decision twice. A card is not dropped on a pad that stands behind a panel. While the upgrade, the result or the pause menu is up the battlefield gets nothing (`BattlefieldBlocked`: the controller is told so, and `Pick` refuses) | SIM VERIFIED — `Hit_APadAndAButtonOnOneRay_…` (the battlefield moved so that a pad and a button share one ray, each way round), `Paused_…`, the whole battle |
| **Cancel, loss, modal** (`DropPress`, `CancelCardDrag`): the cancel key lets go of a press too — the release after it is nobody's click; a pointer lost or a head untracked with the button down, a modal opening, the game pausing: the press and the drag are let go and the hologram hidden; the release after any of them orders nothing | SIM VERIFIED — `Cancel_…`, `Static_ALostPointer…`, `Interface_AClickPressesOnce…` |
| **Hidden panels**: `ArPanel`'s constructor now deactivates its canvas. Until today `Visible = false` in it returned early (the value was already false), so the four panels not shown yet — among them the cards, 54 × 22 cm — stayed active in the hierarchy at the origin where the head was at the start. Nothing hit them (`Hit` asks `_visible`) and from the origin they were edge-on; found by the test of the opening, not on a picture | SIM VERIFIED — `Layout_AtTheOpening_…`: only the HUD and the tray are up |
| **The words' facing**: `Facing` was first written with the canvas's +z towards the head: every panel showed its back and every word was mirrored — caught by the first render through the device's field of view; nothing else could see it | fixed; seen on the three renders |
| The tests of the battlefield fixed are the ones of AR03-H3, their strength unchanged (`Static_TheStationTurnsAndTheHeadMoves_TheBattlefieldDoesNot`, the contract test, the EditMode `SpatialBattlefieldTests`); the ones that held the tray fixed are replaced by the `Follow_` tests | — |
| PC regression of the branch: EditMode 161 of 161; PlayMode 17 of 17 (15 spatial and the 2 of the simulated boot; the screenshot test explicit and not counted); PC Player `Builds\PC\AR03H4` (`8c228f2fec37dd93bd9458c63cead2df56aaac17`); the scripted standard battle at the PC's pace: Victory, `loghash=aa7b506143cf` — the Q197 baseline, the rules unchanged | EDITOR VERIFIED (tests) and a Player run |
| Staged XR build from `8c228f2fec37dd93bd9458c63cead2df56aaac17`: `0.3.5-adaptive-hud`, versionCode 8, 87,075,171 bytes, sha256 `4b4ee5ba251be5e10f42661b3b97caa8d7beb32a4f9be15659b6dc7619d7b7c2`; the same package, libraries and debug certificate as v7; everything v7 kept | APK BUILT — `E:\Rokid2027\BeyondSight-XRBuild\8c228f2fec37\Builds\Android\device-test\BeyondSight.apk`, and a copy in the delivery folder; installed by `adb install -r` on the Station Pro (the first install time kept). **Its log on the device (12:57, the glasses not attached): RUNTIME VERIFIED** — the boot as in version 7 (`[CAMERA] mode=RokidDevice`, `[HOST] AR performance…`), no exception, `[AR] font BSGameSans made; glyphs so far 480` (from the interface's construction), `[AR] the game's own ray made (line + cursor, Universal Render Pipeline/Unlit) under AppRoot`, `[XR] controller: the SDK interactor ThreeDofRayInteractor active True, 3 renderers switched off`, `[XR] controller active | ray valid`, `[AR] pointer lost (head False, …)` — no glasses: the battlefield waits for the head, as it is made to, so `[AR] battlefield placed once` and `[AR] HUD at … and the tray's place at …` were not there to be read; no `GL_INVALID_OPERATION`. The runtime reports an eye buffer of 1920 × 1200 (16:10): by the 50° diagonal that is about 43° across and 27.8° up and down — the layout was made for the narrower 25.8°; neither is measured. **With the glasses on: NOT TESTED**. |

## AR03-H3 — the battlefield fixed and the game's own ray (2026-12-01, late night)

*History: AR03-H3 as it stood before the interface followed the head (2026-12-02). Its rows about the tray and the order panel fixed with the battlefield, the panels turned to the head of the placement and the log line `[AR] tray fixed at` are history — AR03-H4 above replaced them. The battlefield placed once and the game's own ray still stand, and the user has since accepted them on the device.*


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

1. **Version 8 is accepted as a whole, not item by item, and nothing was measured.** The user wore the glasses, played
   version 8 and was satisfied with the overall experience (2026-12-02); the form's items (group A) were not gone
   through one by one. Not measured on the device: the field of view of the glasses (the layout was made for 44°
   across and 25.8° up and down; the runtime reports an eye buffer of 1920 × 1200), the frame rate, heat, comfort,
   stereo correctness. Not done: the store release and its signing key.
2. **The official Emulator was not obtained** and the official rig's input modules throw on entering play
   mode in the Editor (matrix, section 10).
3. **The APK is signed with a debug certificate** (versions 3 to 8 with the same one, so `adb install -r` replaces
   one by the other). Whether the store takes it, and with what key a release is to be signed, is to be read in the
   console after login (the documents of this session could not reach it).

## Known limits

- **The battle by the scripted plan ends in a defeat by 断界将 when it is played by the test's pointer** (every build
  since AR03; and by the test's hands before). Whether a person playing at the device's pace, rebuilding guards during the Boss and
  choosing cards with more thought, wins is not known: it is the first thing for the device test.
- The PC game is unchanged in behaviour and in its manifest (no XR package; Input System 1.7.0 kept; the
  TextMeshPro package it already had is now used); its screen interface, its shadows and its post-processing are
  what they were.
- The interface is laid out by the device's field of view, taken as 44° across and 25.8° up and down (50° diagonal
  by the specification over 16:9): the HUD's angles, the tray's and every panel's are measured from the head against
  it in the tests, and the screenshots are rendered through it. The runtime of the Station reports an eye buffer of
  1920 × 1200 (16:10), by which the same diagonal would be 43° × 27.8°; what the glasses really show is not
  measured, and whether the sizes and the following are comfortable is for the device test. (Until AR03-H4 the
  layout was judged on the simulator's 90° — which is how the tray and the order panel came to stand before the
  field.) The ray of a Station starts under the view (the SDK's `ThreeDofRayPose`), where the simulator's starts at
  the eyes.
- The ray is the game's own since AR03-H3; the SDK interactor's visuals are switched off. Nothing is drawn in a
  batch run without a graphics device (a line renderer drawn by the null device crashes Unity): there the end of the
  ray is computed, not drawn, and the test says so.
- The SDK's 3DoF module puts its own ray to sleep after about ten seconds without a move; the pose is read all the
  same, so the game's ray does not sleep.
- The battlefield's place is made from the Rokid Max Pro's field of view as 44° across (50° diagonal by the
  specification): whether the battlefield stands well for the user's eyes is for the device test (the user has
  accepted it as it is).
- The HUD is read with the head upright and the tray with the head tipped about ten degrees down: in a field of view
  this narrow the two are not in view together. When the player's eyes are within half a metre of the field's near
  edge, or over it, the tray floats 0.85 m before the eyes and may stand over the field.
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

AR04, by `Docs/NEXT_PHASE_AR04.md` — requirements only, nothing started: health and battle information on the AR
battlefield (P0) and the six rift gates as the core strategic mechanism (P0), each beginning with a review of
what the rules already do; taking over a guard (P1) and balance with attack presentation (P1) after them.

