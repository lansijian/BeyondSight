// The Rokid UXR SDK as a spatial input source (AR02; contract of spaces AR03, 2026-11-30): the head and each
// hand on its own.
//
// Written against com.rokid.xr.unity@3.0.3's own source and compiled with it; never run on a device:
// STATIC VERIFIED only. The contract it obeys is the one at the head of the game's BattlefieldSpace:
//
//   The SDK gives poses in Unity scene coordinates. In the XR build the scene is the battle frame, and the
//   XR rig stands at the INVERSE of the battlefield's transform, so a scene pose is not the pose in the
//   room. Everything this source reads goes through ToTracking — the rig's parent, InverseTransformPoint —
//   before it is written: what comes out is the head's and the hands' pose in real metres whatever the
//   battlefield's place and scale are at the moment. (In AR02 the head was read in scene coordinates and
//   taken for the room's: it moved whenever the battlefield moved.)
//
//   Hand joints and the hand's root come as GestureBean.skeletons / position through GesEventInput.OnProcessGesData.
//   No line of the 3.0.3 source names their space, but the SDK's own ray code (GesImplementation → HandRayPose)
//   passes them on untransformed and subtracts a shoulder placed by mainCamera.transform.TransformPoint: the SDK
//   itself reads them as scene coordinates. They are NOT measured on a device. This source takes them through
//   a function the boot hands in (jointToXr), which is where that reading is corrected if a device shows
//   another space; the default brings scene coordinates to tracking space like everything else.
//
//   The hand's ray comes from GesEventInput.GetRayPose(hand).RayPose, a scene pose made by the SDK's
//   HandRayPose relative to the main camera's transform. When the SDK gives no ray, or the hand is not
//   tracked, RayValid is false: a reader clears its hit and keeps no old one.
//
//   The head is the XR rig's camera, read every frame. Whatever moves that camera on the device (the
//   official RKCameraRig), its pose in the room is the head's — read from the scene, brought to the room.
//
//   XRHandSubsystem (XR Hands, which the SDK's aim feature reads) was looked at and not used: its joints
//   and the SDK's would be two spaces mixed in one hand. One source a hand, until measured on a device.
using System;
using Rokid.UXR.Interaction;
using UnityEngine;

namespace BeyondSight.XR
{
    public sealed class RokidSpatialInputSource : ISpatialInputSource, IDisposable
    {
        readonly SpatialInputBuffer _buffer;
        readonly GesEventInput _ges;
        readonly Transform _trackingRoot;
        readonly Transform _head;
        readonly Func<Vector3, Vector3> _jointToXr;
        readonly bool _headTrackedOnThisPlatform;

        public string Name => "RokidXR";
        public bool IsSimulated => false;

        /// <summary>
        /// ges: the SDK's gesture input (its module must be initialised); trackingRoot: the XR rig's parent,
        /// whose local space is the room in real metres (LaunchContext.RigPlacement); head: what stands for
        /// the head (the XR camera); jointToXr: from the SDK's hand data to the room, see the head of this file.
        /// </summary>
        public RokidSpatialInputSource(GesEventInput ges, Transform trackingRoot, Transform head, Func<Vector3, Vector3> jointToXr, bool headTrackedOnThisPlatform)
        {
            _buffer = new SpatialInputBuffer(Name, false, PinchThresholds.Default);
            _ges = ges;
            _trackingRoot = trackingRoot;
            _head = head;
            _jointToXr = jointToXr ?? ToTracking;
            _headTrackedOnThisPlatform = headTrackedOnThisPlatform;
            if (_ges != null)
            {
                GesEventInput.OnProcessGesData += OnHand;
                GesEventInput.OnTrackedSuccess += OnTracked;
                GesEventInput.OnTrackedFailed += OnLost;
            }
            if (!_headTrackedOnThisPlatform)
                _buffer.SetHeadTracking(TrackingState.Lost);   // said as it is: no head tracking is measured here
        }

        public void Dispose()
        {
            if (_ges == null) return;
            GesEventInput.OnProcessGesData -= OnHand;
            GesEventInput.OnTrackedSuccess -= OnTracked;
            GesEventInput.OnTrackedFailed -= OnLost;
        }

        static Handedness Of(HandType hand)
        {
            if (hand == HandType.LeftHand) return Handedness.Left;
            if (hand == HandType.RightHand) return Handedness.Right;
            return Handedness.None;
        }

        static HandType Of(Handedness hand) => hand == Handedness.Left ? HandType.LeftHand : HandType.RightHand;

        // ---- scene coordinates to the room ----

        Vector3 ToTracking(Vector3 scene) => _trackingRoot != null ? _trackingRoot.InverseTransformPoint(scene) : scene;

        Quaternion ToTracking(Quaternion scene) => _trackingRoot != null ? Quaternion.Inverse(_trackingRoot.rotation) * scene : scene;

        void OnTracked(HandType hand)
        {
            if (Of(hand) != Handedness.None) _buffer.SetHandTracked(Of(hand), true, Time.timeAsDouble);
        }

        void OnLost(HandType hand)
        {
            if (Of(hand) != Handedness.None) _buffer.SetHandTracked(Of(hand), false, Time.timeAsDouble);
        }

        void OnHand(HandType hand, GestureBean bean)
        {
            Handedness h = Of(hand);
            if (h == Handedness.None || bean == null || bean.skeletons == null) return;
            int thumb = (int)SkeletonIndexFlag.THUMB_TIP, index = (int)SkeletonIndexFlag.INDEX_FINGER_TIP;
            if (bean.skeletons.Length <= index) return;
            double now = Time.timeAsDouble;
            Vector3 thumbTip = _jointToXr(bean.skeletons[thumb]);
            Vector3 indexTip = _jointToXr(bean.skeletons[index]);
            // The ray is read once a frame, in Frame; here the pose keeps the ray it had.
            HandState had = _buffer.Frame.Hand(h);
            _buffer.SetHandTracked(h, true, now);
            _buffer.SetHandPose(h, thumbTip, indexTip, had.AimPose, had.RayValid, now);
            // The pinch is the SDK's own verdict (GestureType.Pinch). GestureBean.pinchDistance has no unit written
            // in the source, so it is not turned into a strength: the strength is 1 for the SDK's pinch and 0 otherwise.
            bool pinching = (GestureType)bean.gesture_type == GestureType.Pinch;
            _buffer.SetPinchStrength(h, pinching ? 1f : 0f);
        }

        public SpatialInputFrame Frame
        {
            get
            {
                double now = Time.timeAsDouble;
                ReadHead(now);
                ReadRay(Handedness.Left, now);
                ReadRay(Handedness.Right, now);
                return _buffer.Frame;
            }
        }

        void ReadHead(double now)
        {
            if (_head == null || _trackingRoot == null) return;
            _buffer.SetHead(ToTracking(_head.position), ToTracking(_head.rotation), now);
            if (_headTrackedOnThisPlatform) _buffer.SetHeadTracking(HeadTracking());
        }

        TrackingState HeadTracking()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                switch (Rokid.UXR.Native.NativeInterface.NativeAPI.GetHeadTrackingStatus())
                {
                    case Rokid.UXR.Native.HeadTrackingStatus.Tracking: return TrackingState.Tracking;
                    case Rokid.UXR.Native.HeadTrackingStatus.Track_Limited:
                    case Rokid.UXR.Native.HeadTrackingStatus.Detecting: return TrackingState.Limited;
                    default: return TrackingState.Lost;
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[XR] head tracking status could not be read: " + e.Message);
                return TrackingState.Lost;
            }
#else
            return TrackingState.Tracking;
#endif
        }

        void ReadRay(Handedness hand, double now)
        {
            HandState had = _buffer.Frame.Hand(hand);
            if (_ges == null || !had.Tracked)
            {
                _buffer.SetRayValid(hand, false);
                return;
            }
            IRayPose ray = null;
            try { ray = _ges.GetRayPose(Of(hand)); } catch (Exception e) { Debug.LogWarning("[XR] hand ray could not be read: " + e.Message); }
            Pose pose = ray == null ? default : ray.RayPose;
            bool valid = ray != null && !(float.IsNaN(pose.position.x) || float.IsNaN(pose.position.y) || float.IsNaN(pose.position.z))
                && !(float.IsNaN(pose.rotation.x) || float.IsNaN(pose.rotation.y) || float.IsNaN(pose.rotation.z) || float.IsNaN(pose.rotation.w));
            if (!valid)
            {
                _buffer.SetRayValid(hand, false);
                return;
            }
            // The SDK's ray pose is a scene pose: to the room through the rig's parent.
            _buffer.SetHandPose(hand, had.ThumbTip, had.IndexTip, new Pose(ToTracking(pose.position), ToTracking(pose.rotation)), true, now);
        }
    }
}
