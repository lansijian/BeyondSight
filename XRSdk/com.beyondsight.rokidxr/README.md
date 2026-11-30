# BeyondSight Rokid XR adapter (`com.beyondsight.rokidxr`)

The Rokid UXR SDK 3.0.3 as a battle input source, and the owner of the XR session of a device build. It is
a package of its own so that the Rokid SDK never enters the PC game.

## Status (AR01, 2026-11-30)

| Class | What it does | Status |
|---|---|---|
| `BeyondSight.XR.RokidXRInputProvider` | `IBattleInputSource` fed by the SDK's gesture events (`GesEventInput`): a click or a pinch is the primary button, a hand's ray gives the pointer's place through a ray-to-screen function the caller supplies, and when both hands are lost everything held is let go. | compiled against `com.rokid.xr.unity@3.0.3` in the probe project (STATIC VERIFIED). Never ran: no device. |
| `BeyondSight.XR.XRSessionController` | Starts and stops the XR loader of a device build when the game asks (`XRManagerSettings`), never on its own. | compiled against `Unity.XR.Management@4.4.1` (STATIC VERIFIED). Never ran. |

Every SDK member used is listed with its source file in `Docs/ROKID_DEVICE_MATRIX.md`.

## Why it is not in the game's manifest

The SDK starts itself: `Rokid.UXR.Config.UXRSDK.Load()` is a `RuntimeInitializeOnLoadMethod`, and the
`Rokid.Unity.XR` assembly is built for every platform. A PC Player that contains the package runs that at
launch and calls Android-native code. The PC game must run where no XR runtime exists, so the package is
added only for an Android XR build, and the question of what happens to a PC build then is settled in AR02:

1. verify on a PC build what the SDK's automatic start does when its native side is missing, or
2. build the Android XR app from a project of its own that takes the game as a package.

## Using it

The package needs the assembly `BeyondSight.Input` (the game's input contract, in `UnityProject/Assets/_Game/Runtime/Input`) and, from Rokid's registry (`https://npm.rokid.com/`, scope `com.rokid`), `com.rokid.xr.unity` 3.0.3 with its dependencies. Its `Runtime/BeyondSight.RokidXR.asmdef` compiles for Android and the Editor only.

```json
"scopedRegistries": [ { "name": "Rokid", "url": "https://npm.rokid.com/", "scopes": [ "com.rokid" ] } ],
"dependencies": {
  "com.beyondsight.rokidxr": "file:../XRSdk/com.beyondsight.rokidxr",
  "com.rokid.xr.unity": "3.0.3",
  "com.unity.modules.androidjni": "1.0.0",
  "com.unity.modules.unitywebrequesttexture": "1.0.0"
}
```

```csharp
var source = new RokidXRInputProvider(ray => Game.ScreenPointOf(ray));   // AR03 decides the screen
InputRouter.SetSource(source);
var session = new XRSessionController();
if (!session.Start()) Debug.Log("[XR] " + session.Status);
```

The gesture events fire only while the SDK's gesture input module is running (`[RKInput]`, or the gesture
module of the Rokid rig — see the SDK's sample `uxr012-RKHandRay`).

## What is not known yet

- The space of `GestureBean.position` and `skeletons` is not written in the SDK source; measure it on the
  device before relying on the ray built from it.
- Whether a pinch arrives as `OnGesClick`, as `GestureType.Pinch` through `OnProcessGesData`, or both, and
  with what delay.
- The permissions the SDK's archives add to the merged manifest.
