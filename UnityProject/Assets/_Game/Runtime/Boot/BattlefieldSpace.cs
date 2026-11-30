// The battlefield's place in the room (AR02, 2026-11-30).
//
// Three spaces:
//   Rules space    where the rules core thinks (logic units; WorldMap.S = 1.6 metres a unit)
//   Local space    the battlefield as it was built: metres, the origin at the core's axis, y up. Every
//                  model, effect, shot and lane of the game is in this space and stays in it.
//   XR space       the room, as the device or the simulator measures it (the space of AppRoot)
//
// This class is the one place that knows how local and XR meet: a translation, a turn about the vertical
// axis, and one scale for everything. The game's own objects are not moved or re-parented. Instead the XR
// rig — the headset camera's rig, the simulator's head — is placed at the inverse of that transform
// (LaunchContext.RigPlacement): a camera that stands at the inverse place in the untouched battlefield
// sees exactly the battlefield translated, turned and scaled in the room. So lines, particles, feet on
// treads, shots and the rules all agree with each other, because nothing of the game changed its space.
//
// On the PC the transform is the identity and no rig is placed: the game is exactly what it was.
using UnityEngine;

namespace BeyondSight.Boot
{
    public sealed class BattlefieldSpace
    {
        static BattlefieldSpace _current;

        /// <summary>The space in use. Never null: without one it is the identity.</summary>
        public static BattlefieldSpace Current => _current ?? (_current = new BattlefieldSpace(null, null));

        readonly Transform _rigPlacement;
        readonly Transform _battlefieldRoot;

        Vector3 _position = Vector3.zero;
        Quaternion _rotation = Quaternion.identity;
        float _scale = 1f;
        static Bounds? _localBounds;

        public BattlefieldSpace(Transform rigPlacement, Transform battlefieldRoot = null)
        {
            _rigPlacement = rigPlacement;
            _battlefieldRoot = battlefieldRoot;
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

        // ---- where the battlefield is ----

        /// <summary>The battlefield's origin in XR space.</summary>
        public Vector3 Position => _position;

        /// <summary>The turn of the battlefield about the vertical, in XR space.</summary>
        public Quaternion Rotation => _rotation;

        /// <summary>Metres in XR space per metre of the battlefield.</summary>
        public float Scale => _scale;

        public bool IsIdentity => _scale == 1f && _position == Vector3.zero && _rotation == Quaternion.identity;

        public static float MetresPerUnit => WorldMap.S;

        // ---- rules and local ----

        public Vector3 RulesToLocal(Vector3 rules) => new Vector3(rules.x * WorldMap.S, rules.y, rules.z * WorldMap.S);

        public Vector3 RulesToLocal(BeyondSight.Core.Rules.Vec2 p, float y = 0f) => WorldMap.ToWorld(p, y);

        public Vector3 LocalToRules(Vector3 local) => new Vector3(local.x / WorldMap.S, local.y, local.z / WorldMap.S);

        // ---- local and XR ----

        public Vector3 LocalToWorld(Vector3 local) => _rotation * (local * _scale) + _position;

        public Vector3 WorldToLocal(Vector3 world) => Quaternion.Inverse(_rotation) * (world - _position) / _scale;

        // ---- rules and XR ----

        public Vector3 RulesToWorld(Vector3 rules) => LocalToWorld(RulesToLocal(rules));

        public Vector3 RulesToWorld(BeyondSight.Core.Rules.Vec2 p, float y = 0f) => LocalToWorld(RulesToLocal(p, y));

        public Vector3 WorldToRules(Vector3 world) => LocalToRules(WorldToLocal(world));

        // ---- directions, distances, rotations ----

        /// <summary>A direction: turned, never scaled.</summary>
        public Vector3 LocalToWorldDirection(Vector3 direction) => _rotation * direction;

        public Vector3 WorldToLocalDirection(Vector3 direction) => Quaternion.Inverse(_rotation) * direction;

        public float LocalToWorldDistance(float metres) => metres * _scale;

        public float WorldToLocalDistance(float metres) => metres / _scale;

        /// <summary>A rotation: turned about the vertical with the battlefield.</summary>
        public Quaternion LocalToWorldRotation(Quaternion rotation) => _rotation * rotation;

        public Quaternion WorldToLocalRotation(Quaternion rotation) => Quaternion.Inverse(_rotation) * rotation;

        public Ray LocalToWorldRay(Ray ray) => new Ray(LocalToWorld(ray.origin), LocalToWorldDirection(ray.direction));

        public Ray WorldToLocalRay(Ray ray) => new Ray(WorldToLocal(ray.origin), WorldToLocalDirection(ray.direction));

        // ---- changing the place ----

        /// <summary>Puts the battlefield at a place, turned and scaled. Idempotent: absolute values, no accumulation.</summary>
        public void Set(Vector3 position, Quaternion rotation, float scale)
        {
            _position = position;
            // Only the turn about the vertical is the battlefield's: a tilt of the hands never tilts the field.
            _rotation = Quaternion.Euler(0f, rotation.eulerAngles.y, 0f);
            _scale = Mathf.Max(scale, 0.01f);
            Apply();
        }

        public void SetIdentity() => Set(Vector3.zero, Quaternion.identity, 1f);

        void Apply()
        {
            if (_rigPlacement != null)
            {
                // The inverse of the battlefield's transform: position = R⁻¹(−p)/s, turn = R⁻¹, scale = 1/s.
                Quaternion inverse = Quaternion.Inverse(_rotation);
                _rigPlacement.localPosition = inverse * (-_position) / _scale;
                _rigPlacement.localRotation = inverse;
                _rigPlacement.localScale = Vector3.one / _scale;
            }
            if (_battlefieldRoot != null)
            {
                _battlefieldRoot.localPosition = _position;
                _battlefieldRoot.localRotation = _rotation;
                _battlefieldRoot.localScale = Vector3.one * _scale;
            }
        }

        // ---- the extent of the battlefield ----

        /// <summary>
        /// The battlefield's extent in local metres, from the rules' lanes with two metres around them and
        /// from the ground to above the highest lane. For deciding how large it is made in the room.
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
