// The core's own attack and its state of health, on screen (2026-11-27; the attack made over on 2026-11-30).
//
// The rules give the core a bolt (GameState.TickCore): it locks the unit nearest to it inside its range, charges
// for RulesConfig.coreChargeS, and releases one bolt; nothing between two releases for coreAttackIntervalS. The
// rules settle the hit on the tick of the release and log it as a GuardHit from "core". What is shown here follows
// those states and nothing else:
//   lock     four jade brackets close in on the unit, and a thin line runs from the core's crystal to it. Since
//            2026-11-30 the three armillary rings turn from their rest pose towards the unit while the core charges,
//            and ease back afterwards.
//   charge   read from the rules every frame (CoreCharge01): the crystal's light swells, an orb grows at the
//            centre of the armillary rings (a jade body with a hot centre), the three rings turn faster, and motes
//            fall in towards the crystal from a shell round it.
//   release  the rings whip (their spin jumps ninefold and eases off in half a second; the assembly nods back), a
//            lance of jade light runs from the crystal to the unit for an instant, a ring leaves the crystal in the
//            plane of the shot and a ring runs out on the ground from the core's foot. The orb leaves as a bolt
//            from the crystal: a pooled sphere with a hot centre and a tail of jade light (FlightFx). The flash,
//            the seal and the ring on the ground come when it arrives.
//   rest     the rings keep turning slowly: a machine that is running, not a building.
// The core's life shows without a number: as it is lost the light turns from jade to amber and begins to flicker,
// and the rings turn more slowly; at half and at a quarter left a word is said (a toast) and a ring runs out; under
// a third it throws sparks and a slow amber ring beats round its foot.
// -bsCoreShot0 (evidence): the attack as it was to Q187.
using System.Collections.Generic;
using BeyondSight.Boot;
using BeyondSight.Core.Rules;
using UnityEngine;

namespace BeyondSight.Battle
{
    public sealed partial class BattleController
    {
        Transform _core;                     // the core machine (WorldBuilder: "CoreMachine")
        Renderer[] _coreGlow;                // its jade parts: helix, rungs, crystal, glow rings
        Color[] _coreGlowBase;               // the emission each of them was built with
        MaterialPropertyBlock _coreBlock;
        static readonly int CoreEmissionId = Shader.PropertyToID("_EmissionColor");
        Transform[] _coreRings;              // the armillary rings, turned about their own centres
        Transform _coreAim;                  // the three rings hang under it, at the crystal: turned towards the unit the core has locked
        float _coreAimK;                     // how far it has turned towards the unit (0..1)
        float _coreRingKick;                 // the rings' spin after a release: 1 at the release, gone in half a second
        Vector3 _coreMouth;                  // the floating crystal at the centre of the rings: where a bolt leaves
        const float CoreCrystalY = 3.70f;    // metres above the machine's foot (model_prp_coremachine.py: Z_RC)
        GameObject _coreOrb;                 // the charge made visible
        Material _coreMat;
        Memo _mCoreLine;
        Color _coreLineInk = HudSkin.InkMuted;
        float _coreSparkAt, _coreBeatAt;     // the next sparks of a badly hurt core, the next beat of the amber ring round it
        float _coreFlashAt = -10f;           // Time.time of the last release
        float _coreIntake;                   // motes of the charge still to be let go (fractions add up between frames)
        int _coreHurtStage;                  // how far the core's life has been lost: 1 at half, 2 at a quarter left
        float _coreHurtAt = -10f;            // Time.time the core last crossed one of those two lines
        int _coreShotsShown;
        static readonly Color CoreJade = new Color(0.15f, 0.90f, 0.95f);
        static readonly Color CoreHurt = new Color(1.0f, 0.45f, 0.20f);
        float _coreStruckAt = -10f;        // Time.time the core last took a hit
        static readonly bool CoreShotOld = ShotRunner.Has("-bsCoreShot0");

        /// <summary>
        /// The core takes a hit (2026-11-30): until then a unit only sank into it and a bell rang. Its light flares
        /// white for a quarter of a second (UpdateCoreView), two rings run out from its foot, and the camera gives a
        /// small kick. Presentation only: the rules have settled the hit already.
        /// </summary>
        void CoreStruck()
        {
            _coreStruckAt = Time.time;
            FindCore();
            Vector3 foot = CoreGround;
            _fx.Burst(foot, 2.4f, CoreHurt, 0.45f, 9f);
            _fx.Burst(foot, 1.5f, CoreJade, 0.3f, 6f);
            if (_camRig != null) _camRig.Kick(10f, 0.35f);        // ten reference pixels across, back in 0.35 s (a fifth of a metre until Q196: under four pixels)
        }

        // A new run: the core is whole again and its rings hang as they were built.
        void ResetCoreRun()
        {
            _coreHurtStage = 0;
            _coreHurtAt = _coreFlashAt = _coreStruckAt = -10f;
            _coreRingKick = _coreAimK = _coreIntake = 0f;
            _coreBeatAt = _coreSparkAt = 0f;
            if (_coreAim != null) _coreAim.rotation = Quaternion.identity;
        }

        void FindCore()
        {
            if (_core != null) return;
            var go = GameObject.Find("CoreMachine");
            if (go == null) return;
            _core = go.transform;
            var glow = new List<Renderer>();
            var bases = new List<Color>();
            var rings = new List<Transform>();
            foreach (var t in _core.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "Ring_Outer" || t.name == "Ring_Mid" || t.name == "Ring_Inner") rings.Add(t);
                var r = t.GetComponent<Renderer>();
                var m = r != null ? r.sharedMaterial : null;
                if (m == null || !m.HasProperty(CoreEmissionId) || m.name.IndexOf("Jade", System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                glow.Add(r);
                bases.Add(m.GetColor(CoreEmissionId));
            }
            _coreGlow = glow.ToArray();
            _coreGlowBase = bases.ToArray();
            _coreRings = rings.ToArray();
            _coreBlock = new MaterialPropertyBlock();
            _coreMouth = _core.position + Vector3.up * CoreCrystalY;
            // The pivot of the rings (2026-11-30): the three rings, where they are in the world, now hang under one
            // transform at the crystal, which can be turned towards a unit. The ghost of the machine (BattleController.Pad.cs)
            // keeps its own list of renderers and materials, so moving them in the hierarchy changes nothing there.
            if (_coreAim == null && rings.Count > 0)
            {
                var aim = new GameObject("CoreAim");
                aim.transform.SetParent(_core, false);
                aim.transform.position = _coreMouth;
                foreach (var r in rings) r.SetParent(aim.transform, true);
                _coreAim = aim.transform;
            }
            if (_coreOrb == null)
            {
                // The orb and the bolt take the jade of the guards' fire (BattleController.Weapons.cs): a saturated body
                // that reads over pale stone, and a hot centre of light inside it.
                EnsureWeapons();
                _coreOrb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                _coreOrb.name = "CoreOrb";
                Destroy(_coreOrb.GetComponent<Collider>());
                _coreOrb.transform.SetParent(_root, false);
                _coreMat = new Material(_standIn) { color = CoreJade };
                bool own = !CoreShotOld && _shellBody != null && _shellCore != null;
                _coreOrb.GetComponent<Renderer>().sharedMaterial = own ? _shellBody : _coreMat;
                if (own) CoreOf(_coreOrb, false, _shellCore);
                _coreOrb.SetActive(false);
            }
        }

        // Called once a frame from SyncTowers. Reads the rules, writes appearance.
        void UpdateCoreView()
        {
            var s = _state;
            FindCore();
            if (_coreGlow == null) return;
            float hurt = 1f - s.CoreHpFraction;
            float charge = s.Config.coreAttackEnabled && s.CoreCharging ? s.CoreCharge01 : 0f;
            float t = Time.time;
            // How far the core is hurt, in two steps that are said once each: half left, a quarter left (2026-11-30).
            int stage = hurt >= 0.75f ? 2 : hurt >= 0.5f ? 1 : 0;
            if (stage > _coreHurtStage)
            {
                _coreHurtStage = stage;
                if (s.Result == RunResult.Running && !CoreShotOld)
                {
                    _coreHurtAt = t;
                    Toast(stage == 2 ? "界核严重受损" : "界核已失去一半生命", HudSkin.Danger);
                    _fx.Burst(CoreGround, 3.2f, CoreHurt, 0.8f, 8f);
                    SndAt("core_alarm", _coreMouth);          // one stroke of a lower bell (SoundKit.CoreAlarm)
                }
            }
            // Unsteady light as the core is hurt: a noise that gets faster and deeper, with bright spikes.
            float noise = Mathf.PerlinNoise(t * (1.6f + 5f * hurt), 0.37f);
            float spike = Mathf.PerlinNoise(t * 9f, 7.3f);
            float stead = 1f - hurt * (0.55f * noise + (hurt > 0.6f && spike > 0.72f ? -0.9f : 0f));
            Color light = Color.Lerp(CoreJade, CoreHurt, Mathf.Pow(hurt, 0.7f));
            // At rest the light is the material's own (BS_JadeGlow was built at 0.6, 3.6, 3.8: a cyan that still has
            // colour after the tone mapping). The first build (Q103) set three times that at rest, and the crystal and
            // the glow rings were white blobs without a hue (Evidence/Cam10_Q103/cam2.png, bottom of the frame).
            // The charge raises it to a little over twice the rest.
            float k = (1f + 1.3f * charge) * stead;
            // The flare of a hit taken (CoreStruck): white and three times as bright at the first instant, gone in a quarter of a second.
            float struck = (t - _coreStruckAt) / 0.25f;
            if (struck >= 0f && struck < 1f) { float f = 1f - struck; light = Color.Lerp(light, Color.white, 0.85f * f); k *= 1f + 2.2f * f; }
            // The flash of a release (2026-11-30): the crystal's light jumps and is back in 0.14 s.
            float flashed = (t - _coreFlashAt) / 0.14f;
            if (flashed >= 0f && flashed < 1f) k *= 1f + 1.6f * (1f - flashed);
            for (int i = 0; i < _coreGlow.Length; i++)
            {
                var r = _coreGlow[i];
                if (r == null) continue;
                Color b = _coreGlowBase[i];
                // the colour's share of its own brightness, so that each part keeps its built intensity
                float lum = (b.r + b.g + b.b) / 3f;
                _coreBlock.SetColor(CoreEmissionId, new Color(light.r * lum, light.g * lum, light.b * lum) * k);
                r.SetPropertyBlock(_coreBlock);
            }
            // The rings turn, faster while the core charges, more slowly as it is hurt; after a release their spin jumps
            // and eases off (the kick, 1 at the release, gone in 0.55 s).
            _coreRingKick = Mathf.Max(0f, _coreRingKick - Time.deltaTime / 0.55f);
            if (_coreRings != null)
            {
                float turn = (7f - 3.5f * hurt + 70f * charge) * (1f + 9f * _coreRingKick) * Time.deltaTime;
                float[] signs = { 1f, -1f, 1f };
                for (int i = 0; i < _coreRings.Length && i < 3; i++)
                    _coreRings[i].Rotate(0f, turn * signs[i] * (1f + 0.4f * i), 0f);
            }
            // The rings turn towards the unit the core has locked, as far as the charge has gone, and come back after
            // the release; at the release the assembly nods (2026-11-30).
            if (_coreAim != null && !CoreShotOld)
            {
                EnemyRig tr = null;
                bool aiming = s.Config.coreAttackEnabled && s.CoreCharging && _rigs.TryGetValue(s.CoreTargetId, out tr) && tr != null && tr.go != null && !tr.DeathStarted;
                Quaternion goal = Quaternion.identity;
                if (aiming)
                {
                    Vector3 flat = tr.HitPoint - _coreMouth;
                    flat.y = 0f;
                    if (flat.sqrMagnitude > 1e-4f) goal = Quaternion.LookRotation(flat.normalized);
                }
                float want = aiming ? Mathf.Pow(charge, 0.6f) : 0f;
                _coreAimK += (want - _coreAimK) * (1f - Mathf.Exp(-Time.deltaTime / (aiming ? 0.06f : 0.35f)));
                float kick = _coreRingKick;
                Quaternion nod = kick > 0f ? Quaternion.Euler(0f, 0f, 14f * kick * Mathf.Sin((1f - kick) * 16f)) : Quaternion.identity;
                _coreAim.rotation = Quaternion.Slerp(Quaternion.identity, goal, _coreAimK) * nod;
            }
            // The charge at the crystal, and the motes that fall in towards it from a shell round the rings.
            if (_coreOrb != null)
            {
                bool show = charge > 0f;
                _coreOrb.SetActive(show);
                if (show)
                {
                    _coreOrb.transform.position = _coreMouth;
                    _coreOrb.transform.localScale = Vector3.one * (CoreShotOld ? 0.22f + 0.5f * charge : 0.26f + 0.66f * charge);
                    if (CoreShotOld) _coreMat.color = Color.Lerp(CoreJade, Color.white, charge * 0.6f);
                }
                if (show && !CoreShotOld)
                {
                    _coreIntake += (90f + 170f * charge) * Time.deltaTime;
                    while (_coreIntake >= 1f)
                    {
                        _coreIntake -= 1f;
                        Vector3 side = Random.onUnitSphere;
                        Vector3 at = _coreMouth + new Vector3(side.x, side.y * 0.6f, side.z) * WeaponFx.Range(0.95f, 1.45f);
                        float travel = WeaponFx.Range(0.17f, 0.25f);
                        Vector3 swirl = Vector3.Cross(Vector3.up, at - _coreMouth).normalized * WeaponFx.Range(0.5f, 1.3f);
                        _particles.Emit(at, (_coreMouth - at) / travel + swirl, JadeBody, WeaponFx.Range(0.10f, 0.17f), travel, 0f, 0f, 0f, 0.02f);
                    }
                }
            }
            // Sparks while the core is badly hurt, and a slow amber ring that beats round its foot (2026-11-30).
            if (hurt > 0.66f && s.Result == RunResult.Running)
            {
                if (t >= _coreBeatAt)
                {
                    _coreBeatAt = t + 1.0f;
                    _fx.Burst(CoreGround, 3.0f, new Color(CoreHurt.r, CoreHurt.g, CoreHurt.b, 0.75f), 1.0f, 4f);
                }
                if (t >= _coreSparkAt)
                {
                    _coreSparkAt = t + WeaponFx.Range(0.45f, 1.1f);
                    int n = 4 + Random.Range(0, 4);       // look only: the rules draw nothing from here
                    Vector3 at = _core.position + Vector3.up * WeaponFx.Range(1.8f, 3.4f);
                    for (int i = 0; i < n; i++)
                    {
                        Vector3 side = Random.onUnitSphere; side.y = Mathf.Abs(side.y);
                        _particles.Emit(at + side * 0.35f, side * WeaponFx.Range(1.2f, 3f) + Vector3.up * 1.5f,
                            CoreHurt, 0.13f, WeaponFx.Range(0.45f, 0.9f), 9f, 1f, 0f, 0.03f);
                    }
                }
            }
        }

        void OnCoreCharge(string payload)
        {
            FirstUse.Mark("core:charge");
            FindCore();
            SndAt("core_charge", _coreMouth);     // a breath drawn in while the core charges (BattleSound, 2026-11-27)
        }

        // The rules settled the core's bolt on the tick of the release. It is shown flying now and landing on the
        // unit (flash and nudge when it arrives); a kill it caused waits for that (MarkDeath holds it while a shot
        // is flying at the unit). Rule state is never written from here.
        void SpawnCoreShot(int enemyId)
        {
            if (!_rigs.TryGetValue(enemyId, out var rig)) return;
            FindCore();
            if (_coreMat == null) { Impact(enemyId); return; }   // no core machine on the field: the hit lands at once
            FirstUse.Mark("core:shot");
            _coreShotsShown++;
            _firedWeapon++;                                     // it must land with its effect, like a guard's shot
            Vector3 from = _coreMouth, to = rig.HitPoint;
            float d = Vector3.Distance(from, to);
            Vector3 dir = (to - from).normalized;
            OpenFxGate("fxcore", from, to);
            Vector3 ground = rig.Position;
            if (CoreShotOld)
            {
                // As it was to Q187 (since Q106): a larger bolt with a longer trail, and a ring leaves the core with it.
                Shot old = SpawnShot(_coreMat, from, to, Mathf.Clamp(d / 42f, 0.11f, 0.19f), enemyId, null, 0.52f);
                old.trail = CoreJade; old.trailEvery = 0.014f; old.trailSize = 0.26f; old.trailLife = 0.34f;
                old.onLand = () => { _fx.Burst(ground, 1.3f, BattleFx.Teal, 0.32f, 7f); _particles.Muzzle(old.last, -dir, CoreJade); };
                _fx.Burst(_core.position + Vector3.up * 0.15f, 1.6f, BattleFx.Teal, 0.4f, 8f);
                _particles.Muzzle(from, dir, CoreJade);
                SndAt("core_shot", from);
                return;
            }
            EnsureWeapons();
            // (2026-11-30) The release, from the core outwards: the rings whip and the crystal flashes (UpdateCoreView); a
            // lance of jade light with a thread of white runs from the crystal to the unit for an instant; a ring
            // leaves the crystal in the plane of the shot; a ring with a dark edge runs out on the ground from the
            // core's foot (the dark edge is what lets a bright ring be read over pale stone, BattleController.Weapons.cs).
            _coreRingKick = 1f;
            _coreFlashAt = Time.time;
            _fx.Beam(from, to, JadeLine, 7f, 0.13f);
            _fx.Beam(from, to, new Color(1f, 0.98f, 0.92f), 2.4f, 0.13f);
            _fx.MouthRing(from, dir, 1.0f, JadeLine, false, 0.26f, 5f);
            Vector3 foot = CoreGround;
            _fx.Burst(foot, 2.4f, JadeLine, 0.5f, 7f);
            _fx.Burst(foot, 2.4f * 1.12f, new Color(JadeDark.r, JadeDark.g, JadeDark.b, 0.55f), 0.5f, 12f);
            Flash(from, JadeBody, 1.3f, 0.18f, 0.7f);
            // The bolt: a jade body with a hot centre, on screen about 0.3 m across, with a tail of light (FlightFx).
            Shot shot = SpawnShot(_shellBody ?? _coreMat, from, to, Mathf.Clamp(d / 42f, 0.11f, 0.19f), enemyId, null, 0.30f);
            if (_shellCore != null) CoreOf(shot.go, false, _shellCore);
            shot.kind = "core";
            shot.dir = dir;
            shot.onLand = () =>
            {
                // Where it arrives: a jade seal on the ground under the unit with a ring outside it, a body of jade with
                // a point of light at the point struck, and sparks thrown back along the bolt's path.
                _fx.Burst(ground, 1.4f, JadeLine, 0.36f, 7f);
                _fx.Burst(ground, 1.4f * 1.12f, new Color(JadeDark.r, JadeDark.g, JadeDark.b, 0.5f), 0.36f, 11f);
                _fx.Disc(ground, 0.85f, new Color(JadeLine.r, JadeLine.g, JadeLine.b, 0.55f), 0.24f);
                Flash(shot.last, JadeBody, 0.9f, 0.16f, 0.6f);
                for (int i = 0; i < 5; i++)
                    Spark(shot.last, -dir * WeaponFx.Range(2f, 4f) + WeaponFx.Scatter(Vector3.up, 1f) * 2.2f, JadeBody, 0.18f, WeaponFx.Range(0.16f, 0.26f), 5f, 1.5f, 0.1f);
            };
            SndAt("core_shot", from);
        }

        // The line of the info panel: what the core is doing.
        void CoreStatus()
        {
            var s = _state;
            float hurt = 1f - s.CoreHpFraction;
            int state = !s.Config.coreAttackEnabled ? 0 : s.CoreCharging ? 1 : hurt > 0.66f ? 3 : hurt > 0.34f ? 2 : 4;
            int pct = s.CoreCharging ? Mathf.RoundToInt(s.CoreCharge01 * 100f) : 0;
            int shots = s.CoreShotsFired;
            if (_mCoreLine.Stale(((long)state << 20) | ((long)pct << 8) | (uint)shots))
                _mCoreLine.Text = state == 0 ? "界核：不会自行攻击"
                                    : state == 1 ? "界核：已锁定 · 蓄能 " + pct + "%"
                                    : state == 3 ? "界核：严重受损 · 出手 " + shots + " 次"
                                    : state == 2 ? "界核：受损 · 出手 " + shots + " 次"
                                                 : "界核：待机 · 出手 " + shots + " 次";
            _coreLineInk = state == 1 ? HudSkin.Jade : state == 3 ? HudSkin.Danger : state == 2 ? HudSkin.Amber : HudSkin.InkDim;
        }

        // The lock: four brackets that close in on the unit the core has taken, the charge under it, and a line
        // from the crystal. Drawn in the interface (screen space), read from the rules.
        void DrawCoreLock()
        {
            if (!_state.CoreCharging || _state.Result != RunResult.Running) return;
            if (!_rigs.TryGetValue(_state.CoreTargetId, out var rig) || rig.Hidden || rig.DeathStarted || rig.go == null) return;
            Vector3 sp = _cam.WorldToScreenPoint(rig.BarPoint);
            if (sp.z < 0f) return;
            float k = HudSkin.S, c = _state.CoreCharge01;
            float gy = Screen.height - sp.y;
            var at = new Vector2(sp.x, gy);
            if (_core != null)
            {
                Vector3 cs = _cam.WorldToScreenPoint(_coreMouth);
                if (cs.z > 0f)
                {
                    var from = new Vector2(cs.x, Screen.height - cs.y);
                    HudDraw.ScreenLine(from, at, 2.5f, new Color(HudSkin.Jade.r, HudSkin.Jade.g, HudSkin.Jade.b, 0.4f + 0.55f * c));
                }
            }
            float half = (36f - 9f * c) * k, arm = 9f * k;
            Color jade = HudSkin.Jade;
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sy = -1; sy <= 1; sy += 2)
                {
                    var corner = at + new Vector2(sx * half, sy * half);
                    HudDraw.ScreenLine(corner, corner + new Vector2(-sx * arm, 0f), 2.5f, jade);
                    HudDraw.ScreenLine(corner, corner + new Vector2(0f, -sy * arm), 2.5f, jade);
                }
            var bar = new Rect(sp.x - 25f * k, gy + 11f * k, 50f * k, 3f * k);
            HudDraw.Fill(bar, new Color(0f, 0f, 0f, 0.6f));
            HudDraw.Fill(new Rect(bar.x, bar.y, bar.width * c, bar.height), jade);
        }
    }
}
