// Evidence mode (-bsRigDemo): the three enemy rigs on the open plaza in front of the core, driven by a fixed clock
// instead of the rules, so moments too short to time in a battle (a foot landing, wind-up, strike, spear flight, hit
// reaction, death) can be captured by the second. It runs the same EnemyRig and BattleFx code as the battle and
// nothing else: it is a demo of the visuals, NOT a battle. Captures are labelled like any other script launch
// (AUTO / NO-AUTO).
//
//   BeyondSight.exe -bsShotDir <dir> -bsFrames 2 -bsRigDemo -bsShots
//       "step0@0.7,step1@0.9,step2@1.1,step3@1.3,close0@2.8,close1@2.9,close2@3.0,group@3.1,windup@4.5,strike@4.62,hit@5.15,death@6.15"
//
// Clock = seconds since the demo started; a gate is a clock time ("windup@4.5": capture once the clock is 4.5).
//   0.0-2.4 walk: each unit comes 2 m straight towards the camera's far side and stops (real movement, so the gait
//                 and the planted feet are the ones the battle uses)
//   3.2-4.6 wind-up | 4.6 strike (the spearman's spear flies to the target point) | 5.1 and 5.35 hit flashes | 5.9 fall
// Camera per shot: "step*" a low side view of the walking feet, "close<N>" a three-quarter view of unit N's face,
// anything else the whole group with the core behind it.
using System.Collections;
using System.Collections.Generic;
using BeyondSight.Boot;
using BeyondSight.Core.Rules;
using UnityEngine;

namespace BeyondSight.Battle
{
    public sealed class RigDemo : MonoBehaviour
    {
        const float LineZ = -21.0f, Spacing = 2.0f;   // the units end up side by side on this line
        const float WalkS = 2.4f, WalkSpeed = 0.85f;
        const float WindupAt = 3.2f, StrikeAt = 4.6f, DeathAt = 5.9f;

        readonly BattleFx _fx = new BattleFx();
        readonly List<Spear> _spears = new List<Spear>();
        readonly List<float> _meleeAt = new List<float>();
        EnemyRig[] _rigs;
        Vector3 _ground, _target;
        float _t0, _feetAt = -1f;
        bool _struck, _flash1, _flash2, _dead;
        Camera _cam;
        Font _font;
        GUIStyle _style;
        Material _spearMat;

        struct Spear { public GameObject go; public Vector3 from, to; public float t0; }

        public float Clock => Time.time - _t0;

        IEnumerator Start()
        {
            yield return null;
            _cam = Camera.main;
            float y = WorldMap.NearestLaneHeight(new Vec2(0f, LineZ / WorldMap.S));
            _ground = new Vector3(0f, y, LineZ);
            _target = new Vector3(0f, y + 1.3f, LineZ + 2.6f);   // where the strikes land (no tower here)

            float scale = ArgNum("-bsEnemyScale", 1f);
            Material standIn = Resources.Load<Material>("Materials/TestLit");
            if (standIn != null) _spearMat = new Material(standIn) { color = new Color(0.32f, 0.22f, 0.13f) };
            string[] types = { EnemyRig.Armored.id, EnemyRig.Spearman.id, EnemyRig.Runner.id };
            _rigs = new EnemyRig[types.Length];
            for (int i = 0; i < types.Length; i++)
                _rigs[i] = EnemyRig.Spawn(i, types[i], transform, standIn, scale);

            ShotRunner.Gate = g => float.TryParse(g, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) && Clock >= v;
            ShotRunner.DescribeState = () => "rig demo (not a battle) clock=" + Clock.ToString("0.00") +
                " rigs=" + string.Join(",", types) + " enemyScale=" + scale.ToString("0.##") +
                " models=" + _rigs[0].hasModel + "/" + _rigs[1].hasModel + "/" + _rigs[2].hasModel +
                " stricken=" + _struck + " dead=" + _dead + " feet " + FeetText();
            ShotRunner.ApplyShotPose = Pose;
            _t0 = Time.time;
            Debug.Log("[RIGDEMO] start ground=" + _ground + " enemyScale=" + scale +
                " models=" + _rigs[0].hasModel + "/" + _rigs[1].hasModel + "/" + _rigs[2].hasModel);
        }

        static float ArgNum(string key, float fallback)
        {
            var v = ShotRunner.Arg(key);
            return v != null && float.TryParse(v, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var f) ? f : fallback;
        }

        string FeetText()
        {
            var sb = new System.Text.StringBuilder();
            foreach (var rig in _rigs) sb.Append('[').Append(rig.FeetReport()).Append(']');
            return sb.ToString();
        }

        void Update()
        {
            if (_rigs == null) return;
            float t = Clock, dt = Time.deltaTime, now = Time.time;
            float walked = Mathf.Min(t, WalkS) * WalkSpeed;
            for (int i = 0; i < _rigs.Length; i++)
            {
                var rig = _rigs[i];
                if (rig.DeathStarted)
                {
                    rig.StepDeath(now, dt);
                    continue;
                }
                rig.windup = t < WindupAt ? 0f : t < StrikeAt ? Mathf.Clamp01((t - WindupAt) / (StrikeAt - WindupAt)) : 0f;
                rig.March(walked, t < WalkS, dt);
                // They start short of the line and walk up to it, facing the way they go, as enemies do in a battle.
                rig.Place(_ground + new Vector3((i - 1) * Spacing, 0f, walked - WalkS * WalkSpeed), Vector3.forward, now, dt);
            }
            if (t - _feetAt >= 0.5f) { _feetAt = t; Debug.Log("[RIGDEMO] t=" + t.ToString("0.0") + " feet " + FeetText()); }
            // The wind-up rings go into the battle effect mesh, once per frame (BattleFx.Flush).
            for (int i = 0; i < _rigs.Length; i++)
            {
                var rig = _rigs[i];
                if (rig.windup > 0f && !rig.DeathStarted) _fx.Telegraph(rig.Position, 0.9f * rig.scale, rig.windup, BattleFx.Warn);
            }
            _fx.Flush(_cam, transform);

            if (t >= StrikeAt && !_struck)
            {
                _struck = true;
                foreach (var rig in _rigs)
                {
                    rig.Strike(_target + Vector3.right * (rig.Position.x - _ground.x), now);
                    if (rig.HasSpear)
                    {
                        Vector3 tip = rig.SpearTip;
                        rig.HideSpear();
                        Throw(tip, _target + Vector3.right * (rig.Position.x - _ground.x));
                    }
                    else _meleeAt.Add(now + 0.07f);
                }
            }
            for (int i = _meleeAt.Count - 1; i >= 0; i--)
                if (now >= _meleeAt[i]) { _meleeAt.RemoveAt(i); GuardHit(5); }
            for (int i = _spears.Count - 1; i >= 0; i--)
            {
                var s = _spears[i];
                float k = Mathf.Clamp01((now - s.t0) / 0.16f);
                s.go.transform.position = Vector3.Lerp(s.from, s.to, k);
                if (k < 1f) continue;
                Destroy(s.go);
                _spears.RemoveAt(i);
                GuardHit(12);
            }
            if (t >= 5.1f && !_flash1) { _flash1 = true; foreach (var r in _rigs) r.Flash(now); }
            if (t >= 5.35f && !_flash2) { _flash2 = true; foreach (var r in _rigs) r.Flash(now); }
            if (t >= DeathAt && !_dead)
            {
                _dead = true;
                foreach (var r in _rigs) r.BeginDeath(true, now);
            }
        }

        void GuardHit(int dmg)
        {
            _fx.Burst(_target, 1.6f, BattleFx.Harm);
            _fx.Note(_target + Vector3.up * 2.2f, "-" + dmg, BattleFx.Harm);
        }

        void Throw(Vector3 from, Vector3 to)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            go.name = "DemoSpear";
            go.transform.SetParent(transform, false);
            Destroy(go.GetComponent<Collider>());
            if (_spearMat != null) go.GetComponent<Renderer>().sharedMaterial = _spearMat;
            go.transform.position = from;
            go.transform.localScale = new Vector3(0.07f, 0.9f, 0.07f);
            go.transform.rotation = Quaternion.LookRotation(to - from) * Quaternion.Euler(90f, 0f, 0f);
            _spears.Add(new Spear { go = go, from = from, to = to, t0 = Time.time });
        }

        // One camera per shot name. The units face +Z (away from the viewer of the group shot), so the "close"
        // camera stands beyond them and looks back.
        void Pose(string name)
        {
            if (_cam == null || _rigs == null) return;
            Vector3 p, look;
            float fov;
            int i;
            if (name.StartsWith("step", System.StringComparison.Ordinal))
            {
                p = _ground + new Vector3(-6.5f, 1.1f, 0.4f);
                look = _ground + new Vector3(0.5f, 0.6f, 0.0f);
                fov = 42f;
            }
            else if (name.StartsWith("close", System.StringComparison.Ordinal) && int.TryParse(name.Substring(5), out i) &&
                     i >= 0 && i < _rigs.Length)
            {
                Vector3 stand = _rigs[i].Position;
                p = stand + new Vector3(1.5f, 1.3f, 3.0f);
                look = stand + Vector3.up * 0.9f;
                fov = 32f;
            }
            else
            {
                p = _ground + new Vector3(0.4f, 3.2f, -8.5f);
                look = _ground + new Vector3(0f, 0.9f, 0.5f);
                fov = 36f;
            }
            _cam.transform.position = p;
            _cam.transform.rotation = Quaternion.LookRotation(look - p);
            _cam.fieldOfView = fov;
        }

        void OnGUI()
        {
            if (_rigs == null || _cam == null) return;
            _fx.Draw(_cam, _font ?? (_font = Font.CreateDynamicFontFromOSFont(
                new[] { "Microsoft YaHei UI", "Microsoft YaHei", "SimHei", "Noto Sans CJK SC" }, 16)));
            if (_style == null)
                _style = new GUIStyle(GUI.skin.label)
                {
                    font = _font, fontSize = 14, alignment = TextAnchor.MiddleCenter, normal = { textColor = new Color(0.92f, 0.96f, 0.93f) }
                };
            HudDraw.Plate("敌人动作演示（不是对局）  t=" + Clock.ToString("0.0") + " s", _style, new Vector2(16f, Screen.height - 44f), 10f, 0.7f);
        }
    }
}
