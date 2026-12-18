// The battlefield's place in the room (AR02; its contract made strict in AR03, 2026-11-30).
//
// Four spaces, and only these:
//   Rules space     where the rules core thinks (logic units; WorldMap.S = 1.6 metres a unit)
//   Battle frame    the battlefield as it was built: metres, the origin at the core's axis, y up. Every
//                   model, effect, shot and lane of the game is in this space and stays in it.
//   Unity scene     where Unity puts things. On the PC and in the XR build alike the battle frame IS the
//                   scene: the game's objects are never moved or re-parented.
//   Tracking space  the room in real metres, as the device or the simulator measures it: the head and the
//                   hands. Its origin is the XR rig's parent (LaunchContext.RigPlacement).
//
// How the battlefield is placed: the XR rig — the headset camera's rig, the simulator's head — is placed at
// the inverse of the battlefield's transform (translation, turn about the vertical, one scale). A camera
// that stands at the inverse place in the untouched battlefield sees exactly the battlefield translated,
// turned and scaled in the room. So lines, particles, feet on treads, shots and the rules all agree with
// each other, because nothing of the game changed its space.
//
// In the names below "local" is the battle frame and "world" is tracking space — NOT Unity's scene:
//   LocalToWorld(p)            where a point of the battlefield stands in the room;
//   ToScene(v) / ToTracking(v) between tracking space and Unity scene coordinates, through the rig placement;
//   WorldToLocal(p)            the battle-frame point that stands at p in the room.
// Three rules follow, and the tests hold them on real objects (SpatialContractTests):
//   1. A game object's coordinates are battle-frame coordinates, written to the scene as they are.
//   2. What has a size in real metres (markers, panels, proxies) is a child of the rig placement, and its
//      local position is a tracking-space value (LocalToWorld of a battle-frame point): the rig placement's
//      local space is tracking space, and such a child keeps its size in real metres whatever the scale.
//   3. What is read back from the scene — the camera's pose, a hand the SDK gives in scene coordinates —
//      comes to tracking space through ToTracking before it is used; it is never used as it is.
//
// The XR rig is therefore not at unit scale: its scale is the inverse of the battlefield's. By the maths,
// a similarity of scene and observer together changes no image, and the official rig poses its camera in
// local space (RKCameraRig, so it follows its parent); what the device makes of a scaled rig — stereo,
// clip planes, tracking — is DEVICE NOT TESTED.
//
// On the PC the transform is the identity and no rig is placed: the game is exactly what it was.
using UnityEngine;

namespace BeyondSight.Boot
{
    public sealed class BattlefieldSpace
    {
        static BattlefieldSpace _current;

        /// <summary>The space in use. Never null: without one it is the identity.</summary>
        public static BattlefieldSpace Current => _current ?? (_current = new BattlefieldSpace(null));

        readonly Transform _rigPlacement;

        Vector3 _position = Vector3.zero;
        Quaternion _rotation = Quaternion.identity;
        float _scale = 1f;
        static Bounds? _localBounds;

        /// <param name="rigPlacement">the XR rig's parent, whose local space is tracking space; null on the PC.</param>
        public BattlefieldSpace(Transform rigPlacement)
        {
            _rigPlacement = rigPlacement;
        }

        /// <summary>Makes this the space in use and applies it.</summary>
        public BattlefieldSpace Install()
        {
            _current = this;
            Apply();
            return this;
        }

        public static void Uninstall()
        {
            if (_current != null) _current.SetIdentity();
            _current = null;
        }

        /// <summary>The transform whose local space is tracking space; null on the PC.</summary>
        public Transform RigPlacement => _rigPlacement;

        // ---- where the battlefield is ----

        /// <summary>The battlefield's origin in tracking space.</summary>
        public Vector3 Position => _position;

        /// <summary>The placement rotation of the battlefield in tracking space, including its configured pitch.</summary>
        public Quaternion Rotation => _rotation;

        /// <summary>Metres in the room per metre of the battlefield.</summary>
        public float Scale => _scale;

        public bool IsIdentity => _scale == 1f && _position == Vector3.zero && _rotation == Quaternion.identity;

        public static float MetresPerUnit => WorldMap.S;

        // ---- rules and local ----

        public Vector3 RulesToLocal(Vector3 rules) => new Vector3(rules.x * WorldMap.S, rules.y, rules.z * WorldMap.S);

        public Vector3 RulesToLocal(BeyondSight.Core.Rules.Vec2 p, float y = 0f) => WorldMap.ToWorld(p, y);

        public Vector3 LocalToRules(Vector3 local) => new Vector3(local.x / WorldMap.S, local.y, local.z / WorldMap.S);

        // ---- local and world (tracking space) ----

        public Vector3 LocalToWorld(Vector3 local) => _rotation * (local * _scale) + _position;

        public Vector3 WorldToLocal(Vector3 world) => Quaternion.Inverse(_rotation) * (world - _position) / _scale;

        // ---- rules and world ----

        public Vector3 RulesToWorld(Vector3 rules) => LocalToWorld(RulesToLocal(rules));

        public Vector3 RulesToWorld(BeyondSight.Core.Rules.Vec2 p, float y = 0f) => LocalToWorld(RulesToLocal(p, y));

        public Vector3 WorldToRules(Vector3 world) => LocalToRules(WorldToLocal(world));

        // ---- world (tracking space) and the Unity scene: rule 3 ----

        /// <summary>A tracking-space point as Unity scene coordinates (through the rig placement).</summary>
        public Vector3 ToScene(Vector3 tracking) => _rigPlacement != null ? _rigPlacement.TransformPoint(tracking) : tracking;

        /// <summary>Unity scene coordinates as a tracking-space point. This is what a pose read from the scene goes through.</summary>
        public Vector3 ToTracking(Vector3 scene) => _rigPlacement != null ? _rigPlacement.InverseTransformPoint(scene) : scene;

        public Vector3 ToSceneDirection(Vector3 tracking) => _rigPlacement != null ? _rigPlacement.TransformDirection(tracking) : tracking;

        public Vector3 ToTrackingDirection(Vector3 scene) => _rigPlacement != null ? _rigPlacement.InverseTransformDirection(scene) : scene;

        public Quaternion ToScene(Quaternion tracking) => _rigPlacement != null ? _rigPlacement.rotation * tracking : tracking;

        public Quaternion ToTracking(Quaternion scene) => _rigPlacement != null ? Quaternion.Inverse(_rigPlacement.rotation) * scene : scene;

        /// <summary>The pose a transform has in the room: its scene pose brought to tracking space (rule 3).</summary>
        public Pose ToTracking(Transform sceneObject)
        {
            if (_rigPlacement == null || sceneObject == null) return new Pose(sceneObject != null ? sceneObject.position : Vector3.zero, sceneObject != null ? sceneObject.rotation : Quaternion.identity);
            return new Pose(ToTracking(sceneObject.position), ToTracking(sceneObject.rotation));
        }

        public Ray ToSceneRay(Ray tracking) => new Ray(ToScene(tracking.origin), ToSceneDirection(tracking.direction));

        // ---- directions, distances, rotations ----

        /// <summary>A direction: turned, never scaled.</summary>
        public Vector3 LocalToWorldDirection(Vector3 direction) => _rotation * direction;

        public Vector3 WorldToLocalDirection(Vector3 direction) => Quaternion.Inverse(_rotation) * direction;

        public float LocalToWorldDistance(float metres) => metres * _scale;

        public float WorldToLocalDistance(float metres) => metres / _scale;

        /// <summary>A rotation in the battlefield's placed frame.</summary>
        public Quaternion LocalToWorldRotation(Quaternion rotation) => _rotation * rotation;

        public Quaternion WorldToLocalRotation(Quaternion rotation) => Quaternion.Inverse(_rotation) * rotation;

        public Ray LocalToWorldRay(Ray ray) => new Ray(LocalToWorld(ray.origin), LocalToWorldDirection(ray.direction));

        public Ray WorldToLocalRay(Ray ray) => new Ray(WorldToLocal(ray.origin), WorldToLocalDirection(ray.direction));

        // ---- changing the place ----

        /// <summary>Puts the battlefield at a place, turned and scaled. Idempotent: absolute values, no accumulation.</summary>
        public void Set(Vector3 position, Quaternion rotation, float scale)
        {
            _position = position;
            // The controller supplies a deliberate fixed pitch for the AR battlefield. Preserve it here so the
            // configured overhead view reaches the rig instead of being discarded as a hand tilt.
            _rotation = rotation;
            _scale = Mathf.Max(scale, 0.01f);
            Apply();
        }

        public void SetIdentity() => Set(Vector3.zero, Quaternion.identity, 1f);

        void Apply()
        {
            if (_rigPlacement == null) return;
            // The inverse of the battlefield's transform: position = R⁻¹(−p)/s, turn = R⁻¹, scale = 1/s.
            Quaternion inverse = Quaternion.Inverse(_rotation);
            _rigPlacement.localPosition = inverse * (-_position) / _scale;
            _rigPlacement.localRotation = inverse;
            _rigPlacement.localScale = Vector3.one / _scale;
        }

        // ---- the extent of the battlefield ----

        /// <summary>
        /// The battlefield's extent in battle-frame metres, from the rules' lanes with two metres around them
        /// and from the ground to above the highest lane. For deciding how large it is made in the room.
        /// </summary>
        public static Bounds LocalBounds
        {
            get
            {
                if (_localBounds.HasValue) return _localBounds.Value;
                var b = new Bounds(Vector3.zero, Vector3.zero);
                bool first = true;
                float top = 0f;
                for (int lane = 0; lane < 3; lane++)
                {
                    foreach (var p in BeyondSight.Core.Rules.Battlefield.Lanes[lane].points)
                    {
                        var v = new Vector3(p.x * WorldMap.S, 0f, p.y * WorldMap.S);
                        if (first) { b = new Bounds(v, Vector3.zero); first = false; } else b.Encapsulate(v);
                    }
                    var heights = WorldLayoutData.LaneHeights[lane];
                    foreach (var h in heights) if (h > top) top = h;
                }
                b.Encapsulate(new Vector3(0f, top, 0f));
                b.Expand(new Vector3(4f, 0f, 4f));
                b.Expand(new Vector3(0f, top + 4f, 0f));
                _localBounds = b;
                return b;
            }
        }

        /// <summary>The scale that makes the battlefield a given number of metres wide in the room.</summary>
        public static float ScaleForWidth(float metres) => Mathf.Max(0.01f, metres / Mathf.Max(0.01f, LocalBounds.size.x));
    }
}
