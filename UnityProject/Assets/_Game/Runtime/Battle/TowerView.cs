// What a guard tower does between the rules' decisions: it turns its head to its target and kicks when it
// fires. It reads nothing from the rules; the battle calls Aim() and Fire() and asks for Muzzle.
using UnityEngine;

namespace BeyondSight.Battle
{
    public sealed class TowerView : MonoBehaviour
    {
        public string kind = "bolt";           // bolt | piercer | frost
        public Vector3 muzzleLocal = Vector3.up * 1.4f;   // from the pivot, in the facing frame (+z forward)

        public Transform turret;               // the turning part (a child named "Turret"); null: the whole tower turns
        Vector3 _pivot;
        Quaternion _rest;                      // the turret's rotation as imported, with the tower facing +z
        Quaternion _facing = Quaternion.identity;
        float _kick;                           // 1 at the shot, back to 0 over KickTime
        float _kickMetres, _kickDegrees;

        const float TurnSpeed = 300f;          // degrees a second
        const float KickTime = 0.28f;

        /// <summary>Where this guard's shot leaves: each tower is kicked and aimed by its own character.</summary>
        public static void Characterise(TowerView v, string kind)
        {
            v.kind = kind;
            switch (kind)
            {
                case "piercer": v.muzzleLocal = new Vector3(0f, 0.20f, 2.45f); v._kickMetres = 0.16f; v._kickDegrees = 6f; v._windMetres = 0.20f; v._windDegrees = 3f; break;   // a ballista is drawn back
                case "frost":   v.muzzleLocal = new Vector3(0f, 0.84f, 0.55f); v._kickMetres = 0f;    v._kickDegrees = 3f; v._windMetres = 0f;    v._windDegrees = 2.5f; break;  // an instrument lifts as it gathers
                default:        v.muzzleLocal = new Vector3(0f, 0.30f, 1.17f); v._kickMetres = 0.05f; v._kickDegrees = 3f; v._windMetres = 0.05f; v._windDegrees = 2f; break;    // a repeater draws back a little
            }
        }

        void Awake()
        {
            // The turn is taken about the world up axis through the pivot, and the turret's imported rotation is
            // kept underneath it: its own local axes are not the model's axes after the import.
            turret = transform.Find("Turret");
            if (turret != null) { _pivot = turret.position; _rest = turret.rotation; }
            else { turret = transform; _pivot = transform.position; _rest = transform.rotation; }
        }

        public Vector3 Muzzle => _pivot + _facing * muzzleLocal;

        /// <summary>A point of the head's own frame (as `muzzleLocal`: +z forward, x right, y up) in the world.</summary>
        public Vector3 LocalToWorld(Vector3 local) => _pivot + _facing * local;
        public string Kind => kind;

        // The wind-up (2026-11-29): before its shot the head is drawn back and lifts its muzzle a little, by the
        // rules' own clock (the battle sets Charge from how close the guard is to its next shot). At the shot the
        // battle sets it to nothing, and the head snaps forward into the kick.
        float _charge;
        float _windMetres, _windDegrees;
        public float Charge { set => _charge = Mathf.Clamp01(value); }

        public void Aim(Vector3 target, float dt)
        {
            Vector3 d = target - _pivot;
            d.y = 0f;
            if (d.sqrMagnitude > 0.01f) _facing = Quaternion.RotateTowards(_facing, Quaternion.LookRotation(d.normalized), TurnSpeed * dt);
            Pose();
        }

        public void Fire() => _kick = 1f;

        void Update()
        {
            if (_kick > 0f) _kick = Mathf.MoveTowards(_kick, 0f, Time.deltaTime / KickTime);
            Pose();
        }

        void Pose()
        {
            // Out and back: the kick is largest just after the shot and is gone by KickTime.
            float p = 1f - _kick, back = Mathf.Sin(p * Mathf.PI) * (1f - p * 0.5f);
            // The wind-up eases in (a slow draw is a draw; a snap would be a flinch).
            float wind = _charge * _charge * (3f - 2f * _charge);
            turret.SetPositionAndRotation(_pivot + _facing * Vector3.back * (back * _kickMetres + wind * _windMetres),
                _facing * _rest * Quaternion.AngleAxis(back * _kickDegrees - wind * _windDegrees, Vector3.right));
        }
    }
}
