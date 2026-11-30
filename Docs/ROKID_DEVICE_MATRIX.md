# Rokid device matrix

What is known about Rokid AR Studio and its SDK, and how each item is known. Status vocabulary is the one of
`Docs/AR_STATUS.md`. Written on 2026-11-30 in AR01.

Target: **Rokid AR Studio** — Rokid Max Pro (the glasses) with Rokid Station Pro (the compute unit). Not AR
Lite, not Rokid Glasses, not a phone with the CXR SDK.

## 1. SDK identity

| Item | Value | Status |
|---|---|---|
| SDK | Rokid UXR SDK 3.0, `com.rokid.xr.unity` **3.0.3** | STATIC VERIFIED |
| OpenXR plugin | Rokid OpenXR Plugin, `com.rokid.openxr` **3.0.3** | STATIC VERIFIED |
| Where it comes from | npm registry `https://npm.rokid.com/`, scope `com.rokid` (Unity scoped registry) | STATIC VERIFIED |
| `com.rokid.xr.unity-3.0.3.tgz` | 23,671,989 bytes; sha1 `9c0b7bdd7a121cef6b8a0022b5ea385ca10d0773`; sha512 `O0VhTY+1M9l90IT2uITvg/MWshtfijBcJDs8i7+sQtNV2nUTIH5IaEtyDbRwXwRSgJjMdO815gPCaApmnPNAqw==` | download matched the registry's shasum |
| `com.rokid.openxr-3.0.3.tgz` | 28,582,981 bytes; sha1 `a5f3aa0daa9102601dbfbae5250c58881fd03ce4`; sha512 `2wzoKSXLWVkainRL+pr5MLRd66RyopMnExyTCrBZYQx51NbpKETlVQ2wHbI1sapNWGMSxCPoJavm9wOFB1VuTg==` | download matched the registry's shasum |
| Published | `com.rokid.openxr` 3.0.3 on 2025-01-24, `com.rokid.xr.unity` 3.0.3 on 2025-02-06 | from the registry metadata |
| Why 3.0.3 and not the latest | The registry's `latest` is 4.0.2, whose own description reads: "Provides UXR SDK only for Rokid Station 3. If using Rokid AR Studio or Rokid AR Lite, please use the version 3.0.3." | STATIC VERIFIED |
| Unity minimum | `com.rokid.xr.unity`: `unity: 2021.3`; `com.rokid.openxr`: `unity: 2022.3`. The SDK's environment fixer asks for 2020.3.26 or later. The project is on 2022.3.62f3c1 and was not upgraded. | STATIC VERIFIED |
| Not mixed with | UXR 2.0 (2.x lines) was not installed. The package's description asks to remove UXR 2.0 completely before upgrading. | STATIC VERIFIED |
| Redistribution | The SDK is not in this repository. It is fetched from Rokid's registry when a project asks for it. | — |

## 2. What installing it brings

Resolved in the isolated probe project by Unity's package manager on 2026-11-30 (STATIC VERIFIED):

| Package | Version | Declared by |
|---|---|---|
| `com.unity.xr.management` | 4.4.1 | `com.rokid.openxr` |
| `com.unity.xr.openxr` | 1.14.3 | resolved from `com.unity.xr.openxr >= 1.13.2` |
| `com.unity.xr.arfoundation` | 5.2.0 | resolved from `>= 5.1.3` |
| `com.unity.xr.hands` | 1.5.0 | `com.rokid.openxr` |
| `com.unity.xr.interaction.toolkit` | 3.0.5 | `com.rokid.openxr` |
| `com.unity.inputsystem` | 1.8.1 | `com.rokid.openxr` (the game had 1.7.0) |
| `com.unity.xr.legacyinputhelpers` | 2.1.12 | `com.rokid.xr.unity` |
| `com.unity.xr.core-utils` | 2.5.2 | resolved |
| `com.unity.nuget.newtonsoft-json` | 3.0.1 | `com.rokid.xr.unity` |

Two modules the SDK uses but does not declare; without them it does not compile (found in the probe, 57 and
6 compile errors): `com.unity.modules.androidjni` and `com.unity.modules.unitywebrequesttexture`.

Assemblies of the SDK:

| Assembly | Platforms | Holds |
|---|---|---|
| `Rokid.Unity.XR` | any | `Rokid.UXR.*`: interaction (gesture, ray, grab, interactors), modules (camera rig, station input, planes), native calls, UI parts |
| `Rokid.Unity.XR.Editor` | Editor | sample import, hand mesh tools |
| `Rokid.Openxr` | Android, Editor | the OpenXR features and subsystems |
| `Rokid.Openxr.Editor` | Editor | `UXREnvFix` (menu `Rokid/Env/Project Environment Fix`), `XRIActionsFix`, the `USE_ROKID_OPENXR` define |

**The SDK starts by itself.** `Rokid.UXR.Config.UXRSDK.Load()` carries `[RuntimeInitializeOnLoadMethod]` and
`Rokid.Unity.XR` is built for every platform: in any Player that contains the package it runs at launch and
calls Android-native code (`NativeAPI.SetPersistValue`, the global FPS module, the pose listener), and
`StationProDevice.Initialize` registers an Input System layout. This is why the package is not in the PC
game's manifest: the PC game must run where no XR runtime exists. The adapter lives in `XRSdk/` (section 6).

Android archives inside the packages: `openxr_loader.aar` (`jni/arm64-v8a` only), `textureloader.aar`,
`UxrAppTag.aar`. In the minimal APK built from the probe (section 2a) the merged manifest asks for
`INTERNET`, `READ_EXTERNAL_STORAGE`, `WRITE_EXTERNAL_STORAGE`, `CAMERA`, `RECORD_AUDIO`, `VIBRATE` and
`WRITE_SETTINGS`; the native libraries are `libopenxr_loader.so`, `librokid_openxr_api.so`,
`libUnityOpenXR.so`, `libUnityOpenXRHands.so`, `libyuv.so` beside Unity's own. (`UxrAppTag.aar`'s
`meta-data` was not read.)

### 2a. The probe project's results (2026-11-30)

| Step | Result | Status |
|---|---|---|
| Packages resolved from `https://npm.rokid.com/` | 86 seconds; the table above is what was resolved | STATIC VERIFIED |
| Compiled with the samples (`UXRSamples~`, 295 files) and the adapter | 0 errors once the two undeclared modules were added | STATIC VERIFIED |
| Android player settings, URP 14.0.12 asset, XR settings, OpenXR loader for Android, feature sets | done by `Tools/xrprobe/XRProbeSetup.cs` (what the Plug-in Management window does, by script) | STATIC VERIFIED |
| Minimal scene `XRMin.unity`: the official `RKCameraRig` prefab, a ground plane, a cube | made and saved | EDITOR VERIFIED (the object is made; it did not come to life: see below) |
| Minimal XR APK | `beyondsight-xr-probe.apk`, 37,908,071 bytes, sha256 `d0adb159dca35166ce0696913f8ffd13855a95868950ed5eb11a01eca1daa105`; package `com.beyondsight.xrprobe` 0.1.0 (1); minSdk 28, targetSdk 36; `arm64-v8a` only; launcher `com.unity3d.player.UnityPlayerActivity`; 8 minutes | APK BUILT |
| The official rig in play mode in the Editor, no device | entering play mode with the rig throws `NullReferenceException` in `Rokid.UXR.Interaction.PointableCanvasModule.OnEnable` (`Runtime/Scripts/Input/Interaction/CanvasModule/PointableCanvasModule.cs:251`): the rig's input modules expect what a device, or the Emulator, provides | BLOCKED |
| The APK on a device | no device | NOT TESTED |

Two things the builds taught, both measured: Unity's Android tools stop at a project path with
non-ASCII characters; and one build died in the Burst compiler with "access denied" on a temporary file
while the system's temporary folder was being cleaned — the next build, given a temporary folder of its
own, passed.

## 3. OpenXR features for the Android target

Read from the OpenXR settings of the probe project after they were made (STATIC VERIFIED):

| Class | Name in XR Plug-in Management | Id | In the game |
|---|---|---|---|
| `RokidFeature` | Rokid Openxr Support | `com.rokid.openxr.feature` | enable |
| `RokidARFoundationFeature` | Rokid ARFoundation Support | not read in this session | enable |
| `RokidHandTrackingAim` | Rokid Hand Tracking Aim | `com.unity.openxr.feature.input.RokidHandTrackingAim` | enable |
| `RokidHandTrackingProfile` | Rokid HandTracking Profile | `com.unity.openxr.feature.input.rokidhandtrackingprofile` | enable |
| `RokidControllerProfile` | Rokid Controller Profile | `com.unity.openxr.feature.input.rokidcontrollerprofile` | enable (Station Pro controller) |
| `HandTracking` (Unity) | Hand Tracking Subsystem | — | enable: the aim feature reads `XRHandSubsystem` |

The others listed for Android (Oculus Quest, Meta Quest, Mock Runtime, Conformance Automation, Microsoft
hand interaction, eye gaze, …) stay off: they are other devices' features.

Interaction profiles the Rokid plugin declares: `/interaction_profiles/rokid/hand_interaction` and
`/interaction_profiles/rokid/gamepad_controller`; extension `XR_EXT_hand_interaction`.

## 4. Android build requirements

From the SDK's own fixer `com.rokid.openxr/Editor/UXREnvFix.cs` 3.0.3 (STATIC VERIFIED):

| Setting | Value | Enforced by the fixer as |
|---|---|---|
| Build target | Android | Error |
| Unity | 2020.3.26 or later | Error |
| Minimum API level | 28 (Android 9) | Error |
| Target architectures | ARM64 only | Error |
| Default orientation | Portrait | Warning |
| Optimized frame pacing | off | Warning |
| Scripting backend | IL2CPP | fixer has it; its check is commented out |
| Graphics API | OpenGL ES 3 only (no Vulkan) | fixer has it; its check is commented out |
| Internet permission | forced | fixer sets it; check commented out |
| Colour space | the fixer would set Gamma; **its check is commented out**, so a Linear project is not blocked | — |

Unity's Android tools refuse a project path with characters outside ASCII — measured in AR01: the build
stopped with `UnityException: Invalid project path … contains non-ASCII characters`. An APK has to be built
from a path with ASCII characters only.

Toolchain of the development machine (STATIC VERIFIED by reading the editor's saved settings):

| Part | Where |
|---|---|
| Editor | Unity 2022.3.62f3c1 (China edition), Android Build Support installed |
| JDK | 11 (`OpenJDK 11.0.33`), set in the editor as an external JDK |
| Android SDK | build-tools 34.0.0 / 36.1.0 / 37.0.0, platforms android-34 / 36 / 36.1 |
| NDK | 23.1.7779620 (r23b), the one Unity 2022.3 wants |
| adb | in the SDK's `platform-tools` (not on `PATH`) |

## 5. Interfaces, as they are in the 3.0.3 source

Every row was read in the package's own C# source. "Sample" is a scene of `UXRSamples~` that shows the use.

### Head and tracking

| What | Namespace · type · member | File | Status |
|---|---|---|---|
| Head pose | `Rokid.UXR.Native.NativeInterface.GetHeadPose(out long timeStamp)` → `Pose` | `Runtime/Scripts/NativeInterface/NativeInterface_SlamAndRender.cs` | STATIC VERIFIED |
| Head pose of a past frame | `NativeInterface.GetHistoryHeadPose(long timestamp)` → `Pose` | same | STATIC VERIFIED |
| Tracking state | `NativeInterface.GetHeadTrackingStatus()` → `HeadTrackingStatus { Unknown, UnInit, Detecting, Tracking, Track_Limited, Tracking_Bad, Tracking_Paused, Tracking_Stopped, Tracking_Error }` | same | STATIC VERIFIED |
| Tracking quality | `NativeInterface.GetSLAMQuality(out SlamTrackingStatus, out SlamImageQuality, out SlamKineticQuality)` | same | STATIC VERIFIED |
| Recentre | `NativeInterface.Recenter()`, `ResetSlam()`, `ResetHead3DofCenter()` | same | STATIC VERIFIED |
| Tracking mode | `Rokid.UXR.Module.RKCameraRig.headTrackingType` (`HeadTrackingType { RotationAndPosition, RotationOnly, PositionOnly, ZeroDof, ZeroDofEiv }`), `autoRecenterSpace`, `mixThreeDof`, `rotationLock` | `Runtime/Scripts/Module/CameraRig/RKCameraRig.cs` | STATIC VERIFIED |
| The rig | Prefab `RKCameraRig` (`Runtime/Resources/Prefabs/BaseSetting/RKCameraRig.prefab`), with `RKTracePoseListener` and `RokidTrackedPoseDriver` | — | instantiated in the probe's minimal scene (EDITOR VERIFIED: the object is made); in play mode without a device its input modules throw (section 2a) |
| Sample | `uxr001-HeadTracking` | `UXRSamples~/Scenes` | NOT TESTED |

### Hands, joints, gestures, pinch

| What | Namespace · type · member | File | Status |
|---|---|---|---|
| Which hand | `Rokid.UXR.Interaction.HandType { None = 0, LeftHand = 2, RightHand = 1 }` | `Runtime/Scripts/Input/EventInput/GesEventInput/GesEventInput.cs` | STATIC VERIFIED |
| Joints | `SkeletonIndexFlag`, 26 joints: `WRIST = 0 … THUMB_TIP = 4, INDEX_FINGER_MCP = 5, INDEX_FINGER_PIP = 6, INDEX_FINGER_DIP = 7, INDEX_FINGER_TIP = 8 … PALM = 21, METACARPAL_* = 22–25` | same | STATIC VERIFIED |
| Joint data of a frame | `GestureBean.skeletons` (`Vector3[]`), `skeletonsRot` (`Quaternion[]`), `position`, `rotation`, `pinchDistance`, `gesture_type`, `hand_type`, `hand_orientation` | `Runtime/Scripts/Input/Gesture/GestureBean.cs` | STATIC VERIFIED; **the space of `position` and `skeletons` is not written in the source — to be measured on the device** |
| Gesture kinds | `GestureType { None = -1, Grip = 1, Palm = 2, Pinch = 3, OpenPinch = 4 }` | `GesEventInput.cs` | STATIC VERIFIED |
| Events | `GesEventInput.OnProcessGesData` (`Action<HandType, GestureBean>`), `OnGesClick(HandType)`, `OnHandPress(HandType)`, `OnHandRelease(HandType)`, `OnTrackedSuccess(HandType)`, `OnTrackedFailed(HandType)`, `OnHandLostInCameraSpace(HandType)`, `OnHandSleep(HandType, bool)`, `OnHandRayActive(HandType)`, `OnHandOrientationUpdate(HandType, HandOrientation)` | same | STATIC VERIFIED (compiled against in `XRSdk/`); never fired: no device |
| Gesture of a hand | `Gesture` object: `handType`, `gesType`, `handDown`, `handUp`, `handClick`, `handPress`, `trackingSuccess`, `position`, `deltaPos`, `handOrientation`, `pinchDistance` | same | STATIC VERIFIED |
| Native hand query | `NativeInterface.GetTrackingHandNum()`, `GetTrackingHandSkeletonCAM(float[] , int index)`, `GetTrackingHandSkeletonNDC(...)`, `GetTrackingGestureType(int index)`, `GetTrackingHandOrientation(int index)`, `SetMaxHandNum(int)` | `Runtime/Scripts/NativeInterface/NativeInterface_Gesture.cs` | STATIC VERIFIED |
| Thumb and index tips | `SkeletonIndexFlag.THUMB_TIP` (4) and `INDEX_FINGER_TIP` (8) of `GestureBean.skeletons`; pinch is given by the SDK as `GestureType.Pinch` and `pinchDistance` | — | STATIC VERIFIED |
| Unity hand subsystem | `RokidHandTrackingAim` reads `XRHandSubsystem` (of `com.unity.xr.hands`) and exposes the aim pose as the Input System device `RokidAimHand` ("Rokid Aim Hand") | `com.rokid.openxr/Runtime/RokidHandTrackingAim.cs`, `RokidAim.cs` | STATIC VERIFIED |
| Samples | `uxr012-RKHandRay`, `uxr015-RKHandGrab`, `uxr013-RKMultiInteractor` | `UXRSamples~/Scenes` | NOT TESTED |

### Rays, controller, planes, anchors

| What | Namespace · type · member | File | Status |
|---|---|---|---|
| A hand's ray | `GesEventInput.GetRayPose(HandType hand = HandType.None)` → `IRayPose` with `RayPose` (`Pose`); `GetRayCaster(HandType)` → `BaseRayCaster` | `GesEventInput.cs`, `Runtime/Scripts/Input/RayPose/HandRayPose.cs` | STATIC VERIFIED |
| Input modules | `InputModuleType { None, ThreeDof, Gesture, Mouse, TouchPad, All }`; `InputModuleManager` | `Runtime/Scripts/Input/InputModule/InputModuleManager/InputModuleManager.cs` | STATIC VERIFIED |
| Station Pro controller | OpenXR: `RokidControllerProfile` ("Rokid Controller (OpenXR)": trigger, grip, primary button, D-pad, menu, 2-D axis). SDK: `RokidController : XRBaseController`, `RKNativeInput`, `RKVirtualController`, `RKStation2KeyEvent` | `com.rokid.openxr/Runtime/RokidControllerProfile.cs`, `com.rokid.xr.unity/Runtime/Scripts/Module/…` | STATIC VERIFIED |
| Station sample | `uxr019-StationProForNewInputSystem`, `uxr005-GamePadController`, `uxr017-TouchPadRay` | `UXRSamples~/Scenes` | NOT TESTED |
| Planes | OpenXR: `RokidPlaneSubsystem : XRPlaneSubsystem` (through ARFoundation's `ARPlaneManager`). SDK: `NativeInterface.OpenPlaneTracker(PlaneDetectMode)`, `GetChanges(Allocator)`, `TryGetBoundedPlane(long, ref BoundedPlane)`, `ClosePlaneTracker()`; `Rokid.UXR.Module.ARPlane`, `ARPlaneManager`, `PlaneDetectMode` | `com.rokid.openxr/Runtime/ARFoundation/RokidPlaneSubsystem.cs`, `…/NativeInterface_PlaneTracking.cs` | STATIC VERIFIED |
| Anchors | `RokidAnchorSubsystem : XRAnchorSubsystem` (ARFoundation anchors) | `com.rokid.openxr/Runtime/ARFoundation/RokidAnchorSubsystem.cs` | STATIC VERIFIED; whether anchors persist across launches is NOT TESTED |
| Raycast against the environment | `RokidRaycastSubsystem : XRRaycastSubsystem` (ARFoundation `ARRaycastManager`) | `…/RokidRaycastSubsystem.cs`; sample `PlaneRaycastSample` in `com.rokid.openxr/Samples~` | STATIC VERIFIED |
| Session | `RokidSessionSubsystem : XRSessionSubsystem` (session state, tracking state through ARFoundation) | `…/RokidCoreSessionSubsystem.cs` | STATIC VERIFIED |
| Image tracking | `RokidImageTrackingSubsystem`, samples `uxr011-ImageTracking` | — | STATIC VERIFIED |
| Plane sample | `uxr018-PlaneTracking` | `UXRSamples~/Scenes` | NOT TESTED |

No environment mesh, scene mesh or depth is offered by any subsystem of 3.0.3: planes, anchors, raycast and
tracked images are what the package contains.

### Debug and performance tools in the SDK

`Rokid.UXR.Utility.FPS`, `GlobalFPS`, `FPSAnalyzer` (prefab `RKFPSAnalyzer`), `RKLog`, `GlobalEventLogUI`;
`NativeInterface.GetDebugInfo()` → `string`; `Rokid.UXR.UI.DebugTipPanel`. STATIC VERIFIED.

## 6. The adapter of this repository

`XRSdk/com.beyondsight.rokidxr` — a local package, not in the game's manifest:

| Class | Role | Status |
|---|---|---|
| `BeyondSight.XR.RokidXRInputProvider` | `IBattleInputSource` fed by `GesEventInput` (click and press → primary button, hand ray → pointer through a supplied ray-to-screen function, tracking lost of both hands → everything let go) | compiled in the probe against the SDK (STATIC VERIFIED); never ran |
| `BeyondSight.XR.XRSessionController` | starts and stops the XR loader of a device build on request (`XRManagerSettings.InitializeLoaderSync`, `StartSubsystems`, `StopSubsystems`, `DeinitializeLoader`) | compiled in the probe (STATIC VERIFIED); never ran |

## 7. Emulator

**BLOCKED.** The developer site's front page lists a Unity-side debugging tool, "Emulator" ("让开发者在不打包
APK 的前提下，模拟空间应用的交互流程"), with a link to its own page. In this session:

- the two SDK packages of 3.0.3 contain no file and no mention of an Emulator;
- the registry has no package under `com.rokid.xr.emulator`, `com.rokid.emulator`, `com.rokid.uxr.emulator`, `com.rokid.xr.unity.emulator`, `com.rokid.uemulator` (all HTTP 404);
- `https://developerdoc.rokid.com/` is a single-page application: its sitemap holds no URLs, its scripts hold no routes, and the page reader that renders it failed on the follow-up calls. The Emulator page's address and the tool were not obtained.

What the SDK itself offers for the Editor: `Rokid.UXR.Utility.HandGestureInEditor` ("编辑的模拟手势", an
`AutoInjectBehaviour` that plays a recorded gesture while key X is held) and
`Rokid.UXR.Interaction.GestureMockInEditor` (the `TrackingHandData` / `TrackingFrameData` structures of a
recorded frame: `verts_ndc`, `verts_cam`, `skeleton_ndc`, `quaternion`, `euler`, `rotation_axis`, `lr_hand`,
`gesture_type`, `hand_orientation`, `is_pinch`). STATIC VERIFIED as code; NOT TESTED.

Until the official tool is obtained, the simulation of this project is its own: `XRSimulation.unity` with
`SimulatedXRInputProvider` (a scripted source, always marked as simulated).

## 8. Device facts that are not from the SDK

From `https://arstudio.rokid.com/` (the product page), quoted as the maker's statement, not measured:
Rokid Station Pro — Snapdragon XR2+ Gen 1, 48 MP camera, 12 GB RAM, 128 GB storage; the glasses — 1920 × 1200
per eye, Micro OLED, field of view about 50°, up to 120 Hz (90 Hz with Station Pro); "厘米级 6DoF 跟踪精度";
hand tracking with one camera; interaction by gesture, ray, voice, keyboard and mouse; YodaOS-Master.

Not known until a device is connected (all NOT TESTED): firmware version and its SDK compatibility, real
hand-tracking latency and joint quality, plane-detection behaviour in a lit room, anchor persistence, the
merged manifest's permissions, stereo rendering on the device, thermal limits.

## 9. Lifecycle and loss of tracking, as the source has it

- The SDK initialises on its own at Player start (`UXRSDK.Load`: modules, settings, the virtual controller).
- Hand tracking per hand: `GesEventInput.OnTrackedSuccess` / `OnTrackedFailed`; a hand that leaves the
  cameras' view: `OnHandLostInCameraSpace`; a hand that goes still: `OnHandSleep`.
- Head tracking: `GetHeadTrackingStatus()`; `RKCameraRig.autoRecenterSpace` recentres the space on its own.
- XR session state and loss: ARFoundation's `XRSessionSubsystem` through `RokidSessionSubsystem`
  (`session.state`, `trackingState`), NOT TESTED.
- What the game does on loss is decided by the game: the simulated source lets go of everything held and
  holds nothing until tracking is back (`SimulatedXRInputProvider.LoseTracking` / `RestoreTracking`,
  covered by tests); the device source does the same when both hands are lost (`RokidXRInputProvider`).

## 10. Findings of AR02 (2026-11-30)

All read in the 3.0.3 source or produced by this project's own runs; none on a device.

| Finding | Status |
|---|---|
| The official rig prefab `RKCameraRig` (`Runtime/Resources/Prefabs/BaseSetting/RKCameraRig.prefab`) holds a Camera and an AudioListener and three SDK components; it is loaded from `Resources` as `Prefabs/BaseSetting/RKCameraRig`. | STATIC VERIFIED |
| The gesture module assembles itself: `GesEventInput.Initialize(Transform parent)` (an instance method of the `MonoSingleton<GesEventInput>`) instantiates `Prefabs/Interactor/RKHand` when no object named `RKHand` is there, calls `GesInput.Initialize()`, and — in the Editor only — adds `GestureMockInEditor`. It does nothing on Android when `FuncDeviceCheck.CheckHandTrackingFunc()` says the device has no hand tracking. | STATIC VERIFIED |
| The hand's ray: `GesEventInput.GetRayPose(HandType hand = HandType.None)` returns `IRayPose` (`Rokid.UXR.Interaction`), whose `RayPose` is a `Pose`. `HandRayPose` makes it from `GesEventInput.OnRayPoseUpdate(hand, wrist, handCenter, pinchCenterOri, pinchCenter)` relative to `MainCameraCache.mainCamera.transform`: a world pose of the running game, aimed from the pinch. | STATIC VERIFIED; never produced on a device |
| `HandRayPose` sets its position to zero and logs `Data Error` when the numbers are NaN: a ray can be invalid, so `HandState.RayValid` exists and a reader clears its hit. | STATIC VERIFIED |
| The space of `GestureBean.position` and `GestureBean.skeletons` is written nowhere as a statement, but the SDK's own ray code settles how it reads them: `GesImplementation` passes the raw `skeletons[WRIST]`, `skeletons[THUMB_MCP]…INDEX_FINGER_MCP` and `GestureBean.position` to `OnRayPoseUpdate` untransformed (`GetSkeletonPose`), and `HandRayPose` subtracts from that wrist a shoulder placed with `mainCamera.transform.TransformPoint` — world positions of the running scene, by the SDK's own use. `RokidSpatialInputSource` takes the joints through a function the boot supplies; the XR build passes none, i.e. keeps them as they come. | STATIC VERIFIED (the SDK's use); NOT TESTED on a device: the thumb and index tips are to be measured against the camera before the two-hand gesture is trusted |
| `RKTouchInput` sets the screen to portrait when it starts (`UnityPlayerAPI.SetSystemScreenOrientation(ScreenOrientation.Portrait)`); the XR build declares the app portrait too. | STATIC VERIFIED; the device NOT TESTED |
| `XRHandSubsystem` (XR Hands; the SDK's `RokidHandTrackingAim` reads it and exposes the Input System device `RokidAimHand`) was evaluated and not used: its joints and the SDK's `GestureBean` joints would be two spaces in one hand. | decision, not a measurement |
| The pinch verdict is the SDK's `GestureType.Pinch` in `GestureBean.gesture_type`; `GestureBean.pinchDistance` has no unit written in the source and is not turned into a strength. | STATIC VERIFIED |
| Plane detection, environment raycast and session-only anchors exist as subsystems (`RokidPlaneSubsystem`, `RokidRaycastSubsystem`, `RokidAnchorSubsystem`, `RokidSessionSubsystem`) but were not wired into the game in AR02: the battlefield is placed on a plane at a fixed height below the eyes, where the hand's ray meets it. | the subsystems STATIC VERIFIED; placing on a detected plane NOT TESTED |
| Cross-launch anchor persistence: not implemented, not required this round. | NOT TESTED |
| In the Editor the official rig's input modules throw on entering play mode (`PointableCanvasModule.OnEnable`): the XR boot of the game (XRSdk) instantiates the rig and the gesture module only in the Android build path; the Editor plays the game through the project's own simulator. | BLOCKED in the Editor, as in AR01 |

