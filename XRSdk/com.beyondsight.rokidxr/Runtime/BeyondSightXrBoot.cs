// The entry of the Rokid device build (AR02, 2026-11-30): the one object of the XR launch scene.
//
// What it does, in order, before the game is made:
//   AppRoot                          the application root, at the scene's origin (the battle frame)
//   └─ SpatialAnchorRoot            where the battlefield is anchored in the room (this session only)
//      └─ XrRigPlacement             the rig's parent: moved by BattlefieldSpace to the INVERSE of the battlefield's
//         │                          transform. Its local space is the room in real metres (tracking space):
//         │                          everything read from the scene is brought to it, everything with a size in
//         │                          real metres is a child of it (BattlefieldSpace, the contract).
//         └─ RKCameraRig              the official rig of the SDK (its camera, its listener, its tracking)
//   GesEventInput                    the SDK's gesture module, started with its own Initialize
//   RokidSpatialInputSource          head and hands as ISpatialInputSource, in the room's metres, bound through
//                                    LaunchContext
//   XRSessionController              started (or left to XR Management when that starts the loader itself)
// and then BootEntry.StartGame(): the whole game, seen through the rig's camera.
//
// When the XR runtime fails, nothing falls back to the desktop: the game still starts on the rig's camera
// (or on nothing, when the rig is missing), the failure is logged as [XR] FAILED with its reason, and a
// text in front of the camera says it. Never run on a device: STATIC VERIFIED only.
using System;
using BeyondSight.Boot;
using Rokid.UXR.Interaction;
using UnityEngine;

namespace BeyondSight.XR
{
    public sealed class BeyondSightXrBoot : MonoBehaviour
    {
        public XRSessionController Session { get; private set; }

        public RokidSpatialInputSource Source { get; private set; }

        void Awake()
        {
            LaunchContext.Reset();
            LaunchConfiguration.Override(AppLaunchMode.RokidDevice);

            var appRoot = new GameObject("AppRoot").transform;
            var anchor = new GameObject("SpatialAnchorRoot").transform;
            anchor.SetParent(appRoot, false);
            var rigPlacement = new GameObject("XrRigPlacement").transform;
            rigPlacement.SetParent(anchor, false);

            // The official rig. Without it there is no camera of the device: said as it is.
            GameObject rigPrefab = Resources.Load<GameObject>("Prefabs/BaseSetting/RKCameraRig");
            GameObject rig = rigPrefab != null ? Instantiate(rigPrefab, rigPlacement) : null;
            if (rig != null) rig.name = "RKCameraRig";
            Camera camera = rig != null ? rig.GetComponentInChildren<Camera>(true) : null;
            if (camera == null) Debug.LogError("[XR] FAILED: the official RKCameraRig prefab or its camera was not found (is com.rokid.xr.unity in this project?)");

            // The gesture module, started the way the SDK starts it: it makes its own hand object.
            GesEventInput ges = null;
            GameObject gesPrefab = Resources.Load<GameObject>("Prefabs/RKInput/GesEventInput");
            if (gesPrefab != null)
            {
                GameObject go = Instantiate(gesPrefab, anchor);
                go.name = "GesEventInput";
                ges = go.GetComponent<GesEventInput>();
                if (ges != null)
                {
                    try { ges.Initialize(anchor); }
                    catch (Exception e) { Debug.LogError("[XR] the gesture module did not initialise: " + e.Message); }
                }
                if (ges == null) Debug.LogError("[XR] FAILED: GesEventInput component missing on the SDK's prefab");
            }
            else Debug.LogError("[XR] FAILED: the SDK's gesture input prefab was not found (Prefabs/RKInput/GesEventInput)");

            bool android = Application.platform == RuntimePlatform.Android;
            // The SDK's poses are scene coordinates; the source brings them to the room through the rig's parent.
            // That the SDK's hand data are scene coordinates is the unconfirmed part (RokidSpatialInputSource).
            Source = new RokidSpatialInputSource(ges, rigPlacement, camera != null ? camera.transform : null, null, android);
            Session = new XRSessionController();
            bool started = Session.Start();
            LaunchContext.Bind(camera, rigPlacement, appRoot, Source, "XR session " + Session.Describe());

            BootEntry.StartGame();

            if (!started || camera == null) ShowFailure(camera, Session.Describe());
            else Debug.Log("[XR] started: " + Session.Describe() + " | gesture module " + (ges != null) + " | camera " + (camera != null));
        }

        void Update()
        {
            if (Session != null) Session.Observe();
        }

        void ShowFailure(Camera camera, string reason)
        {
            string text = "XR FAILED - no fallback to the desktop\n" + reason + "\nSee the log: [XR] FAILED";
            Debug.LogError("[XR] FAILED: " + reason);
            Transform parent = camera != null ? camera.transform : null;
            var go = new GameObject("XrFailureText");
            if (parent != null)
            {
                go.transform.SetParent(parent, false);
                go.transform.localPosition = new Vector3(0f, 0f, 1f);
                go.transform.localScale = Vector3.one * 0.02f;
            }
            var mesh = go.AddComponent<TextMesh>();
            try { mesh.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); }
            catch (Exception) { mesh.font = Resources.GetBuiltinResource<Font>("Arial.ttf"); }
            mesh.text = text;
            mesh.fontSize = 64;
            mesh.characterSize = 1f;
            mesh.color = new Color(1f, 0.5f, 0.3f);
            if (mesh.font != null) go.GetComponent<MeshRenderer>().sharedMaterial = mesh.font.material;
        }
    }
}
