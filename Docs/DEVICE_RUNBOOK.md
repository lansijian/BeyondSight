# Device runbook

How the game is simulated on the PC, built for Android (the PC game and the Rokid XR build), put on Rokid
AR Studio and checked there. Each section says how far it has been executed (AR03, 2026-12-01). Status
words: `Docs/AR_STATUS.md`.

## 1. Simulation on the PC — SIM VERIFIED

No device and no SDK is needed; the PC game has no Rokid package.

**The spatial simulator.** In the Editor (Unity 2022.3.62f3c1, project folder `UnityProject`) open
`Assets/_Game/Scenes/XRSimulation.unity` and press **Play**. The scene's one object starts
`SpatialSimulator` (Editor and development builds only): a head camera and the mouse as THE pointer — the
Station Pro's controller on a device — that write the same `ISpatialInputSource` the Rokid source writes.
The game is then started the way the Rokid boot starts it — the camera under `LaunchContext.RigPlacement`,
the battlefield placed by `SpatialBattlefieldController` — so the simulator drives the one production
path. There are no hands in the simulator since AR03-H2 (2026-12-01), and since AR03-H3 the battlefield is
placed once, by itself, when the head's tracking has been steady for 0.4 s — there is nothing to confirm and no
order that moves it. The overlay at the top left says what the controller and the ray see
(`Placed | scale … | anchor … | pointer tracked ray held | hover … | ray -> button start 1.02 m | tray before the eyes`).

| Input | What it does |
|---|---|
| mouse | the ray: where it points |
| **left mouse button** | the primary button: press, hold, release — a click on a button or a pad; pressed on a guard card and carried off, a drag of the card |
| **right mouse button** (a click) or **Esc** | cancel: lets go one thing at a time |
| hold the **right mouse button** and move | look around |
| **W A S D** or arrows, **Q** / **E** | move the head; down / up |
| **F5** | the pointer lost; **F7** or **F9**: all lost (head too); **F8** or **F10**: back |

What is visible (AR03-H4, 2026-12-02): a marker on every pad and rift gate (gold under the ray, orange when
picked), the game's own ray (a cyan line with a cursor at its end), and — the battle's interface in the room —
the **HUD**, 36 × 6.2 cm a metre before the eyes and 10 cm above them (the wave and the phase, the core's life
with its bar, the crystals, the rift energy; the Boss's life while it is on the field; no button, it takes no
ray); the **tray**, 38 × 6.9 cm, on the plane of the battlefield before its near edge along the line before the
eyes (the three guard cards with their price and what they do; *开始潮汐* / *开始决战* and *暂停*; a line that
says what to do next). Both are laid out from the head's position and turn, again when the head has moved more
than 10 cm or turned more than 10°, and go there in about 0.2 s; they stand still while a button is down or a
card is dragged. The **panel of a pad** that was picked and the **rift panel** open where the tray was (the tray
steps aside while one is up). The **pause menu** (*继续*, *重新开始* — asked twice) and the **cards of the
upgrade** and the **result** open where the head is at that moment and stay there. On a spatial launch the PC
sky, the clouds and the far mountains are hidden; in the simulator a plain grey stands for the room.

The simulator's field of view is far wider than the device's (the Rokid Max Pro's is taken as 44° across and
25.8° up and down: `SpatialConfig`). What the device shows of the HUD and the tray is therefore judged by
angles — the tests measure every panel's bearing and elevation from the head against that field of view — and by
`SpatialScreenshotTests`, which renders through it.

What starts: the battlefield comes up at 0.9 m wide on a plane 35 cm below the eyes, placed once as far as makes
its width fill no more than 85 % of the device's horizontal field of view at the nearest edge of its ground
(1.74 m before the eyes in the simulator), `+z` away from where the head looks. The mouse is used the way a mouse
is: a button under the ray lights up; pressed on it and released on it, it is pressed once — one press, one
order; a guard card pressed and carried off is dragged, and the release on a pad deploys it there (the rules
refuse an illegal place; nothing is spent); the cancel key lets go one thing at a time. A ray has one target: a
button when one is under it and no pad or gate is nearer along it, else the pad or the gate — so a panel never
clicks through a pad before it, a pad never clicks through a panel before it, and a card is not dropped on a pad
behind a panel. While the upgrade, the result or the pause menu is up, the battlefield gets nothing.

A whole battle by the pointer, two ways to set a guard: click a card (it turns jade: chosen), click an empty pad
— that one click sets the guard there, and the card stays chosen for the next pad (click it again to let the
choice go); or pick a pad, and in its panel click a guard's name; or press a card, carry the ray to a pad, let
go. Then *开始潮汐* on the tray; when a wave runs, pick a gate and click *开启* in the rift panel (the row the
game's own scripted player would open is marked ★); after the wave, click a card; and so on through the fourth
wave and 断界将 to the result and *再玩一次*. Every order goes through the rules (`BattleController.Spatial`,
then `Send`). The look of the panels was judged on real renders (`SpatialScreenshotTests`): a canvas shows its
face towards −z, a Filled image with an amount of 0 drew its whole rectangle, a panel before the battlefield's
near edge was hidden by the island's front, and with version 7 the tray and the order panel stood before the
field in the device's narrow field of view (the user's report of 2026-12-02).

What the simulation does **not** exercise: a real room, a real controller, the device's own field of view and
picture. Those are the device's.

Automated: PlayMode tests `XRSimulationPlayModeTests` (2) and `SpatialPlayModeTests` (15): the scene starts the
game on a head; the contract of spaces on the real objects (markers on pads and gates at four places and
scales, the ray hits what the eye sees, the head's pose does not change with the place, the panels keep a real
size); **the battlefield is placed once and nothing moves it** (the Station swept with the button down and up,
the head walked and turned); at the opening only the HUD and the tray are up and no line from the eyes to a
piece of the field's ground passes through either, both inside the device's field of view; the player walks
round the field and both come before the eyes, hiding nothing of it; the controller turns and nothing of the
interface moves; a shake or a nod moves nothing, a clear turn or walk moves only the HUD and the tray; the tray
stands still under a press and a drag and lets the operation go when the head goes far (the release after it
deploys nothing); the ray ends where the hits are; a click presses once; a pad and a button on one ray — only
the nearer is the target, and nothing is dropped through a panel; the cancel key, a lost pointer and lost head
tracking order nothing; the Chinese of the panels can be drawn; **a whole battle played by one pointer through
the fourth wave and 断界将 to the result, 再玩一次 and 重新开始 from the pause menu (asked twice)** — it asserts
that the preparation before the Boss and the Boss itself were reached, that the HUD was the battle's at every
step, and logs the outcome. The follower itself is in the EditMode tests (`ArFollowerTests`); the controller's
own behaviour in `SpatialBattlefieldTests`. Screenshots on demand: `SpatialScreenshotTests` (explicit; it needs
a graphics device, so it is run without `-nographics`, and it does nothing without one).

**The pointer simulation of AR01** (the battle on a simulated pointer and buttons, F9/F10 for the hands)
is kept for its PlayMode test and is started by `BootEntry.StartGame()` with the XRSimulation mode when
no spatial source is bound; in a Player with `-bsLaunch xrsim`.

```
D:\Unity\Editor\Unity.exe -batchmode -nographics -projectPath UnityProject -runTests -testPlatform PlayMode -testResults Evidence\playmode.xml -logFile Evidence\unity_playmode.log
```

(`Tools\unity_tests.ps1 -Platform PlayMode -Tag <name>`; `-Filter <name>` runs one fixture or test.)

## 2. Android toolchain

| Part | On the development machine | How to see it in the Editor |
|---|---|---|
| Editor | Unity 2022.3.62f3c1, Android Build Support module | Hub → Installs |
| JDK | 11, external: `D:\Unity\tools\jdk-11` | Edit → Preferences → External Tools → JDK |
| Android SDK | `D:\Android\Sdk` (build-tools 34.0.0 / 36.1.0 / 37.0.0, platforms android-34 / 36 / 36.1) | same, Android SDK |
| NDK | 23.1.7779620 (r23b) | same, NDK |
| adb | `D:\Android\Sdk\platform-tools\adb.exe` (not on `PATH`) | — |

Rokid UXR 3.0.3 asks for: Minimum API Level 28, ARM64 only, IL2CPP, OpenGL ES 3; the adapter sets them.
Unity's Android tools refuse a project path with characters outside ASCII, and one build was lost to a
cleanup of the system's temporary folder: the staged build below has an ASCII path and a `TEMP`/`TMP` of
its own (`E:\Rokid2027\BeyondSight-BuildTemp`).

## 3. Building an APK

### 3.1 The Rokid XR build of the game — the staged workspace

The XR build is made from a commit, never from a working tree, and never by keeping a second copy of the
game. `Tools\xr\prepare_xr_stage.ps1` exports the commit (plain `git archive`: no history, no Library, no
evidence) into `E:\Rokid2027\BeyondSight-XRBuild\<first 12 of the sha>` and writes the XR manifest over the
game's: the Rokid registry (`https://npm.rokid.com/`, scope `com.rokid`), `com.rokid.xr.unity` 3.0.3,
Input System 1.8.1, the two modules the SDK needs and does not declare, and the adapter
`com.beyondsight.rokidxr` from the same commit (`file:../../XRSdk/com.beyondsight.rokidxr`). The PC
game's own manifest is not touched and keeps Input System 1.7.0 and no XR package.

```
cd E:\Rokid2027\界隙\BeyondSight-Development
powershell -NoProfile -ExecutionPolicy Bypass -File Tools\xr\prepare_xr_stage.ps1 -SourceRepo . -Commit <sha>
powershell -NoProfile -ExecutionPolicy Bypass -File Tools\xr\build_rokid.ps1 -Stage E:\Rokid2027\BeyondSight-XRBuild\<sha12> [-Name rokid] [-Dev]
```

`build_rokid.ps1` takes the Unity lock, runs `BeyondSight.XR.Editor.XRStageSetup.Prepare` (the Android
settings, the OpenXR loader for Android with Rokid's five features and Unity's Hand Tracking — the steps
that worked in the probe of AR01 — and the XR launch scene `XRLaunch.unity`, which holds one object), then
`XRStageSetup.BuildApk`. It accepts the result only on evidence: the APK and its `BUILD_INFO.txt` written
by that run, no compile error, no shader error, no failed build in the logs, the package read from the
APK (`com.beyondsight.game`), the XR native libraries and the game's data in it. Output:
`<stage>\Builds\Android\<name>\BeyondSight.apk`.

Measured on the development machine (2026-11-30, commit `6f2686ecdb41…`): a new stage opens and imports the
game in about 2½ minutes, `prepare` took 3 min 39 s and the build 7 min 46 s; the APK is 85.9 MB with
0 build errors. The device-test candidate of 2026-12-01 (`0.3.0-device-test`, versionCode 2, with the
interface of AR03) is built the same way with `-Name device-test`; its numbers are in `AR_STATUS.md`. What cost runs on the way, for the next script: `tar` on this machine is GNU tar, which
reads `E:` in an archive name as a remote host (the script gives it relative paths); a PowerShell string
that opens with `'` and closes with `"` keeps a whole script from parsing — parse a script with
`[System.Management.Automation.Language.Parser]::ParseFile` before a long run; and code that is not in the
PC project is compiled for the first time in the stage, where the Android player compile is a second
gate after the Editor's.

The first APK with the game in it: `E:\Rokid2027\BeyondSight-XRBuild\6f2686ecdb41\Builds\Android\rokid\BeyondSight.apk`
(sha256 `ae1dc23dcc3f5df53d9b990e5546eb0ba65ab8b0000dc8ecdc767dcd636e50e4`), never installed anywhere.

What the XR launch does (`XRSdk/com.beyondsight.rokidxr/Runtime/BeyondSightXrBoot.cs`): AppRoot →
SpatialAnchorRoot → XrRigPlacement → the official `RKCameraRig` (its camera is the only camera and its
listener the only one); the SDK's gesture module; `RokidSpatialInputSource`; `XRSessionController`
(observing when XR Plug-in Management starts the loader itself, as it is set to here); then
`BootEntry.StartGame()`. The game makes no camera of its own, no tactical camera, and in AR shows no
skybox, no fog and no far mountains with the cloud sea: the room is the background, the floating
battlefield stays. When the XR runtime fails, a text in front of the camera says `XR FAILED` and the log
has `[XR] FAILED: …`; there is no fallback to the desktop.

The stage is a build artefact: not committed, nothing in it edited by hand, made again for each commit.

### 3.2 The PC game as a plain Android app

`Tools\android_build.ps1 -Build <name>` (entry `BootBuild.BuildAndroid`) still builds the PC battle as an
Android app. Since AR02 an Android build without `-bsLaunch desktop` is a RokidDevice launch, and that
needs the rig the XR build brings: a plain Android build of the PC game has no camera to show anything.
NOT TESTED in AR02.

### 3.3 The isolated probe of AR01

`E:\Rokid2027\BeyondSight-XRProbe` (the SDK alone, its samples, a minimal scene and its APK) is kept as
it was; its script is `Tools/xrprobe/XRProbeSetup.cs`.

## 4. Installing on the device

```
powershell -NoProfile -ExecutionPolicy Bypass -File Tools\xr\install_rokid.ps1 -Action check
powershell -NoProfile -ExecutionPolicy Bypass -File Tools\xr\install_rokid.ps1 -Action info
powershell -NoProfile -ExecutionPolicy Bypass -File Tools\xr\install_rokid.ps1 -Action install -Apk <apk> [-Serial <serial>]
powershell -NoProfile -ExecutionPolicy Bypass -File Tools\xr\install_rokid.ps1 -Action launch  [-Serial <serial>]
powershell -NoProfile -ExecutionPolicy Bypass -File Tools\xr\install_rokid.ps1 -Action logcat  [-Serial <serial>] [-LogcatLines 500]
```

`check` lists the devices (`adb devices -l`) and reads model, Android release, SDK, ABI and firmware of the
one it will use; `install` does `adb -s <serial> install -r` and reads the version back; `launch` resolves
the launcher activity from the device (`cmd package resolve-activity`) and starts it; `logcat` writes the whole
buffers of the game's process when it runs (else the last lines of every process) and prints the lines that begin
with `[XR]`, `[HOST]`, `[CAMERA]`, `[SPATIAL]`, `[WORLD]`.
One device at a time: with several attached and no `-Serial` it refuses; with none it says NOT TESTED once
and exits — it never waits or scans again.

### 4.1 What the Station Pro taught on 2026-12-01 (the first device session)

- **What the user saw with version 6 (2026-12-01, glasses on): the interface swung with the Station, no ray, nothing
  to click.** The log alone had said "controller active, ray valid": a valid pose is not a visible ray, and a
  battlefield that follows the ray until confirmed never stops moving. Since AR03-H3 the game logs its state changes
  as `[AR] …` lines (placed once; since AR03-H4 `HUD at … and the tray's place at …`, laid out from the head; pointer
  lost; primary down on; click; drag begins / released / cancelled); a click that reached a button is an `[AR] click`
  line, nothing less.
- **Read the log once, as a whole.** `adb -s <serial> logcat -d -b main -b system -b crash -v threadtime --pid=<pid>`
  gives everything the game's process has logged since it started (the `main` ring buffer is 2 MiB; it held four
  minutes while the game ran). `-Action logcat` does this now. A **stream** (`adb logcat` without `-d`, a
  host-side redirect or a device-side `-f` file alike) stopped by itself about 15 s after the game began to
  render — twice. A line limit (`-t 500`) covers under two seconds: with no glasses on, the runtime logs
  several `oxr_getHeadPose` errors a frame.
- **Never a pipe around a bare `adb` that may start the server.** `install_rokid.ps1` starts it detached first
  (`Start-Process adb start-server -WindowStyle Hidden -Wait`). An `adb install` hung once for five minutes while
  the host's adb server was being restarted by another client; a bounded retry installed in three seconds.
- **The first thing to look for is the game's own lines**: `[HOST]`, `[WORLD]`, `[CAMERA] mode=RokidDevice`, `[AR] font
  BSGameSans made`, `[XR] started: …`. When they are missing and the XR session is `FOCUSED`, the game did not boot;
  the exception is in the same buffer, usually a few lines above. `extract*.py` in the delivery folder's
  `05_device_logs\H1\` print bounded digests instead of the whole buffer.
- **Without the glasses attached** the runtime says `getAttachedGlassInfo: return when count = 0` and
  `未成功获取眼镜sn`, every head pose fails with `-101`, and the SDK logs `HandTracking: 功能不支持, 眼镜设备模型:` with an
  empty model. That is the state of the room, not a verdict on the game: nothing of tracking can be judged until the
  glasses are on.
- **The SDK's define** `USE_ROKID_OPENXR` is set by `XRStageSetup.Configure` for Android. Without it every native call
  of the SDK looks for `GfxPluginRokidXRLoader` and throws — about four thousand log lines a second (AR_STATUS, the
  device session).
- **The Station Pro's controller** (AR03-H2) is read through the SDK's own 3DoF module, `ThreeDofEventInput`
  (`RokidSpatialInputSource.cs`): `GetRayPose().RayPose` is the ray (the SDK interactor's own line and cursor are
  switched off since AR03-H3 — the user never saw them on the device; the game draws its own ray from the pose),
  its `ThreeDofSelector` the confirm key, `RKNativeInput` the back key and the directions. The module is started in
  `BeyondSightXrBoot.Start`, after a bare `EventSystem` (the SDK's `ActiveModule` writes `EventSystem.current`).
  The keys a Station reports are read, not guessed: `adb -s <serial> shell getevent -l /dev/input/event2` while the
  user presses (on 2026-12-01: the confirm key `KEY_SELECT`, the back key `KEY_BACK`, the directions `KEY_UP` /
  `KEY_DOWN`), and in the app the `[CTRL] key …` lines of the first 90 s (`WatchKeys`). A long `adb shell getevent`
  capture dies with exit 255 after some minutes: read what it wrote.
- **What the user saw with version 7 (2026-12-02, glasses on) and what it taught**: the battlefield, the ray and the
  basic interaction were accepted; a large panel stood before the view at the opening, the cards and the start button
  stayed where they had been put, the wave and the core's life were hard to see. The simulator's wide field of view
  had hidden all three: the tray and the order panel, fixed at the field's near edge and turned to the head of the
  placement, stood before the field in the device's narrow view. Since AR03-H4 the tests measure every panel's
  angles from the head against the device's field of view and the screenshots are rendered through it
  (`SpatialScreenshotTests`), and the interface follows the head. The runtime of the Station reports an eye buffer of
  1920 × 1200 per eye; the glasses' real field of view is still not measured.

## 5. Device preparation — NOT TESTED

Developer options and USB debugging on Station Pro; Max Pro connected to Station Pro; the ADB authorisation
dialogue accepted on the device; the model, system version and ABI read with `-Action check`; the Rokid
firmware compared with the SDK's compatibility list; first the probe's APK, then the game's.

## 6. Acceptance list on the device

*The table below is the list of AR02 (the hands); its rows about hands, pinch and two-hand gestures are history*
*(there are no hands in the game since AR03-H2). The current acceptance list is the delivery folder's*
*`04_测试说明\真机测试反馈表.md` (version 8: group A, thirteen items of this phase, and group B); what each*
*rests on is in `Docs/AR_STATUS.md`. A Station Pro has been connected since 2026-12-01 (four sessions; the*
*device's own rows there).* What the old rows rest on in the meantime:

| # | Item | On the device | On the PC |
|---|---|---|---|
| 1 | The APK installs and starts | NOT TESTED | APK BUILT: 85.9 MB, commit `6f2686ecdb41…`, 2026-11-30 (see `AR_STATUS.md`) |
| 2 | Real 6DoF head tracking | NOT TESTED | the head is a made-up pose |
| 3 | Left and right eye shown correctly | NOT TESTED | — |
| 4 | The battlefield is placed and can be re-placed | NOT TESTED | SIM VERIFIED (also through the panels) |
| 5 | Hand tracking | NOT TESTED | — |
| 6 | Pinch confirms | NOT TESTED | SIM VERIFIED (held 0.15 s on a button, a pad or a gate) |
| 7 | Two hands translate, rotate, scale | NOT TESTED | SIM VERIFIED |
| 8 | Guards and rifts picked by ray | NOT TESTED | SIM VERIFIED (pads and gates picked through the ray in a whole battle) |
| 9 | Upgrade chosen | NOT TESTED | SIM VERIFIED (a card held by the hand's ray) |
| 10 | A guard taken over | NOT TESTED | not made: the rules have no command for it (AR04) |
| 11 | Tracking lost and back | NOT TESTED | SIM VERIFIED (a hand, the head; no jump on return; a lost gesture blocks one hand for 0.4 s at most) |
| 12 | Pause, background, resume | NOT TESTED | pause and resume SIM VERIFIED through the console; the XR session states never ran |
| 13 | Four waves and the Boss to the end | NOT TESTED | SIM VERIFIED: a whole battle by hands alone in the simulator |
| 14 | Audio and where it comes from | NOT TESTED | — |
| 15 | Frame rate and heat over time | NOT TESTED | AR05 |
| 16 | Interface readable and comfortable | NOT TESTED | the panels are drawn in the simulator; their size and place on a device are not judged |

A row becomes DEVICE VERIFIED only by a run on the real device, with the device's serial, its firmware
and the APK's version written down.

## 7. Android permissions

The SDK's archives bring `CAMERA`, `RECORD_AUDIO`, `READ_EXTERNAL_STORAGE`, `WRITE_EXTERNAL_STORAGE`,
`VIBRATE` and `WRITE_SETTINGS` into the merged manifest (read from the probe's APK in AR01). None was
removed in AR02: which of them the SDK needs to work is not known without a device, and the game itself
records nothing — no camera picture, no hand image, no room data leaves the device. Deciding what may go
is a device test (AR06).

## 8. Release

- Store: `https://open.rokid.com/` — AR Studio Store → 空间应用 → Rokid Max Pro (to confirm in the
  console). NOT VERIFIED.
- Contest: `https://spatialjoy.rokid.com/2026` — the AR game track's format to be read from the page.
  NOT VERIFIED. Android games are not submitted through the AIUI platform.
- Publishing, submitting, paid apps and agreements are decided by the user.
